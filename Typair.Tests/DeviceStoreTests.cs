using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Time.Testing;
using Typair.Services;

namespace Typair.Tests;

public sealed class DeviceStoreTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory();
    private readonly FakeTimeProvider _clock = new();
    private string FilePath => Path.Combine(_directory.FullName, "Typair", "devices.json");

    [Fact]
    public void PersistsOnlyMetadataAndHashAndUpdatesLastUseAfterReload()
    {
        var store = new DeviceStore(_clock, FilePath);
        Assert.Empty(store.GetDevices());
        var created = _clock.GetUtcNow();
        var (id, token) = store.Register("测试手机");
        Assert.Equal(32, Convert.FromHexString(token).Length);

        string json = File.ReadAllText(FilePath);
        Assert.DoesNotContain(token, json);
        using var document = JsonDocument.Parse(json);
        var device = Assert.Single(document.RootElement.EnumerateArray());
        Assert.Equal(["createdAt", "deviceId", "deviceName", "deviceTokenHash", "lastUsedAt"],
            device.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal));
        Assert.Equal(SHA256.HashData(Encoding.UTF8.GetBytes(token)), device.GetProperty("deviceTokenHash").GetBytesFromBase64());
        Assert.Equal(id, device.GetProperty("deviceId").GetGuid());
        Assert.Equal("测试手机", device.GetProperty("deviceName").GetString());
        Assert.Equal(created, device.GetProperty("createdAt").GetDateTimeOffset());
        Assert.Equal(created, device.GetProperty("lastUsedAt").GetDateTimeOffset());

        _clock.Advance(TimeSpan.FromHours(1));
        var reloaded = new DeviceStore(_clock, FilePath);
        Assert.Null(reloaded.Authenticate(null));
        Assert.Null(reloaded.Authenticate(new string('x', token.Length)));
        Assert.Equal(json, File.ReadAllText(FilePath));
        Assert.Equal(id, reloaded.Authenticate(token));
        var updated = Assert.Single(new DeviceStore(_clock, FilePath).GetDevices());
        Assert.Equal(created, updated.CreatedAt);
        Assert.Equal(_clock.GetUtcNow(), updated.LastUsedAt);
        Assert.Equal(FilePath, Assert.Single(Directory.GetFiles(_directory.FullName, "*", SearchOption.AllDirectories)));
    }

    [Fact]
    public void ReuseUpdatesOnlyNameAndLastUseAndKeepsOriginalCredential()
    {
        var store = new DeviceStore(_clock, FilePath);
        var (id, token) = store.Register("Phone");
        var original = Assert.Single(store.GetDevices());
        _clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(id, store.Authenticate(token, "Tablet"));

        var reopened = new DeviceStore(_clock, FilePath);
        var updated = Assert.Single(reopened.GetDevices());
        Assert.Equal(id, updated.DeviceId);
        Assert.Equal(original.CreatedAt, updated.CreatedAt);
        Assert.Equal(_clock.GetUtcNow(), updated.LastUsedAt);
        Assert.Equal("Tablet", updated.DeviceName);
        string json = File.ReadAllText(FilePath);
        Assert.DoesNotContain(token, json);
        using var document = JsonDocument.Parse(json);
        Assert.Equal(SHA256.HashData(Encoding.UTF8.GetBytes(token)),
            document.RootElement[0].GetProperty("deviceTokenHash").GetBytesFromBase64());

        _clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Null(reopened.Authenticate(new string('x', token.Length), "Unknown"));
        Assert.Throws<ArgumentException>(() => reopened.Authenticate(token, " "));
        Assert.Equal(json, File.ReadAllText(FilePath));
        Assert.Equal(id, reopened.Authenticate(token));
        Assert.Equal("Tablet", Assert.Single(reopened.GetDevices()).DeviceName);
    }

    [Fact]
    public void RevocationSurvivesReloadAndTargetsDeviceIdRatherThanName()
    {
        var store = new DeviceStore(_clock, FilePath);
        var a = store.Register("Phone");
        var b = store.Register("Phone");
        Assert.NotEqual(a.DeviceId, b.DeviceId);
        Assert.NotEqual(a.DeviceToken, b.DeviceToken);
        store.Revoke(a.DeviceId);

        store = new DeviceStore(_clock, FilePath);
        Assert.Null(store.Authenticate(a.DeviceToken));
        Assert.Equal(b.DeviceId, store.Authenticate(b.DeviceToken));
        var c = store.Register("Tablet");
        store.RevokeAll();

        store = new DeviceStore(_clock, FilePath);
        Assert.Empty(store.GetDevices());
        Assert.Null(store.Authenticate(b.DeviceToken));
        Assert.Null(store.Authenticate(c.DeviceToken));
    }

    [Fact]
    public void FailedReadDoesNotReplaceExistingData()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, "[");
        var store = new DeviceStore(_clock, FilePath);
        Assert.Throws<JsonException>(() => store.Register("Phone"));
        Assert.Equal("[", File.ReadAllText(FilePath));
    }

    [Fact]
    public void OpenReaderKeepsCompleteSnapshotDuringReplacement()
    {
        var store = new DeviceStore(_clock, FilePath);
        var device = store.Register("Phone");
        string original = File.ReadAllText(FilePath);
        using (var reader = File.OpenText(FilePath))
        {
            if (OperatingSystem.IsWindows())
            {
                // File.OpenText does not share delete access, so Windows refuses replacement.
                var error = Record.Exception(store.RevokeAll);
                Assert.True(error is IOException or UnauthorizedAccessException);
                Assert.Equal(original, File.ReadAllText(FilePath));
            }
            else
            {
                store.RevokeAll();
                Assert.Empty(store.GetDevices());
            }
            Assert.Equal(original, reader.ReadToEnd());
        }
        Assert.Equal(FilePath, Assert.Single(Directory.GetFiles(_directory.FullName, "*", SearchOption.AllDirectories)));
        if (OperatingSystem.IsWindows())
            Assert.Equal(device.DeviceId, store.Authenticate(device.DeviceToken));
    }

    [Fact]
    public async Task ConcurrentRegistrationsDoNotLoseUpdates()
    {
        var store = new DeviceStore(_clock, FilePath);
        var registrations = await Task.WhenAll(Enumerable.Range(0, 4).Select(i => Task.Run(() => store.Register($"Phone {i}"))));
        Assert.Equal(registrations.Select(r => r.DeviceId).Order(), store.GetDevices().Select(d => d.DeviceId).Order());
    }

    public void Dispose() => _directory.Delete(recursive: true);
}
