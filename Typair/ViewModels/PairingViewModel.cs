using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using QRCoder;
using Typair.Services;

namespace Typair.ViewModels;

public partial class PairingViewModel : ViewModelBase
{
    private readonly PairingCodeService _codes;
    private readonly Func<int, Task<string?>> _apply;
    private readonly AppSettingsStore _settings;
    private int? _listeningPort;

    public PairingViewModel(PairingCodeService codes, int port, string? error, Func<int, Task<string?>> apply,
        AppSettingsStore? settings = null)
    {
        _codes = codes;
        _apply = apply;
        _settings = settings ?? new AppSettingsStore(Environment.GetEnvironmentVariable("TYPAIR_DATA_DIR"));
        _listeningPort = error is null ? port : null;
        PortText = port.ToString();
        Error = error;
    }

    public IReadOnlyList<IPAddress> Addresses { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Address), nameof(HasAddress), nameof(QrUrl))]
    public partial IPAddress? SelectedAddress { get; set; }

    [ObservableProperty]
    public partial bool IsQuickAccess { get; set; }

    partial void OnIsQuickAccessChanged(bool value) => RefreshCode();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPairingCode))]
    public partial string? PairingCode { get; private set; }

    public bool HasPairingCode => PairingCode is not null;
    public bool HasAddress => _listeningPort is not null && SelectedAddress is not null;
    public string DefaultHostName => _settings.DefaultHostName;

    [ObservableProperty]
    public partial string? DisplayName { get; set; }

    [ObservableProperty]
    public partial string? PortText { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string? Error { get; private set; }

    public bool HasError => Error is not null;

    public string Address => _listeningPort is null ? "当前未监听，暂时无法配对。"
        : SelectedAddress is null ? "未找到可用的 IPv4 地址，请联网后重新打开配对窗口。"
        : $"http://{SelectedAddress}:{_listeningPort}/";

    public string? QrUrl => !HasAddress ? null : IsQuickAccess ? Address
        : PairingCode is null ? null : $"{Address}?pair={PairingCode}";

    public void Open(IReadOnlyList<IPAddress> addresses, bool quickAccess = false)
    {
        Addresses = addresses;
        SelectedAddress = addresses.FirstOrDefault();
        if (_listeningPort is int port)
        {
            PortText = port.ToString();
            Error = null;
        }
        if (IsQuickAccess == quickAccess)
            RefreshCode();
        else
            IsQuickAccess = quickAccess;

        try
        {
            DisplayName = _settings.ReadDisplayName();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DisplayName = null;
            Error = "无法读取电脑名称，请检查设置文件及访问权限。";
        }
    }

    public void Close()
    {
        Addresses = [];
        SelectedAddress = null;
        RefreshCode();
    }

    private void RefreshCode()
    {
        if (!IsQuickAccess && HasAddress)
            PairingCode = _codes.Generate();
        else
        {
            _codes.Cancel();
            PairingCode = null;
        }
        OnPropertyChanged(nameof(QrUrl));
    }

    [RelayCommand]
    private void ApplyDisplayName()
    {
        try
        {
            _settings.SaveDisplayName(DisplayName);
            DisplayName = DisplayName?.Trim();
            Error = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Error = "无法保存电脑名称，请检查设置文件及访问权限。";
        }
    }

    [RelayCommand]
    private async Task ApplyPortAsync()
    {
        if (!int.TryParse(PortText, out int port) || port is < 1 or > 65535)
        {
            Error = "请输入 1 至 65535 之间的整数端口。";
            return;
        }

        Error = await _apply(port);
        if (Error is not null)
            return;

        PortText = port.ToString();
        if (port != _listeningPort)
        {
            _listeningPort = port;
            // The window may have closed or switched modes while the old listener drained.
            RefreshCode();
            OnPropertyChanged(nameof(Address));
            OnPropertyChanged(nameof(HasAddress));
        }
    }

    public byte[]? CreateQrPng() => QrUrl is { } url
        ? PngByteQRCodeHelper.GetQRCode(url, QRCodeGenerator.ECCLevel.M, 8, true) : null;
}
