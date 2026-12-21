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
    [Required(ErrorMessage = "form_error_required")]
    [RegularExpression(AccountRules.UserNamePattern, ErrorMessage = "account_error_username_shape")]
    public string UserName { get; set; } = "";

    [Display(Name = "account_password_label")]
    [Required(ErrorMessage = "form_error_required")]
    [StringLength(AccountRules.PasswordMax, MinimumLength = AccountRules.PasswordMin, ErrorMessage = "form_error_length_between")]
    [DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [Display(Name = "account_password_again_label")]
    [Required(ErrorMessage = "form_error_required")]
    [Compare(nameof(Password), ErrorMessage = "form_error_compare")]
    [DataType(DataType.Password)]
    public string PasswordAgain { get; set; } = "";
}

public class LoginForm
{
    [Display(Name = "account_username_label")]
    [Required(ErrorMessage = "form_error_required")]
    [StringLength(24, ErrorMessage = "form_error_length_max")]
    public string UserName { get; set; } = "";

    [Display(Name = "account_password_label")]
    [Required(ErrorMessage = "form_error_required")]
    [StringLength(AccountRules.PasswordMax, ErrorMessage = "form_error_length_max")]
    [DataType(DataType.Password)]
    public string Password { get; set; } = "";

    [Display(Name = "account_remember_label")]
    public bool RememberMe { get; set; } = true;
}

/// <summary>Getting back in: a recovery code and the new password in one step, so a code is never spent for nothing.</summary>
public class RecoverForm
{
    [Display(Name = "settings_recovery_label")]
    [Required(ErrorMessage = "form_error_required")]
    [StringLength(40, ErrorMessage = "form_error_length_max")]
    public string Code { get; set; } = "";

    [Display(Name = "account_password_new_label")]
    [Required(ErrorMessage = "form_error_required")]
    [StringLength(AccountRules.PasswordMax, MinimumLength = AccountRules.PasswordMin, ErrorMessage = "form_error_length_between")]
    [DataType(DataType.Password)]
    public string NewPassword { get; set; } = "";

    [Display(Name = "account_password_again_label")]
    [Required(ErrorMessage = "form_error_required")]
    [Compare(nameof(NewPassword), ErrorMessage = "form_error_compare")]
    [DataType(DataType.Password)]
    public string NewPasswordAgain { get; set; } = "";
}

public class ChangePasswordForm
{
    [Display(Name = "account_password_current_label")]
    [Required(ErrorMessage = "form_error_required")]
    [StringLength(AccountRules.PasswordMax, ErrorMessage = "form_error_length_max")]
    [DataType(DataType.Password)]
    public string CurrentPassword { get; set; } = "";

    [Display(Name = "account_password_new_label")]
    [Required(ErrorMessage = "form_error_required")]
    [StringLength(AccountRules.PasswordMax, MinimumLength = AccountRules.PasswordMin, ErrorMessage = "form_error_length_between")]
    [DataType(DataType.Password)]
    public string NewPassword { get; set; } = "";

    [Display(Name = "account_password_again_label")]
    [Required(ErrorMessage = "form_error_required")]
    [Compare(nameof(NewPassword), ErrorMessage = "form_error_compare")]
    [DataType(DataType.Password)]
    public string NewPasswordAgain { get; set; } = "";
}

/// <summary>Asks for the password again before new recovery codes or deleting the account.</summary>
public class ConfirmPasswordForm
{
    [Display(Name = "account_password_label")]
    [Required(ErrorMessage = "form_error_required")]
    [StringLength(AccountRules.PasswordMax, ErrorMessage = "form_error_length_max")]
    [DataType(DataType.Password)]
    public string Password { get; set; } = "";
}
