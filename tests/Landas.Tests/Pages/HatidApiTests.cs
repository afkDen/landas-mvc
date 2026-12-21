using System.Net;
using System.Text.Json;
using Landas.Tests.Support;

namespace Landas.Tests.Pages;

public class HatidApiTests : DatabaseTest
{
    [Test]
    public async Task A_walk_from_start_to_arrival_is_seen_through_the_link_only()
    {
        // Arrange
        var walker = await AddUserAsync();
        using var phone = await App.SignInAsync(walker.UserName!, Password);
        using var contact = App.CreateBrowser();
        var (id, key) = (SealedBox.RandomText(16), SealedBox.RandomText(32));
        var position = SealedBox.Seal(key, id, "pos:1", "here");

        // Act
        using var started = await phone.SendJsonAsync(HttpMethod.Post, "/api/hatid", StartBody(id, key));
        var token = (await JsonAsync(started)).GetProperty("token").GetString();
        using var sent = await phone.SendJsonAsync(
            HttpMethod.Put, $"/api/hatid/{id}/pos", new { token, seq = 1, iv = position.Iv, ct = position.Ct, still_s = 0 });
        using var again = await phone.SendJsonAsync(
            HttpMethod.Put, $"/api/hatid/{id}/pos", new { token, seq = 1, iv = position.Iv, ct = position.Ct, still_s = 0 });
        var live = await JsonAsync(await contact.GetAsync($"/api/hatid/{id}"));
        using var ended = await phone.SendJsonAsync(HttpMethod.Delete, $"/api/hatid/{id}", new { reason = "arrived" });
        var after = await contact.GetStringAsync($"/api/hatid/{id}");

        // Assert
        Assert.That(started.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        Assert.That(sent.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(again.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That((await JsonAsync(again)).GetProperty("seq").GetInt32(), Is.EqualTo(1));
        var box = live.GetProperty("pos");
        Assert.That(new SealedBox(box.GetProperty("iv").GetString()!, box.GetProperty("ct").GetString()!).Open(key, id, "pos:1"), Is.EqualTo("here"));
        Assert.That(ended.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(after, Does.Contain("\"reason\":\"arrived\"").And.Not.Contain("pos").And.Not.Contain("route"));
    }

    [Test]
    public async Task Start_signed_out_is_refused_without_a_redirect()
    {
        // Arrange
        using var browser = App.CreateBrowser();

        // Act
        using var response = await browser.SendJsonAsync(
            HttpMethod.Post, "/api/hatid", StartBody(SealedBox.RandomText(16), SealedBox.RandomText(32)), "/account/login");

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
    }

    [Test]
    public async Task Start_without_the_antiforgery_header_is_refused()
    {
        // Arrange
        var walker = await AddUserAsync();
        using var browser = await App.SignInAsync(walker.UserName!, Password);

        // Act
        using var response = await browser.PostAsync("/api/hatid", System.Net.Http.Json.JsonContent.Create(
            StartBody(SealedBox.RandomText(16), SealedBox.RandomText(32))));

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    [Test]
    public async Task Start_with_an_id_or_route_of_the_wrong_shape_is_refused()
    {
        // Arrange
        var walker = await AddUserAsync();
        using var browser = await App.SignInAsync(walker.UserName!, Password);

        // Act
        using var response = await browser.SendJsonAsync(HttpMethod.Post, "/api/hatid", new
        {
            id = "short", arrive_by = App.Clock.GetUtcNow().AddHours(1).ToUnixTimeMilliseconds(), route = new { iv = "x", ct = "120.98, 14.58" }
        });

        // Assert
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
    }

    private object StartBody(string id, string key)
    {
        var route = SealedBox.Seal(key, id, "route", "the way");
        return new
        {
            id,
            arrive_by = App.Clock.GetUtcNow().AddHours(1).ToUnixTimeMilliseconds(),
            route = new { iv = route.Iv, ct = route.Ct }
        };
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
}
