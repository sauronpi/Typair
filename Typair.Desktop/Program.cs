using System;
using System.Threading;
using System.Threading.Tasks;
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
        using var uiLifetime = OperatingSystem.IsMacOS() ? new CancellationTokenSource() : null;
        Dispatcher? uiThread = null;
        IPlatformBridge bridge = OperatingSystem.IsWindows() ? new WindowsPlatformBridge(clock)
            : OperatingSystem.IsMacOS() ? new MacPlatformBridge(InvokeOnUiThreadAsync)
            : new UnsupportedPlatformBridge();
        using var paste = new PasteService(bridge, clock);
        var server = new TypairServer(codes, devices, paste, settings);
        int port = settings.ResolvePort(Environment.GetEnvironmentVariable("TYPAIR_PORT"));
        var host = new ServerController(server, settings);

        // Keep the desktop lifetime on the entry STA and stop HTTP before disposing the paste channel.
        try
        {
            var error = host.StartAsync(port).GetAwaiter().GetResult();
            var pairing = new PairingViewModel(codes, host.Port ?? port, error, host.ApplyAsync, settings);
            var tray = new TrayController(pairing, devices, paste, bridge as IAccessibilityPermission);
            server.Paired += (_, _) => Dispatcher.UIThread.Post(tray.OnPaired);
            return BuildAvaloniaApp()
                .AfterSetup(builder =>
                {
                    Volatile.Write(ref uiThread, Dispatcher.UIThread);
                    tray.Attach(builder.Instance!);
                })
                .StartWithClassicDesktopLifetime(args);
        }
        finally
        {
            uiLifetime?.Cancel();
            codes.Cancel();
            // The Avalonia loop has ended and cannot run HTTP shutdown continuations.
            SynchronizationContext.SetSynchronizationContext(null);
            host.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }

        async ValueTask<bool> InvokeOnUiThreadAsync(Func<bool> action)
        {
            // HTTP starts before Avalonia and drains after the UI loop has stopped.
            var dispatcher = Volatile.Read(ref uiThread);
            if (dispatcher is null || uiLifetime is null || uiLifetime.IsCancellationRequested)
                return false;
            try
            {
                return await dispatcher.InvokeAsync(action, DispatcherPriority.Normal, uiLifetime.Token)
                    .GetTask().ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (uiLifetime.IsCancellationRequested)
            {
                return false;
            }
        }
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .With(new MacOSPlatformOptions { ShowInDock = false })
            .WithInterFont()
            .LogToTrace();
}
