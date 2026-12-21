using Microsoft.Extensions.Time.Testing;
using Typair.Services;

namespace Typair.Tests;

public class PairingCodeServiceTests
{
    private readonly FakeTimeProvider _clock = new();

    [Fact]
    public void OnlyCurrentCodeCanBeConsumedOnce()
    {
        var codes = new PairingCodeService(_clock);
        var previous = codes.Generate();
        var current = codes.Generate();
        Assert.Equal(16, Convert.FromHexString(current).Length);
        Assert.False(codes.TryConsume(previous));
        Assert.False(codes.TryConsume(null));
        Assert.True(codes.TryConsume(current));
        Assert.False(codes.TryConsume(current));
    }

    [Fact]
    public void ClosingWindowInvalidatesCode()
    {
        var codes = new PairingCodeService(_clock);
        var code = codes.Generate();
        codes.Cancel();
        Assert.False(codes.TryConsume(code));
    }

    [Fact]
    public void ExpiresExactlyThreeMinutesAfterGeneration()
    {
        var codes = new PairingCodeService(_clock);
        var code = codes.Generate();
        _clock.Advance(TimeSpan.FromMinutes(3) - TimeSpan.FromTicks(1));
        Assert.True(codes.TryConsume(code));
        code = codes.Generate();
        _clock.Advance(TimeSpan.FromMinutes(3));
        Assert.False(codes.TryConsume(code));
    }

    [Fact]
    public async Task CompetingConsumersHaveOneWinner()
    {
        var codes = new PairingCodeService(_clock);
        string code = codes.Generate();
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var attempts = Enumerable.Range(0, 8).Select(async _ =>
        {
            await start.Task;
            return codes.TryConsume(code);
        }).ToArray();
        start.SetResult();
        Assert.Single(await Task.WhenAll(attempts), success => success);
    }
}
