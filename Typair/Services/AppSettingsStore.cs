using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;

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

    private sealed record Settings(
        [property: JsonPropertyName("port")] int Port = DefaultPort,
        [property: JsonPropertyName("displayName"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        string? DisplayName = null);

    private readonly Lock _gate = new();

    public AppSettingsStore(string? dataDirectory, string? machineName = null, string? platform = null)
    {
        DefaultHostName = NormalizeName(machineName ?? Environment.MachineName) ?? "Typair";
        Platform = platform switch
        {
            null => OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "macos" : "other",
            "windows" or "macos" or "other" => platform,
            _ => throw new ArgumentOutOfRangeException(nameof(platform))
        };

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
    public string DefaultHostName { get; }
    public string Platform { get; }

    public string? ReadDisplayName() => NormalizeName(Read().DisplayName);

    public string ResolveHostName() => ReadDisplayName() ?? DefaultHostName;

    public int ResolvePort(string? environmentPort)
    {
        // Only the environment override may request an ephemeral Kestrel port.
        if (ushort.TryParse(environmentPort, out var port))
            return port;

        int savedPort = Read().Port;
        return savedPort is >= 1 and <= 65535 ? savedPort : DefaultPort;
    }

    public void SavePort(int port)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(port, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(port, 65535);
        lock (_gate)
            AtomicJson.Write(SettingsPath, Read(forUpdate: true) with { Port = port });
    }

    public void SaveDisplayName(string? displayName)
    {
        lock (_gate)
            AtomicJson.Write(SettingsPath, Read(forUpdate: true) with { DisplayName = NormalizeName(displayName) });
    }

    private static string? NormalizeName(string? name) => string.IsNullOrWhiteSpace(name) ? null : name.Trim();

    private Settings Read(bool forUpdate = false)
    {
        try
        {
            using var file = new FileStream(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            return JsonSerializer.Deserialize<Settings>(file) ?? throw new JsonException("Expected a settings object.");
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return new Settings();
        }
        catch (JsonException ex)
        {
            if (forUpdate)
                throw new IOException("Cannot safely update invalid settings.json.", ex);
            return new Settings();
        }
    }
}
