using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Typair.Services;

public sealed class LanAddressService(Func<IEnumerable<(IPAddress Address, bool HasGateway)>>? source = null)
{
    public IReadOnlyList<IPAddress> GetAddresses() =>
    [
        .. (source?.Invoke() ?? Enumerate())
            .Where(item => IsUnicastIPv4(item.Address))
            .OrderByDescending(item => IsPrivate(item.Address))
            .ThenByDescending(item => item.HasGateway)
            .Select(item => item.Address)
            .Distinct()
    ];

    private static IEnumerable<(IPAddress Address, bool HasGateway)> Enumerate()
    {
        foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (adapter.OperationalStatus != OperationalStatus.Up || adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                continue;

            var properties = adapter.GetIPProperties();
            bool hasGateway = properties.GatewayAddresses.Any(gateway => IsUnicastIPv4(gateway.Address));
            foreach (var unicast in properties.UnicastAddresses)
                yield return (unicast.Address, hasGateway);
        }
    }

    private static bool IsUnicastIPv4(IPAddress address) =>
        address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(address)
        && address.GetAddressBytes()[0] is > 0 and < 224;

    private static bool IsPrivate(IPAddress address) => address.GetAddressBytes() is
        [10, ..] or [172, >= 16 and <= 31, ..] or [192, 168, ..];
}
