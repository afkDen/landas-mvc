using System.Text;
using Landas.Tests.Support;
using Landas.Web.Models.Entities;
using Landas.Web.Services;
using Landas.Web.Services.Mapathons;

namespace Landas.Tests.Mapathons;

public class MapathonResultsTests : MapathonTest
{
    private IMapathonResultsService Results => Get<IMapathonResultsService>();

    private async Task<(ApplicationUser Organizer, Guid Id)> MapathonWithAnswersAsync()
    {
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);
        var id = await AddMapathonAsync(organizer, streets: 3);
        var done = await TaskIdAsync(id, 0);
        await CheckAsync(await AddUserAsync(), done, Answers(("lighting", "lit"), ("curbs", "unsure")));
        await CheckAsync(await AddUserAsync(), done, Answers(("lighting", "lit"), ("curbs", "high")));
        await CheckAsync(await AddUserAsync(), await TaskIdAsync(id, 1));
        return (organizer, id);
    }

    [Test]
    public async Task Only_a_finished_street_has_verified_answers_and_not_sure_is_left_out()
    {
        // Arrange
        var (organizer, id) = await MapathonWithAnswersAsync();

        // Act
        var page = await Results.GetAsync(organizer.Id, id, null, 1);

        // Assert
        Assert.That(page.Succeeded, Is.True, page.MessageKey);
        var streets = page.Value.Streets.Items;
        var finished = streets.Single(s => s.Status == StreetTaskStatus.Agreed);
        Assert.That(finished.Verified["lighting"], Is.EqualTo("lit"));
        Assert.That(finished.Verified, Does.Not.ContainKey("curbs"), "one person was not sure");
        Assert.That(streets.Where(s => s.Status != StreetTaskStatus.Agreed).Select(s => s.Verified.Count), Is.All.Zero);
        Assert.That(page.Value.Counts, Is.EqualTo(new MapathonCounts(3, 1, 1, 1, 0, 0)));
    }

    [Test]
    public async Task The_results_can_be_filtered_by_status()
    {
        // Arrange
        var (organizer, id) = await MapathonWithAnswersAsync();

        // Act
        var waiting = await Results.GetAsync(organizer.Id, id, StreetTaskStatus.One, 1);

        // Assert
        Assert.That(waiting.Value.Streets.Items, Has.Count.EqualTo(1));
        Assert.That(waiting.Value.Streets.Total, Is.EqualTo(1));
    }

    [Test]
    public async Task A_moderators_decision_is_part_of_the_results()
    {
        // Arrange
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);
        var moderator = await AddStaffAsync(StaffRole.Moderator, Malate);
        var id = await AddMapathonAsync(organizer, streets: 1);
        var task = await TaskIdAsync(id);
        await CheckAsync(await AddUserAsync(), task, Answers(("lighting", "lit")));
        await CheckAsync(await AddUserAsync(), task, Answers(("lighting", "dark")));
        await Checks.SettleAsync(moderator.Id, task, new Dictionary<string, string> { ["lighting"] = "dark" });

        // Act
        var page = await Results.GetAsync(organizer.Id, id, null, 1);

        // Assert
        Assert.That(page.Value.Streets.Items.Single().Verified["lighting"], Is.EqualTo("dark"));
    }

    [Test]
    public async Task Only_the_organizer_and_admins_may_read_the_results()
    {
        // Arrange
        var (organizer, id) = await MapathonWithAnswersAsync();
        var neighbour = await AddStaffAsync(StaffRole.Organizer, Malate);
        var moderator = await AddStaffAsync(StaffRole.Moderator, Malate);
        var walker = await AddUserAsync();
        var admin = await AddStaffAsync(StaffRole.Admin, null);

        // Act
        foreach (var other in new[] { neighbour, moderator, walker })
        {
            Assert.That((await Results.GetAsync(other.Id, id, null, 1)).Error, Is.EqualTo(ServiceError.Forbidden));
            Assert.That((await Results.ExportCsvAsync(other.Id, id)).Error, Is.EqualTo(ServiceError.Forbidden));
        }

        // Assert
        Assert.That((await Results.GetAsync(admin.Id, id, null, 1)).Succeeded, Is.True);
        Assert.That((await Results.GetAsync(organizer.Id, Guid.NewGuid(), null, 1)).Error, Is.EqualTo(ServiceError.NotFound));
    }

    [Test]
    public async Task The_csv_has_a_header_one_row_per_street_and_only_verified_answers()
    {
        // Arrange
        var (organizer, id) = await MapathonWithAnswersAsync();

        // Act
        var csv = await Results.ExportCsvAsync(organizer.Id, id);

        // Assert
        Assert.That(csv.Succeeded, Is.True);
        var text = Encoding.UTF8.GetString(csv.Value.Content).TrimStart('\uFEFF');
        var lines = text.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.That(lines[0], Is.EqualTo("street_key,street_name,status,sidewalk,surface,curbs,ramps,crossings,lighting,obstacles"));
        Assert.That(lines, Has.Length.EqualTo(4));
        Assert.That(lines.Single(l => l.Contains(",agreed,")), Does.Contain(",lit,"));
        Assert.That(text, Does.Not.Contain("unsure"));
        Assert.That(csv.Value.FileName, Is.EqualTo("malate-walk-streets.csv"));
    }

    [Test]
    public async Task A_street_name_that_looks_like_a_formula_cannot_run_in_a_spreadsheet()
    {
        // Arrange
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);
        var street = MalateStreets.All[0] with { Name = "=HYPERLINK(\"http://example.test\",\"x\")" };
        var created = await Mapathons.CreateAsync(organizer.Id, new NewMapathon(
            "Formula walk", null, PhilippineTime.Today(App.Clock).AddDays(3), MalatePlace(), MalateStreets.Json([street])));

        // Act
        var csv = await Results.ExportCsvAsync(organizer.Id, created.Value);

        // Assert
        Assert.That(Encoding.UTF8.GetString(csv.Value.Content), Does.Contain("\"'=HYPERLINK(\"\"http://example.test\"\",\"\"x\"\")\""));
    }
}
