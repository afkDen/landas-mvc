using System.Net;
using System.Text.Json;
using Landas.Tests.Support;
using Landas.Web.Models.Entities;
using Landas.Web.Services;
using Landas.Web.Services.Mapathons;
using Microsoft.EntityFrameworkCore;

namespace Landas.Tests.Journeys;

/// <summary>A street check campaign from the organizer's first form to its deletion.</summary>
[TestFixture, Category("Journey")]
public class MapathonJourneyTests : MapathonTest
{
    private string LastDay => PhilippineTime.Today(App.Clock).AddDays(14).ToString("yyyy-MM-dd");

    private (string, string)[] AreaFields(string name, string area = Malate) =>
    [
        ("Name", name), ("Description", "Around Mabini."), ("LastDay", LastDay),
        ("AreaCode", area), ("West", "120.983"), ("South", "14.5695"), ("East", "120.987"), ("North", "14.573")
    ];

    /// <summary>Answers seven questions on the pages, reads the summary and sends.</summary>
    private static async Task<HttpResponseMessage> CheckStreetAsync(HttpClient browser, Guid taskId, IReadOnlyDictionary<string, string> answers)
    {
        for (var step = 1; step <= CheckQuestions.Ids.Count; step++)
        {
            using var answered = await browser.PostFormAsync($"/checks/{taskId}/{step}", $"/checks/{taskId}/{step}",
                ("Answer", answers[CheckQuestions.Ids[step - 1]]));
            Assert.That(answered.StatusCode, Is.EqualTo(HttpStatusCode.Redirect), $"question {step}");
        }

        Assert.That(await browser.GetStringAsync($"/checks/{taskId}/review"), Does.Contain("Check your answers"));
        return await browser.PostFormAsync($"/checks/{taskId}/review", $"/checks/{taskId}/send");
    }

    private static async Task<string[]> StatusesAsync(HttpClient browser, Guid mapathonId)
    {
        var json = JsonDocument.Parse(await browser.GetStringAsync($"/api/mapathons/{mapathonId}"));
        return [.. json.RootElement.GetProperty("tasks").EnumerateArray().Select(t => t.GetProperty("status").GetString()!)];
    }

    [Test]
    public async Task A_mapathon_is_made_checked_by_two_people_settled_by_a_moderator_and_deleted()
    {
        // Arrange
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);
        var otherOrganizer = await AddStaffAsync(StaffRole.Organizer, Malate);
        var moderator = await AddStaffAsync(StaffRole.Moderator, Malate);
        var cebuModerator = await AddStaffAsync(StaffRole.Moderator, Cebu);
        var (helperOne, helperTwo, walker) = (await AddUserAsync(), await AddUserAsync(), await AddUserAsync());
        using var owner = await App.CreateBrowserForAsync(organizer);
        using var stranger = await App.CreateBrowserForAsync(otherOrganizer);
        using var settler = await App.CreateBrowserForAsync(moderator);
        using var faraway = await App.CreateBrowserForAsync(cebuModerator);
        using var one = await App.CreateBrowserForAsync(helperOne);
        using var two = await App.CreateBrowserForAsync(helperTwo);
        using var plain = await App.CreateBrowserForAsync(walker);
        var about = new[] { ("Name", "Journey walk"), ("Description", "Around Mabini."), ("LastDay", LastDay) };

        // Act: a walker cannot start one, and wrong forms come back with a message.
        using var notAllowed = await plain.PostFormAsync("/account/manage", "/mapathons/create/streets",
            [.. AreaFields("Not allowed"), ("StreetsJson", MalateStreets.Json(2))]);
        using var shortName = await owner.PostFormAsync("/mapathons/create", "/mapathons/create", ("Name", "a"), ("LastDay", LastDay));
        using var pastDay = await owner.PostFormAsync("/mapathons/create", "/mapathons/create/streets",
            [.. AreaFields("Late walk").Select(f => f.Item1 == "LastDay" ? ("LastDay", "2020-01-01") : f), ("StreetsJson", MalateStreets.Json(2))]);
        using var wrongPlace = await owner.PostFormAsync("/mapathons/create", "/mapathons/create/area", AreaFields("Cebu walk", Cebu));
        using var noStreets = await owner.PostFormAsync("/mapathons/create", "/mapathons/create/streets",
            [.. AreaFields("No streets walk"), ("StreetsJson", "[]")]);

