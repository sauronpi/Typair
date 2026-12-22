using System;
using System.IO;
using System.Net;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Typair.Models;
using Typair.Services;

namespace Typair.Desktop.Server;

public sealed class TypairServer(PairingCodeService codes, DeviceStore devices, PasteService paste)
{
    private sealed record PairRequest(string? PairCode, string? DeviceName);
    private sealed record PasteRequest(string? Id, string? Text, bool Submit = false);

    public event EventHandler? Paired;

    public WebApplication Build(int port = AppSettingsStore.DefaultPort, IPAddress? address = null)
    {
        var assembly = typeof(TypairServer).Assembly;
        using var page = new StreamReader(assembly.GetManifestResourceStream("Typair.Mobile.html")!);
        string html = page.ReadToEnd();

        // Use only the requested listener; default request logging would include the pairing URL.
        var builder = WebApplication.CreateEmptyBuilder(new WebApplicationOptions());
        builder.WebHost.UseKestrel(options => options.Listen(address ?? IPAddress.Any, port));
        builder.Services.AddRouting();
        var app = builder.Build();
        app.Use(async (context, next) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            await next(context);
        });
        app.MapGet("/", () => Results.Content(html, "text/html; charset=utf-8"));
        app.MapGet("/favicon.ico", () => Results.Stream(
            assembly.GetManifestResourceStream("Typair.favicon.ico")!, "image/x-icon"));
        app.MapGet("/apple-touch-icon.png", () => Results.Stream(
            assembly.GetManifestResourceStream("Typair.apple-touch-icon.png")!, "image/png"));
        app.MapPost("/api/pair", PairAsync);
        app.MapGet("/api/status", GetStatus);
        app.MapPost("/api/paste", PasteAsync);
        return app;
    }

    private async Task<IResult> PairAsync(HttpRequest request)
    {
        var body = await ReadBodyAsync<PairRequest>(request);
        if (body is null || string.IsNullOrWhiteSpace(body.DeviceName))
            return Error(400, "请提供配对码和设备名");
        if (!codes.TryConsume(body.PairCode))
            return Error(400, "配对码无效或已过期，请重新扫码");

        var (deviceId, deviceToken) = devices.Register(body.DeviceName);
        Paired?.Invoke(this, EventArgs.Empty);
        return Results.Ok(new { deviceId, deviceToken });
    }

    private Guid? Authenticate(HttpRequest request)
    {
        const string prefix = "Bearer ";
        var values = request.Headers.Authorization;
        if (values.Count == 1 && values[0] is string header && header.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            return devices.Authenticate(header[prefix.Length..]);
        return null;
    }

    private static IResult Unauthorized(HttpRequest request)
    {
        request.HttpContext.Response.Headers.WWWAuthenticate = "Bearer";
        return Error(401, "设备未配对或授权已失效，请重新扫码");
    }

    private IResult GetStatus(HttpRequest request) => Authenticate(request) is null
        ? Unauthorized(request)
        : Results.Ok(new { paused = paste.IsPaused });

    private async Task<IResult> PasteAsync(HttpRequest request)
    {
        if (Authenticate(request) is not Guid deviceId)
            return Unauthorized(request);
        if (paste.IsPaused)
            return Paused();

        var body = await ReadBodyAsync<PasteRequest>(request);
        if (body is null)
            return Error(400, "请发送有效的 JSON 对象");

        var result = await paste.PasteAsync(deviceId, body.Id, body.Text, body.Submit);
        return result switch
        {
            PasteResult.Submitted => Results.Ok(new { status = "submitted", message = "已触发粘贴并回车" }),
            PasteResult.Pasted when body.Submit => Results.Ok(new { status = "pasted", message = "已触发粘贴，请核对结果，必要时手动按回车" }),
            PasteResult.Pasted => Results.Ok(new { status = "pasted", message = "已触发粘贴" }),
            PasteResult.CopiedOnly => Results.Ok(new { status = "copied_only", message = "已复制，请手动粘贴" }),
            PasteResult.Duplicate => Results.Ok(new { status = "duplicate", message = "重复消息已忽略" }),
            PasteResult.InvalidMessageId => Error(400, "缺少消息编号"),
            PasteResult.EmptyText => Error(400, "文本不能为空"),
            PasteResult.TextTooLong => Error(400, "文本超过 64 KB"),
            PasteResult.InvalidControlCharacter => Error(400, "文本包含非法控制字符"),
            PasteResult.Paused => Paused(),
            PasteResult.ClipboardWriteFailed => Error(500, "剪贴板写入失败，未触发粘贴"),
            _ => throw new ArgumentOutOfRangeException(nameof(result))
        };
    }

    private static IResult Paused() => Error(423, "电脑已暂停接收，请恢复后重试");

    private static IResult Error(int statusCode, string message) => Results.Json(new { message }, statusCode: statusCode);

    private static async Task<T?> ReadBodyAsync<T>(HttpRequest request) where T : class
    {
        if (!request.HasJsonContentType())
            return null;
        try
        {
            return await JsonSerializer.DeserializeAsync<T>(request.Body, JsonSerializerOptions.Web, request.HttpContext.RequestAborted);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
