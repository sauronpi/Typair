using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Typair.Services;

namespace Typair.Desktop.Server;

public sealed class ServerController(TypairServer server, AppSettingsStore settings, IPAddress? address = null)
    : IAsyncDisposable
{
    private WebApplication? _host;
    private Task? _pending;

    public int? Port => _host is null ? null : new Uri(_host.Urls.Single()).Port;

    public Task<string?> StartAsync(int port) => ChangeAsync(port, persist: false);

    // The single pairing command serializes changes. Shutdown may race the last one
    // after the UI loop exits, so neither binding nor draining can depend on that loop.
    public Task<string?> ApplyAsync(int port)
    {
        var change = Task.Run(() => ChangeAsync(port, persist: true));
        _pending = change;
        return change;
    }

    private async Task<string?> ChangeAsync(int port, bool persist)
    {
        WebApplication? candidate = null;
        try
        {
            if (port != Port)
            {
                candidate = server.Build(port, address);
                try
                {
                    await candidate.StartAsync();
                }
                catch (Exception ex) when (ex is IOException or SocketException)
                {
                    var reason = ex.GetBaseException() is SocketException { SocketErrorCode: SocketError.AddressAlreadyInUse }
                        ? "已被占用" : "无法监听，可能已被占用或无权使用";
                    return $"端口 {port} {reason}，请更换端口后点击「应用」。";
                }
            }

            if (persist)
            {
                try
                {
                    settings.SavePort(port);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    return "无法保存 settings.json，端口未更改。请检查数据目录的写入权限。";
                }
            }

            if (candidate is not null)
            {
                var previous = _host;
                _host = candidate;
                candidate = null;
                if (previous is not null)
                    await StopAsync(previous);
            }
            return null;
        }
        finally
        {
            if (candidate is not null)
                await candidate.DisposeAsync();
        }
    }

    private static async Task StopAsync(WebApplication host)
    {
        await using (host)
            await host.StopAsync();
    }

    public async ValueTask DisposeAsync()
    {
        if (_pending is not null)
            await _pending;
        if (_host is not null)
            await StopAsync(_host);
        _host = null;
    }
}
