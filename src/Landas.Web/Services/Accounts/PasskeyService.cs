using System.Buffers.Text;
using Landas.Web.Models.Entities;
using Microsoft.AspNetCore.Identity;

namespace Landas.Web.Services.Accounts;

public class PasskeyService(UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn) : IPasskeyService
{
    private const int MaxPasskeys = 10;
    private const int MaxNameLength = 40;

    public async Task<string> GetCreationOptionsAsync(Guid userId)
    {
        var user = await FindAsync(userId);
        return await signIn.MakePasskeyCreationOptionsAsync(new PasskeyUserEntity
        {
            Id = user.Id.ToString(),
            Name = user.UserName!,
            DisplayName = user.DisplayName
        });
    }

    public async Task<ServiceResult> AddAsync(Guid userId, string credentialJson, string name)
    {
        var user = await FindAsync(userId);
        if ((await users.GetPasskeysAsync(user)).Count >= MaxPasskeys)
        {
            return ServiceResult.Fail(ServiceError.Conflict, "account_error_passkey_many");
        }

        var attestation = await signIn.PerformPasskeyAttestationAsync(credentialJson);
        if (!attestation.Succeeded)
        {
            return ServiceResult.Fail(ServiceError.Invalid, "account_error_passkey_add");
        }

        name = name.Trim();
        attestation.Passkey.Name = name.Length > MaxNameLength ? name[..MaxNameLength] : name;
        var added = await users.AddOrUpdatePasskeyAsync(user, attestation.Passkey);
        return added.Succeeded
            ? ServiceResult.Ok("account_passkey_added")
            : ServiceResult.Fail(ServiceError.Invalid, "account_error_passkey_add");
    }

    public async Task<ServiceResult> RemoveAsync(Guid userId, string passkeyId)
    {
        var user = await FindAsync(userId);
        var passkey = (await users.GetPasskeysAsync(user)).FirstOrDefault(p => ToText(p.CredentialId) == passkeyId);
        if (passkey is null)
        {
            return ServiceResult.Fail(ServiceError.NotFound, "app_error_not_found_api");
        }

        await users.RemovePasskeyAsync(user, passkey.CredentialId);
        return ServiceResult.Ok("account_passkey_removed");
    }

    public async Task<IReadOnlyList<PasskeyInfo>> ListAsync(Guid userId)
    {
        var passkeys = await users.GetPasskeysAsync(await FindAsync(userId));
        return [.. passkeys.OrderBy(p => p.CreatedAt).Select(p => new PasskeyInfo(ToText(p.CredentialId), p.Name ?? "", p.CreatedAt))];
    }

    public Task<string> GetSignInOptionsAsync() => signIn.MakePasskeyRequestOptionsAsync(user: null);

    public async Task<ServiceResult> SignInAsync(string credentialJson)
    {
        var result = await signIn.PasskeySignInAsync(credentialJson);
        return result switch
        {
            { Succeeded: true } => ServiceResult.Ok(),
            { IsLockedOut: true } => ServiceResult.Fail(ServiceError.Forbidden, "account_error_locked"),
            _ => ServiceResult.Fail(ServiceError.Invalid, "settings_signin_error_failed")
        };
    }

    private async Task<ApplicationUser> FindAsync(Guid userId) => await users.FindByIdAsync(userId.ToString())
        ?? throw new InvalidOperationException("The signed-in account no longer exists.");

    private static string ToText(byte[] credentialId) => Base64Url.EncodeToString(credentialId);
}
