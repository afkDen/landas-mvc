using System.Net;
using System.Text.Json;
using Landas.Tests.Support;
using Landas.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace Landas.Tests.Journeys;

/// <summary>Sharing a walk live with someone who only has a link.</summary>
[TestFixture, Category("Journey")]
public class HatidJourneyTests : DatabaseTest
{
    [Test]
    public async Task A_shared_walk_is_followed_through_its_link_until_arrival_and_then_no_position_is_left()
    {
        // Arrange
        var walker = await AddUserAsync();
        var stranger = await AddUserAsync();
        using var phone = await App.SignInAsync(walker.UserName!, Password);
        using var other = await App.SignInAsync(stranger.UserName!, Password);
        using var contact = App.CreateBrowser();
        using var signedOut = App.CreateBrowser();
        var (id, key, viewer) = (SealedBox.RandomText(16), SealedBox.RandomText(32), SealedBox.RandomText(16));
        var route = SealedBox.Seal(key, id, "route", "the way home");
        long Deadline(int minutes) => App.Clock.GetUtcNow().AddMinutes(minutes).ToUnixTimeMilliseconds();

        // Act: bad starts.
        using var offline = await signedOut.SendJsonAsync(HttpMethod.Post, "/api/hatid", new { id, arrive_by = Deadline(30), route = new { iv = route.Iv, ct = route.Ct } }, "/account/login");
        using var tooSoon = await phone.SendJsonAsync(HttpMethod.Post, "/api/hatid", new { id, arrive_by = Deadline(0), route = new { iv = route.Iv, ct = route.Ct } });
        using var badId = await phone.SendJsonAsync(HttpMethod.Post, "/api/hatid", new { id = "short", arrive_by = Deadline(30), route = new { iv = route.Iv, ct = route.Ct } });

        // Assert
        Assert.That(offline.StatusCode, Is.EqualTo(HttpStatusCode.Unauthorized));
        Assert.That(tooSoon.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(badId.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(await Db.HatidShares.AnyAsync(s => s.OwnerId == walker.Id), Is.False);

        // Act: start the share.
        using var started = await phone.SendJsonAsync(HttpMethod.Post, "/api/hatid", new { id, arrive_by = Deadline(30), route = new { iv = route.Iv, ct = route.Ct } });
        var token = (await JsonAsync(started)).GetProperty("token").GetString();
        using var again = await phone.SendJsonAsync(HttpMethod.Post, "/api/hatid", new { id, arrive_by = Deadline(30), route = new { iv = route.Iv, ct = route.Ct } });

        // Assert
        Assert.That(started.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        Assert.That(again.StatusCode, Is.EqualTo(HttpStatusCode.Conflict), "an id is never used twice");
        var stored = await Db.HatidShares.SingleAsync(s => s.OwnerId == walker.Id);
        Assert.That(stored.RouteCiphertext, Does.Not.Contain("the way home"), "the server holds only what the phone sealed");
        Assert.That(stored.WriteTokenHash, Is.Not.EqualTo(token), "the write token is stored as a hash");

        // Act: the contact opens the link before any position arrives.
        var linkPage = await contact.GetAsync($"/h/{id}");
        var empty = await contact.GetAsync($"/api/hatid/{id}");
        var unknown = await contact.GetAsync($"/api/hatid/{SealedBox.RandomText(16)}");

        // Assert
        Assert.That(linkPage.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(empty.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(unknown.StatusCode, Is.EqualTo(HttpStatusCode.NotFound), "an unknown link says nothing about who might exist");

        // Act: positions, a stale one, and someone who does not own the share.
        var first = SealedBox.Seal(key, id, "pos:1", "14.5764,120.9840");
        var second = SealedBox.Seal(key, id, "pos:2", "14.5770,120.9845");
        using var sentOne = await phone.SendJsonAsync(HttpMethod.Put, $"/api/hatid/{id}/pos", new { token, seq = 1, iv = first.Iv, ct = first.Ct, still_s = 0 });
        using var sentTwo = await phone.SendJsonAsync(HttpMethod.Put, $"/api/hatid/{id}/pos", new { token, seq = 2, iv = second.Iv, ct = second.Ct, still_s = 0 });
        using var stale = await phone.SendJsonAsync(HttpMethod.Put, $"/api/hatid/{id}/pos", new { token, seq = 1, iv = first.Iv, ct = first.Ct, still_s = 0 });
        using var wrongToken = await phone.SendJsonAsync(HttpMethod.Put, $"/api/hatid/{id}/pos", new { token = SealedBox.RandomText(32), seq = 3, iv = first.Iv, ct = first.Ct });
        using var notOwner = await other.SendJsonAsync(HttpMethod.Put, $"/api/hatid/{id}/pos", new { token, seq = 3, iv = first.Iv, ct = first.Ct });
        using var notOwnerEnds = await other.SendJsonAsync(HttpMethod.Delete, $"/api/hatid/{id}", new { reason = "stopped" });
        using var beat = await phone.SendJsonAsync(HttpMethod.Post, $"/api/hatid/{id}/heartbeat", new { token, still_s = 0 });
        using var checkedIn = await phone.SendJsonAsync(HttpMethod.Post, $"/api/hatid/{id}/checkin", new { token, action = "ok" });

        // Assert
        Assert.That(new[] { sentOne, sentTwo, beat, checkedIn }.Select(r => r.StatusCode), Has.All.EqualTo(HttpStatusCode.OK));
        Assert.That(stale.StatusCode, Is.EqualTo(HttpStatusCode.Conflict));
        Assert.That((await JsonAsync(stale)).GetProperty("seq").GetInt32(), Is.EqualTo(2), "the phone is told which number the server has");
        Assert.That(new[] { wrongToken, notOwner, notOwnerEnds }.Select(r => r.StatusCode), Has.None.EqualTo(HttpStatusCode.OK));
        Assert.That(await Db.HatidShares.AnyAsync(s => s.Id == id), Is.True, "someone else could not end it");

        // Act: the contact follows the walk.
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/hatid/{id}");
        request.Headers.Add("X-Hatid-Viewer", viewer);
        using var live = await contact.SendAsync(request);
        var view = await JsonAsync(live);

        // Assert
        var box = view.GetProperty("pos");
        Assert.That(new SealedBox(box.GetProperty("iv").GetString()!, box.GetProperty("ct").GetString()!).Open(key, id, "pos:2"), Is.EqualTo("14.5770,120.9845"));
        Assert.That(live.Content.Headers.ContentType!.MediaType, Is.EqualTo("application/json"));
        Assert.That(await live.Content.ReadAsStringAsync(), Does.Not.Contain(walker.UserName!).And.Not.Contain(walker.Id.ToString()));
        Assert.That((await Reload().HatidShares.SingleAsync(s => s.Id == id)).Viewers, Has.Count.EqualTo(1), "viewers are counted, not named");

        // Act: the walker arrives.
        using var arrived = await phone.SendJsonAsync(HttpMethod.Delete, $"/api/hatid/{id}", new { reason = "arrived" });
        var after = await contact.GetStringAsync($"/api/hatid/{id}");
        var linkAfter = await contact.GetAsync($"/h/{id}");
        using var endedAgain = await phone.SendJsonAsync(HttpMethod.Delete, $"/api/hatid/{id}", new { reason = "arrived" });

        // Assert
        Assert.That(arrived.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(after, Does.Contain("\"reason\":\"arrived\""));
        Assert.That(after, Does.Not.Contain("pos").And.Not.Contain("route").And.Not.Contain(first.Ct).And.Not.Contain(second.Ct));
        Assert.That(linkAfter.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(endedAgain.StatusCode, Is.EqualTo(HttpStatusCode.NotFound));
        Assert.That(await Reload().HatidShares.AnyAsync(s => s.Id == id), Is.False, "positions and route are gone");
        var note = await Db.HatidEnded.SingleAsync(e => e.Id == id);
        Assert.That(note.Reason, Is.EqualTo(HatidEndReason.Arrived));
        Assert.That(await Db.HatidEnded.CountAsync(e => e.Id == id), Is.EqualTo(1));
    }

    [Test]
    public async Task Stopping_all_shares_ends_every_walk_of_the_account_and_no_one_elses()
    {
        // Arrange
        var walker = await AddUserAsync();
        var neighbor = await AddUserAsync();
        using var phone = await App.SignInAsync(walker.UserName!, Password);
        using var neighborsPhone = await App.SignInAsync(neighbor.UserName!, Password);
        var ids = new[] { SealedBox.RandomText(16), SealedBox.RandomText(16) };
        var neighborsId = SealedBox.RandomText(16);

        // Act
        foreach (var (phoneToUse, id) in new[] { (phone, ids[0]), (phone, ids[1]), (neighborsPhone, neighborsId) })
        {
            var route = SealedBox.Seal(SealedBox.RandomText(32), id, "route", "somewhere");
            using var started = await phoneToUse.SendJsonAsync(HttpMethod.Post, "/api/hatid", new
            {
                id, arrive_by = App.Clock.GetUtcNow().AddMinutes(30).ToUnixTimeMilliseconds(), route = new { iv = route.Iv, ct = route.Ct }
            });
            Assert.That(started.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        }

        using var stopped = await phone.SendJsonAsync(HttpMethod.Delete, "/api/hatid", new { });

        // Assert
        Assert.That((await JsonAsync(stopped)).GetProperty("ended").GetInt32(), Is.EqualTo(2));
        Assert.That(await Reload().HatidShares.Where(s => s.OwnerId == walker.Id).AnyAsync(), Is.False);
        Assert.That(await Db.HatidShares.AnyAsync(s => s.Id == neighborsId), Is.True);
        Assert.That(await Db.HatidEnded.CountAsync(e => ids.Contains(e.Id) && e.Reason == HatidEndReason.Stopped), Is.EqualTo(2));
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
}
