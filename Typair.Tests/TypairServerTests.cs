using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Time.Testing;
using Typair.Desktop.Server;
using Typair.Services;
using Typair.ViewModels;

namespace Typair.Tests;

public sealed class TypairServerTests : IAsyncLifetime
{
    private sealed class Bridge : IPlatformBridge
    {
        public List<string> Writes { get; } = [];
        public int Triggers { get; private set; }
        public bool CanWrite { get; set; } = true;
        public bool CanPaste { get; set; } = true;
        public bool CanEnter { get; set; } = true;
        public int Enters { get; private set; }

        public ValueTask<bool> TryWriteClipboardAsync(string normalizedText)
        {
            Writes.Add(normalizedText);
            return ValueTask.FromResult(CanWrite);
        }

        public ValueTask<bool> TryTriggerPasteAsync()
        {
            Triggers++;
            return ValueTask.FromResult(CanPaste);
        }

        public ValueTask<bool> TryTriggerEnterAsync()
        {
            Enters++;
            return ValueTask.FromResult(CanEnter);
        }
    }

    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory();
    private readonly FakeTimeProvider _clock = new();
    private readonly Bridge _bridge = new();
    private readonly HttpClient _client = new(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false });
    private readonly PairingCodeService _codes;
    private readonly AppSettingsStore _settings;
    private readonly DeviceStore _devices;
    private readonly PasteService _paste;
    private readonly TypairServer _server;
    private readonly WebApplication _app;

    public TypairServerTests()
    {
        _codes = new PairingCodeService(_clock);
        _settings = new AppSettingsStore(_directory.FullName, "Office", "windows");
        _devices = new DeviceStore(_clock, _settings.DevicesPath);
        _paste = new PasteService(_bridge, _clock, _ => Task.CompletedTask);
        _server = new TypairServer(_codes, _devices, _paste, _settings);
        _app = _server.Build(port: 0, address: IPAddress.Loopback);
    }

    public async Task InitializeAsync()
    {
        await _app.StartAsync();
        _client.BaseAddress = new Uri(Assert.Single(_app.Urls));
        Assert.Equal("127.0.0.1", _client.BaseAddress.Host);
        Assert.NotEqual(0, _client.BaseAddress.Port);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _app.StopAsync();
        await _app.DisposeAsync();
        _paste.Dispose();
        _directory.Delete(recursive: true);
    }

    private async Task<JsonElement> SendAsync(string path, HttpStatusCode expected, string? authorization = null,
        HttpContent? content = null)
    {
        using var request = new HttpRequestMessage(content is null ? HttpMethod.Get : HttpMethod.Post, path) { Content = content };
        if (authorization is not null)
            request.Headers.TryAddWithoutValidation("Authorization", authorization);
        using var response = await _client.SendAsync(request);
        Assert.Equal(expected, response.StatusCode);
        var data = await response.Content.ReadFromJsonAsync<JsonElement>();
        if (!response.IsSuccessStatusCode)
            Assert.False(string.IsNullOrWhiteSpace(data.GetProperty("message").GetString()));
        return data;
    }

    private async Task<(Guid Id, string Header)> PairAsync(string name)
    {
        var data = await SendAsync("/api/pair", HttpStatusCode.OK,
            content: JsonContent.Create(new { pairCode = _codes.Generate(), deviceName = name }));
        Assert.False(data.GetProperty("reused").GetBoolean());
        return (data.GetProperty("deviceId").GetGuid(), "Bearer " + data.GetProperty("deviceToken").GetString());
    }

    private Task<JsonElement> PasteAsync(string? header, string id, string text, HttpStatusCode expected = HttpStatusCode.OK) =>
        SendAsync("/api/paste", expected, header, JsonContent.Create(new { id, text }));

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private async Task AssertListeningAsync(int port)
    {
        using var response = await _client.GetAsync($"http://127.0.0.1:{port}/");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task PairingRecoversFromStartupConflictAndSwitchesOnlyToAvailablePorts()
    {
        var settings = new AppSettingsStore(_directory.FullName);
        await using var host = new ServerController(_server, settings, IPAddress.Loopback);
        int occupied = _client.BaseAddress!.Port;
        string? error = await host.StartAsync(occupied);
        Assert.Contains("占用", error);
        Assert.Null(host.Port);
        var model = new PairingViewModel(_codes, occupied, error, host.ApplyAsync);
        model.Open([IPAddress.Loopback]);
        Assert.Null(model.CreateQrPng());
        Assert.DoesNotContain("http", model.Address);
        model.PortText = "0";
        await model.ApplyPortCommand.ExecuteAsync(null);
        Assert.True(model.HasError);
        Assert.Null(host.Port);
        Assert.False(File.Exists(settings.SettingsPath));

        int first = FreePort();
        model.PortText = first.ToString();
        await model.ApplyPortCommand.ExecuteAsync(null);
        Assert.Null(model.Error);
        Assert.Equal(first, host.Port);
        Assert.Equal($"http://127.0.0.1:{first}/", model.Address);
        var qr = model.CreateQrPng();
        Assert.NotNull(qr);
        await AssertListeningAsync(first);

        model.PortText = occupied.ToString();
        await model.ApplyPortCommand.ExecuteAsync(null);
        Assert.Contains("占用", model.Error);
        Assert.Equal(first, host.Port);
        Assert.Equal(first, settings.ResolvePort(null));
        Assert.Equal(qr, model.CreateQrPng());
        await AssertListeningAsync(first);

        int second = FreePort();
        model.PortText = second.ToString();
        await model.ApplyPortCommand.ExecuteAsync(null);
        Assert.Null(model.Error);
        Assert.Equal(second, host.Port);
        Assert.Equal(second, new AppSettingsStore(_directory.FullName).ResolvePort(null));
        Assert.Equal($"http://127.0.0.1:{second}/", model.Address);
        Assert.NotEqual(qr, model.CreateQrPng());
        await AssertListeningAsync(second);
        using var released = new TcpListener(IPAddress.Loopback, first);
        released.Start();
        model.Close();
        Assert.Null(model.CreateQrPng());
    }

    [Fact]
    public async Task FailedSaveReleasesCandidateAndPreservesDynamicListener()
    {
        var settings = new AppSettingsStore(_directory.FullName);
        await using var host = new ServerController(_server, settings, IPAddress.Loopback);
        Assert.Null(await host.StartAsync(0));
        int original = Assert.IsType<int>(host.Port);
        Assert.True(original > 0);
        Assert.False(File.Exists(settings.SettingsPath));
        Directory.CreateDirectory(settings.SettingsPath);
        int candidate = FreePort();
        Assert.Contains("无法保存", await host.ApplyAsync(candidate));
        Assert.Equal(original, host.Port);
        await AssertListeningAsync(original);
        string origin = $"http://127.0.0.1:{original}";
        Assert.Contains("<title>Typair · Office · 发送文字</title>", await _client.GetStringAsync(origin + "/"));
        var manifest = await _client.GetFromJsonAsync<JsonElement>(origin + ManifestPath);
        Assert.Equal("Office", manifest.GetProperty("name").GetString());
        using var released = new TcpListener(IPAddress.Loopback, candidate);
        released.Start();
        Assert.Empty(_directory.GetFiles());
    }

    private const string FaviconPath = "/favicon.ico";
    private const string TouchIconPath = "/apple-touch-icon.png";
    private const string ManifestPath = "/manifest.webmanifest";

    private static string CheckAndRemoveIconLinks(string html)
    {
        int head = html.IndexOf("<head>", StringComparison.Ordinal);
        Assert.True(head >= 0);
        foreach (string link in new[]
        {
            $"<link rel=\"icon\" href=\"{FaviconPath}\">",
            $"<link rel=\"apple-touch-icon\" sizes=\"180x180\" href=\"{TouchIconPath}\">"
        })
        {
            int index = html.IndexOf(link, StringComparison.Ordinal);
            Assert.InRange(index, head, html.IndexOf("</head>", StringComparison.Ordinal));
            html = html.Remove(index, link.Length);
        }
        return html;
    }

    [Fact]
    public async Task RootServesSelfContainedPageWithoutConsumingCode()
    {
        string code = _codes.Generate();
        using var response = await _client.GetAsync("/?pair=" + code);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        string html = await response.Content.ReadAsStringAsync();
        Assert.Contains("<textarea", html);
        Assert.Contains("<style>", html);
        Assert.Contains("<script>", html);
        string resources = CheckAndRemoveIconLinks(html).Replace($"<link rel=\"manifest\" href=\"{ManifestPath}\">", "");
        Assert.DoesNotMatch(@"(?i)https?:|\b(?:src|href)\s*=|@import|url\(\s*['""/]+", resources);
        Assert.DoesNotContain(code, html);
        Assert.True(_codes.TryConsume(code));
    }

    [Fact]
    public async Task AnonymousPageAndManifestAndProtectedStatusReflectNameChangesWithoutRestart()
    {
        var device = await PairAsync("private-device");
        await PasteAsync(device.Header, "1", "private-clipboard");
        string code = _codes.Generate();
        await CheckIdentityAsync("Office");
        const string alias = "电脑 </title><script>alert('x')</script> & \"Office\"";
        _settings.SaveDisplayName(alias);
        await CheckIdentityAsync(alias);
        Assert.True(_codes.TryConsume(code));

        async Task CheckIdentityAsync(string name)
        {
            using var page = await _client.GetAsync("/");
            Assert.Equal(HttpStatusCode.OK, page.StatusCode);
            Assert.True(page.Headers.CacheControl?.NoStore);
            string html = await page.Content.ReadAsStringAsync();
            string encoded = WebUtility.HtmlEncode(name);
            Assert.Contains("<html data-platform=\"windows\"", html);
            Assert.Contains($"<title>Typair · {encoded} · 发送文字</title>", html);
            Assert.Contains($"<meta name=\"apple-mobile-web-app-title\" content=\"{encoded}\">", html);
            Assert.DoesNotContain("<script>alert(", html);

            using var response = await _client.GetAsync(ManifestPath);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.True(response.Headers.CacheControl?.NoStore);
            Assert.Equal("application/manifest+json; charset=utf-8", response.Content.Headers.ContentType?.ToString());
            string json = await response.Content.ReadAsStringAsync();
            var manifest = JsonSerializer.Deserialize<JsonElement>(json);
            Assert.Equal(name, manifest.GetProperty("name").GetString());
            Assert.Equal(name, manifest.GetProperty("short_name").GetString());
            Assert.Equal("windows", manifest.GetProperty("platform").GetString());
            Assert.Equal("#005FB8", manifest.GetProperty("theme_color").GetString());
            Assert.Equal("/", manifest.GetProperty("start_url").GetString());
            Assert.Equal("standalone", manifest.GetProperty("display").GetString());
            Assert.Equal([TouchIconPath, FaviconPath], manifest.GetProperty("icons").EnumerateArray()
                .Select(icon => icon.GetProperty("src").GetString()));
            foreach (string value in new[] { device.Header[7..], device.Id.ToString(), "private-device", "private-clipboard", code })
            {
                Assert.DoesNotContain(value, html);
                Assert.DoesNotContain(value, json);
            }

            var status = await SendAsync("/api/status", HttpStatusCode.OK, device.Header);
            Assert.False(status.GetProperty("paused").GetBoolean());
            Assert.Equal(name, status.GetProperty("hostName").GetString());
            Assert.Equal("windows", status.GetProperty("platform").GetString());
        }
    }

    [Theory]
    [InlineData("macos", "#7436B5")]
    [InlineData("other", "#08685E")]
    public async Task InjectedPlatformControlsPageManifestAndStatus(string platform, string color)
    {
        var settings = new AppSettingsStore(_directory.FullName, "Office", platform);
        var server = new TypairServer(_codes, _devices, _paste, settings);
        await using var app = server.Build(0, IPAddress.Loopback);
        await app.StartAsync();
        string origin = Assert.Single(app.Urls);
        Assert.Contains($"<html data-platform=\"{platform}\"", await _client.GetStringAsync(origin + "/"));
        var manifest = await _client.GetFromJsonAsync<JsonElement>(origin + ManifestPath);
        Assert.Equal(platform, manifest.GetProperty("platform").GetString());
        Assert.Equal(color, manifest.GetProperty("theme_color").GetString());
        var device = _devices.Register("Phone");
        var status = await SendAsync(origin + "/api/status", HttpStatusCode.OK, "Bearer " + device.DeviceToken);
        Assert.Equal(platform, status.GetProperty("platform").GetString());
        await app.StopAsync();
    }

    [Theory]
    [InlineData(FaviconPath, "image/x-icon", "Typair.Browser/wwwroot/favicon.ico")]
    [InlineData(TouchIconPath, "image/png", "Typair.iOS/Assets.xcassets/AppIcon.appiconset/AppIcon-60x60@3x.png")]
    public async Task PageIconsAreServedAnonymouslyFromLightAssets(string path, string mediaType, string asset)
    {
        CheckAndRemoveIconLinks(await _client.GetStringAsync("/"));
        using var response = await _client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(mediaType, response.Content.Headers.ContentType?.ToString());
        byte[] bytes = await response.Content.ReadAsByteArrayAsync();
        Assert.Equal(await File.ReadAllBytesAsync(AssetPath(asset)), bytes);
        if (path == TouchIconPath)
        {
            Assert.True(bytes.AsSpan().StartsWith(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }));
            Assert.True(bytes.AsSpan(12, 4).SequenceEqual("IHDR"u8));
            Assert.Equal(180, BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16)));
            Assert.Equal(180, BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20)));
        }

        static string AssetPath(string name, [CallerFilePath] string testFile = "") =>
            Path.Combine(Path.GetDirectoryName(testFile)!, "..", name);
    }

    [Fact]
    public async Task PairValidatesNameBeforeConsumptionAndNotifiesOnlyAfterRegistration()
    {
        var notifications = new List<Guid>();
        _server.Paired += (_, _) => notifications.Add(_devices.GetDevices().Single().DeviceId);
        string code = _codes.Generate();
        await SendAsync("/api/pair", HttpStatusCode.BadRequest,
            content: JsonContent.Create(new { pairCode = code, deviceName = " " }));
        var request = new { pairCode = code, deviceName = "手机" };
        var data = await SendAsync("/api/pair", HttpStatusCode.OK, content: JsonContent.Create(request));
        Guid id = data.GetProperty("deviceId").GetGuid();
        Assert.Equal(id, _devices.Authenticate(data.GetProperty("deviceToken").GetString()));
        Assert.Equal("手机", Assert.Single(_devices.GetDevices()).DeviceName);
        await SendAsync("/api/pair", HttpStatusCode.BadRequest, content: JsonContent.Create(request));
        string expired = _codes.Generate();
        _clock.Advance(TimeSpan.FromMinutes(3));
        await SendAsync("/api/pair", HttpStatusCode.BadRequest,
            content: JsonContent.Create(new { pairCode = expired, deviceName = "手机" }));
        Assert.Equal(id, Assert.Single(notifications));
        Assert.Single(_devices.GetDevices());
    }

    [Fact]
    public async Task PairWithExistingBearerRequiresFreshCodeAndNotifiesAfterReuse()
    {
        var device = await PairAsync("Phone");
        var notifications = new List<string>();
        _server.Paired += (_, _) => notifications.Add(_devices.GetDevices().Single().DeviceName);
        var before = Assert.Single(_devices.GetDevices());
        _clock.Advance(TimeSpan.FromMinutes(1));
        string code = _codes.Generate();
        await SendAsync("/api/pair", HttpStatusCode.BadRequest, device.Header,
            JsonContent.Create(new { pairCode = code, deviceName = " " }));
        await SendAsync("/api/pair", HttpStatusCode.BadRequest, device.Header,
            JsonContent.Create(new { pairCode = "wrong", deviceName = "Unknown" }));
        Assert.Equal(before, Assert.Single(_devices.GetDevices()));
        Assert.Empty(notifications);

        var request = new { pairCode = code, deviceName = "Tablet" };
        var data = await SendAsync("/api/pair", HttpStatusCode.OK, device.Header, JsonContent.Create(request));
        Assert.True(data.GetProperty("reused").GetBoolean());
        Assert.Equal(device.Id, data.GetProperty("deviceId").GetGuid());
        Assert.Equal(device.Header, "Bearer " + data.GetProperty("deviceToken").GetString());
        await SendAsync("/api/pair", HttpStatusCode.BadRequest, device.Header, JsonContent.Create(request));
        Assert.Equal("Tablet", Assert.Single(notifications));
        Assert.Equal(_clock.GetUtcNow(), Assert.Single(_devices.GetDevices()).LastUsedAt);
        await SendAsync("/api/status", HttpStatusCode.OK, device.Header);
    }

    [Fact]
    public async Task RevokedBearerCanPairWithFreshCodeButCannotRecoverItsOldAccess()
    {
        var old = await PairAsync("Phone");
        _devices.Revoke(old.Id);
        int notifications = 0;
        _server.Paired += (_, _) => notifications++;
        var request = new { pairCode = _codes.Generate(), deviceName = "Phone" };
        var data = await SendAsync("/api/pair", HttpStatusCode.OK, old.Header, JsonContent.Create(request));
        Assert.False(data.GetProperty("reused").GetBoolean());
        Guid id = data.GetProperty("deviceId").GetGuid();
        Assert.NotEqual(old.Id, id);
        Assert.Equal(id, Assert.Single(_devices.GetDevices()).DeviceId);
        string header = "Bearer " + data.GetProperty("deviceToken").GetString();
        Assert.NotEqual(old.Header, header);
        await SendAsync("/api/status", HttpStatusCode.Unauthorized, old.Header);
        await SendAsync("/api/status", HttpStatusCode.OK, header);
        await SendAsync("/api/pair", HttpStatusCode.BadRequest, old.Header, JsonContent.Create(request));
        Assert.Equal(1, notifications);
    }

    [Fact]
    public async Task BothProtectedRoutesRequireOneValidBearerAndRespectRevocation()
    {
        var a = await PairAsync("A");
        var b = await PairAsync("B");
        string token = a.Header[7..];
        foreach (string? invalid in new[] { null, token, "Basic " + token, "Bearer " + new string('0', 64), a.Header + ", " + b.Header })
        {
            await SendAsync("/api/status", HttpStatusCode.Unauthorized, invalid);
            await PasteAsync(invalid, "1", "a", HttpStatusCode.Unauthorized);
        }
        _devices.Revoke(a.Id);
        await SendAsync("/api/status", HttpStatusCode.Unauthorized, a.Header);
        await PasteAsync(a.Header, "1", "a", HttpStatusCode.Unauthorized);
        await SendAsync("/api/status", HttpStatusCode.OK, b.Header);
        _devices.RevokeAll();
        await SendAsync("/api/status", HttpStatusCode.Unauthorized, b.Header);
        await PasteAsync(b.Header, "1", "b", HttpStatusCode.Unauthorized);
        Assert.Empty(_bridge.Writes);
    }

    [Fact]
    public async Task StatusAndPasteSharePauseStateAndAuthenticateBeforeReadingText()
    {
        var device = await PairAsync("Phone");
        _paste.IsPaused = true;
        var paused = await SendAsync("/api/status", HttpStatusCode.OK, device.Header);
        Assert.True(paused.GetProperty("paused").GetBoolean());
        await SendAsync("/api/paste", HttpStatusCode.Unauthorized, content: new StringContent("{", Encoding.UTF8, "application/json"));
        await PasteAsync(device.Header, "1", "a", HttpStatusCode.Locked);
        Assert.Empty(_bridge.Writes);
        _paste.IsPaused = false;
        var resumed = await SendAsync("/api/status", HttpStatusCode.OK, device.Header);
        Assert.False(resumed.GetProperty("paused").GetBoolean());
        await PasteAsync(device.Header, "1", "a");
        Assert.Equal("a", Assert.Single(_bridge.Writes));
    }

    [Fact]
    public async Task ConcurrentRetriesPasteOnceAndAnotherDeviceCanUseTheSameId()
    {
        var a = await PairAsync("A");
        var b = await PairAsync("B");
        var results = await Task.WhenAll(PasteAsync(a.Header, "1", "a\r\nb"), PasteAsync(a.Header, "1", "a\r\nb"));
        var pasted = Assert.Single(results, data => data.GetProperty("status").GetString() == "pasted");
        var duplicate = Assert.Single(results, data => data.GetProperty("status").GetString() == "duplicate");
        Assert.Equal("已触发粘贴", pasted.GetProperty("message").GetString());
        Assert.Equal("重复消息已忽略", duplicate.GetProperty("message").GetString());
        _bridge.CanPaste = false;
        var copied = await PasteAsync(b.Header, "1", "c");
        Assert.Equal("copied_only", copied.GetProperty("status").GetString());
        Assert.Equal("已复制，请手动粘贴", copied.GetProperty("message").GetString());
        Assert.Equal(["a\nb", "c"], _bridge.Writes);
        Assert.Equal(2, _bridge.Triggers);
    }

    [Fact]
    public async Task OnlyExplicitSubmitTriggersEnterAndRetriesNeverRepeatIt()
    {
        var device = await PairAsync("Phone");
        var original = await PasteAsync(device.Header, "1", "a");
        var plain = await SendAsync("/api/paste", HttpStatusCode.OK, device.Header,
            JsonContent.Create(new { id = "2", text = "b", submit = false }));
        foreach (var data in new[] { original, plain })
        {
            Assert.Equal("pasted", data.GetProperty("status").GetString());
            Assert.Equal("已触发粘贴", data.GetProperty("message").GetString());
        }
        Assert.Equal(0, _bridge.Enters);

        var body = new { id = "3", text = "c", submit = true };
        var submitted = await SendAsync("/api/paste", HttpStatusCode.OK, device.Header, JsonContent.Create(body));
        Assert.Equal("submitted", submitted.GetProperty("status").GetString());
        Assert.Equal("已触发粘贴并回车", submitted.GetProperty("message").GetString());
        var retry = await SendAsync("/api/paste", HttpStatusCode.OK, device.Header, JsonContent.Create(body));
        Assert.Equal("duplicate", retry.GetProperty("status").GetString());
        Assert.Equal("重复消息已忽略", retry.GetProperty("message").GetString());
        Assert.Equal(1, _bridge.Enters);
    }

    [Fact]
    public async Task SubmitPromptsForManualEnterOnlyAfterPaste()
    {
        var device = await PairAsync("Phone");
        _bridge.CanEnter = false;
        var pasted = await SendAsync("/api/paste", HttpStatusCode.OK, device.Header,
            JsonContent.Create(new { id = "1", text = "a", submit = true }));
        Assert.Equal("pasted", pasted.GetProperty("status").GetString());
        Assert.Equal("已触发粘贴，请核对结果，必要时手动按回车", pasted.GetProperty("message").GetString());
        _bridge.CanPaste = false;
        var copied = await SendAsync("/api/paste", HttpStatusCode.OK, device.Header,
            JsonContent.Create(new { id = "2", text = "b", submit = true }));
        Assert.Equal("copied_only", copied.GetProperty("status").GetString());
        Assert.Equal("已复制，请手动粘贴", copied.GetProperty("message").GetString());
        Assert.Equal(1, _bridge.Enters);
    }

    [Fact]
    public async Task InvalidJsonOrPayloadIsRejectedAndLimitAppliesToDecodedText()
    {
        var device = await PairAsync("Phone");
        foreach (string json in new[] { "{", "null", "[]", "{}", "{\"id\":1,\"text\":true}" })
            await SendAsync("/api/paste", HttpStatusCode.BadRequest, device.Header, new StringContent(json, Encoding.UTF8, "application/json"));
        await SendAsync("/api/paste", HttpStatusCode.BadRequest, device.Header,
            JsonContent.Create(new { id = "1", text = "a", submit = "true" }));
        await PasteAsync(device.Header, " ", "a", HttpStatusCode.BadRequest);
        await PasteAsync(device.Header, "1", "", HttpStatusCode.BadRequest);
        await PasteAsync(device.Header, "1", "a\0b", HttpStatusCode.BadRequest);
        string limit = new string('中', 21845) + "a";
        await PasteAsync(device.Header, "1", limit + "x", HttpStatusCode.BadRequest);
        Assert.Empty(_bridge.Writes);
        await PasteAsync(device.Header, "1", limit);
        Assert.Equal(limit, Assert.Single(_bridge.Writes));
    }

    [Fact]
    public async Task ClipboardFailureReturns500WithoutTriggeringOrConsumingMessageId()
    {
        var device = await PairAsync("Phone");
        _bridge.CanWrite = false;
        await PasteAsync(device.Header, "1", "a", HttpStatusCode.InternalServerError);
        Assert.Equal(0, _bridge.Triggers);
        _bridge.CanWrite = true;
        var retry = await PasteAsync(device.Header, "1", "a");
        Assert.Equal("pasted", retry.GetProperty("status").GetString());
        Assert.Equal(1, _bridge.Triggers);
    }
}
