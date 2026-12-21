namespace Landas.Web.Services.Accounts;

/// <summary>A person's rights over their data: a copy of it, and deleting it.</summary>
public interface IAccountDataService
{
    /// <summary>Everything stored about this person as a JSON file. Never password, code or passkey secrets.</summary>
    Task<byte[]> ExportAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes the account and the person's own rows. Reports, votes and staff work stay, without their name, because
    /// other people rely on them.
    /// </summary>
    Task<ServiceResult> DeleteAsync(Guid userId, string password, CancellationToken cancellationToken = default);
}
