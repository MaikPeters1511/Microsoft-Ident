using System.Net;
using App.Api.Security;

namespace App.Api.Tests;

public class RateLimitPartitionTests
{
    private static string Key(string address) => AuthRateLimit.PartitionKey(IPAddress.Parse(address));

    [Test]
    public async Task AddressesOfOneIpv6Network_ShareAQuota()
    {
        await Assert.That(Key("2001:db8:1:2::1")).IsEqualTo(Key("2001:db8:1:2:ffff:ffff:ffff:ffff"));
        await Assert.That(Key("2001:db8:1:2::1")).IsNotEqualTo(Key("2001:db8:1:3::1"));
    }

    [Test]
    public async Task Ipv4_IsCountedPerAddress_AlsoWhenMapped()
    {
        await Assert.That(Key("192.0.2.1")).IsNotEqualTo(Key("192.0.2.2"));
        await Assert.That(Key("::ffff:192.0.2.1")).IsEqualTo(Key("192.0.2.1"));
        await Assert.That(AuthRateLimit.PartitionKey(null)).IsEqualTo("unknown");
    }
}
