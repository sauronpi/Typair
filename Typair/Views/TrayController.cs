using System;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;
using Typair.Services;
using Typair.ViewModels;

[assembly: InternalsVisibleTo("Typair.Tests")]

namespace Typair.Views;

public sealed class TrayController(PairingViewModel pairing, DeviceStore devices, PasteService paste,
    IAccessibilityPermission? accessibility = null)
{
    private readonly DevicesViewModel _devices = new(devices);
    private PairingWindow? _pairingWindow;
    private DevicesWindow? _devicesWindow;

    public void Attach(Application app)
    {
        if (app.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime lifetime)
            return;
        var pause = new NativeMenuItem("暂停接收");
        pause.Command = new RelayCommand(() =>
        {
            paste.IsPaused = !paste.IsPaused;
            pause.Header = paste.IsPaused ? "恢复接收" : "暂停接收";
        });
        var menu = new NativeMenu();
        AddPairingItems(menu, OpenPairing);
        menu.Add(new NativeMenuItem("管理设备") { Command = new RelayCommand(OpenDevices) });
        bool isMac = OperatingSystem.IsMacOS();
        if (isMac && accessibility is not null)
            AddAccessibilityItem(menu, accessibility);
        menu.Add(pause);
        menu.Add(new NativeMenuItem("撤销全部配对") { Command = new RelayCommand(RevokeAll) });
        menu.Add(new NativeMenuItem("退出") { Command = new RelayCommand(() => lifetime.Shutdown()) });

        string asset = isMac ? "tray-icon-macos-template.png" : "app-icon.ico";
        using var icon = AssetLoader.Open(new Uri($"avares://Typair/Assets/{asset}"));
        var tray = new TrayIcon { ToolTipText = "Typair", Menu = menu };
        if (isMac)
            MacOSProperties.SetIsTemplateIcon(tray, true);
        tray.Icon = new WindowIcon(icon);
        tray.IsVisible = true;
        TrayIcon.SetIcons(app, [tray]);
        lifetime.Exit += (_, _) => tray.Dispose();
        if (pairing.Error is not null)
            Dispatcher.UIThread.Post(() => OpenPairing(quickAccess: false));
    }

    internal static void AddPairingItems(NativeMenu menu, Action<bool> open)
    {
        menu.Add(new NativeMenuItem("配对") { Command = new RelayCommand(() => open(false)) });
        menu.Add(new NativeMenuItem("快速访问") { Command = new RelayCommand(() => open(true)) });
    }

    internal static void AddAccessibilityItem(NativeMenu menu, IAccessibilityPermission accessibility)
    {
        var permission = new NativeMenuItem("辅助功能：未授权，前往设置…");
        permission.Command = new RelayCommand(() =>
        {
            if (!accessibility.HasAccess)
                accessibility.RequestAccessAndOpenSettings();
        });
        menu.Add(permission);
        menu.NeedsUpdate += (_, _) =>
        {
            bool ready = accessibility.HasAccess;
            permission.Header = ready ? "辅助功能：已就绪" : "辅助功能：未授权，前往设置…";
            permission.IsEnabled = !ready;
        };
    }

    public void OnPaired()
    {
        _pairingWindow?.Close();
        if (_devicesWindow is not null)
            _devices.Refresh();
    }

    private void OpenPairing(bool quickAccess)
    {
        if (_pairingWindow is not null)
        {
            pairing.IsQuickAccess = quickAccess;
            _pairingWindow.WindowState = WindowState.Normal;
            _pairingWindow.Activate();
            return;
        }

        pairing.Open(new LanAddressService().GetAddresses(), quickAccess);
        _pairingWindow = new PairingWindow { DataContext = pairing };
        _pairingWindow.Closed += (_, _) =>
        {
            pairing.Close();
            _pairingWindow.DataContext = null;
            _pairingWindow = null;
        };
        ShowWindow(_pairingWindow);
    }

    private void OpenDevices()
    {
        _devices.Refresh();
        ShowDevices();
    }

    private void ShowDevices()
    {
        if (_devicesWindow is null)
        {
            _devicesWindow = new DevicesWindow { DataContext = _devices };
            _devicesWindow.Activated += (_, _) =>
            {
                if (_devices.Error is null)
                    _devices.Refresh();
            };
            _devicesWindow.Closed += (_, _) => _devicesWindow = null;
        }
        ShowWindow(_devicesWindow);
    }

    private static void ShowWindow(Window window)
    {
        window.WindowState = WindowState.Normal;
        if (OperatingSystem.IsMacOS())
            window.ShowActivated = true;
        window.Show();
        if (OperatingSystem.IsMacOS())
            window.Activate();
    }

    private void RevokeAll()
    {
        _devices.RevokeAll();
        if (_devices.Error is not null && _devicesWindow is null)
            ShowDevices();
    }
}
