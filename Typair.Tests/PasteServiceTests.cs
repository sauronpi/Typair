using Microsoft.Extensions.Time.Testing;
using Typair.Models;
using Typair.Services;

namespace Typair.Tests;

public class PasteServiceTests
{
    private sealed class Bridge : IPlatformBridge
    {
        public List<string> Writes { get; } = [];
        public int Triggers { get; private set; }
        public Task<bool> WriteResult { get; set; } = Task.FromResult(true);
        public Task<bool> TriggerResult { get; set; } = Task.FromResult(true);

        public ValueTask<bool> TryWriteClipboardAsync(string normalizedText)
        {
            Writes.Add(normalizedText);
            return new(WriteResult);
        }

        public ValueTask<bool> TryTriggerPasteAsync()
        {
            Triggers++;
            return new(TriggerResult);
        }
    }

    private readonly Bridge _bridge = new();
    private readonly FakeTimeProvider _clock = new();
    private readonly Guid _device = Guid.NewGuid();
    private PasteService CreateService() => new(_bridge, _clock, _ => Task.CompletedTask);

    [Fact]
    public async Task PausedAndInvalidRequestsNeverReachClipboardOrConsumeId()
    {
        using var service = CreateService();
        service.IsPaused = true;
        Assert.Equal(PasteResult.Paused, await service.PasteAsync(_device, "1", "text"));
        service.IsPaused = false;
        Assert.Equal(PasteResult.InvalidMessageId, await service.PasteAsync(_device, " ", "text"));
        Assert.Equal(PasteResult.EmptyText, await service.PasteAsync(_device, "1", null));
        Assert.Equal(PasteResult.TextTooLong, await service.PasteAsync(_device, "1", new string('a', 65537)));
        Assert.Equal(PasteResult.InvalidControlCharacter, await service.PasteAsync(_device, "1", "\0"));
        Assert.Empty(_bridge.Writes);
        Assert.Equal(0, _bridge.Triggers);
        Assert.Equal(PasteResult.Pasted, await service.PasteAsync(_device, "1", "a\r\nb\rc"));
        Assert.Equal("a\nb\nc", Assert.Single(_bridge.Writes));
    }

    [Fact]
    public async Task FailedWriteSkipsTriggerAndAllowsRetryButCopyOnlyIsRemembered()
    {
        using var service = CreateService();
        _bridge.WriteResult = Task.FromResult(false);
        Assert.Equal(PasteResult.ClipboardWriteFailed, await service.PasteAsync(_device, "1", "a"));
        Assert.Equal(0, _bridge.Triggers);
        _bridge.WriteResult = Task.FromResult(true);
        _bridge.TriggerResult = Task.FromResult(false);
        Assert.Equal(PasteResult.CopiedOnly, await service.PasteAsync(_device, "1", "a"));
        Assert.Equal(PasteResult.Duplicate, await service.PasteAsync(_device, "1", "a"));
        Assert.Equal(1, _bridge.Triggers);
        Assert.Equal(["a", "a"], _bridge.Writes);
    }

    [Fact]
    public async Task HitsRefreshFiveMinuteWindowOnlyForThatDevice()
    {
        using var service = CreateService();
        Guid other = Guid.NewGuid();
        Assert.Equal(PasteResult.Pasted, await service.PasteAsync(_device, "1", "a"));
        Assert.Equal(PasteResult.Pasted, await service.PasteAsync(other, "1", "b"));
        _clock.Advance(TimeSpan.FromMinutes(4));
        Assert.Equal(PasteResult.Duplicate, await service.PasteAsync(_device, "1", "a"));
        _clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(PasteResult.Duplicate, await service.PasteAsync(_device, "1", "a"));
        Assert.Equal(PasteResult.Pasted, await service.PasteAsync(other, "1", "b"));
        _clock.Advance(TimeSpan.FromMinutes(6));
        Assert.Equal(PasteResult.Pasted, await service.PasteAsync(_device, "1", "a"));
        Assert.Equal(["a", "b", "b", "a"], _bridge.Writes);
    }

    [Fact]
    public async Task CapacityIsOneHundredAcrossDevicesEvenWithIdenticalTimestamps()
    {
        using var service = CreateService();
        for (int i = 0; i < 100; i++)
            Assert.Equal(PasteResult.Pasted, await service.PasteAsync(_device, i.ToString(), "a"));

        Assert.Equal(PasteResult.Duplicate, await service.PasteAsync(_device, "0", "a"));
        Assert.Equal(PasteResult.Pasted, await service.PasteAsync(Guid.NewGuid(), "0", "b"));
        Assert.Equal(PasteResult.Duplicate, await service.PasteAsync(_device, "0", "a"));
        Assert.Equal(PasteResult.Pasted, await service.PasteAsync(_device, "1", "a"));
        Assert.Equal(102, _bridge.Triggers);
    }

    [Fact]
    public async Task ConcurrentRequestsShareChannelThroughWriteTriggerAndCooldown()
    {
        var write = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var trigger = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var cooling = new TaskCompletionSource<TimeSpan>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _bridge.WriteResult = write.Task;
        _bridge.TriggerResult = trigger.Task;
        using var service = new PasteService(_bridge, _clock, duration =>
        {
            cooling.TrySetResult(duration);
            return release.Task;
        });

        var first = service.PasteAsync(_device, "1", "a");
        var repeat = service.PasteAsync(_device, "1", "a");
        var other = service.PasteAsync(Guid.NewGuid(), "1", "b");
        Assert.Equal("a", Assert.Single(_bridge.Writes));
        Assert.Equal(0, _bridge.Triggers);
        write.SetResult(true);
        trigger.SetResult(true);
        Assert.Equal(TimeSpan.FromMilliseconds(150), await cooling.Task);
        Assert.Equal("a", Assert.Single(_bridge.Writes));
        Assert.Equal(1, _bridge.Triggers);
        Assert.False(first.IsCompleted);
        Assert.False(repeat.IsCompleted);
        Assert.False(other.IsCompleted);
        release.SetResult();
        Assert.Equal(PasteResult.Pasted, await first);
        Assert.Equal(PasteResult.Duplicate, await repeat);
        Assert.Equal(PasteResult.Pasted, await other);
        Assert.Equal(["a", "b"], _bridge.Writes);
        Assert.Equal(2, _bridge.Triggers);
    }

    [Fact]
    public async Task DefaultCooldownUsesInjectedClockAndQueuedRequestsObservePause()
    {
        using var service = new PasteService(_bridge, _clock);
        var first = service.PasteAsync(_device, "1", "a");
        var second = service.PasteAsync(_device, "2", "b");
        service.IsPaused = true;
        _clock.Advance(TimeSpan.FromMilliseconds(149));
        Assert.False(first.IsCompleted);
        Assert.False(second.IsCompleted);
        _clock.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal(PasteResult.Pasted, await first);
        Assert.Equal(PasteResult.Paused, await second);
        Assert.Equal("a", Assert.Single(_bridge.Writes));
    }
}
