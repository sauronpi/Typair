using System.Text.Json;
using Typair.Services;

namespace Typair.Tests;

public sealed class AppSettingsStoreTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory();

    public void Dispose() => _directory.Delete(recursive: true);

    [Fact]
    public void BuildDefaultsKeepDevicesAndSettingsTogether()
    {
#if DEBUG
        const string name = "Typair-Dev";
        const int port = 51901;
#else
        const string name = "Typair";
        const int port = 51900;
#endif
        var local = OperatingSystem.IsMacOS()
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support", name)
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), name);
        var defaults = new AppSettingsStore(null);
        Assert.Equal(Path.Combine(local, "devices.json"), defaults.DevicesPath);
        Assert.Equal(Path.Combine(local, "settings.json"), defaults.SettingsPath);

        var isolated = new AppSettingsStore(_directory.FullName);
        Assert.Equal(Path.Combine(_directory.FullName, "devices.json"), isolated.DevicesPath);
        Assert.Equal(Path.Combine(_directory.FullName, "settings.json"), isolated.SettingsPath);
        Assert.Equal(port, isolated.ResolvePort(null));
        Assert.Empty(_directory.GetFiles());
    }

    [Fact]
    public void ValidEnvironmentIncludingDynamicPortOverridesSavedPortWithoutChangingIt()
    {
        string directory = Path.Combine(_directory.FullName, "instance");
        new AppSettingsStore(directory).SavePort(65535);
        var store = new AppSettingsStore(directory);
        Assert.Equal(1, store.ResolvePort("1"));
        Assert.Equal(0, store.ResolvePort("0"));
        Assert.Equal(65535, store.ResolvePort("65536"));
        Assert.Equal(65535, store.ResolvePort("invalid"));
        Assert.Equal(65535, store.ResolvePort(null));
        using var json = JsonDocument.Parse(File.ReadAllText(store.SettingsPath));
        Assert.Equal(65535, json.RootElement.GetProperty("port").GetInt32());
    }

    [Fact]
    public void PortOnlySettingsUseSystemIdentityWithoutChangingFile()
    {
        var store = new AppSettingsStore(_directory.FullName);
        const string json = """{"port": 51900}""";
        File.WriteAllText(store.SettingsPath, json);

        Assert.Equal(51900, store.ResolvePort(null));
        Assert.Null(store.ReadDisplayName());
        string machineName = Environment.MachineName.Trim();
        Assert.Equal(machineName.Length == 0 ? "Typair" : machineName, store.ResolveHostName());
        Assert.Equal(OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "macos" : "other", store.Platform);
        Assert.Equal(json, File.ReadAllText(store.SettingsPath));
    }

    [Theory]
    [InlineData("  Office  ", "Office", "windows")]
    [InlineData("Mac", "Mac", "macos")]
    [InlineData(" \t", "Typair", "other")]
    public void HostIdentityUsesInjectedDefaultsWithoutPersistingThem(string machineName, string expected, string platform)
    {
        var store = new AppSettingsStore(_directory.FullName, machineName, platform);
        Assert.Equal(expected, store.DefaultHostName);
        Assert.Equal(expected, store.ResolveHostName());
        Assert.Equal(platform, store.Platform);
        Assert.Empty(_directory.GetFiles());
    }

    [Fact]
    public void UpdatingEitherSettingPreservesTheOtherAndClearingRestoresHostName()
    {
        var store = new AppSettingsStore(_directory.FullName, "  Office  ");
        File.WriteAllText(store.SettingsPath, """{"port": 52000}""");
        Assert.Equal(0, store.ResolvePort("0"));
        store.SaveDisplayName("  工作电脑  ");
        Assert.Equal(52000, store.ResolvePort(null));
        Assert.Equal("工作电脑", store.ResolveHostName());

        store.SavePort(52001);
        var reopened = new AppSettingsStore(_directory.FullName, "Office");
        Assert.Equal("工作电脑", reopened.ReadDisplayName());
        using var saved = JsonDocument.Parse(File.ReadAllText(store.SettingsPath));
        Assert.Equal(52001, saved.RootElement.GetProperty("port").GetInt32());
        Assert.Equal("工作电脑", saved.RootElement.GetProperty("displayName").GetString());

        reopened.SaveDisplayName(" \t ");
        Assert.Null(store.ReadDisplayName());
        Assert.Equal("Office", store.ResolveHostName());
        Assert.Equal(52001, store.ResolvePort(null));
        using var cleared = JsonDocument.Parse(File.ReadAllText(store.SettingsPath));
        Assert.False(cleared.RootElement.TryGetProperty("displayName", out _));
    }

    [Fact]
    public void SavingNameFirstDoesNotPersistDynamicPort()
    {
        var store = new AppSettingsStore(_directory.FullName);
        Assert.Equal(0, store.ResolvePort("0"));
        store.SaveDisplayName("Desk");
        Assert.Equal(AppSettingsStore.DefaultPort, store.ResolvePort(null));
        Assert.Equal("Desk", store.ResolveHostName());
        using var saved = JsonDocument.Parse(File.ReadAllText(store.SettingsPath));
        Assert.Equal(AppSettingsStore.DefaultPort, saved.RootElement.GetProperty("port").GetInt32());
    }

    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("""{"port":"80","displayName":"Desk"}""")]
    [InlineData("""{"port":52000,"displayName":123}""")]
    public void UnreadableSettingsUseDefaultsAndRejectDestructiveUpdates(string json)
    {
        var store = new AppSettingsStore(_directory.FullName, "Office");
        File.WriteAllText(store.SettingsPath, json);
        Assert.Equal(AppSettingsStore.DefaultPort, store.ResolvePort(null));
        Assert.Equal("Office", store.ResolveHostName());
        Assert.Equal(json, File.ReadAllText(store.SettingsPath));
        Assert.Throws<IOException>(() => store.SaveDisplayName("Desk"));
        Assert.Throws<IOException>(() => store.SavePort(52001));
        Assert.Equal(json, File.ReadAllText(store.SettingsPath));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"port\":0}")]
    [InlineData("{\"port\":-1}")]
    [InlineData("{\"port\":65536}")]
    public void InvalidSettingsFallBackWithoutOverwriting(string json)
    {
        var store = new AppSettingsStore(_directory.FullName);
        File.WriteAllText(store.SettingsPath, json);
        Assert.Equal(AppSettingsStore.DefaultPort, store.ResolvePort(null));
        Assert.Equal(json, File.ReadAllText(store.SettingsPath));
    }

    [Fact]
    public void ReplacementKeepsOldSnapshotAndRejectsInvalidPorts()
    {
        var store = new AppSettingsStore(_directory.FullName);
        store.SavePort(1);
        using (var old = File.OpenRead(store.SettingsPath))
        {
            if (OperatingSystem.IsWindows())
            {
                // The open handle denies replacement; the failed publish must leave only the original.
                var error = Record.Exception(() => store.SavePort(12345));
                Assert.True(error is IOException or UnauthorizedAccessException);
                Assert.Equal(1, store.ResolvePort(null));
            }
            else
            {
                store.SavePort(12345);
                Assert.Equal(12345, store.ResolvePort(null));
            }
            using var snapshot = JsonDocument.Parse(old);
            Assert.Equal(1, snapshot.RootElement.GetProperty("port").GetInt32());
        }
        store.SavePort(23456);
        Assert.Throws<ArgumentOutOfRangeException>(() => store.SavePort(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => store.SavePort(65536));
        Assert.Equal(23456, store.ResolvePort(null));
        Assert.Equal(store.SettingsPath, Assert.Single(_directory.GetFiles()).FullName);
    }
}
