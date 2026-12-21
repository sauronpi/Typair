using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Typair.Models;

namespace Typair.Services;

public sealed class PasteService(IPlatformBridge bridge, TimeProvider clock, Func<TimeSpan, Task>? delay = null) : IDisposable
{
    private readonly SemaphoreSlim _channel = new(1, 1);
    private readonly List<(Guid DeviceId, string MessageId, long Timestamp)> _recent = [];
    private volatile bool _paused;

    public bool IsPaused
    {
        get => _paused;
        set => _paused = value;
    }

    public async Task<PasteResult> PasteAsync(Guid deviceId, string? messageId, string? text, bool submit = false)
    {
        if (IsPaused)
            return PasteResult.Paused;
        if (string.IsNullOrWhiteSpace(messageId))
            return PasteResult.InvalidMessageId;
        if (PasteText.ValidateAndNormalize(text, out var normalized) is { } error)
            return error;

        await _channel.WaitAsync().ConfigureAwait(false);
        try
        {
            // The user may have paused reception while this request was queued.
            if (IsPaused)
                return PasteResult.Paused;
            if (IsDuplicate(deviceId, messageId))
                return PasteResult.Duplicate;
            if (!await bridge.TryWriteClipboardAsync(normalized).ConfigureAwait(false))
                return PasteResult.ClipboardWriteFailed;

            bool pasted = await bridge.TryTriggerPasteAsync().ConfigureAwait(false);
            var result = pasted ? PasteResult.Pasted : PasteResult.CopiedOnly;
            if (pasted && submit)
            {
                await DelayAsync(TimeSpan.FromMilliseconds(120)).ConfigureAwait(false);
                if (await bridge.TryTriggerEnterAsync().ConfigureAwait(false))
                    result = PasteResult.Submitted;
            }
            if (_recent.Count == 100)
                _recent.RemoveAt(0);
            _recent.Add((deviceId, messageId, clock.GetTimestamp()));

            await DelayAsync(TimeSpan.FromMilliseconds(150)).ConfigureAwait(false);
            return result;
        }
        finally
        {
            _channel.Release();
        }
    }

    private Task DelayAsync(TimeSpan duration) => delay?.Invoke(duration) ?? Task.Delay(duration, clock);

    private bool IsDuplicate(Guid deviceId, string messageId)
    {
        var now = clock.GetTimestamp();
        _recent.RemoveAll(item => clock.GetElapsedTime(item.Timestamp, now) >= TimeSpan.FromMinutes(5));
        int index = _recent.FindIndex(item => item.DeviceId == deviceId && item.MessageId == messageId);
        if (index < 0)
            return false;

        // A hit refreshes both sliding expiry and recency, even when the clock hasn't advanced.
        _recent.RemoveAt(index);
        _recent.Add((deviceId, messageId, now));
        return true;
    }

    public void Dispose() => _channel.Dispose();
}
