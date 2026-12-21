using System;
using System.ComponentModel;
using System.IO;
using Avalonia.Controls;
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
            model.PropertyChanged += OnAddressChanged;
            RenderCode(model);
        }
    }

    private void OnAddressChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (sender is PairingViewModel model && e.PropertyName == nameof(PairingViewModel.SelectedAddress))
            RenderCode(model);
    }

    private void RenderCode(PairingViewModel model)
    {
        var old = QrImage.Source as Bitmap;
        using var stream = model.CreateQrPng() is { } png ? new MemoryStream(png) : null;
        QrImage.Source = stream is null ? null : new Bitmap(stream);
        QrImage.IsVisible = stream is not null;
        old?.Dispose();
    }

    protected override void OnClosed(EventArgs e)
    {
        if (DataContext is PairingViewModel model)
            model.PropertyChanged -= OnAddressChanged;
        (QrImage.Source as Bitmap)?.Dispose();
        base.OnClosed(e);
    }
}
