using System;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;
using Typair.Services;

namespace Typair.Desktop.Platform;

[SupportedOSPlatform("windows")]
internal sealed class WindowsPlatformBridge(TimeProvider clock) : IPlatformBridge
{
    private const uint CfUnicodeText = 13;
    private const uint GmemMoveable = 0x0002;
    private const int HwndMessage = -3;

    public async ValueTask<bool> TryWriteClipboardAsync(string normalizedText)
    {
        string text = PasteText.ToPlatformNewLines(normalizedText, "\r\n");
        for (int attempt = 0; ; attempt++)
        {
            // EmptyClipboard needs a non-null owner. Never cross an await with a thread-owned HWND.
            nint owner = CreateWindowExW(0, "STATIC", null, 0, 0, 0, 0, 0, HwndMessage, 0, 0, 0);
            if (owner == 0)
                return false;
            try
            {
                if (OpenClipboard(owner))
                {
                    bool closed;
                    bool written;
                    try
                    {
                        written = WriteUnicodeText(text);
                    }
                    finally
                    {
                        closed = CloseClipboard();
                    }
                    return written && closed;
                }
            }
            finally
            {
                DestroyWindow(owner);
            }

            if (attempt == 4)
                return false;
            await Task.Delay(TimeSpan.FromMilliseconds(10), clock).ConfigureAwait(false);
        }
    }

    private static bool WriteUnicodeText(string text)
    {
        char[] chars = new char[text.Length + 1];
        text.CopyTo(chars.AsSpan());
        nint memory = GlobalAlloc(GmemMoveable, (nuint)chars.Length * sizeof(char));
        if (memory == 0)
            return false;

        try
        {
            nint buffer = GlobalLock(memory);
            if (buffer == 0)
                return false;
            bool unlocked;
            try
            {
                Marshal.Copy(chars, 0, buffer, chars.Length);
            }
            finally
            {
                // The last unlock returns zero on success as well as on error.
                unlocked = !GlobalUnlock(memory) && Marshal.GetLastPInvokeError() == 0;
            }

            if (!unlocked || !EmptyClipboard() || SetClipboardData(CfUnicodeText, memory) == 0)
                return false;
            memory = 0; // Ownership passed to the system, even if CloseClipboard later fails.
            return true;
        }
        finally
        {
            if (memory != 0)
                GlobalFree(memory);
        }
    }

    public ValueTask<bool> TryTriggerPasteAsync() => ValueTask.FromResult(CanInject() && SendPaste());

    public ValueTask<bool> TryTriggerEnterAsync() => ValueTask.FromResult(CanInject() && SendEnter());

    private static bool CanInject()
    {
        nint foreground = GetForegroundWindow();
        if (foreground == 0 || GetWindowThreadProcessId(foreground, out uint pid) == 0)
            return false;

        // UIPI allows only equal or lower integrity. Skip injection if either level is unknown.
        return GetIntegrityLevel(pid) is uint target &&
               GetIntegrityLevel((uint)Environment.ProcessId) is uint current && target <= current;
    }

    private static uint? GetIntegrityLevel(uint pid)
    {
        const uint processQueryLimitedInformation = 0x1000;
        const uint tokenQuery = 0x0008;
        const int tokenIntegrityLevel = 25;
        const int errorInsufficientBuffer = 122;

        using var process = OpenProcess(processQueryLimitedInformation, false, pid);
        if (process.IsInvalid || !OpenProcessToken(process, tokenQuery, out var token))
            return null;

        using (token)
        {
            if (GetTokenInformation(token, tokenIntegrityLevel, 0, 0, out uint size) ||
                Marshal.GetLastPInvokeError() != errorInsufficientBuffer)
                return null;

            nint label = Marshal.AllocHGlobal(checked((int)size));
            try
            {
                if (!GetTokenInformation(token, tokenIntegrityLevel, label, size, out _))
                    return null;

                // TOKEN_MANDATORY_LABEL starts with a SID pointer; its last RID is the integrity level.
                nint sid = Marshal.ReadIntPtr(label);
                if (sid == 0 || !IsValidSid(sid))
                    return null;
                uint count = Marshal.ReadByte(GetSidSubAuthorityCount(sid));
                if (count == 0)
                    return null;
                return (uint)Marshal.ReadInt32(GetSidSubAuthority(sid, count - 1));
            }
            finally
            {
                Marshal.FreeHGlobal(label);
            }
        }
    }

