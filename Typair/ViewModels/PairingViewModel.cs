using System.Collections.Generic;
using System.Linq;
using System.Net;
using CommunityToolkit.Mvvm.ComponentModel;
using QRCoder;

namespace Typair.ViewModels;

public partial class PairingViewModel : ViewModelBase
{
    private readonly int _port;
    private readonly string _code;

    public PairingViewModel(IReadOnlyList<IPAddress> addresses, int port, string code)
    {
        Addresses = addresses;
        _port = port;
        _code = code;
        SelectedAddress = addresses.FirstOrDefault();
    }

    public IReadOnlyList<IPAddress> Addresses { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Address))]
    public partial IPAddress? SelectedAddress { get; set; }

    public string Address => SelectedAddress is null
        ? "未找到可用的 IPv4 地址，请联网后重新打开配对窗口。"
        : $"http://{SelectedAddress}:{_port}/";

    public byte[]? CreateQrPng() => SelectedAddress is null ? null :
        PngByteQRCodeHelper.GetQRCode($"{Address}?pair={_code}", QRCodeGenerator.ECCLevel.M, 8, true);
}
