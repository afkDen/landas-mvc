namespace Landas.Web.Models.Entities;

/// <summary>The staff roles. Use <c>nameof(StaffRole.Officer)</c> in <c>[Authorize(Roles = ...)]</c>.</summary>
public enum StaffRole
{
    Moderator,
    VenueManager,
    Officer,
    Organizer,
    Admin
}