    private const ushort Control = 0x11;

    private static bool KeysDown(ushort key)
    {
        const ushort shift = 0x10, alt = 0x12, leftWin = 0x5B, rightWin = 0x5C;
        return GetAsyncKeyState(Control) < 0 || GetAsyncKeyState(shift) < 0 || GetAsyncKeyState(alt) < 0 ||
               GetAsyncKeyState(leftWin) < 0 || GetAsyncKeyState(rightWin) < 0 || GetAsyncKeyState(key) < 0;
    }

    private static bool SendEnter()
    {
        const ushort enter = 0x0D;
        if (KeysDown(enter))
            return false;

        Input[] keys = [Key(enter), Key(enter, up: true)];
        int size = Marshal.SizeOf<Input>();
        uint sent = SendInput(2, keys, size);
        // A delivered key-down can already submit the draft. Only retry the missing key-up.
        return sent == 2 || (sent == 1 && SendInput(1, [keys[1]], size) == 1);
    }

    private static bool SendPaste()
    {
        const ushort v = 0x56;
        if (KeysDown(v))
            return false;

        Input[] keys = [Key(Control), Key(v), Key(v, up: true), Key(Control, up: true)];
        int size = Marshal.SizeOf<Input>();
        uint sent = SendInput((uint)keys.Length, keys, size);
        if (sent == keys.Length)
            return true;

        // A partial batch can leave synthetic keys down. Release only those keys; never replay V-down.
        if (sent > 0)
        {
            Input[] releases = sent == 2 ? [keys[2], keys[3]] : [keys[3]];
            SendInput((uint)releases.Length, releases, size);
        }
        return false;
    }

    private static Input Key(ushort key, bool up = false) => new()
    {
        Type = 1, // INPUT_KEYBOARD
        Data = new InputData { Keyboard = new KeyboardInput { VirtualKey = key, Flags = up ? 0x0002u : 0 } }
    };

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint Type;
        public InputData Data;
    }

    // MOUSEINPUT determines the union size even for keyboard events (INPUT: 28 bytes x86, 40 x64).
    [StructLayout(LayoutKind.Explicit)]
    private struct InputData
    {
        [FieldOffset(0)] public KeyboardInput Keyboard;
        [FieldOffset(0)] public MouseInput Mouse;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public ushort VirtualKey, ScanCode;
        public uint Flags, Time;
        public nuint ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int X, Y;
        public uint MouseData, Flags, Time;
        public nuint ExtraInfo;
    }

    [DllImport("user32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern nint CreateWindowExW(uint exStyle, string className, string? title, uint style,
        int x, int y, int width, int height, nint parent, nint menu, nint instance, nint parameter);

    [DllImport("user32.dll")]
    private static extern bool DestroyWindow(nint window);

    [DllImport("user32.dll")]
    private static extern bool OpenClipboard(nint owner);

    [DllImport("user32.dll")]
    private static extern bool EmptyClipboard();

    [DllImport("user32.dll")]
    private static extern nint SetClipboardData(uint format, nint memory);

    [DllImport("user32.dll")]
    private static extern bool CloseClipboard();

    [DllImport("kernel32.dll")]
    private static extern nint GlobalAlloc(uint flags, nuint bytes);

    [DllImport("kernel32.dll")]
    private static extern nint GlobalLock(nint memory);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GlobalUnlock(nint memory);

    [DllImport("kernel32.dll")]
    private static extern nint GlobalFree(nint memory);

    [DllImport("user32.dll")]
    private static extern nint GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint pid);

    [DllImport("kernel32.dll")]
    private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, uint pid);

    [DllImport("advapi32.dll")]
    private static extern bool OpenProcessToken(SafeProcessHandle process, uint access, out SafeAccessTokenHandle token);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool GetTokenInformation(SafeAccessTokenHandle token, int infoClass, nint buffer,
        uint length, out uint required);

    [DllImport("advapi32.dll")]
    private static extern bool IsValidSid(nint sid);

    [DllImport("advapi32.dll")]
    private static extern nint GetSidSubAuthorityCount(nint sid);

    [DllImport("advapi32.dll")]
    private static extern nint GetSidSubAuthority(nint sid, uint index);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);

    [DllImport("user32.dll")]
    private static extern uint SendInput(uint count, [In] Input[] inputs, int size);
}
