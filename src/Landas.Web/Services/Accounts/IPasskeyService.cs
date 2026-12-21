namespace Landas.Web.Services.Accounts;

/// <summary>A passkey as shown on the account page. The id is what the Remove button sends back.</summary>
public sealed record PasskeyInfo(string Id, string Name, DateTimeOffset CreatedAt);

/// <summary>
/// Passkeys: signing in with a fingerprint, face or PIN. They are an extra; every account keeps its password.
/// The options and answers are the browser's own WebAuthn JSON.
/// </summary>
public interface IPasskeyService
{
    Task<string> GetCreationOptionsAsync(Guid userId);
    Task<ServiceResult> AddAsync(Guid userId, string credentialJson, string name);
    Task<ServiceResult> RemoveAsync(Guid userId, string passkeyId);
    Task<IReadOnlyList<PasskeyInfo>> ListAsync(Guid userId);
    Task<string> GetSignInOptionsAsync();
    Task<ServiceResult> SignInAsync(string credentialJson);
}