        // Assert
        Assert.That(notAllowed.StatusCode, Is.AnyOf(HttpStatusCode.Redirect, HttpStatusCode.Forbidden));
        Assert.That(new[] { shortName, wrongPlace, noStreets }.Select(r => r.StatusCode), Has.All.EqualTo(HttpStatusCode.OK));
        Assert.That(pastDay.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await Db.Mapathons.AnyAsync(m => m.Name == "Not allowed" || m.Name == "Cebu walk" || m.Name == "No streets walk" || m.Name == "Late walk"), Is.False);

        // Act: the organizer goes through the three steps.
        using var step1 = await owner.PostFormAsync("/mapathons/create", "/mapathons/create", about);
        using var step2 = await owner.PostFormAsync("/mapathons/create", "/mapathons/create/area", AreaFields("Journey walk"));
        using var step3 = await owner.PostFormAsync("/mapathons/create", "/mapathons/create/streets",
            [.. AreaFields("Journey walk"), ("StreetsJson", MalateStreets.Json(3))]);
        var mapathon = await Db.Mapathons.SingleAsync(m => m.Name == "Journey walk");
        var page = $"/mapathons/{mapathon.Id}";

        // Assert
        Assert.That(step3.Headers.Location!.ToString(), Is.EqualTo(page));
        Assert.That(await Db.StreetTasks.CountAsync(t => t.MapathonId == mapathon.Id), Is.EqualTo(3));
        Assert.That(mapathon.OrganizerId, Is.EqualTo(organizer.Id));
        Assert.That(await plain.GetStringAsync(page), Does.Contain("0 of 3 streets checked"));
        Assert.That(await plain.GetStringAsync("/mapathons"), Does.Contain("Journey walk"));
        Assert.That(await StatusesAsync(plain, mapathon.Id), Is.EqualTo(new[] { "open", "open", "open" }));

        // Act: two helpers walk the first street and agree, then the second and disagree about the sidewalk.
        var streetA = await TaskIdAsync(mapathon.Id, 0);
        var streetB = await TaskIdAsync(mapathon.Id, 1);
        using var sentOne = await CheckStreetAsync(one, streetA, Answers());
        using var again = await one.GetAsync($"/checks/{streetA}/1");
        using var sentTwo = await CheckStreetAsync(two, streetA, Answers());
        using var disputeOne = await CheckStreetAsync(one, streetB, Answers(("sidewalk", "none")));
        var halfWay = await StatusesAsync(plain, mapathon.Id);
        using var disputeTwo = await CheckStreetAsync(two, streetB, Answers(("sidewalk", "both")));

        // Assert
        Assert.That(sentOne.Headers.Location!.ToString(), Is.EqualTo($"/checks/{streetA}/done"));
        Assert.That(again.Headers.Location!.ToString(), Is.EqualTo($"/checks/{streetA}"), "a street cannot be checked twice by one person");
        Assert.That(await Db.StreetChecks.CountAsync(c => c.StreetTaskId == streetA), Is.EqualTo(2));
        Assert.That(halfWay.Count(s => s == "one"), Is.EqualTo(1));
        Assert.That((await Db.StreetTasks.FindAsync(streetA))!.Status, Is.EqualTo(StreetTaskStatus.Agreed));
        Assert.That((await Reload().StreetTasks.FindAsync(streetB))!.Status, Is.EqualTo(StreetTaskStatus.Disputed));
        Assert.That(await plain.GetStringAsync(page), Does.Contain("1 of 3 streets checked"));

