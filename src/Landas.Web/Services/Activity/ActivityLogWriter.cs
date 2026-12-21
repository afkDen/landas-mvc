using System.Text.Json;
using Landas.Web.Data;
using Landas.Web.Models.Entities;

namespace Landas.Web.Services.Activity;

public class ActivityLogWriter(ApplicationDbContext db, TimeProvider time) : IActivityLog
{
    public void Add(Guid? actorId, StaffRole? role, string action, string? target = null, object? details = null)
    {
        db.ActivityLogs.Add(new ActivityLog
        {
            ActorId = actorId,
            Role = role,
            Action = action,
            Target = target,
            Details = details is null ? null : JsonSerializer.Serialize(details, JsonSerializerOptions.Web),
            At = time.GetUtcNow()
        });
    }
}
