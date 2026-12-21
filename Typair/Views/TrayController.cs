using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform;
using CommunityToolkit.Mvvm.Input;
using Typair.Services;
using Typair.ViewModels;

namespace Typair.Views;

public sealed class TrayController(PairingCodeService codes, DeviceStore devices, PasteService paste, int port)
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
            var addresses = new LanAddressService().GetAddresses();
            _pairingWindow = new PairingWindow
            {
                DataContext = new PairingViewModel(addresses, port, codes.Generate())
            };
            _pairingWindow.Closed += (_, _) =>
            {
                codes.Cancel();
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
