using System.Net;
using System.Security.Claims;
using Landas.Web.Services.Security;
using Microsoft.AspNetCore.Http;

namespace Landas.Tests.Services;

public class RateLimitTests
{
    [TestCase("203.0.113.5", "203.0.113.5")]
    [TestCase("::ffff:203.0.113.5", "203.0.113.5")]
    [TestCase("2001:db8:1:2:aaaa::1", "2001:db8:1:2::/64")]
    [TestCase("2001:db8:1:2:bbbb::9", "2001:db8:1:2::/64")]
    [TestCase("2001:db8:1:3::1", "2001:db8:1:3::/64")]
    public void AddressKey_takes_a_home_connection_as_one_address(string address, string expected)
    {
        // Act and assert
        Assert.That(RateLimits.AddressKey(IPAddress.Parse(address)), Is.EqualTo(expected));
    }

    [Test]
    public void AddressOf_ignores_who_is_signed_in()
    {
        // Arrange
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "somebody")], "test"))
        };
        context.Connection.RemoteIpAddress = IPAddress.Parse("203.0.113.5");

        // Act and assert
        Assert.That(RateLimits.AddressOf(context), Is.EqualTo("203.0.113.5"));
        Assert.That(RateLimits.PersonOf(context), Is.EqualTo("somebody"));
    }
}
