using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Typair.Desktop.Platform;
using Typair.Models;
using Typair.Services;

namespace Typair.Tests;

// dotnet run --project Typair.Tests/Typair.Tests.csproj -p:MacPlatformProbe=true -- clipboard|denied|secure
[SupportedOSPlatform("macos")]
internal static class MacPlatformProbe
{
    private const string Sample = "Typair 中文 English 😀\n\n第二行\tTab\\n";

    public static int Main(string[] args)
    {
        if (!OperatingSystem.IsMacOS() || args is not ["clipboard" or "denied" or "secure"])
            return 2;

        Assert.Equal(1, pthread_main_np());
        int checks = 0;
        var bridge = new MacPlatformBridge(action =>
        {
            Assert.Equal(1, pthread_main_np());
            return new(action());
        })
        {
            SecureInput = () =>
            {
                checks++;
                bool secure = MacPlatformBridge.IsSecureEventInputEnabled();
                Console.WriteLine($"gate: secure={secure}");
                Assert.Equal(args[0] == "secure", secure);
                return secure;
            },
            PostKey = (_, _) => throw new InvalidOperationException("Unexpected event delivery attempt.")
        };
        bool trusted = bridge.IsTrusted(), canPost = bridge.CanPost();
        bool before = MacPlatformBridge.IsSecureEventInputEnabled();
        Console.WriteLine($"{args[0]} pid={Environment.ProcessId} main=1 AX={trusted} post={canPost} secure={before}");
        if (args[0] == "clipboard")
        {
            Assert.True(bridge.TryWriteClipboardAsync(Sample).GetAwaiter().GetResult());
            CheckClipboard(Sample);
            return 0;
        }

        if (args[0] == "denied" && (trusted || before))
        {
            Console.Error.WriteLine("Requires an untrusted process without secure input; not tested.");
            return 3;
        }

        bool enable = args[0] == "secure";
        if (enable)
            Assert.Equal(0, EnableSecureEventInput());
        try
        {
            Assert.Equal(enable, MacPlatformBridge.IsSecureEventInputEnabled());
            var observed = new ObservedBridge(bridge);
            using var service = new PasteService(observed, TimeProvider.System, _ => Task.CompletedTask);
            string text = args[0] + ": " + Sample;
            var result = service.PasteAsync(Guid.NewGuid(), "probe", text, submit: true).GetAwaiter().GetResult();
            Console.WriteLine($"written={observed.Written} paste={observed.Pasted} result={result} enterCalls={observed.Enters} secureChecks={checks}");
            Assert.True(observed.Written);
            Assert.False(observed.Pasted);
            Assert.Equal(PasteResult.CopiedOnly, result);
            Assert.Equal(0, observed.Enters);
            Assert.Equal(1, checks);
        }
        finally
        {
            if (enable)
            {
                int status = DisableSecureEventInput();
                bool after = MacPlatformBridge.IsSecureEventInputEnabled();
                Console.WriteLine($"disable={status} secureAfter={after}");
                Assert.Equal(0, status);
                Assert.Equal(before, after);
            }
        }
        CheckClipboard(args[0] + ": " + Sample);
        return 0;
    }

    private static void CheckClipboard(string text)
    {
        using var reader = Process.Start(new ProcessStartInfo("/usr/bin/pbpaste")
        {
            RedirectStandardOutput = true,
            Environment = { ["LC_ALL"] = "en_US.UTF-8" }
        })!;
        using var data = new MemoryStream();
        reader.StandardOutput.BaseStream.CopyTo(data);
        reader.WaitForExit();
        Assert.Equal(0, reader.ExitCode);
        Assert.True(Encoding.UTF8.GetBytes(text).AsSpan().SequenceEqual(data.ToArray()), "Unexpected clipboard bytes.");
        Console.WriteLine($"pbpaste: {data.Length} UTF-8 bytes identical");
    }

    private sealed class ObservedBridge(IPlatformBridge inner) : IPlatformBridge
    {
        public bool? Written { get; private set; }
        public bool? Pasted { get; private set; }
        public int Enters { get; private set; }

        public async ValueTask<bool> TryWriteClipboardAsync(string normalizedText)
        {
            bool written = await inner.TryWriteClipboardAsync(normalizedText);
            Written = written;
            return written;
        }

        public async ValueTask<bool> TryTriggerPasteAsync()
        {
            bool pasted = await inner.TryTriggerPasteAsync();
            Pasted = pasted;
            return pasted;
        }

        public ValueTask<bool> TryTriggerEnterAsync()
        {
            Enters++;
            return inner.TryTriggerEnterAsync();
        }
    }

    [DllImport("/usr/lib/libSystem.B.dylib")]
    private static extern int pthread_main_np();

    [DllImport("/System/Library/Frameworks/Carbon.framework/Carbon")]
    private static extern int EnableSecureEventInput();

    [DllImport("/System/Library/Frameworks/Carbon.framework/Carbon")]
    private static extern int DisableSecureEventInput();
}
