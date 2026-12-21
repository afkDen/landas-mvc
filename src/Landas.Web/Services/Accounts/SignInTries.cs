using Landas.Web.Services.Security;
using Microsoft.Extensions.Caching.Memory;

namespace Landas.Web.Services.Accounts;

/// <summary>
/// Counts password tries for one name from one address. Locking the account itself would let a stranger keep somebody out
/// by typing wrong passwords, so only the address that tried has to wait. Unknown names are counted the same way, and the
/// answer is the same.
/// </summary>
public class SignInTries(IMemoryCache cache, IHttpContextAccessor accessor, TimeProvider time)
{
    public const int Most = 5;
    public static readonly TimeSpan Wait = TimeSpan.FromMinutes(10);

    private readonly Lock _counting = new();

    /// <summary>Counts one try before the password is checked, so many tries at once cannot slip through.</summary>
    public bool TryTake(string userName)
    {
        var key = KeyFor(userName);
        var now = time.GetUtcNow();
        lock (_counting)
        {
            var tries = cache.Get<Tries>(key);
            if (tries is null || now - tries.Since >= Wait)
            {
                tries = new Tries(now, 0);
            }

            tries = tries with { Count = tries.Count + 1 };
            cache.Set(key, tries, Wait);
            return tries.Count <= Most;
        }
    }

    /// <summary>The person proved who they are, so their typing mistakes no longer matter.</summary>
    public void Forget(string userName) => cache.Remove(KeyFor(userName));

    private (string, string, string) KeyFor(string userName) =>
        (nameof(SignInTries), RateLimits.AddressOf(accessor.HttpContext), userName.Trim().ToLowerInvariant());

    private sealed record Tries(DateTimeOffset Since, int Count);
}
