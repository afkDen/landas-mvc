using System.ComponentModel.DataAnnotations;

namespace Landas.Web.Models.ViewModels;

/// <summary>What the username and password fields accept. The labels and messages are text keys.</summary>
public static class AccountRules
{
    public const string UserNamePattern = "^[A-Za-z0-9_]{3,24}$";
    public const int PasswordMin = 10;
    public const int PasswordMax = 128;
}

public class RegisterForm
{
    [Display(Name = "account_username_label")]
    [Required]
    [RegularExpression(AccountRules.UserNamePattern, ErrorMessage = "account_error_username_shape")]
    public string UserName { get; set; } = "";

    [Display(Name = "account_password_label")]
    [Required]
    [StringLength(AccountRules.PasswordMax, MinimumLength = AccountRules.PasswordMin)]
    [DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [Display(Name = "account_password_again_label")]
    [Required]
    [Compare(nameof(Password))]
    [DataType(DataType.Password)]
    public string PasswordAgain { get; set; } = "";
}

public class LoginForm
{
    [Display(Name = "account_username_label")]
    [Required]
    [StringLength(24)]
    public string UserName { get; set; } = "";

    [Display(Name = "account_password_label")]
    [Required]
    [StringLength(AccountRules.PasswordMax)]
    [DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [Display(Name = "account_remember_label")]
    public bool RememberMe { get; set; } = true;
}

/// <summary>Getting back in: a recovery code and the new password in one step, so a code is never spent for nothing.</summary>
public class RecoverForm
{
    [Display(Name = "settings_recovery_label")]
    [Required]
    [StringLength(40)]
    public string Code { get; set; } = "";

    [Display(Name = "account_password_new_label")]
    [Required]
    [StringLength(AccountRules.PasswordMax, MinimumLength = AccountRules.PasswordMin)]
    [DataType(DataType.Password)]
    public string NewPassword { get; set; } = "";

    [Display(Name = "account_password_again_label")]
    [Required]
    [Compare(nameof(NewPassword))]
    [DataType(DataType.Password)]
    public string NewPasswordAgain { get; set; } = "";
}

public class ChangePasswordForm
{
    [Display(Name = "account_password_current_label")]
    [Required]
    [StringLength(AccountRules.PasswordMax)]
    [DataType(DataType.Password)]
    public string CurrentPassword { get; set; } = "";

    [Display(Name = "account_password_new_label")]
    [Required]
    [StringLength(AccountRules.PasswordMax, MinimumLength = AccountRules.PasswordMin)]
    [DataType(DataType.Password)]
    public string NewPassword { get; set; } = "";

    [Display(Name = "account_password_again_label")]
    [Required]
    [Compare(nameof(NewPassword))]
    [DataType(DataType.Password)]
    public string NewPasswordAgain { get; set; } = "";
}

/// <summary>Asks for the password again before new recovery codes or deleting the account.</summary>
public class ConfirmPasswordForm
{
    [Display(Name = "account_password_label")]
    [Required]
    [StringLength(AccountRules.PasswordMax)]
    [DataType(DataType.Password)]
    public string Password { get; set; } = "";
}
