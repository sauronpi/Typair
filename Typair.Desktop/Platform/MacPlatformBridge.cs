using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using Typair.Services;

[assembly: InternalsVisibleTo("Typair.Tests")]

namespace Typair.Desktop.Platform;

[SupportedOSPlatform("macos")]
internal sealed class MacPlatformBridge(Func<Func<bool>, ValueTask<bool>> invokeOnMainThread)
    : IPlatformBridge, IAccessibilityPermission
{
    private const ushort V = 0x09, Return = 0x24, LeftCommand = 0x37;
    private const ulong CommandFlag = 0x00100000;
    private const int HidSystemState = 1;
    private const uint HidEventTap = 0;

    internal Func<bool> IsTrusted { get; init; } = AXIsProcessTrusted;
    internal Func<bool> CanPost { get; init; } = CGPreflightPostEventAccess;
    internal Func<bool> SecureInput { get; init; } = IsSecureEventInputEnabled;
    internal Func<ushort, bool> KeyDown { get; init; } = key => CGEventSourceKeyState(HidSystemState, key);
    internal Func<ushort, bool, nint> CreateKey { get; init; } = (key, down) => CGEventCreateKeyboardEvent(0, key, down);
    internal Action<nint, ulong> SetFlags { get; init; } = CGEventSetFlags;
    internal Action<uint, nint> PostKey { get; init; } = CGEventPost;
    internal Action<nint> ReleaseKey { get; init; } = CFRelease;

    public bool HasAccess => IsTrusted() && CanPost();

    public bool RequestAccessAndOpenSettings()
    {
        if (pthread_main_np() == 0)
            return false;

        return WithAppKit(() =>
        {
            // Requesting PostEvent before AX trust can leave preflight denied for this process.
            var services = NativeLibrary.Load(ApplicationServices);
            try
            {
                var prompt = Marshal.ReadIntPtr(NativeLibrary.GetExport(services, "kAXTrustedCheckOptionPrompt"));
                var enabled = Marshal.ReadIntPtr(NativeLibrary.GetExport(services, "kCFBooleanTrue"));
                var options = Message(Class("NSDictionary"), Selector("dictionaryWithObject:forKey:"), enabled, prompt);
                AXIsProcessTrustedWithOptions(options);
            }
            finally
            {
                NativeLibrary.Free(services);
            }

            var workspace = Message(Class("NSWorkspace"), Selector("sharedWorkspace"));
            var address = String("x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility");
            var url = Message(Class("NSURL"), Selector("URLWithString:"), address);
            return url != 0 && OpenUrl(workspace, Selector("openURL:"), url);
        });
    }

    public ValueTask<bool> TryWriteClipboardAsync(string normalizedText) => invokeOnMainThread(() =>
        WithAppKit(() =>
        {
            var board = Message(Class("NSPasteboard"), Selector("generalPasteboard"));
            var type = String("public.utf8-plain-text");
            var text = String(normalizedText);
            if (board == 0 || type == 0 || text == 0)
                return false;

            Message(board, Selector("clearContents"));
            return SetString(board, Selector("setString:forType:"), text, type);
        }));

    public ValueTask<bool> TryTriggerPasteAsync() => invokeOnMainThread(() => TrySend(V));
    public ValueTask<bool> TryTriggerEnterAsync() => invokeOnMainThread(() => TrySend(Return));

    private bool TrySend(ushort key)
    {
        if (SecureInput() || !HasAccess || KeyDown(key))
            return false;

        // The HID virtual keys from right Command through Fn include both sides and Caps Lock.
        for (ushort modifier = 0x36; modifier <= 0x3F; modifier++)
            if (KeyDown(modifier))
                return false;

        ReadOnlySpan<(ushort Key, bool Down, ulong Flags)> sequence = key == V
            ? [(LeftCommand, true, CommandFlag), (V, true, CommandFlag), (V, false, CommandFlag), (LeftCommand, false, 0)]
            : [(Return, true, 0), (Return, false, 0)];
        Span<nint> events = stackalloc nint[sequence.Length];
        int created = 0;
        try
        {
            // CGEventPost has no rollback. Prepare every release before posting the first press.
            foreach (var step in sequence)
            {
                var handle = CreateKey(step.Key, step.Down);
                if (handle == 0)
                    return false;
                events[created++] = handle;
                SetFlags(handle, step.Flags);
            }

            int target = key == V ? 1 : 0;
            if (key == V)
                PostKey(HidEventTap, events[0]);
            try
            {
                PostKey(HidEventTap, events[target]);
                PostKey(HidEventTap, events[target + 1]);
            }
            finally
            {
                if (key == V)
                    PostKey(HidEventTap, events[^1]);
            }
            return true;
        }
        finally
        {
            while (created > 0)
                ReleaseKey(events[--created]);
        }
    }

    private static bool WithAppKit(Func<bool> action)
    {
        // A command-line host may not have loaded AppKit when resolving Objective-C classes.
        var framework = NativeLibrary.Load("/System/Library/Frameworks/AppKit.framework/AppKit");
        nint pool = 0;
        try
        {
            pool = objc_autoreleasePoolPush();
            return action();
        }
        finally
        {
            if (pool != 0)
                objc_autoreleasePoolPop(pool);
            NativeLibrary.Free(framework);
        }
    }

    private static nint String(string value) => FromUtf8(Class("NSString"), Selector("stringWithUTF8String:"), value);

    private const string ObjC = "/usr/lib/libobjc.A.dylib";
    private const string Graphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    private const string ApplicationServices = "/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices";

    [DllImport("/usr/lib/libSystem.B.dylib")]
    private static extern int pthread_main_np();

    [DllImport(ObjC)]
    private static extern nint objc_autoreleasePoolPush();

    [DllImport(ObjC)]
    private static extern void objc_autoreleasePoolPop(nint pool);

    [DllImport(ObjC, EntryPoint = "objc_getClass")]
    private static extern nint Class(string name);

    [DllImport(ObjC, EntryPoint = "sel_registerName")]
    private static extern nint Selector(string name);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern nint Message(nint receiver, nint selector);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern nint Message(nint receiver, nint selector, nint argument);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern nint Message(nint receiver, nint selector, nint value, nint key);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    private static extern nint FromUtf8(nint receiver, nint selector, [MarshalAs(UnmanagedType.LPUTF8Str)] string text);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool SetString(nint receiver, nint selector, nint text, nint type);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool OpenUrl(nint receiver, nint selector, nint url);

    [DllImport(ApplicationServices)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool AXIsProcessTrusted();

    [DllImport(ApplicationServices)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool AXIsProcessTrustedWithOptions(nint options);

    [DllImport("/System/Library/Frameworks/Carbon.framework/Carbon")]
    [return: MarshalAs(UnmanagedType.I1)]
    internal static extern bool IsSecureEventInputEnabled();

    [DllImport(Graphics)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool CGPreflightPostEventAccess();


    [DllImport(Graphics)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool CGEventSourceKeyState(int state, ushort key);

    [DllImport(Graphics)]
    private static extern nint CGEventCreateKeyboardEvent(nint source, ushort key, [MarshalAs(UnmanagedType.I1)] bool down);

    [DllImport(Graphics)]
    private static extern void CGEventSetFlags(nint keyboardEvent, ulong flags);

    [DllImport(Graphics)]
    private static extern void CGEventPost(uint tap, nint keyboardEvent);

    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static extern void CFRelease(nint value);
}
