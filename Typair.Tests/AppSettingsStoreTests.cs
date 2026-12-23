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

    [Theory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("{\"port\":\"80\"}")]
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
