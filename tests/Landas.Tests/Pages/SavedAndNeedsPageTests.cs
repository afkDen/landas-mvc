using System.Net;
using System.Text.Json;
using Landas.Tests.Support;
using Landas.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace Landas.Tests.Pages;

public class SavedAndNeedsPageTests : DatabaseTest
{
    /// <summary>A browser that is signed in as a new person.</summary>
    private async Task<(HttpClient Browser, ApplicationUser User)> SignInAsync()
    {
        var user = await AddUserAsync();
        var browser = App.CreateBrowser();
        using var response = await browser.PostFormAsync("/account/login", "/account/login",
            ("UserName", user.UserName!), ("Password", Password), ("RememberMe", "false"));
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        return (browser, user);
    }

    [Test]
    public async Task Signed_out_people_see_a_way_to_sign_in_and_cannot_add_places()
    {
        // Arrange
        using var browser = App.CreateBrowser();

        // Act
        var page = await browser.GetStringAsync("/saved");
        using var create = await browser.GetAsync("/saved/create");

        // Assert
        Assert.That(page, Does.Contain("/account/login").And.Not.Contain("/saved/create"));
        Assert.That(create.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(create.Headers.Location!.ToString(), Does.Contain("/account/login"));
    }

    [Test]
    public async Task A_signed_in_walker_adds_a_place_and_sees_it_after_the_redirect()
    {
        // Arrange
        var (browser, user) = await SignInAsync();
        using var _ = browser;

        // Act
        using var response = await browser.PostFormAsync("/saved/create", "/saved/create",
            ("Name", "Bahay ni Lola"), ("Latitude", "14.5764"), ("Longitude", "120.9840"), ("Kind", "pin"), ("UseAs", "home"));
        var list = await browser.GetStringAsync("/saved");

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(response.Headers.Location!.ToString(), Is.EqualTo("/saved"));
        Assert.That(list, Does.Contain("Saved. You will find it here.").And.Contain("Bahay ni Lola"));
        var row = await Db.SavedPlaces.SingleAsync(p => p.UserId == user.Id);
        Assert.That(row.Shortcut, Is.EqualTo(PlaceShortcut.Home));
    }

    [Test]
    public async Task A_place_form_without_a_spot_comes_back_with_a_plain_message()
    {
        // Arrange
        var (browser, user) = await SignInAsync();
        using var _ = browser;

        // Act
        using var response = await browser.PostFormAsync("/saved/create", "/saved/create", ("Name", "Nowhere"), ("Kind", "pin"));

        // Assert
        var html = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(html, Does.Contain("Choose a spot on the map, pick a station or type the numbers."));
        Assert.That(html, Does.Not.Contain("saved_error_").And.Not.Contain("form_error_"));
        Assert.That(await Db.SavedPlaces.AnyAsync(p => p.UserId == user.Id), Is.False);
    }

    [Test]
    public async Task A_place_form_without_the_antiforgery_token_is_refused()
    {
        // Arrange
        var (browser, user) = await SignInAsync();
        using var _ = browser;

        // Act
        using var response = await browser.PostAsync("/saved/create", new FormUrlEncodedContent(
            new Dictionary<string, string> { ["Name"] = "Sneaky", ["Latitude"] = "14.5", ["Longitude"] = "121", ["Kind"] = "pin" }));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await Db.SavedPlaces.AnyAsync(p => p.UserId == user.Id), Is.False);
    }

