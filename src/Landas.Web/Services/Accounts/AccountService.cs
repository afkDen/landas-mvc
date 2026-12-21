using Landas.Web.Data;
using Landas.Web.Models.Entities;
using Landas.Web.Services.Activity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Landas.Web.Services.Accounts;

public class AccountService(
    ApplicationDbContext db,
    UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signIn,
    IRecoveryCodeService recoveryCodes,
    IPasskeyService passkeys,
    IActivityLog activity,
    TimeProvider time) : IAccountService
{
    public async Task<ServiceResult<IReadOnlyList<string>>> RegisterAsync(
        string userName, string password, string language, CancellationToken cancellationToken = default)
    {
        userName = userName.Trim().ToLowerInvariant();
        var user = new ApplicationUser
        {
            UserName = userName,
            DisplayName = userName,
            Language = language == "fil" ? "fil" : "en",
            CreatedAt = time.GetUtcNow()
        };

        // An account without recovery codes could never be recovered, so both are saved or neither is.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var created = await users.CreateAsync(user, password);
            if (!created.Succeeded)
            {
                return ToFailure(created);
            }
        }
        catch (DbUpdateException)
        {
            // Two people asked for the same name at the same moment.
            return ServiceResult<IReadOnlyList<string>>.Invalid("UserName", "account_error_username_taken");
        }

        var codes = await recoveryCodes.ReplaceAsync(user.Id, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        await signIn.SignInAsync(user, isPersistent: true);
        return ServiceResult<IReadOnlyList<string>>.Ok(codes);
    }

    public async Task<ServiceResult> SignInAsync(string userName, string password, bool rememberMe)
    {
        var result = await signIn.PasswordSignInAsync(userName.Trim(), password, rememberMe, lockoutOnFailure: true);
        return ToServiceResult(result, "account_error_signin");
    }

    public Task SignOutAsync() => signIn.SignOutAsync();

    public async Task<ServiceResult<string>> RecoverAsync(
        string code, string newPassword, CancellationToken cancellationToken = default)
    {
        var userId = await recoveryCodes.FindOwnerAsync(code, cancellationToken);
        var user = userId is null ? null : await users.FindByIdAsync(userId.Value.ToString());
        if (user is null)
        {
            return ServiceResult<string>.Invalid("Code", "settings_recovery_error_wrong");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var token = await users.GeneratePasswordResetTokenAsync(user);
        var reset = await users.ResetPasswordAsync(user, token, newPassword);
        if (!reset.Succeeded)
        {
            return ServiceResult<string>.Invalid("NewPassword", "account_error_password_weak");
        }

        if (!await recoveryCodes.UseAsync(code, cancellationToken))
        {
            // Another request used the same code first. Leaving without a commit also undoes the new password.
            return ServiceResult<string>.Invalid("Code", "settings_recovery_error_wrong");
        }

        await users.SetLockoutEndDateAsync(user, null);
        await users.ResetAccessFailedCountAsync(user);
        activity.Add(null, null, "account.recover");
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        await signIn.SignInAsync(user, isPersistent: true);
        return ServiceResult<string>.Ok(user.UserName!);
    }

    public async Task<ServiceResult> ChangePasswordAsync(Guid userId, string currentPassword, string newPassword)
    {
        var check = await CheckPasswordAsync(userId, currentPassword);
        if (!check.Succeeded)
        {
            return ServiceResult.Invalid("CurrentPassword", check.MessageKey!);
        }

        var user = await users.FindByIdAsync(userId.ToString());
        var changed = await users.ChangePasswordAsync(user!, currentPassword, newPassword);
        if (!changed.Succeeded)
        {
            return ServiceResult.Invalid("NewPassword", "account_error_password_weak");
        }

        // The new password makes every old cookie invalid; this gives the current device a new one.
        await signIn.RefreshSignInAsync(user!);
        return ServiceResult.Ok("account_password_changed");
    }

    public async Task<ServiceResult> CheckPasswordAsync(Guid userId, string password)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return ServiceResult.Fail(ServiceError.NotFound, "app_error_not_found_api");
        }

        var result = await signIn.CheckPasswordSignInAsync(user, password, lockoutOnFailure: true);
        var checkedPassword = ToServiceResult(result, "account_error_password_wrong");
        return checkedPassword.Succeeded ? checkedPassword : ServiceResult.Invalid("Password", checkedPassword.MessageKey!);
    }

    public async Task<AccountOverview?> GetOverviewAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
        {
            return null;
        }

        return new AccountOverview(
            user.UserName!,
            user.CreatedAt,
            await recoveryCodes.CountLeftAsync(userId, cancellationToken),
            await passkeys.ListAsync(userId));
    }

    private static ServiceResult ToServiceResult(SignInResult result, string wrongKey) => result switch
    {
        { Succeeded: true } => ServiceResult.Ok(),
        { IsLockedOut: true } => ServiceResult.Fail(ServiceError.Forbidden, "account_error_locked"),
        _ => ServiceResult.Fail(ServiceError.Invalid, wrongKey)
    };

    private static ServiceResult<IReadOnlyList<string>> ToFailure(IdentityResult result)
    {
        var codes = result.Errors.Select(e => e.Code).ToHashSet();
        if (codes.Contains(nameof(IdentityErrorDescriber.DuplicateUserName)))
        {
            return ServiceResult<IReadOnlyList<string>>.Invalid("UserName", "account_error_username_taken");
        }

        return codes.Contains(nameof(IdentityErrorDescriber.InvalidUserName))
            ? ServiceResult<IReadOnlyList<string>>.Invalid("UserName", "account_error_username_shape")
            : ServiceResult<IReadOnlyList<string>>.Invalid("Password", "account_error_password_weak");
    }
}
