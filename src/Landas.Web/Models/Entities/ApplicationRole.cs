using Microsoft.AspNetCore.Identity;

namespace Landas.Web.Models.Entities;

/// <summary>A staff role. The names match <see cref="StaffRole"/>.</summary>
public class ApplicationRole : IdentityRole<Guid>
{
}
