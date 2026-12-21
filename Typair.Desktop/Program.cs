using System;
using System.Threading;
using Avalonia;
using Avalonia.Threading;
using Typair.Desktop.Platform;
using Typair.Desktop.Server;
using Typair.Services;
using Typair.ViewModels;
using Typair.Views;

namespace Typair.Desktop;

sealed class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        var clock = TimeProvider.System;
        var codes = new PairingCodeService(clock);
        var settings = new AppSettingsStore(Environment.GetEnvironmentVariable("TYPAIR_DATA_DIR"));
        var devices = new DeviceStore(clock, settings.DevicesPath);
        IPlatformBridge bridge = OperatingSystem.IsWindows()
            ? new WindowsPlatformBridge(clock) : new UnsupportedPlatformBridge();
        using var paste = new PasteService(bridge, clock);
        var server = new TypairServer(codes, devices, paste);
        int port = settings.ResolvePort(Environment.GetEnvironmentVariable("TYPAIR_PORT"));
        var host = new ServerController(server, settings);

        // Keep the desktop lifetime on the entry STA and stop HTTP before disposing the paste channel.
        try
        {
            var error = host.StartAsync(port).GetAwaiter().GetResult();
            var pairing = new PairingViewModel(codes, host.Port ?? port, error, host.ApplyAsync);
            var tray = new TrayController(pairing, devices, paste);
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
            host.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