    [Test]
    public async Task Another_persons_place_is_not_found_on_every_page()
    {
        // Arrange
        var (browser, _) = await SignInAsync();
        using var __ = browser;
        var owner = await AddUserAsync();
        var place = new SavedPlace { UserId = owner.Id, Name = "Secret", Location = Landas.Web.Services.Geo.GeoShapes.Point(121, 14.5), CreatedAt = App.Clock.GetUtcNow(), UpdatedAt = App.Clock.GetUtcNow() };
        Db.SavedPlaces.Add(place);
        await Db.SaveChangesAsync();

        // Act
        var codes = new List<HttpStatusCode>();
        foreach (var path in new[] { "details", "edit", "delete" })
        {
            using var response = await browser.GetAsync($"/saved/{path}/{place.Id}");
            codes.Add(response.StatusCode);
        }

        // Assert
        Assert.That(codes, Is.All.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task The_delete_page_removes_the_place_with_its_row_version()
    {
        // Arrange
        var (browser, user) = await SignInAsync();
        using var _ = browser;
        using (await browser.PostFormAsync("/saved/create", "/saved/create", ("Name", "Short stay"), ("Latitude", "14.5"), ("Longitude", "121"), ("Kind", "pin"))) { }
        var row = await Db.SavedPlaces.SingleAsync(p => p.UserId == user.Id);

        // Act
        var question = await browser.GetStringAsync($"/saved/delete/{row.Id}");
        using var response = await browser.PostFormAsync($"/saved/delete/{row.Id}", $"/saved/delete/{row.Id}", ("RowVersion", Convert.ToBase64String(row.RowVersion)));

        // Assert
        Assert.That(question, Does.Contain("Delete Short stay?"));
        Assert.That(response.Headers.Location!.ToString(), Is.EqualTo("/saved"));
        Assert.That(await Reload().SavedPlaces.AnyAsync(p => p.Id == row.Id), Is.False);
    }

    [Test]
    public async Task A_phone_copy_is_added_when_the_walker_says_yes()
    {
        // Arrange
        var (browser, user) = await SignInAsync();
        using var _ = browser;
        const string copy = """
            {"places":[{"id":"n1","name":"Palengke","lon":121,"lat":14.5}],"shortcuts":{},
             "needs":{"id":"custom:1","saved":[{"id":"custom:1","name":"Mama","base":"cane_senior","missingData":"optimistic",
             "limits":{"maxInclinePermille":50,"minWidthCm":null,"maxKerbMm":null,"stairsAllowed":true,"speedMps":0.9}}]}}
            """;

        // Act
        using var response = await browser.PostFormAsync("/saved", "/saved/keep", ("Copy", copy));
        var list = await browser.GetStringAsync("/saved");

        // Assert
        Assert.That(response.Headers.Location!.ToString(), Is.EqualTo("/saved"));
        Assert.That(list, Does.Contain("places 1").And.Contain("sets of needs 1"));
        Assert.That(await Db.SavedPlaces.CountAsync(p => p.UserId == user.Id), Is.EqualTo(1));
        Assert.That((await Db.WalkingProfiles.SingleAsync(p => p.UserId == user.Id)).IsActive, Is.True);
    }

    [Test]
    public async Task A_broken_phone_copy_adds_nothing_and_does_not_crash()
    {
        // Arrange
        var (browser, user) = await SignInAsync();
        using var _ = browser;

        // Act
        using var response = await browser.PostFormAsync("/saved", "/saved/keep", ("Copy", "{{{ not json"));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(await Db.SavedPlaces.AnyAsync(p => p.UserId == user.Id), Is.False);
    }

    [Test]
    public async Task Signed_out_people_can_use_a_ready_made_set_on_the_phone_but_not_in_an_account()
    {
        // Arrange
        using var browser = App.CreateBrowser();

        // Act
        var page = await browser.GetStringAsync("/needs");
        using var use = await browser.PostFormAsync("/account/login", "/needs/ready/wheelchair");

        // Assert
        Assert.That(page, Does.Contain("Wheelchair and stroller").And.Contain("data-needs=\"cane_senior\"").And.Contain("Your choice stays on this phone.").And.Contain("/account/login").And.Not.Contain("/needs/ready/"));
        Assert.That(use.StatusCode, Is.EqualTo(HttpStatusCode.Redirect));
        Assert.That(use.Headers.Location!.ToString(), Does.Contain("/account/login"));
    }

    [Test]
    public async Task A_walker_makes_a_set_and_the_page_shows_its_limits_with_their_sources()
    {
        // Arrange
        var (browser, user) = await SignInAsync();
        using var _ = browser;

        // Act
        using var response = await browser.PostFormAsync("/needs/create?from=Wheelchair", "/needs/create",
            ("Name", "Mama sa wheelchair"), ("Base", "Wheelchair"), ("RiseCm", "6"), ("WidthCm", "100"), ("KerbCm", "2.5"),
            ("SpeedMps", "0.8"), ("StairsAllowed", "false"), ("MissingData", "Cautious"));
        var page = await browser.GetStringAsync("/needs");

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect), await response.Content.ReadAsStringAsync());
        var row = await Db.WalkingProfiles.SingleAsync(p => p.UserId == user.Id);
        Assert.That((row.MaxInclinePermille, row.MinWidthCm, row.MaxKerbMm, row.StairsAllowed, row.SpeedMps, row.IsActive),
            Is.EqualTo((60, 100, 25, false, 0.8, true)));
        Assert.That(page, Does.Contain("6 cm up per metre").And.Contain("Your setting").And.Contain("Mama sa wheelchair"));
    }

