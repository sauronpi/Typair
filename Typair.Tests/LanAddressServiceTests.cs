using System.Net;
using Typair.Services;

namespace Typair.Tests;

public class LanAddressServiceTests
{
    [Fact]
    public void PrefersPrivateAddressesWithGatewaysAndRetainsDistinctAlternatives()
    {
        var wifi = IPAddress.Parse("192.168.1.12");
        var wired = IPAddress.Parse("10.1.1.2");
        var hotspot = IPAddress.Parse("172.20.10.3");
        var other = IPAddress.Parse("192.0.2.1");
        var service = new LanAddressService(() =>
        [
            (other, true), (wired, false), (wifi, false), (hotspot, true), (wifi, true),
            (IPAddress.Loopback, true), (IPAddress.IPv6Loopback, true), (IPAddress.Any, true),
            (IPAddress.Parse("ff02::1"), false), (IPAddress.Parse("224.0.0.1"), true), (IPAddress.Broadcast, false)
        ]);

        Assert.Equal([hotspot, wifi, wired, other], service.GetAddresses());
    }

    [Fact]
    public void RefreshTakesANewSnapshotWithoutAssumingAnAdapterExists()
    {
        List<(IPAddress, bool)> addresses = [];
        var service = new LanAddressService(() => addresses);
        Assert.Empty(service.GetAddresses());
        var address = IPAddress.Parse("192.168.0.10");
        addresses.Add((address, false));
        Assert.Equal(address, Assert.Single(service.GetAddresses()));
    }
}
