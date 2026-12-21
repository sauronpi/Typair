using System;
using System.IO;
using System.Linq;
using System.Threading;
using Avalonia;
using Avalonia.Threading;
using Typair.Desktop.Platform;
using Typair.Desktop.Server;
using Typair.Services;
using Typair.Views;

namespace Typair.Desktop;

sealed class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        var clock = TimeProvider.System;
        var codes = new PairingCodeService(clock);
        string? dataDirectory = Environment.GetEnvironmentVariable("TYPAIR_DATA_DIR");
        var devices = new DeviceStore(clock, string.IsNullOrWhiteSpace(dataDirectory)
            ? null : Path.Combine(dataDirectory, "devices.json"));
        IPlatformBridge bridge = OperatingSystem.IsWindows()
            ? new WindowsPlatformBridge(clock) : new UnsupportedPlatformBridge();
        using var paste = new PasteService(bridge, clock);
        var server = new TypairServer(codes, devices, paste);
        string? configuredPort = Environment.GetEnvironmentVariable("TYPAIR_PORT");
        using var host = string.IsNullOrWhiteSpace(configuredPort)
            ? server.Build() : server.Build(ushort.Parse(configuredPort));

        // Keep the desktop lifetime on the entry STA and stop HTTP before disposing the paste channel.
        host.StartAsync().GetAwaiter().GetResult();
        try
        {
            var tray = new TrayController(codes, devices, paste, new Uri(host.Urls.Single()).Port);
            server.Paired += (_, _) => Dispatcher.UIThread.Post(tray.OnPaired);
            return BuildAvaloniaApp()
                .AfterSetup(builder => tray.Attach(builder.Instance!))
                .StartWithClassicDesktopLifetime(args);
        }
        finally
        {
            codes.Cancel();
            // The Avalonia loop has ended and cannot run HTTP shutdown continuations.
            SynchronizationContext.SetSynchronizationContext(null);
            host.StopAsync().GetAwaiter().GetResult();
        }
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