    [Test]
    public async Task A_set_with_a_speed_the_map_cannot_use_comes_back_with_a_plain_message()
    {
        // Arrange
        var (browser, user) = await SignInAsync();
        using var _ = browser;

        // Act
        using var response = await browser.PostFormAsync("/needs/create", "/needs/create",
            ("Name", "Too fast"), ("Base", "Standard"), ("SpeedMps", "50"), ("MissingData", "Optimistic"));

        // Assert
        var html = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(html, Does.Contain("Enter a number from 0.1 to 10."));
        Assert.That(await Db.WalkingProfiles.AnyAsync(p => p.UserId == user.Id), Is.False);
    }

    [Test]
    public async Task Choosing_a_ready_made_set_is_remembered_in_the_account()
    {
        // Arrange
        var (browser, user) = await SignInAsync();
        using var _ = browser;

        // Act
        using var response = await browser.PostFormAsync("/needs", "/needs/ready/cane_senior".Replace("_", ""));
        var page = await browser.GetStringAsync("/needs");

        // Assert
        Assert.That(response.Headers.Location!.ToString(), Is.EqualTo("/needs"));
        Assert.That((await Db.UserSettings.SingleAsync(s => s.UserId == user.Id)).WalkingBase, Is.EqualTo(WalkingBase.CaneSenior));
        Assert.That(page, Does.Contain("In use"));
    }

    [TestCase("/plan", "/plan")]
    [TestCase("https://example.com/", "/needs")]
    public async Task Choosing_a_set_returns_to_the_map_screen_that_asked_and_never_to_another_site(string back, string expected)
    {
        // Arrange
        var (browser, _) = await SignInAsync();
        using var signedIn = browser;

        // Act
        using var response = await browser.PostFormAsync("/needs", $"/needs/ready/Wheelchair?back={Uri.EscapeDataString(back)}");
        var page = await browser.GetStringAsync($"/needs?back={Uri.EscapeDataString(back)}");

        // Assert
        Assert.That(response.Headers.Location!.ToString(), Is.EqualTo(expected));
        Assert.That(page, Does.Not.Contain("example.com"));
    }

    [Test]
    public async Task Every_page_names_its_own_account_so_the_phone_can_clear_the_one_before()
    {
        // Arrange
        var (browser, user) = await SignInAsync();
        using var _ = browser;

        // Act
        var page = await browser.GetStringAsync("/you");

        // Assert
        Assert.That(page, Does.Contain($"data-account=\"{user.Id}\""));
    }

    [Test]
    public async Task Another_persons_set_is_not_found_on_every_page()
    {
        // Arrange
        var (browser, _) = await SignInAsync();
        using var __ = browser;
        var owner = await AddUserAsync();
        var set = new WalkingProfile { UserId = owner.Id, Name = "Secret", CreatedAt = App.Clock.GetUtcNow(), UpdatedAt = App.Clock.GetUtcNow() };
        Db.WalkingProfiles.Add(set);
        await Db.SaveChangesAsync();

        // Act
        var codes = new List<HttpStatusCode>();
        foreach (var path in new[] { "details", "edit", "delete" })
        {
            using var response = await browser.GetAsync($"/needs/{path}/{set.Id}");
            codes.Add(response.StatusCode);
        }

        // Assert
        Assert.That(codes, Is.All.EqualTo(HttpStatusCode.NotFound));
    }

    [Test]
    public async Task The_map_starts_with_the_walkers_own_places_and_needs()
    {
        // Arrange
        var (browser, _) = await SignInAsync();
        using var signedIn = browser;
        using var saved = await browser.PostFormAsync("/saved/create", "/saved/create",
            ("Name", "Bahay </script>"), ("Latitude", "14.5764"), ("Longitude", "120.9840"), ("Kind", "pin"), ("UseAs", "home"));
        using var chosen = await browser.PostFormAsync("/needs", "/needs/ready/Wheelchair");

        // Act
        var html = await browser.GetStringAsync("/");
        var block = html.Split("id=\"landas-context\">")[1].Split("</script>")[0];
        var context = JsonSerializer.Deserialize<JsonElement>(block);

        // Assert
        var home = context.GetProperty("savedPlaces")[0];
        Assert.Multiple(() =>
        {
            Assert.That(home.GetProperty("name").GetString(), Is.EqualTo("Bahay </script>"));
            Assert.That(home.GetProperty("shortcut").GetString(), Is.EqualTo("home"));
            Assert.That(context.GetProperty("needs").GetProperty("base").GetString(), Is.EqualTo("wheelchair"));
            Assert.That(context.GetProperty("needs").GetProperty("own").ValueKind, Is.EqualTo(JsonValueKind.Null));
        });
    }
}
