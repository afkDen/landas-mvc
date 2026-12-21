using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Landas.Tests.Support;
using Landas.Web.Models.Entities;
using Landas.Web.Services.Accounts;

namespace Landas.Tests.Journeys;

/// <summary>People and small helpers shared by the journeys. Each journey uses its own people and its own spots.</summary>
[Category("Journey")]
public abstract partial class JourneyTest : DatabaseTest
{
    protected const string Manila = "1380600000";
    protected const string Makati = "1380300000";

    /// <summary>A place inside Manila.</summary>
    protected const double ManilaLatitude = 14.5811, ManilaLongitude = 120.9861;

    private static int _spots;

    /// <summary>A new spot in Manila at least 200 m from every other one.</summary>
    protected static (double Latitude, double Longitude) NewSpot()
    {
        var number = Interlocked.Increment(ref _spots);
        return (14.58 + number % 10 * 0.002, 120.985 + number / 10 * 0.002);
    }

    protected static string Text(double number) => number.ToString(CultureInfo.InvariantCulture);

    /// <summary>A person whose account is old enough to have a say.</summary>
    protected async Task<ApplicationUser> AddWalkerAsync(int trust = 10, double accountDays = 30)
    {
        var user = await AddUserAsync();
        (user.Trust, user.CreatedAt) = (trust, App.Clock.GetUtcNow().AddDays(-accountDays));
        await Db.SaveChangesAsync();
        return user;
    }

    protected async Task<ApplicationUser> AddStaffAsync(StaffRole role, string? areaCode)
    {
        var user = await AddWalkerAsync();
        var result = await Get<IRoleGrantService>().GrantAsync(null, user.Id, role, areaCode);
        Assert.That(result.Succeeded, Is.True);
        return user;
    }

    protected async Task<ApplicationUser> AddAdminAsync() => await AddStaffAsync(StaffRole.Admin, null);

    protected static (string, string)[] ReportFields(string kind, (double Latitude, double Longitude) spot, string note = "", Guid? key = null) =>
        [("KindCode", kind), ("Latitude", Text(spot.Latitude)), ("Longitude", Text(spot.Longitude)), ("Note", note),
            ("SubmissionKey", (key ?? Guid.NewGuid()).ToString())];

    /// <summary>"Still there" (yes) or "gone" (no) from the map, standing at the spot.</summary>
    protected static async Task<string> VoteAsync(HttpClient browser, Guid reportId, string answer, double latitude, double longitude)
    {
        using var response = await browser.SendJsonAsync(HttpMethod.Post, $"/api/reports/{reportId}/votes",
            new { answer, lat = latitude, lon = longitude });
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        return await response.Content.ReadAsStringAsync();
    }

    /// <summary>The page a redirect leads to, as text.</summary>
    protected static async Task<string> FollowAsync(HttpClient browser, HttpResponseMessage response)
    {
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Redirect), await response.Content.ReadAsStringAsync());
        return WebUtility.HtmlDecode(await browser.GetStringAsync(response.Headers.Location));
    }

    /// <summary>The value of a hidden field, as the page wrote it.</summary>
    protected static async Task<string> HiddenAsync(HttpClient browser, string page, string name)
    {
        var html = await browser.GetStringAsync(page);
        var field = InputTag().Matches(html).Select(m => m.Value).Single(i => i.Contains($"name=\"{name}\"", StringComparison.OrdinalIgnoreCase));
        return WebUtility.HtmlDecode(ValueAttribute().Match(field).Groups[1].Value);
    }

    [GeneratedRegex("<input[^>]*>")]
    private static partial Regex InputTag();

    [GeneratedRegex("value=\"([^\"]*)\"")]
    private static partial Regex ValueAttribute();
}
