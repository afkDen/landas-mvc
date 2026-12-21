using Microsoft.AspNetCore.Identity;

namespace Landas.Web.Models.Entities;

/// <summary>A person with an account. No email, phone or real name is collected.</summary>
public class ApplicationUser : IdentityUser<Guid>
{
    /// <summary>The name shown to staff. It starts as the username.</summary>
    public string DisplayName { get; set; } = "";

    /// <summary>"en" or "fil".</summary>
    public string Language { get; set; } = "en";

    /// <summary>Grows when other people confirm this person's reports.</summary>
    public int Trust { get; set; }

    /// <summary>True for accounts made by the demo seed.</summary>
    public bool IsDemo { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
