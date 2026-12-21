using Landas.Web.Models.Entities;
using Landas.Web.Services;
using Landas.Web.Services.Accounts;
using Landas.Web.Services.Geo;
using Landas.Web.Services.Mapathons;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Landas.Tests.Support;

/// <summary>
/// Base for mapathon tests: two small test places (the first holds the Malate streets, the second is far away) and
/// helpers for people with a role and for making a mapathon.
/// </summary>
public abstract class MapathonTest : DatabaseTest
{
    /// <summary>A barangay-sized place around the Malate streets, inside Manila.</summary>
    protected const string Malate = "9900000042";

    /// <summary>A place in Cebu, for the wrong-area tests.</summary>
    protected const string Cebu = "9900000043";

    protected const string Manila = "1380600000";

    [OneTimeSetUp]
    public async Task AddTestPlacesAsync()
    {
        await using var scope = App.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<Landas.Web.Data.ApplicationDbContext>();
        db.Areas.AddRange(
            new Area
            {
                Code = Malate, Name = "Test Malate", Level = AreaLevel.Barangay, ParentCode = Manila, IsDemo = true,
                Boundary = GeoShapes.MultiPolygon([[[[120.98, 14.568], [120.99, 14.568], [120.99, 14.575], [120.98, 14.575], [120.98, 14.568]]]])
            },
            new Area
            {
                Code = Cebu, Name = "Test Cebu", Level = AreaLevel.Barangay, IsDemo = true,
                Boundary = GeoShapes.MultiPolygon([[[[123.89, 10.29], [123.90, 10.29], [123.90, 10.30], [123.89, 10.30], [123.89, 10.29]]]])
            });
        await db.SaveChangesAsync();
    }

    protected IMapathonService Mapathons => Get<IMapathonService>();

    protected IStreetCheckService Checks => Get<IStreetCheckService>();

    protected async Task<ApplicationUser> AddStaffAsync(StaffRole role, string? areaCode)
    {
        var user = await AddUserAsync();
        var result = await Get<IRoleGrantService>().GrantAsync(null, user.Id, role, areaCode);
        Assert.That(result.Succeeded, Is.True);
        return user;
    }

    protected static MapathonPlace MalatePlace(string areaCode = Malate) => new(
        areaCode, null, MalateStreets.West, MalateStreets.South, MalateStreets.East, MalateStreets.North);

    /// <summary>A mapathon of the first <paramref name="streets"/> Malate streets, made by <paramref name="organizer"/>.</summary>
    protected async Task<Guid> AddMapathonAsync(ApplicationUser organizer, int streets = 3, string name = "Malate walk")
    {
        var result = await Mapathons.CreateAsync(organizer.Id, new NewMapathon(
            name, "Streets around Mabini.", DateOnly.FromDateTime(App.Clock.GetUtcNow().AddHours(8).DateTime).AddDays(14),
            MalatePlace(), MalateStreets.Json(streets)));
        Assert.That(result.Succeeded, Is.True, result.MessageKey);
        return result.Value;
    }

    protected async Task<Guid> TaskIdAsync(Guid mapathonId, int index = 0) =>
        (await Db.StreetTasks.AsNoTracking().Where(t => t.MapathonId == mapathonId).OrderBy(t => t.StreetKey).Select(t => t.Id).ToListAsync())[index];

    /// <summary>Everything answered the same way, apart from the questions in <paramref name="different"/>.</summary>
    protected static Dictionary<string, string> Answers(params (string Question, string Answer)[] different)
    {
        var all = CheckQuestions.Ids.ToDictionary(question => question, question => CheckQuestions.AnswersFor(question)[0]);
        foreach (var (question, answer) in different)
        {
            all[question] = answer;
        }

        return all;
    }

    protected async Task<ServiceResult> CheckAsync(ApplicationUser walker, Guid taskId, Dictionary<string, string>? answers = null) =>
        await Checks.SubmitAsync(walker.Id, taskId, Guid.NewGuid(), answers ?? Answers());
}
