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

    private void AssertQuickAccess(string address)
    {
        Assert.True(_model.IsQuickAccess);
        Assert.False(_model.HasPairingCode);
        Assert.Null(_model.PairingCode);
        Assert.Null(ActiveCode(_codes));
        Assert.Equal(address, _model.Address);
        Assert.Equal(address, _model.QrUrl);
        Assert.Equal(PngByteQRCodeHelper.GetQRCode(address, QRCodeGenerator.ECCLevel.M, 8, true), _model.CreateQrPng());
    }

    [Fact]
    public void QuickOpenAndModeChangesCancelCodesAndRedrawWithoutChangingAddress()
    {
        string previous = _codes.Generate();
        _model.Open([IPAddress.Loopback], quickAccess: true);
        Assert.False(_codes.TryConsume(previous));
        const string address = "http://127.0.0.1:51900/";
        AssertQuickAccess(address);

        var rendered = new List<string?>();
        _model.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(PairingViewModel.QrUrl))
                rendered.Add(_model.QrUrl);
        };
        _model.IsQuickAccess = false;
        string code = Assert.IsType<string>(_model.PairingCode);
        Assert.Equal(32, code.Length);
        Assert.True(_model.HasPairingCode);
        Assert.Equal(address, _model.Address);
        string pairingUrl = address + "?pair=" + code;
        Assert.Equal(pairingUrl, _model.QrUrl);
        Assert.Equal(PngByteQRCodeHelper.GetQRCode(pairingUrl, QRCodeGenerator.ECCLevel.M, 8, true), _model.CreateQrPng());
        _model.IsQuickAccess = true;
        Assert.False(_codes.TryConsume(code));
        AssertQuickAccess(address);
        Assert.Equal([pairingUrl, address], rendered);

        _model.IsQuickAccess = false;
        Assert.NotEqual(code, _model.PairingCode);
        Assert.True(_codes.TryConsume(_model.PairingCode));
        _model.Close();
        Assert.Null(_model.CreateQrPng());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PortCompletionInQuickModeKeepsOnlyTheUpdatedBaseAddress(bool startInQuickMode)
    {
        var second = IPAddress.Parse("192.168.1.20");
        _model.Open([IPAddress.Loopback, second], startInQuickMode);
        string? old = _model.PairingCode;
        _model.PortText = "52000";
        var change = _model.ApplyPortCommand.ExecuteAsync(null);
        Assert.False(change.IsCompleted);
        _model.IsQuickAccess = true;
        AssertQuickAccess("http://127.0.0.1:51900/");
        _apply.SetResult(null);
        await change;
        AssertQuickAccess("http://127.0.0.1:52000/");
        Assert.False(_codes.TryConsume(old));
        _model.SelectedAddress = second;
        AssertQuickAccess("http://192.168.1.20:52000/");
        _model.Close();
        Assert.Null(_model.QrUrl);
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
        string? code = _model.PairingCode;
        _model.DisplayName = "  工作电脑  ";
        _model.ApplyDisplayNameCommand.Execute(null);
        Assert.Null(_model.Error);
        Assert.Equal("工作电脑", _settings.ResolveHostName());
        Assert.Equal(code, _model.PairingCode);
        _model.Close();
        _model.Open([IPAddress.Loopback], quickAccess: true);
        Assert.Equal("工作电脑", _model.DisplayName);
        _model.DisplayName = " ";
        _model.ApplyDisplayNameCommand.Execute(null);
        Assert.Null(_settings.ReadDisplayName());
        Assert.Equal("Office", _model.DefaultHostName);
        Assert.Equal(_model.DefaultHostName, _settings.ResolveHostName());
        AssertQuickAccess("http://127.0.0.1:51900/");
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
