using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Typair.Services;
using Typair.Views;

namespace Typair.Tests;

public sealed class TrayControllerTests
{
    [Fact]
    public void SinglePairingMenuItemOpensPairingOnClick()
    {
        var menu = new NativeMenu();
        int requests = 0;
        TrayController.AddPairingItem(menu, () => requests++);
        var item = Assert.IsType<NativeMenuItem>(Assert.Single(menu.Items));
        Assert.Equal("配对", item.Header);
        Assert.Equal(0, requests);
        Assert.NotNull(item.Command);
        item.Command.Execute(item.CommandParameter);
        Assert.Equal(1, requests);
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
