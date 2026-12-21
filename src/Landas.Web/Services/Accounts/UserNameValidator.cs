using System.Text.RegularExpressions;
using Landas.Web.Models.Entities;
using Landas.Web.Models.ViewModels;
using Microsoft.AspNetCore.Identity;

namespace Landas.Web.Services.Accounts;

/// <summary>Usernames have 3 to 24 letters, numbers or underscores. Identity itself checks only the letters used.</summary>
public class UserNameValidator : IUserValidator<ApplicationUser>
{
    public Task<IdentityResult> ValidateAsync(UserManager<ApplicationUser> manager, ApplicationUser user) =>
        Task.FromResult(Regex.IsMatch(user.UserName ?? "", AccountRules.UserNamePattern)
            ? IdentityResult.Success
            : IdentityResult.Failed(new IdentityErrorDescriber().InvalidUserName(user.UserName)));
}
