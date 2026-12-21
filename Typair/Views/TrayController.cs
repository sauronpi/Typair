using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;
using Typair.Services;
using Typair.ViewModels;

namespace Typair.Views;

public sealed class TrayController(PairingViewModel pairing, DeviceStore devices, PasteService paste)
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
        var menu = new NativeMenu
        {
            Items =
            {
                new NativeMenuItem("配对") { Command = new RelayCommand(OpenPairing) },
                new NativeMenuItem("管理设备") { Command = new RelayCommand(OpenDevices) },
                pause,
                new NativeMenuItem("撤销全部配对") { Command = new RelayCommand(RevokeAll) },
                new NativeMenuItem("退出") { Command = new RelayCommand(() => lifetime.Shutdown()) }
            }
        };
        using var icon = AssetLoader.Open(new Uri("avares://Typair/Assets/avalonia-logo.ico"));
        var tray = new TrayIcon { Icon = new WindowIcon(icon), ToolTipText = "Typair", Menu = menu, IsVisible = true };
        TrayIcon.SetIcons(app, [tray]);
        lifetime.Exit += (_, _) => tray.Dispose();
        if (pairing.Error is not null)
            Dispatcher.UIThread.Post(OpenPairing);
    }

    public void OnPaired()
    {
        _pairingWindow?.Close();
        if (_devicesWindow is not null)
            _devices.Refresh();
    }

    private void OpenPairing()
    {
        if (_pairingWindow is null)
        {
            pairing.Open(new LanAddressService().GetAddresses());
            _pairingWindow = new PairingWindow { DataContext = pairing };
            _pairingWindow.Closed += (_, _) =>
            {
                pairing.Close();
                _pairingWindow.DataContext = null;
                _pairingWindow = null;
            };
        }
        _pairingWindow.WindowState = WindowState.Normal;
        _pairingWindow.Show();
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
        _devicesWindow.WindowState = WindowState.Normal;
        _devicesWindow.Show();
    }

    private void RevokeAll()
    {
        _devices.RevokeAll();
        if (_devices.Error is not null && _devicesWindow is null)
            ShowDevices();
    }
}
