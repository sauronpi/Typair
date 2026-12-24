using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using Typair.Models;

namespace Typair.Services;

public sealed class DeviceStore(TimeProvider clock, string? filePath = null)
{
    private sealed record StoredDevice(Guid DeviceId, string DeviceName, DateTimeOffset CreatedAt,
        DateTimeOffset LastUsedAt, byte[] DeviceTokenHash);

    private readonly Lock _gate = new();
    private readonly string _path = filePath is null
        ? new AppSettingsStore(Environment.GetEnvironmentVariable("TYPAIR_DATA_DIR")).DevicesPath
        : Path.GetFullPath(filePath);

    public (Guid DeviceId, string DeviceToken) Register(string deviceName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceName);
        var id = Guid.NewGuid();
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        lock (_gate)
        {
            var devices = Read();
            var now = clock.GetUtcNow();
            devices.Add(new StoredDevice(id, deviceName, now, now, Hash(token)));
            Write(devices);
        }
        return (id, token);
    }

    public Guid? Authenticate(string? deviceToken, string? deviceName = null)
    {
        if (deviceName is not null)
            ArgumentException.ThrowIfNullOrWhiteSpace(deviceName);
        if (deviceToken is not { Length: 64 })
            return null;

        var hash = Hash(deviceToken);
        lock (_gate)
        {
            var devices = Read();
            int index = devices.FindIndex(device => CryptographicOperations.FixedTimeEquals(device.DeviceTokenHash, hash));
            if (index < 0)
                return null;

            var device = devices[index];
            devices[index] = device with { DeviceName = deviceName ?? device.DeviceName, LastUsedAt = clock.GetUtcNow() };
            Write(devices);
            return device.DeviceId;
        }
    }

    public IReadOnlyList<PairedDevice> GetDevices()
    {
        lock (_gate)
            return [.. Read().Select(d => new PairedDevice(d.DeviceId, d.DeviceName, d.CreatedAt, d.LastUsedAt))];
    }

    public void Revoke(Guid deviceId)
    {
        lock (_gate)
        {
            var devices = Read();
            if (devices.RemoveAll(device => device.DeviceId == deviceId) > 0)
                Write(devices);
        }
    }

    public void RevokeAll()
    {
        lock (_gate)
            Write([]);
    }

    private static byte[] Hash(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));

    private List<StoredDevice> Read()
    {
        try
        {
            using var file = File.OpenRead(_path);
            return JsonSerializer.Deserialize<List<StoredDevice>>(file, JsonSerializerOptions.Web)
                ?? throw new JsonException("Expected a device list.");
        }
        catch (FileNotFoundException)
        {
            return [];
        }
        catch (DirectoryNotFoundException)
        {
            return [];
        }
    }

    private void Write(List<StoredDevice> devices) => AtomicJson.Write(_path, devices);
}
