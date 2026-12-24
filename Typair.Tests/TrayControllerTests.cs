using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Typair.Services;
using Typair.Views;

namespace Typair.Tests;

public sealed class TrayControllerTests
{
    [Fact]
    public void PairingAndQuickAccessMenuItemsRequestTheirOwnMode()
    {
        var menu = new NativeMenu();
        var modes = new List<bool>();
        TrayController.AddPairingItems(menu, modes.Add);
        var items = menu.Items.Cast<NativeMenuItem>().ToArray();
        Assert.Equal(["配对", "快速访问"], items.Select(item => item.Header));
        foreach (var item in new[] { items[1], items[0], items[1] })
            item.Command!.Execute(item.CommandParameter);
        Assert.Equal([true, false, true], modes);
    }

    [Fact]
    public void SameMenuRefreshesAccessAndRequestsSettingsOnlyWhenDenied()
    {
        var access = new MutablePermission();
        var menu = new NativeMenu();
        TrayController.AddAccessibilityItem(menu, access);
        var item = Assert.IsType<NativeMenuItem>(Assert.Single(menu.Items));

        RefreshAndClick(false, "辅助功能：未授权，前往设置…", true, 1);
        RefreshAndClick(true, "辅助功能：已就绪", false, 1);
        RefreshAndClick(false, "辅助功能：未授权，前往设置…", true, 2);

        void RefreshAndClick(bool hasAccess, string header, bool enabled, int expectedRequests)
        {
            access.HasAccess = hasAccess;
            int before = access.Requests;
            RaiseNeedsUpdate(menu);
            Assert.Same(item, Assert.Single(menu.Items));
            Assert.Equal(header, item.Header);
            Assert.Equal(enabled, item.IsEnabled);
            Assert.Equal(before, access.Requests);

            // Invoke even when disabled to exercise the command's own permission check.
            Assert.NotNull(item.Command);
            item.Command.Execute(item.CommandParameter);
            Assert.Equal(expectedRequests, access.Requests);
        }
    }

    // Avalonia exposes the event raiser only through its private native menu exporter API.
    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "Avalonia.Controls.INativeMenuExporterEventsImplBridge.RaiseNeedsUpdate")]
    private static extern void RaiseNeedsUpdate(NativeMenu menu);

    private sealed class MutablePermission : IAccessibilityPermission
    {
        public bool HasAccess { get; set; }
        public int Requests { get; private set; }

        public bool RequestAccessAndOpenSettings()
        {
            Requests++;
            return true;
        }
    }
}
