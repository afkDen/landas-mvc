using System.Security.Cryptography;
using System.Text.Json;
using Landas.Tests.Support;
using Landas.Web.Models.Entities;
using Landas.Web.Services;
using Landas.Web.Services.Hatid;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Landas.Tests.Services;

public class HatidServiceTests : DatabaseTest
{
    private const string Position = """{"seq":1,"lon":120.98196,"lat":14.58937}""";
    private const string Route = """{"name":"Ana Reyes","to":"Quiapo Church","line":[[120.98196,14.58937]]}""";

    /// <summary>A running share together with what only the walker's phone knows.</summary>
    private sealed record Walk(Guid OwnerId, string Id, string Key, string Token);

    /// <summary>Each use forgets tracked rows, because every message is a request of its own.</summary>
    private IHatidService Hatid
    {
        get
        {
            Reload();
            return Get<IHatidService>();
        }
    }

    [Test]
    public async Task WhatIsStored_holds_no_readable_position_name_or_key()
    {
        // Arrange
        var walk = await StartAsync();
        await SendAsync(walk, 1);

        // Act: everything the database knows about this share.
        var row = await Reload().HatidShares.AsNoTracking().SingleAsync(s => s.Id == walk.Id);
        var stored = JsonSerializer.Serialize(row);

        // Assert
        Assert.That(stored, Does.Not.Contain("120.98").And.Not.Contain("14.58").And.Not.Contain("Ana").And.Not.Contain("Quiapo"));
        Assert.That(stored, Does.Not.Contain(walk.Key).And.Not.Contain(walk.Token));
        Assert.That(new SealedBox(row.Iv!, row.Ciphertext!).Open(walk.Key, walk.Id, "pos:1"), Is.EqualTo(Position));
        Assert.That(
            () => new SealedBox(row.Iv!, row.Ciphertext!).Open(SealedBox.RandomText(32), walk.Id, "pos:1"),
            Throws.InstanceOf<CryptographicException>(), "another key opens nothing");
    }

    [Test]
    public async Task SavePosition_with_a_wrong_token_is_refused()
    {
        // Arrange
        var walk = await StartAsync();

        // Act
        var result = await SendAsync(walk with { Token = SealedBox.RandomText(32) }, 1);

        // Assert
        Assert.That(result.Error, Is.EqualTo(ServiceError.NotFound));
        Assert.That((await RowAsync(walk)).Ciphertext, Is.Null);
    }

    [Test]
    public async Task SavePosition_from_another_account_is_refused_even_with_the_token()
    {
        // Arrange
        var walk = await StartAsync();
        var stranger = await AddUserAsync();

        // Act
        var result = await SendAsync(walk with { OwnerId = stranger.Id }, 1);

        // Assert
        Assert.That(result.Error, Is.EqualTo(ServiceError.NotFound));
        Assert.That((await RowAsync(walk)).Ciphertext, Is.Null);
    }

    [TestCase(5, Description = "repeated")]
    [TestCase(4, Description = "late")]
    public async Task SavePosition_late_or_repeated_changes_nothing(int sequence)
    {
        // Arrange
        var walk = await StartAsync();
        await SendAsync(walk, 5);
        var before = (await RowAsync(walk)).Ciphertext;

        // Act
        var result = await SendAsync(walk, sequence);

        // Assert
        Assert.That(result.Value.Stale, Is.True);
        Assert.That(result.Value.Sequence, Is.EqualTo(5), "the phone learns which number to go on from");
        Assert.That((await RowAsync(walk)).Ciphertext, Is.EqualTo(before));
    }

    [TestCase(HatidEndReason.Arrived)]
    [TestCase(HatidEndReason.Stopped)]
    public async Task End_deletes_the_position_and_leaves_only_how_it_ended(HatidEndReason reason)
    {
        // Arrange
        var walk = await StartAsync();
        await SendAsync(walk, 1);

        // Act
        var ended = await Hatid.EndAsync(walk.OwnerId, walk.Id, reason);
        var link = await Hatid.ViewAsync(walk.Id, null);

        // Assert
        Assert.That(ended.Succeeded, Is.True);
        Assert.That(await Reload().HatidShares.AnyAsync(s => s.Id == walk.Id), Is.False);
        Assert.That(link.Value.Live, Is.Null);
        Assert.That(link.Value.Ended!.Reason, Is.EqualTo(reason));
        var name = link.Value.Ended.Name!.Split('.');
        Assert.That(new SealedBox(name[0], name[1]).Open(walk.Key, walk.Id, "name"), Is.EqualTo("Ana Reyes"));
    }

    [Test]
    public async Task End_by_someone_else_is_refused()
    {
        // Arrange
        var walk = await StartAsync();
        var stranger = await AddUserAsync();

        // Act
        var result = await Hatid.EndAsync(stranger.Id, walk.Id, HatidEndReason.Arrived);

        // Assert
        Assert.That(result.Error, Is.EqualTo(ServiceError.NotFound));
        Assert.That((await Hatid.ViewAsync(walk.Id, null)).Value.Live, Is.Not.Null);
    }

