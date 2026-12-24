using System.Net;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.Time.Testing;
using QRCoder;
using Typair.Services;
using Typair.ViewModels;

namespace Typair.Tests;

public sealed class PairingViewModelTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory();
    private readonly PairingCodeService _codes = new(new FakeTimeProvider());
    private readonly AppSettingsStore _settings;
    private readonly TaskCompletionSource<string?> _apply = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly PairingViewModel _model;

    public PairingViewModelTests()
    {
        _settings = new AppSettingsStore(_directory.FullName, "Office");
        _model = new PairingViewModel(_codes, 51900, null, _ => _apply.Task, _settings);
    }

    public void Dispose() => _directory.Delete(recursive: true);

    // Check for any outstanding code, including one not exposed by the view model.
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_code")]
    private static extern ref string? ActiveCode(PairingCodeService service);

    private void AssertPairing(string address, string code)
    {
        Assert.True(_model.HasPairingCode);
        Assert.Equal(code, ActiveCode(_codes));
        Assert.Equal(address, _model.Address);
        string pairingUrl = address + "?pair=" + code;
        Assert.Equal(pairingUrl, _model.QrUrl);
        Assert.Equal(PngByteQRCodeHelper.GetQRCode(pairingUrl, QRCodeGenerator.ECCLevel.M, 8, true), _model.CreateQrPng());
    }

    [Fact]
    public void OpenReplacesCodeAddressChangeRedrawsQrAndCloseCancelsCode()
    {
        string previous = _codes.Generate();
        var second = IPAddress.Parse("192.168.1.20");
        _model.Open([IPAddress.Loopback, second]);
        Assert.False(_codes.TryConsume(previous));
        string code = Assert.IsType<string>(_model.PairingCode);
        Assert.Equal(32, code.Length);
        AssertPairing("http://127.0.0.1:51900/", code);

        Assert.PropertyChanged(_model, nameof(PairingViewModel.QrUrl), () => _model.SelectedAddress = second);
        AssertPairing("http://192.168.1.20:51900/", code);

        _model.Close();
        Assert.False(_codes.TryConsume(code));
        Assert.False(_model.HasPairingCode);
        Assert.Null(_model.PairingCode);
        Assert.Null(_model.QrUrl);
        Assert.Null(_model.CreateQrPng());
    }

    [Fact]
    public async Task PortCompletionWhileOpenReplacesCodeAndUpdatesAddressAndQr()
    {
        _model.Open([IPAddress.Loopback]);
        string old = Assert.IsType<string>(_model.PairingCode);
        _model.PortText = "52000";
        var change = _model.ApplyPortCommand.ExecuteAsync(null);
        Assert.False(change.IsCompleted);
        AssertPairing("http://127.0.0.1:51900/", old);

        _apply.SetResult(null);
        await change;
        Assert.False(_codes.TryConsume(old));
        string code = Assert.IsType<string>(_model.PairingCode);
        Assert.NotEqual(old, code);
        AssertPairing("http://127.0.0.1:52000/", code);
        Assert.True(_codes.TryConsume(code));
    }

    [Fact]
    public async Task PortCompletionAfterCloseDoesNotIssueAnotherCode()
    {
        _model.Open([IPAddress.Loopback]);
        string code = Assert.IsType<string>(_model.PairingCode);
        _model.PortText = "52000";
        var change = _model.ApplyPortCommand.ExecuteAsync(null);
        _model.Close();
        _apply.SetResult(null);
        await change;
        Assert.False(_codes.TryConsume(code));
        Assert.Null(ActiveCode(_codes));
        Assert.Null(_model.CreateQrPng());
    }

    [Fact]
    public void AppliesNameImmediatelyAndClearsToDefaultWithoutChangingCode()
    {
        _model.Open([IPAddress.Loopback]);
        string code = Assert.IsType<string>(_model.PairingCode);
        _model.DisplayName = "  工作电脑  ";
        _model.ApplyDisplayNameCommand.Execute(null);
        Assert.Null(_model.Error);
        Assert.Equal("工作电脑", _settings.ResolveHostName());
        Assert.Equal(code, _model.PairingCode);
        _model.Close();
        _model.Open([IPAddress.Loopback]);
        code = Assert.IsType<string>(_model.PairingCode);
        Assert.Equal("工作电脑", _model.DisplayName);
        _model.DisplayName = " ";
        _model.ApplyDisplayNameCommand.Execute(null);
        Assert.Null(_settings.ReadDisplayName());
        Assert.Equal("Office", _model.DefaultHostName);
        Assert.Equal(_model.DefaultHostName, _settings.ResolveHostName());
        Assert.Equal(code, _model.PairingCode);
    }

    [Fact]
    public void FailedNameSavePreservesInputAndReportsError()
    {
        _model.Open([IPAddress.Loopback]);
        Directory.CreateDirectory(_settings.SettingsPath);
        _model.DisplayName = "Desk";
        _model.ApplyDisplayNameCommand.Execute(null);
        Assert.Contains("无法保存电脑名称", _model.Error);
        Assert.Equal("Desk", _model.DisplayName);
    }
}
