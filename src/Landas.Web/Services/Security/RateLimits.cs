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

    /// <summary>Anything else that stores something.</summary>
    public const string Write = "Write";

    /// <summary>Signed-in people are counted by account, so a shared office network is not one person.</summary>
    public static string KeyFor(HttpContext context) =>
        context.User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? context.Connection.RemoteIpAddress?.ToString()
        ?? "unknown";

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