    [Test]
    public async Task AfterTheEnd_nothing_can_be_sent_and_the_id_is_not_used_again()
    {
        // Arrange
        var walk = await StartAsync();
        await Hatid.EndAsync(walk.OwnerId, walk.Id, HatidEndReason.Stopped);

        // Act
        var position = await SendAsync(walk, 1);
        var beat = await Hatid.SaveBeatAsync(walk.OwnerId, walk.Id, new HatidBeatRequest { Token = walk.Token });
        var again = await Hatid.StartAsync(walk.OwnerId, Request(walk.Id, walk.Key));

        // Assert
        Assert.That(position.Error, Is.EqualTo(ServiceError.NotFound));
        Assert.That(beat.Error, Is.EqualTo(ServiceError.NotFound));
        Assert.That(again.Error, Is.EqualTo(ServiceError.Conflict));
    }

    [Test]
    public async Task OnceTimeIsUp_the_link_shows_no_position_even_before_the_clean_up()
    {
        // Arrange
        var walk = await StartAsync();
        await SendAsync(walk, 1);

        // Act
        App.Clock.Advance(HatidTiming.LongestShare);
        var link = await Hatid.ViewAsync(walk.Id, null);
        var late = await SendAsync(walk, 2);

        // Assert
        Assert.That(link.Value.Live, Is.Null);
        Assert.That(link.Value.Ended!.Reason, Is.EqualTo(HatidEndReason.Expired));
        Assert.That(late.Error, Is.EqualTo(ServiceError.NotFound));
    }

    [Test]
    public async Task RemoveExpired_deletes_the_share_then_a_day_later_the_note()
    {
        // Arrange
        var walk = await StartAsync();
        await SendAsync(walk, 1);
        var running = await StartAsync(arriveInHours: 5);
        App.Clock.Advance(TimeSpan.FromHours(3));

        // Act and assert: the share goes, a running one stays, and the link says time ran out.
        await Hatid.RemoveExpiredAsync();
        Assert.That(await Reload().HatidShares.AnyAsync(s => s.Id == walk.Id), Is.False);
        Assert.That(await Db.HatidShares.AnyAsync(s => s.Id == running.Id), Is.True);
        Assert.That((await Hatid.ViewAsync(walk.Id, null)).Value.Ended!.Reason, Is.EqualTo(HatidEndReason.Expired));

        // A day after the end nothing is left.
        App.Clock.Advance(TimeSpan.FromHours(24));
        Assert.That((await Hatid.ViewAsync(walk.Id, null)).Error, Is.EqualTo(ServiceError.NotFound));
        await Hatid.RemoveExpiredAsync();
        Assert.That(await Reload().HatidEnded.AnyAsync(e => e.Id == walk.Id), Is.False);
    }

    [Test]
    public async Task View_counts_each_browser_once()
    {
        // Arrange
        var walk = await StartAsync();
        var (ana, ben) = (SealedBox.RandomText(16), SealedBox.RandomText(16));

        // Act
        foreach (var viewer in new[] { ana, ana, ben, null, "not an id" })
        {
            await Hatid.ViewAsync(walk.Id, viewer);
        }

        // Assert
        var row = await RowAsync(walk);
        Assert.That(row.Viewers, Has.Count.EqualTo(2));
        Assert.That(row.Viewers, Has.None.EqualTo(ana), "only a short hash is kept");
    }

    [Test]
    public async Task View_of_an_id_nobody_shared_is_not_found()
    {
        // Act
        var result = await Hatid.ViewAsync(SealedBox.RandomText(16), null);

        // Assert
        Assert.That(result.Error, Is.EqualTo(ServiceError.NotFound));
    }

    [Test]
    public async Task Answer_tell_my_contacts_shows_the_alert_at_once_and_ok_clears_it()
    {
        // Arrange: 71 minutes into a one-hour walk with ten minutes of grace.
        var walk = await StartAsync();
        App.Clock.Advance(TimeSpan.FromMinutes(71));

        // Act
        var told = await AnswerAsync(walk, HatidAnswer.Tell);
        var seen = (await Hatid.ViewAsync(walk.Id, null)).Value.Live!.Alert;
        var ok = await AnswerAsync(walk, HatidAnswer.Ok);

        // Assert
        Assert.That(told.Value.Told, Is.True);
        Assert.That(seen, Is.EqualTo(HatidAlert.Overdue));
        Assert.That(ok.Value.Ask, Is.Null);
        Assert.That((await Hatid.ViewAsync(walk.Id, null)).Value.Live!.Alert, Is.Null);
    }

