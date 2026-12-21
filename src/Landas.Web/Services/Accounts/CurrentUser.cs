using System.Security.Claims;
using Landas.Web.Models.Entities;

namespace Landas.Web.Services.Accounts;

/// <summary>Reads the signed-in person from the request's cookie.</summary>
public class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal? Principal => accessor.HttpContext?.User;

    public Guid? Id => Guid.TryParse(Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    public string? UserName => Principal?.Identity?.Name;

    public bool IsSignedIn => Id is not null;

    public bool IsInRole(StaffRole role) => Principal?.IsInRole(role.ToString()) ?? false;

    public Guid RequireId() => Id ?? throw new InvalidOperationException("This action needs [Authorize].");
}
