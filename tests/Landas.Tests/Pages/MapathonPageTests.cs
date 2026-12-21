using System.Net;
using Landas.Tests.Support;
using Landas.Web.Services;
using Landas.Web.Models.Entities;
using Landas.Web.Services.Mapathons;
using Microsoft.EntityFrameworkCore;

namespace Landas.Tests.Pages;

public class MapathonPageTests : MapathonTest
{
    private string LastDay => PhilippineTime.Today(App.Clock).AddDays(14).ToString("yyyy-MM-dd");

    private async Task<HttpClient> SignedInAsync(ApplicationUser user)
    {
        var browser = App.CreateBrowser();
        using var response = await browser.PostFormAsync("/account/login", "/account/login",
            ("UserName", user.UserName!), ("Password", Password), ("RememberMe", "false"));
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect), "signing in");
        return browser;
    }

    private (string, string)[] AboutFields(string name) => [("Name", name), ("Description", "Around Mabini."), ("LastDay", LastDay)];

    private (string, string)[] AreaFields(string name) =>
    [
        .. AboutFields(name),
        ("AreaCode", Malate), ("West", "120.983"), ("South", "14.5695"), ("East", "120.987"), ("North", "14.573")
    ];

    [Test]
    public async Task An_organizer_makes_a_mapathon_in_three_steps_and_lands_on_its_page()
    {
        // Arrange
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);
        using var browser = await SignedInAsync(organizer);

        // Act
        using var first = await browser.PostFormAsync("/mapathons/create", "/mapathons/create", AboutFields("Three step walk"));
        using var second = await browser.PostFormAsync("/mapathons/create", "/mapathons/create/area", AreaFields("Three step walk"));
        using var third = await browser.PostFormAsync("/mapathons/create", "/mapathons/create/streets",
            [.. AreaFields("Three step walk"), ("StreetsJson", MalateStreets.Json(3))]);

        // Assert
        var areaStep = await first.Content.ReadAsStringAsync();
        var streetsStep = await second.Content.ReadAsStringAsync();
        var made = await Db.Mapathons.AsNoTracking().SingleAsync(m => m.Name == "Three step walk");
        Assert.That(areaStep, Does.Contain("name=\"AreaCode\"").And.Contain("data-landas-screen=\"area\""));
        Assert.That(streetsStep, Does.Contain("name=\"StreetsJson\""));
        Assert.That(third.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(third.Headers.Location!.ToString(), Is.EqualTo($"/mapathons/{made.Id}"));
        Assert.That(await Db.StreetTasks.CountAsync(t => t.MapathonId == made.Id), Is.EqualTo(3));
        Assert.That(await browser.GetStringAsync($"/mapathons/{made.Id}"), Does.Contain("Three step walk").And.Contain("data-landas-screen=\"view\"").And.Contain("LineString"));
    }

    [Test]
    public async Task A_step_with_a_mistake_comes_back_in_plain_words_and_nothing_is_saved()
    {
        // Arrange
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);
        using var browser = await SignedInAsync(organizer);

        // Act
        using var response = await browser.PostFormAsync("/mapathons/create", "/mapathons/create", ("Name", "a"), ("LastDay", LastDay));

        // Assert
        var html = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(html, Does.Contain("Step 1 of 3").And.Not.Contain("_error_").And.Not.Contain("console_mapathon"));
        Assert.That(await Db.Mapathons.AnyAsync(m => m.Name == "a"), Is.False);
    }

    [Test]
    public async Task The_last_step_checks_the_streets_again_even_when_the_earlier_steps_were_skipped()
    {
        // Arrange
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);
        using var browser = await SignedInAsync(organizer);

        // Act
        using var response = await browser.PostFormAsync("/mapathons/create", "/mapathons/create/streets",
            [.. AreaFields("Forged walk"), ("StreetsJson", """[{"key":"x","name":"No","line":[[1,1],[2,2]]}]""")]);

        // Assert
        var html = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(html, Does.Contain("One street in the list is not right"));
        Assert.That(await Db.Mapathons.AnyAsync(m => m.Name == "Forged walk"), Is.False);
    }

    [Test]
    public async Task Someone_without_the_role_cannot_start_one_and_a_form_without_a_token_is_refused()
    {
        // Arrange
        var walker = await AddUserAsync();
        using var browser = await SignedInAsync(walker);
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);
        using var organizerBrowser = await SignedInAsync(organizer);

        // Act
        using var refused = await browser.PostFormAsync("/account/manage", "/mapathons/create/streets",
            [.. AreaFields("Not allowed walk"), ("StreetsJson", MalateStreets.Json(2))]);
        using var noToken = await organizerBrowser.PostAsync("/mapathons/create", new FormUrlEncodedContent(
            new Dictionary<string, string> { ["Name"] = "No token walk", ["LastDay"] = LastDay }));

        // Assert
        Assert.That(refused.StatusCode, Is.AnyOf(HttpStatusCode.Redirect, HttpStatusCode.Forbidden));
        Assert.That(noToken.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await Db.Mapathons.AnyAsync(m => m.Name == "Not allowed walk"), Is.False);
    }

    [Test]
    public async Task A_signed_out_visitor_sees_the_list_but_is_sent_to_sign_in_to_start_or_check()
    {
        // Arrange
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);
        var id = await AddMapathonAsync(organizer, name: "Open to all walk");
        var taskId = await TaskIdAsync(id);
        using var browser = App.CreateBrowser();

        // Act
        var list = await browser.GetStringAsync("/mapathons");
        using var create = await browser.GetAsync("/mapathons/create");
        using var check = await browser.GetAsync($"/checks/{taskId}");

        // Assert
        Assert.That(list, Does.Contain("Open to all walk"));
        Assert.That(create.Headers.Location!.ToString(), Does.Contain("/account/login"));
        Assert.That(check.Headers.Location!.ToString(), Does.Contain("/account/login"));
    }

    [Test]
    public async Task The_list_can_be_searched_and_shows_a_next_step_when_nothing_matches()
    {
        // Arrange
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);
        await AddMapathonAsync(organizer, name: "Searchable walk");
        using var browser = await SignedInAsync(organizer);

        // Act
        var found = await browser.GetStringAsync("/mapathons?q=searchable");
        var none = await browser.GetStringAsync("/mapathons?q=zzzzzz");

        // Assert
        Assert.That(found, Does.Contain("Searchable walk"));
        Assert.That(none, Does.Not.Contain("Searchable walk").And.Contain("Start one"));
    }

    [Test]
    public async Task A_walker_answers_seven_questions_goes_back_without_losing_answers_and_sends_once()
    {
        // Arrange
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);
        var id = await AddMapathonAsync(organizer, name: "Check flow walk");
        var taskId = await TaskIdAsync(id);
        var walker = await AddUserAsync();
        using var browser = await SignedInAsync(walker);

        // Act
        var start = await browser.GetStringAsync($"/checks/{taskId}");
        for (var step = 1; step <= 7; step++)
        {
            var question = CheckQuestions.Ids[step - 1];
            using var answered = await browser.PostFormAsync($"/checks/{taskId}/{step}", $"/checks/{taskId}/{step}", ("Answer", CheckQuestions.AnswersFor(question)[0]));
            Assert.That(answered.Headers.Location!.ToString(), Is.EqualTo(step < 7 ? $"/checks/{taskId}/{step + 1}" : $"/checks/{taskId}/review"));
        }

        var backOnOne = await browser.GetStringAsync($"/checks/{taskId}/1");
        var review = await browser.GetStringAsync($"/checks/{taskId}/review");
        using var sent = await browser.PostFormAsync($"/checks/{taskId}/review", $"/checks/{taskId}/send");
        var done = await browser.GetStringAsync($"/checks/{taskId}/done");

        // Assert
        Assert.That(start, Does.Contain("Start the questions"));
        Assert.That(backOnOne, Does.Contain("value=\"both\" checked"));
        Assert.That(review, Does.Contain("Check your answers").And.Contain("Yes, on both sides"));
        Assert.That(sent.Headers.Location!.ToString(), Is.EqualTo($"/checks/{taskId}/done"));
        Assert.That(done, Does.Contain("Thank you"));
        Assert.That(await Db.StreetChecks.CountAsync(c => c.StreetTaskId == taskId && c.UserId == walker.Id), Is.EqualTo(1));
    }

    [Test]
    public async Task A_question_sent_without_an_answer_asks_again_in_plain_words()
    {
        // Arrange
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);
        var taskId = await TaskIdAsync(await AddMapathonAsync(organizer, name: "Blank answer walk"));
        using var browser = await SignedInAsync(await AddUserAsync());

        // Act
        using var response = await browser.PostFormAsync($"/checks/{taskId}/1", $"/checks/{taskId}/1", ("Answer", "made up"));

        // Assert
        var html = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(html, Does.Contain("Pick one answer to go on.").And.Not.Contain("community_audit"));
    }

    [Test]
    public async Task The_review_sends_a_person_back_to_the_first_question_they_skipped()
    {
        // Arrange
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);
        var taskId = await TaskIdAsync(await AddMapathonAsync(organizer, name: "Skipped walk"));
        using var browser = await SignedInAsync(await AddUserAsync());

        // Act
        using var response = await browser.GetAsync($"/checks/{taskId}/review");

        // Assert
        Assert.That(response.Headers.Location!.ToString(), Is.EqualTo($"/checks/{taskId}/1"));
    }

    [Test]
    public async Task Only_the_organizer_reads_the_results_and_the_csv_has_one_line_per_street()
    {
        // Arrange
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);
        var id = await AddMapathonAsync(organizer, streets: 2, name: "Results walk");
        var other = await AddStaffAsync(StaffRole.Organizer, Malate);
        using var owner = await SignedInAsync(organizer);
        using var stranger = await SignedInAsync(other);

        // Act
        using var csv = await owner.GetAsync($"/mapathons/{id}/results.csv");
        using var refused = await stranger.GetAsync($"/mapathons/{id}/results.csv");
        var page = await owner.GetStringAsync($"/mapathons/{id}/results");

        // Assert
        var lines = (await csv.Content.ReadAsStringAsync()).TrimStart('\uFEFF').Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.That(csv.Content.Headers.ContentType!.MediaType, Is.EqualTo("text/csv"));
        Assert.That(lines, Has.Length.EqualTo(3));
        Assert.That(lines[0], Does.StartWith("street_key,street_name,status"));
        Assert.That(refused.StatusCode, Is.AnyOf(HttpStatusCode.Redirect, HttpStatusCode.Forbidden));
        Assert.That(page, Does.Contain("Download CSV"));
    }

    [Test]
    public async Task The_organizer_changes_the_name_and_a_stale_form_is_told_so_plainly()
    {
        // Arrange
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);
        var id = await AddMapathonAsync(organizer, name: "Edit me walk");
        using var browser = await SignedInAsync(organizer);
        var form = await browser.GetStringAsync($"/mapathons/{id}/edit");
        var version = System.Text.RegularExpressions.Regex.Match(form, "name=\"RowVersion\" value=\"([^\"]+)\"").Groups[1].Value;

        // Act
        using var saved = await browser.PostFormAsync($"/mapathons/{id}/edit", $"/mapathons/{id}/edit",
            ("Id", id.ToString()), ("RowVersion", System.Net.WebUtility.HtmlDecode(version)), ("Name", "Edited walk"), ("LastDay", LastDay));
        var afterSave = await browser.GetStringAsync($"/mapathons/{id}");
        using var stale = await browser.PostFormAsync($"/mapathons/{id}/edit", $"/mapathons/{id}/edit",
            ("Id", id.ToString()), ("RowVersion", System.Net.WebUtility.HtmlDecode(version)), ("Name", "Edited again"), ("LastDay", LastDay));

        // Assert
        var html = await browser.GetStringAsync(stale.Headers.Location);
        Assert.That(saved.Headers.Location!.ToString(), Is.EqualTo($"/mapathons/{id}"));
        Assert.That(afterSave, Does.Contain("Changes saved."), "one message after the redirect");
        Assert.That(html, Does.Contain("Someone changed this a moment ago").And.Contain("value=\"Edited walk\""), "the form as it is now");
        Assert.That((await Db.Mapathons.AsNoTracking().SingleAsync(m => m.Id == id)).Name, Is.EqualTo("Edited walk"));
    }

    [Test]
    public async Task Closing_asks_first_and_the_closed_mapathon_leaves_the_open_list()
    {
        // Arrange
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);
        var id = await AddMapathonAsync(organizer, name: "Close me walk");
        using var browser = await SignedInAsync(organizer);
        var version = (await Db.Mapathons.AsNoTracking().SingleAsync(m => m.Id == id)).RowVersion;

        // Act
        var question = await browser.GetStringAsync($"/mapathons/{id}/close");
        using var closed = await browser.PostFormAsync($"/mapathons/{id}/close", $"/mapathons/{id}/close", ("RowVersion", Convert.ToBase64String(version)));

        // Assert
        Assert.That(question, Does.Contain("Close this mapathon?"));
        Assert.That(closed.Headers.Location!.ToString(), Is.EqualTo($"/mapathons/{id}"));
        Assert.That(await browser.GetStringAsync("/mapathons"), Does.Not.Contain("Close me walk"));
        Assert.That(await browser.GetStringAsync("/mapathons?show=ended"), Does.Contain("Close me walk"));
    }

    [Test]
    public async Task Deleting_asks_first_then_removes_the_mapathon_and_goes_to_the_list()
    {
        // Arrange
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);
        var id = await AddMapathonAsync(organizer, name: "Delete me walk");
        using var browser = await SignedInAsync(organizer);
        var version = (await Db.Mapathons.AsNoTracking().SingleAsync(m => m.Id == id)).RowVersion;

        // Act
        var question = await browser.GetStringAsync($"/mapathons/{id}/delete");
        using var deleted = await browser.PostFormAsync($"/mapathons/{id}/delete", $"/mapathons/{id}/delete", ("RowVersion", Convert.ToBase64String(version)));

        // Assert
        Assert.That(question, Does.Contain("Delete Delete me walk?"));
        Assert.That(deleted.Headers.Location!.ToString(), Is.EqualTo("/mapathons"));
        Assert.That(await Db.Mapathons.AnyAsync(m => m.Id == id), Is.False);
    }

    [Test]
    public async Task A_moderator_settles_the_answers_that_differ_and_a_plain_walker_cannot_see_the_page()
    {
        // Arrange
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);
        var id = await AddMapathonAsync(organizer, streets: 1, name: "Settle walk");
        var taskId = await TaskIdAsync(id);
        var first = await AddUserAsync();
        var second = await AddUserAsync();
        await CheckAsync(first, taskId, Answers(("sidewalk", "none")));
        await CheckAsync(second, taskId, Answers(("sidewalk", "both")));
        var moderator = await AddStaffAsync(StaffRole.Moderator, Malate);
        using var browser = await SignedInAsync(moderator);
        using var walker = await SignedInAsync(await AddUserAsync());

        // Act
        var list = await browser.GetStringAsync("/mapathons/settle");
        var street = await browser.GetStringAsync($"/mapathons/settle/{taskId}");
        using var decided = await browser.PostFormAsync($"/mapathons/settle/{taskId}", $"/mapathons/settle/{taskId}", ("Picks[sidewalk]", "both"));
        using var refused = await walker.GetAsync("/mapathons/settle");

        // Assert
        Assert.That(list, Does.Contain("Settle walk"));
        Assert.That(street, Does.Contain("First person").And.Contain("Second person"));
        Assert.That(decided.Headers.Location!.ToString(), Is.EqualTo("/mapathons/settle"));
        Assert.That((await Db.StreetTasks.AsNoTracking().SingleAsync(t => t.Id == taskId)).Status, Is.EqualTo(StreetTaskStatus.Resolved));
        Assert.That(refused.StatusCode, Is.AnyOf(HttpStatusCode.Redirect, HttpStatusCode.Forbidden));
    }

    [Test]
    public async Task The_help_page_lists_the_open_mapathons()
    {
        // Arrange
        var organizer = await AddStaffAsync(StaffRole.Organizer, Malate);
        await AddMapathonAsync(organizer, name: "Help page walk");
        using var browser = App.CreateBrowser();

        // Act
        var html = await browser.GetStringAsync("/help");

        // Assert
        Assert.That(html, Does.Contain("Help page walk"));
        Assert.That(html, Does.Not.Contain("civic_mapathons"));
    }
}
