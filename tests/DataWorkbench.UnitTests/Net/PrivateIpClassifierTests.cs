using System.Net;
using DataWorkbench.Domain.Net;
using FluentAssertions;

namespace DataWorkbench.UnitTests.Net;

public sealed class PrivateIpClassifierTests
{
    [Theory]
    [InlineData("127.0.0.1")]          // loopback
    [InlineData("::1")]                // loopback v6
    [InlineData("10.0.0.5")]           // RFC1918
    [InlineData("172.16.0.1")]         // RFC1918 low edge
    [InlineData("172.31.255.255")]     // RFC1918 high edge
    [InlineData("192.168.1.1")]        // RFC1918
    [InlineData("169.254.0.1")]        // link-local
    [InlineData("169.254.169.254")]    // cloud metadata — the important one
    [InlineData("100.64.0.1")]         // carrier-grade NAT
    [InlineData("0.0.0.0")]            // unspecified
    [InlineData("224.0.0.1")]          // multicast
    [InlineData("fe80::1")]            // IPv6 link-local
    [InlineData("fc00::1")]            // IPv6 unique-local
    [InlineData("fd12:3456::1")]       // IPv6 unique-local
    [InlineData("ff02::1")]            // IPv6 multicast
    [InlineData("::ffff:10.0.0.1")]    // IPv4-mapped private
    [InlineData("::ffff:169.254.169.254")] // IPv4-mapped metadata
    public void Blocks_private_and_local_addresses(string ip)
    {
        PrivateIpClassifier.IsBlocked(IPAddress.Parse(ip), out var reason).Should().BeTrue($"{ip} is {reason}");
    }

    [Theory]
    [InlineData("8.8.8.8")]            // public
    [InlineData("1.1.1.1")]            // public
    [InlineData("93.184.216.34")]      // example.com
    [InlineData("172.15.0.1")]         // just below the 172.16/12 block
    [InlineData("172.32.0.1")]         // just above the 172.16/12 block
    [InlineData("2606:4700:4700::1111")] // public IPv6 (Cloudflare)
    public void Allows_public_addresses(string ip)
    {
        PrivateIpClassifier.IsBlocked(IPAddress.Parse(ip), out _).Should().BeFalse();
    }
}
