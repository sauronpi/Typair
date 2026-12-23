using Typair.Desktop.Platform;

namespace Typair.Tests;

public sealed class MacPlatformBridgeTests
{
    [Theory]
    [InlineData(false, true, false, -1)]
    [InlineData(true, false, false, -1)]
    [InlineData(true, true, true, -1)]
    [InlineData(true, true, false, 0x36)]
    [InlineData(true, true, false, 0x37)]
    [InlineData(true, true, false, 0x38)]
    [InlineData(true, true, false, 0x39)]
    [InlineData(true, true, false, 0x3A)]
    [InlineData(true, true, false, 0x3B)]
    [InlineData(true, true, false, 0x3C)]
    [InlineData(true, true, false, 0x3D)]
    [InlineData(true, true, false, 0x3E)]
    [InlineData(true, true, false, 0x3F)]
    public async Task BothKeysRequireFullAccessAndIdleModifiers(bool trusted, bool canPost, bool secure, int held)
    {
        if (!OperatingSystem.IsMacOS())
            return;

        var bridge = new MacPlatformBridge(action => new(action()))
        {
            IsTrusted = () => trusted,
            CanPost = () => canPost,
            SecureInput = () => secure,
            KeyDown = key => key == held,
            PostKey = (_, _) => throw new InvalidOperationException("A blocked key reached the event sink.")
        };

        Assert.Equal(trusted && canPost, bridge.HasAccess);
        Assert.False(await bridge.TryTriggerPasteAsync());
        Assert.False(await bridge.TryTriggerEnterAsync());
    }

    [Fact]
    public async Task PreflightWaitsForTrustAndRechecksAccessOnTheSameBridge()
    {
        if (!OperatingSystem.IsMacOS())
            return;

        bool trusted = false, canPost = false;
        int preflights = 0, sent = 0;
        var bridge = new MacPlatformBridge(action => new(action()))
        {
            IsTrusted = () => trusted,
            CanPost = () => { preflights++; return canPost; },
            SecureInput = () => false,
            KeyDown = _ => false,
            PostKey = (_, _) => sent++
        };

        Assert.False(bridge.HasAccess);
        Assert.False(await bridge.TryTriggerPasteAsync());
        Assert.Equal(0, preflights);

        trusted = true;
        Assert.False(bridge.HasAccess);
        Assert.False(await bridge.TryTriggerPasteAsync());
        Assert.Equal(2, preflights);
        Assert.Equal(0, sent);

        canPost = true;
        Assert.True(bridge.HasAccess);
        Assert.True(await bridge.TryTriggerPasteAsync());
        canPost = false;
        Assert.False(await bridge.TryTriggerEnterAsync());
        Assert.Equal(5, preflights);
        Assert.Equal(4, sent);
    }

    [Fact]
    public async Task EachAttemptRechecksTheTargetAndPostsOnlyTheRequestedChord()
    {
        if (!OperatingSystem.IsMacOS())
            return;

        var events = new KeyboardEvents { Held = 0x09 };
        var bridge = events.CreateBridge();
        Assert.False(await bridge.TryTriggerPasteAsync());
        events.Held = 0x24;
        Assert.False(await bridge.TryTriggerEnterAsync());
        Assert.Empty(events.Sent);

        events.Held = -1;
        Assert.True(await bridge.TryTriggerPasteAsync());
        Assert.True(await bridge.TryTriggerEnterAsync());
        Assert.Equal([
            (0x37, true, 0x00100000UL), (0x09, true, 0x00100000UL),
            (0x09, false, 0x00100000UL), (0x37, false, 0UL),
            (0x24, true, 0UL), (0x24, false, 0UL)
        ], events.Sent);
        Assert.Empty(events.Live);
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(true, 2)]
    [InlineData(true, 3)]
    [InlineData(true, 4)]
    [InlineData(false, 1)]
    [InlineData(false, 2)]
    public async Task CreationFailurePostsNothingAndReleasesEarlierEvents(bool paste, int failAt)
    {
        if (!OperatingSystem.IsMacOS())
            return;

        var events = new KeyboardEvents { FailCreationAt = failAt };
        var bridge = events.CreateBridge();
        Assert.False(paste ? await bridge.TryTriggerPasteAsync() : await bridge.TryTriggerEnterAsync());
        Assert.Empty(events.Sent);
        Assert.Empty(events.Live);
    }

    [Fact]
    public async Task InterruptedPasteReleasesCommandOnlyIfItsPressWasPosted()
    {
        if (!OperatingSystem.IsMacOS())
            return;

        var events = new KeyboardEvents { FailPostAt = 1 };
        Func<ValueTask<bool>> paste = events.CreateBridge().TryTriggerPasteAsync;
        await Assert.ThrowsAsync<InvalidOperationException>(() => paste().AsTask());
        Assert.Empty(events.Sent);
        Assert.Empty(events.Live);

        events.FailPostAt = 2;
        await Assert.ThrowsAsync<InvalidOperationException>(() => paste().AsTask());
        Assert.Equal([(0x37, true, 0x00100000UL), (0x37, false, 0UL)], events.Sent);
        Assert.Empty(events.Live);
    }

    private sealed class KeyboardEvents
    {
        private int _created;
        public int Held { get; set; } = -1;
        public int FailCreationAt { get; init; }
        public int FailPostAt { get; set; }
        public Dictionary<nint, (ushort Key, bool Down, ulong Flags)> Live { get; } = [];
        public List<(ushort, bool, ulong)> Sent { get; } = [];

        [System.Runtime.Versioning.SupportedOSPlatform("macos")]
        public MacPlatformBridge CreateBridge() => new(action => new(action()))
        {
            IsTrusted = () => true,
            CanPost = () => true,
            SecureInput = () => false,
            KeyDown = key => key == Held,
            CreateKey = (key, down) =>
            {
                if (++_created == FailCreationAt)
                    return 0;
                Live.Add(_created, (key, down, ulong.MaxValue));
                return _created;
            },
            SetFlags = (handle, flags) => Live[handle] = Live[handle] with { Flags = flags },
            PostKey = (tap, handle) =>
            {
                Assert.Equal(0u, tap);
                if (Sent.Count + 1 == FailPostAt)
                {
                    FailPostAt = 0;
                    throw new InvalidOperationException("Interrupted before post.");
                }
                Sent.Add(Live[handle]);
            },
            ReleaseKey = handle => Assert.True(Live.Remove(handle))
        };
    }
}
