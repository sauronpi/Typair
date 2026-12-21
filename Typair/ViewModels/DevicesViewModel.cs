using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Typair.Models;
using Typair.Services;

namespace Typair.ViewModels;

public partial class DevicesViewModel(DeviceStore store) : ViewModelBase
{
    [ObservableProperty]
    public partial IReadOnlyList<PairedDevice> Devices { get; private set; } = [];

    [ObservableProperty]
    public partial string? Error { get; private set; }

    public void Refresh() => Update(null);

    [RelayCommand]
    private void Revoke(Guid deviceId) => Update(() => store.Revoke(deviceId));

    [RelayCommand]
    public void RevokeAll() => Update(store.RevokeAll);

    private void Update(Action? change)
    {
        try
        {
            change?.Invoke();
            Devices = store.GetDevices();
            Error = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Error = "无法读取或更新设备列表，请检查设备文件及访问权限。";
        }
    }
}