    [Test]
    public async Task Answer_more_time_never_goes_past_six_hours()
    {
        // Arrange
        var walk = await StartAsync(arriveInHours: 5.4);
        var started = (await RowAsync(walk)).CreatedAt;

        // Act
        for (var i = 0; i < 4; i++)
        {
            await AnswerAsync(walk, HatidAnswer.More);
        }

        // Assert
        Assert.That((await RowAsync(walk)).ExpiresAt, Is.EqualTo(started + HatidTiming.LongestShare));
    }

    [Test]
    public async Task EndAll_stops_only_the_persons_own_shares()
    {
        // Arrange
        var first = await StartAsync();
        await StartAsync(ownerId: first.OwnerId);
        var other = await StartAsync();

        // Act
        var ended = await Hatid.EndAllAsync(first.OwnerId);

        // Assert
        Assert.That(ended, Is.EqualTo(2));
        Assert.That((await Hatid.ViewAsync(other.Id, null)).Value.Live, Is.Not.Null);
    }

    [TestCase(-1)]
    [TestCase(5.9)]
    public async Task Start_with_an_arrival_in_the_past_or_too_far_ahead_is_refused(double hours)
    {
        // Arrange
        var user = await AddUserAsync();

        // Act
        var result = await Hatid.StartAsync(user.Id, Request(SealedBox.RandomText(16), SealedBox.RandomText(32), hours));

        // Assert
        Assert.That(result.MessageKey, Is.EqualTo("hatid_error_arrive"));
    }

    [Test]
    public async Task Start_a_fourth_walk_is_refused_until_one_has_ended()
    {
        // Arrange
        var owner = (await AddUserAsync()).Id;
        var first = await StartAsync(ownerId: owner);
        await StartAsync(ownerId: owner);
        await StartAsync(ownerId: owner);

        // Act
        var fourth = await Hatid.StartAsync(owner, Request(SealedBox.RandomText(16), SealedBox.RandomText(32)));
        await Hatid.EndAsync(owner, first.Id, HatidEndReason.Arrived);
        var afterOneEnded = await Hatid.StartAsync(owner, Request(SealedBox.RandomText(16), SealedBox.RandomText(32)));

        // Assert
        Assert.That((fourth.Error, fourth.MessageKey), Is.EqualTo((ServiceError.Conflict, "hatid_error_many")));
        Assert.That(afterOneEnded.Succeeded, Is.True);
    }

    [Test]
    public async Task Start_many_at_the_same_moment_never_passes_the_limit()
    {
        // Arrange
        var owner = (await AddUserAsync()).Id;

        // Act: each start has its own database session, like separate requests.
        await Task.WhenAll(Enumerable.Range(0, 6).Select(async _ =>
        {
            await using var scope = App.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IHatidService>()
                .StartAsync(owner, Request(SealedBox.RandomText(16), SealedBox.RandomText(32)));
        }));

        // Assert
        Assert.That(await Db.HatidShares.CountAsync(s => s.OwnerId == owner), Is.InRange(1, 3));
    }

    private async Task<Walk> StartAsync(double arriveInHours = 1, Guid? ownerId = null)
    {
        var owner = ownerId ?? (await AddUserAsync()).Id;
        var (id, key) = (SealedBox.RandomText(16), SealedBox.RandomText(32));
        var started = await Hatid.StartAsync(owner, Request(id, key, arriveInHours));
        Assert.That(started.Succeeded, Is.True);
        return new Walk(owner, id, key, started.Value.Token);
    }

    private StartHatidRequest Request(string id, string key, double arriveInHours = 1)
    {
        var route = SealedBox.Seal(key, id, "route", Route);
        var name = SealedBox.Seal(key, id, "name", "Ana Reyes");
        return new StartHatidRequest
        {
            Id = id,
            ArriveBy = App.Clock.GetUtcNow().AddHours(arriveInHours).ToUnixTimeMilliseconds(),
            Route = new SealedRoute { Iv = route.Iv, Ct = route.Ct },
            Name = new SealedName { Iv = name.Iv, Ct = name.Ct }
        };
    }

    private Task<ServiceResult<HatidWalkerView>> SendAsync(Walk walk, int sequence)
    {
        var box = SealedBox.Seal(walk.Key, walk.Id, $"pos:{sequence}", Position);
        return Hatid.SavePositionAsync(walk.OwnerId, walk.Id, new HatidPositionRequest
        {
            Token = walk.Token, Sequence = sequence, Iv = box.Iv, Ct = box.Ct, StillSeconds = 0
        });
    }

    private Task<ServiceResult<HatidWalkerView>> AnswerAsync(Walk walk, HatidAnswer answer) =>
        Hatid.AnswerAsync(walk.OwnerId, walk.Id, new HatidAnswerRequest { Token = walk.Token, Action = answer });

    private Task<HatidShare> RowAsync(Walk walk) => Reload().HatidShares.AsNoTracking().SingleAsync(s => s.Id == walk.Id);
}
