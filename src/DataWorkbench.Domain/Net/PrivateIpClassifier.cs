using System.Net;
using System.Net.Sockets;

namespace DataWorkbench.Domain.Net;

/// <summary>
/// Decides whether an IP address is one a server-side fetch must never connect to: loopback,
/// private (RFC1918), link-local (including the 169.254.169.254 cloud-metadata address),
/// carrier-grade NAT, IPv6 unique-local and link-local, multicast, and the unspecified
/// address — plus their IPv4-mapped-IPv6 disguises. Pure, so every category is a test case.
///
/// This is the check applied to the <em>resolved</em> IPs of a user-supplied URL. Validating
/// the hostname alone is defeated by DNS rebinding; validating the address it resolves to is
/// not.
/// </summary>
public static class PrivateIpClassifier
{
    public static bool IsBlocked(IPAddress address, out string reason)
    {
        ArgumentNullException.ThrowIfNull(address);

        // Unwrap an IPv4 address disguised as ::ffff:a.b.c.d before classifying.
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address))
        {
            reason = "loopback";
            return true;
        }

        return address.AddressFamily switch
        {
            AddressFamily.InterNetwork => IsBlockedV4(address, out reason),
            AddressFamily.InterNetworkV6 => IsBlockedV6(address, out reason),
            _ => Block(out reason, "unsupported address family"),
        };
    }

    private static bool IsBlockedV4(IPAddress address, out string reason)
    {
        var b = address.GetAddressBytes();

        return (b[0], b[1]) switch
        {
            (0, _) => Block(out reason, "unspecified"),                         // 0.0.0.0/8
            (10, _) => Block(out reason, "private"),                            // 10.0.0.0/8
            (127, _) => Block(out reason, "loopback"),                          // 127.0.0.0/8
            (169, 254) => Block(out reason, "link-local"),                      // 169.254.0.0/16 (metadata)
            (172, >= 16 and <= 31) => Block(out reason, "private"),             // 172.16.0.0/12
            (192, 168) => Block(out reason, "private"),                         // 192.168.0.0/16
            (100, >= 64 and <= 127) => Block(out reason, "carrier-grade-nat"),  // 100.64.0.0/10
            ( >= 224, _) => Block(out reason, "multicast-or-reserved"),         // 224.0.0.0/3
            _ => Allow(out reason),
        };
    }

    private static bool IsBlockedV6(IPAddress address, out string reason)
    {
        if (address.IsIPv6LinkLocal)
        {
            return Block(out reason, "link-local");
        }

        if (address.IsIPv6SiteLocal)
        {
            return Block(out reason, "site-local");
        }

        if (address.IsIPv6Multicast)
        {
            return Block(out reason, "multicast");
        }

        var first = address.GetAddressBytes()[0];
        if ((first & 0xFE) == 0xFC)
        {
            return Block(out reason, "unique-local"); // fc00::/7
        }

        if (address.Equals(IPAddress.IPv6Any))
        {
            return Block(out reason, "unspecified");
        }

        return Allow(out reason);
    }

    private static bool Block(out string reason, string value)
    {
        reason = value;
        return true;
    }

    private static bool Allow(out string reason)
    {
        reason = string.Empty;
        return false;
    }
}
