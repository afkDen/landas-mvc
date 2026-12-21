using System.Net;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace Landas.Web.Services.Security;

/// <summary>Names for <c>[EnableRateLimiting(RateLimits.Write)]</c> and what a refused person sees.</summary>
public static class RateLimits
{
    /// <summary>Signing in with a password, passkey or recovery code.</summary>
    public const string SignIn = "SignIn";
    public const string Register = "Register";

    /// <summary>Typing the password again while signed in, before something important.</summary>
    public const string PasswordCheck = "PasswordCheck";

    /// <summary>Anything else that stores something.</summary>
    public const string Write = "Write";

    /// <summary>Public lists, photos and map data. High enough for a whole office moving the map around.</summary>
    public const string Read = "Read";

    /// <summary>Signed-in people are counted by account, so a shared office network is not one person.</summary>
    public static string PersonOf(HttpContext context) =>
        context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? AddressOf(context);

    /// <summary>The network address, also for someone who is signed in: a new account must not bring a new set of tries.</summary>
    public static string AddressOf(HttpContext? context) =>
        context?.Connection.RemoteIpAddress is { } address ? AddressKey(address) : "unknown";

    /// <summary>One home connection gets a whole /64 of IPv6 addresses, so those count as one.</summary>
    public static string AddressKey(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        var bytes = address.GetAddressBytes();
        return bytes.Length == 4 ? address.ToString() : $"{new IPAddress([.. bytes[..8], .. new byte[8]])}/64";
    }

    /// <summary>Forms go to a page that says to wait. The API answers 429 with problem details.</summary>
    public static async ValueTask ExplainAsync(OnRejectedContext context, CancellationToken cancellationToken)
    {
        var http = context.HttpContext;
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var wait))
        {
            http.Response.Headers.RetryAfter = ((int)Math.Ceiling(wait.TotalSeconds)).ToString();
        }

        if (http.Request.Path.StartsWithSegments("/api"))
        {
            await Results.Problem(statusCode: StatusCodes.Status429TooManyRequests).ExecuteAsync(http);
            return;
        }

        http.Response.Redirect("/account/wait");
    }
}