        // Act: only the moderator of this place can settle it.
        using var farList = await faraway.GetAsync($"/mapathons/settle/{streetB}");
        using var plainList = await plain.GetAsync("/mapathons/settle");
        var list = await settler.GetStringAsync("/mapathons/settle");
        using var farDecision = await faraway.PostFormAsync("/account/manage", $"/mapathons/settle/{streetB}", ("Picks[sidewalk]", "both"));
        var stillDisputed = (await Reload().StreetTasks.FindAsync(streetB))!.Status;
        using var decided = await settler.PostFormAsync($"/mapathons/settle/{streetB}", $"/mapathons/settle/{streetB}", ("Picks[sidewalk]", "both"));

        // Assert
        Assert.That(farList.StatusCode, Is.Not.EqualTo(HttpStatusCode.OK));
        Assert.That(plainList.StatusCode, Is.AnyOf(HttpStatusCode.Redirect, HttpStatusCode.Forbidden));
        Assert.That(list, Does.Contain("Journey walk"));
        Assert.That(farDecision.StatusCode, Is.Not.EqualTo(HttpStatusCode.Redirect));
        Assert.That(stillDisputed, Is.EqualTo(StreetTaskStatus.Disputed));
        Assert.That(decided.Headers.Location!.ToString(), Is.EqualTo("/mapathons/settle"));
        Assert.That((await Reload().StreetTasks.FindAsync(streetB))!.Status, Is.EqualTo(StreetTaskStatus.Resolved));
        Assert.That(await plain.GetStringAsync(page), Does.Contain("2 of 3 streets checked"));
        Assert.That((await StatusesAsync(plain, mapathon.Id)).Order(), Is.EqualTo(new[] { "agreed", "open", "resolved" }));

        // Act: the organizer reads the results; another organizer cannot.
        using var csv = await owner.GetAsync($"{page}/results.csv");
        using var theirCsv = await stranger.GetAsync($"{page}/results.csv");
        using var theirEdit = await stranger.GetAsync($"{page}/edit");

        // Assert
        var lines = (await csv.Content.ReadAsStringAsync()).TrimStart('\uFEFF').Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.That(lines, Has.Length.EqualTo(4), "a header and one line per street");
        Assert.That(lines.Skip(1).Count(l => l.Contains(",resolved,")), Is.EqualTo(1));
        Assert.That(theirCsv.StatusCode, Is.Not.EqualTo(HttpStatusCode.OK));
        Assert.That(theirEdit.StatusCode, Is.Not.EqualTo(HttpStatusCode.OK));

        // Act: the organizer deletes it; a wrong version is refused first.
        var version = (await Reload().Mapathons.SingleAsync(m => m.Id == mapathon.Id)).RowVersion;
        using var wrongVersion = await owner.PostFormAsync($"{page}/delete", $"{page}/delete", ("RowVersion", Convert.ToBase64String(new byte[8])));
        var stillThere = await Db.Mapathons.AnyAsync(m => m.Id == mapathon.Id);
        using var deleted = await owner.PostFormAsync($"{page}/delete", $"{page}/delete", ("RowVersion", Convert.ToBase64String(version)));

        // Assert
        Assert.That(stillThere, Is.True, "the old version deleted nothing");
        Assert.That(deleted.Headers.Location!.ToString(), Is.EqualTo("/mapathons"));
        Assert.That(await Reload().Mapathons.AnyAsync(m => m.Id == mapathon.Id), Is.False);
        Assert.That(await Db.StreetTasks.AnyAsync(t => t.MapathonId == mapathon.Id), Is.False);
        Assert.That(await Db.StreetChecks.AnyAsync(c => c.StreetTaskId == streetA || c.StreetTaskId == streetB), Is.False);
        Assert.That((await plain.GetAsync(page)).StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
    }
}
