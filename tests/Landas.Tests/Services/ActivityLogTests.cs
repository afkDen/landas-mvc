using Landas.Tests.Support;
using Landas.Web.Models.Entities;
using Landas.Web.Services.Activity;
using Microsoft.EntityFrameworkCore;

namespace Landas.Tests.Services;

public class ActivityLogTests : DatabaseTest
{
    [Test]
    public async Task A_row_is_saved_with_the_change_it_describes()
    {
        // Arrange
        var actor = Guid.NewGuid();

        // Act
        Get<IActivityLog>().Add(actor, StaffRole.Moderator, "report.reject", "report:1", new { reason = "spam" });
        var beforeSave = await Db.ActivityLogs.CountAsync(a => a.ActorId == actor);
        await Db.SaveChangesAsync();

        // Assert
        var row = await Reload().ActivityLogs.SingleAsync(a => a.ActorId == actor);
        Assert.That(beforeSave, Is.Zero);
        Assert.That(row.Details, Is.EqualTo("{\"reason\":\"spam\"}"));
        Assert.That(row.Role, Is.EqualTo(StaffRole.Moderator));
    }

    [Test]
    public async Task Rows_cannot_be_changed_or_removed()
    {
        // Arrange
        Get<IActivityLog>().Add(null, null, "test.keep");
        await Db.SaveChangesAsync();
        var row = await Db.ActivityLogs.FirstAsync(a => a.Action == "test.keep");

        // Act and assert
        row.Action = "test.changed";
        await Assert.ThrowsAsync<InvalidOperationException>(() => Db.SaveChangesAsync());
        Db.Entry(row).State = EntityState.Deleted;
        await Assert.ThrowsAsync<InvalidOperationException>(() => Db.SaveChangesAsync());
    }
}
