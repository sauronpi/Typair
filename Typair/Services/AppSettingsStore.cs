using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Typair.Services;

public sealed class AppSettingsStore
{
#if DEBUG
    public const int DefaultPort = 51901;
    private const string DirectoryName = "Typair-Dev";
#else
    public const int DefaultPort = 51900;
    private const string DirectoryName = "Typair";
#endif

    private sealed record Settings([property: JsonPropertyName("port")] int Port);

    public AppSettingsStore(string? dataDirectory)
    {
        string directory;
        if (string.IsNullOrWhiteSpace(dataDirectory))
        {
            // Keep the macOS Application Support path even before the directory exists.
            var option = OperatingSystem.IsMacOS()
                ? Environment.SpecialFolderOption.DoNotVerify
                : Environment.SpecialFolderOption.None;
            directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, option), DirectoryName);
        }
        else
        {
            directory = Path.GetFullPath(dataDirectory);
        }
        DevicesPath = Path.Combine(directory, "devices.json");
        SettingsPath = Path.Combine(directory, "settings.json");
    }

    public string DevicesPath { get; }
    public string SettingsPath { get; }

    public int ResolvePort(string? environmentPort)
    {
        // Only the environment override may request an ephemeral Kestrel port.
        if (ushort.TryParse(environmentPort, out var port))
            return port;

        try
        {
            using var file = new FileStream(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            var settings = JsonSerializer.Deserialize<Settings>(file);
            return settings is { Port: >= 1 and <= 65535 } ? settings.Port : DefaultPort;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException or JsonException)
        {
            return DefaultPort;
        }
    }

    public void SavePort(int port)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(port, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(port, 65535);
        AtomicJson.Write(SettingsPath, new Settings(port));
    }
}
