namespace Landas.Web.Services.Accounts;

/// <summary>One-time codes for getting back into an account. They are shown once and stored only as hashes.</summary>
public interface IRecoveryCodeService
{
    /// <summary>Makes a new set. The old codes stop working.</summary>
    Task<IReadOnlyList<string>> ReplaceAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<int> CountLeftAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>Whose unused code this is, or null.</summary>
    Task<Guid?> FindOwnerAsync(string code, CancellationToken cancellationToken = default);

    /// <summary>Uses the code up. False when it was already used, also by a request at the same moment.</summary>
    Task<bool> UseAsync(string code, CancellationToken cancellationToken = default);
}
