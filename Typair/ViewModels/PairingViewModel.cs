using System;
using System.Collections.Generic;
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
    private int? _listeningPort;
    private string? _code;

    public PairingViewModel(PairingCodeService codes, int port, string? error, Func<int, Task<string?>> apply)
    {
        _codes = codes;
        _apply = apply;
        _listeningPort = error is null ? port : null;
        PortText = port.ToString();
        Error = error;
    }

    public IReadOnlyList<IPAddress> Addresses { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Address))]
    public partial IPAddress? SelectedAddress { get; set; }

    [ObservableProperty]
    public partial string? PortText { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string? Error { get; private set; }

    public bool HasError => Error is not null;

    public string Address => _listeningPort is null ? "当前未监听，暂时无法配对。"
        : SelectedAddress is null ? "未找到可用的 IPv4 地址，请联网后重新打开配对窗口。"
        : $"http://{SelectedAddress}:{_listeningPort}/";

    public void Open(IReadOnlyList<IPAddress> addresses)
    {
        Addresses = addresses;
        SelectedAddress = addresses.FirstOrDefault();
        if (_listeningPort is int port)
        {
            PortText = port.ToString();
            Error = null;
            _code = _codes.Generate();
        }
    }

    public void Close()
    {
        _codes.Cancel();
        _code = null;
        Addresses = [];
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
            // The window can close while the old listener drains.
            if (Addresses.Count > 0)
                _code = _codes.Generate();
            OnPropertyChanged(nameof(Address));
        }
    }

    public byte[]? CreateQrPng() => SelectedAddress is null || _code is null ? null :
        PngByteQRCodeHelper.GetQRCode($"{Address}?pair={_code}", QRCodeGenerator.ECCLevel.M, 8, true);
}
