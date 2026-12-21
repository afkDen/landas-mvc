namespace Landas.Web.Services.Accounts;

/// <summary>What the account page shows.</summary>
public sealed record AccountOverview(
    string UserName, DateTimeOffset CreatedAt, int RecoveryCodesLeft, IReadOnlyList<PasskeyInfo> Passkeys);

/// <summary>Making an account, signing in and out, and getting back in.</summary>
public interface IAccountService
{
    /// <summary>Makes the account, signs the person in and returns their recovery codes to show once.</summary>
    Task<ServiceResult<IReadOnlyList<string>>> RegisterAsync(
        string userName, string password, string language, CancellationToken cancellationToken = default);

    /// <summary>Signs in. After five wrong passwords for one name, the same address waits ten minutes.</summary>
    Task<ServiceResult> SignInAsync(string userName, string password, bool rememberMe);

    Task SignOutAsync();

    /// <summary>Uses up one recovery code, sets the new password and signs in. Returns the username, in case they forgot it.</summary>
    Task<ServiceResult<string>> RecoverAsync(string code, string newPassword, CancellationToken cancellationToken = default);

    /// <summary>Changes the password and signs out every other device.</summary>
    Task<ServiceResult> ChangePasswordAsync(Guid userId, string currentPassword, string newPassword);

    /// <summary>Checks the password of someone who is signed in already. Wrong tries never keep them from signing in.</summary>
    Task<ServiceResult> CheckPasswordAsync(Guid userId, string password);

    Task<AccountOverview?> GetOverviewAsync(Guid userId, CancellationToken cancellationToken = default);
}
