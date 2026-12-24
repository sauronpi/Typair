using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Typair.ViewModels;

namespace Typair.Views;

public partial class PairingWindow : Window
{
    public PairingWindow() => InitializeComponent();

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        if (DataContext is PairingViewModel model)
        {
            model.PropertyChanged += OnQrChanged;
            RenderCode(model);
        }
    }

    private void OnQrChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is PairingViewModel model && e.PropertyName == nameof(PairingViewModel.QrUrl))
            RenderCode(model);
    }

    private void RenderCode(PairingViewModel model)
    {
        CopyFeedback.IsVisible = false;
        var old = QrImage.Source as Bitmap;
        using var stream = model.CreateQrPng() is { } png ? new MemoryStream(png) : null;
        QrImage.Source = stream is null ? null : new Bitmap(stream);
        QrImage.IsVisible = stream is not null;
        old?.Dispose();
    }

    private async void CopyAddress(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PairingViewModel { HasAddress: true } model)
            await CopyAsync(model.Address, "网址已复制");
    }

    private async void CopyPairingCode(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PairingViewModel { PairingCode: { } code })
            await CopyAsync(code, "配对码已复制");
    }

    private async Task CopyAsync(string text, string success)
    {
        try
        {
            if (Clipboard is { } clipboard)
            {
                await clipboard.SetTextAsync(text);
                CopyFeedback.Text = success;
            }
            else
                CopyFeedback.Text = "剪贴板不可用。";
        }
        catch (Exception ex) when (ex is ExternalException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            CopyFeedback.Text = "复制失败，请检查剪贴板后重试。";
        }
        CopyFeedback.IsVisible = true;
    }

    protected override void OnClosed(EventArgs e)
    {
        if (DataContext is PairingViewModel model)
            model.PropertyChanged -= OnQrChanged;
        var old = QrImage.Source as Bitmap;
        QrImage.Source = null;
        old?.Dispose();
        base.OnClosed(e);
    }
}
