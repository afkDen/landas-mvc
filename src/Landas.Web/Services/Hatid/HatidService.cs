using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Landas.Web.Data;
using Landas.Web.Models.Entities;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace Landas.Web.Services.Hatid;

public partial class HatidService(ApplicationDbContext db, TimeProvider time) : IHatidService
{
    private const string NotShared = "hatid_viewer_ended_title";
    private const int MostViewers = 20;

    /// <summary>Enough for a phone that lost an earlier walk. More would only fill the table.</summary>
    public const int MostShares = 3;

    public async Task<ServiceResult<HatidStarted>> StartAsync(
        Guid ownerId, StartHatidRequest request, CancellationToken cancellationToken = default)
    {
        var now = time.GetUtcNow();
        var arriveBy = DateTimeOffset.FromUnixTimeMilliseconds(request.ArriveBy);
        if (arriveBy < now.AddMinutes(1) || arriveBy > now + HatidTiming.LongestShare - TimeSpan.FromMinutes(30))
        {
            return ServiceResult<HatidStarted>.Invalid(nameof(request.ArriveBy), "hatid_error_arrive");
        }

        // People may still be reading how an ended walk with this id went, so ids are never used twice.
        var taken = await db.HatidShares.AnyAsync(s => s.Id == request.Id, cancellationToken)
            || await db.HatidEnded.AnyAsync(e => e.Id == request.Id, cancellationToken);
        if (taken)
        {
            return ServiceResult<HatidStarted>.Fail(ServiceError.Conflict, "hatid_start_error");
        }

        var token = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var share = new HatidShare
        {
            Id = request.Id,
            OwnerId = ownerId,
            WriteTokenHash = Hash(token),
            RouteCiphertext = request.Route!.Packed,
            NameCiphertext = request.Name?.Packed,
            DeadlineAt = arriveBy,
            GraceSeconds = request.GraceSeconds,
            BeatAt = now,
            CreatedAt = now,
            UpdatedAt = now,
            ExpiresAt = HatidTiming.ExpiryFor(now, arriveBy, request.GraceSeconds)
        };
        var added = await AddWithinLimitAsync(share, now, cancellationToken);
        return added.Succeeded
            ? ServiceResult<HatidStarted>.Ok(new HatidStarted(
                share.Id, token, share.ExpiresAt.ToUnixTimeMilliseconds(), share.GraceSeconds))
            : ServiceResult<HatidStarted>.Fail(added.Error, added.MessageKey!);
    }

    /// <summary>Counts and saves in one serializable transaction, so walks started at the same moment count each other.</summary>
    private async Task<ServiceResult> AddWithinLimitAsync(HatidShare share, DateTimeOffset now, CancellationToken cancellationToken)
    {
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
            if (await db.HatidShares.CountAsync(s => s.OwnerId == share.OwnerId && s.ExpiresAt > now, cancellationToken) >= MostShares)
            {
                return ServiceResult.Fail(ServiceError.Conflict, "hatid_error_many");
            }

            db.HatidShares.Add(share);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return ServiceResult.Ok();
        }
        catch (Exception error) when (SqlErrors.IsDeadlock(error))
        {
            return ServiceResult.Fail(ServiceError.Conflict, "hatid_start_error");
        }
    }

    public async Task<ServiceResult<HatidWalkerView>> SavePositionAsync(
        Guid ownerId, string id, HatidPositionRequest request, CancellationToken cancellationToken = default)
    {
        var now = time.GetUtcNow();
        var stillFrom = StillFrom(request.StillSeconds, now);

        // One UPDATE that also checks the number, so two messages arriving together cannot swap places.
        var saved = await Writable(ownerId, id, request.Token)
            .Where(s => s.LastSequence < request.Sequence)
            .ExecuteUpdateAsync(set => set
                .SetProperty(s => s.Ciphertext, request.Ct)
                .SetProperty(s => s.Iv, request.Iv)
                .SetProperty(s => s.LastSequence, request.Sequence)
                .SetProperty(s => s.BeatAt, now)
                .SetProperty(s => s.UpdatedAt, now)
                .SetProperty(s => s.StillSince, s => stillFrom == null ? null : s.StillSince ?? stillFrom),
                cancellationToken);
        return await WalkerViewAsync(ownerId, id, request.Token, stale: saved == 0, cancellationToken);
    }

    public async Task<ServiceResult<HatidWalkerView>> SaveBeatAsync(
        Guid ownerId, string id, HatidBeatRequest request, CancellationToken cancellationToken = default)
    {
        var now = time.GetUtcNow();
        var stillFrom = StillFrom(request.StillSeconds, now);
        await Writable(ownerId, id, request.Token).ExecuteUpdateAsync(set => set
            .SetProperty(s => s.BeatAt, now)
            .SetProperty(s => s.StillSince, s => stillFrom == null ? null : s.StillSince ?? stillFrom),
            cancellationToken);
        return await WalkerViewAsync(ownerId, id, request.Token, stale: false, cancellationToken);
    }

    public async Task<ServiceResult<HatidWalkerView>> AnswerAsync(
        Guid ownerId, string id, HatidAnswerRequest request, CancellationToken cancellationToken = default)
    {
        var now = time.GetUtcNow();
        var writable = Writable(ownerId, id, request.Token);
        var share = await writable.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (share is null)
        {
            return ServiceResult<HatidWalkerView>.Fail(ServiceError.NotFound, NotShared);
        }

        if (request.Action == HatidAnswer.Tell)
        {
            var late = HatidTiming.CheckIn(share, now).Ask == HatidAlert.Overdue;
            await writable.ExecuteUpdateAsync(set => set
                .SetProperty(s => s.OverdueToldAt, s => late ? now : s.OverdueToldAt)
                .SetProperty(s => s.StopToldAt, s => late ? s.StopToldAt : now), cancellationToken);
        }
        else
        {
            var deadline = share.DeadlineAt ?? share.ExpiresAt;
            var expires = share.ExpiresAt;
            if (request.Action == HatidAnswer.More)
            {
                deadline = (deadline > now ? deadline : now) + HatidTiming.Snooze;
                var later = HatidTiming.ExpiryFor(share.CreatedAt, deadline, share.GraceSeconds);
                expires = later > expires ? later : expires;
            }

            await writable.ExecuteUpdateAsync(set => set
                .SetProperty(s => s.SnoozeUntil, now + HatidTiming.Snooze)
                .SetProperty(s => s.StillSince, (DateTimeOffset?)null)
                .SetProperty(s => s.DeadlineAt, deadline)
                .SetProperty(s => s.ExpiresAt, expires), cancellationToken);
        }

        return await WalkerViewAsync(ownerId, id, request.Token, stale: false, cancellationToken);
    }

    public async Task<ServiceResult> EndAsync(
        Guid ownerId, string id, HatidEndReason reason, CancellationToken cancellationToken = default)
    {
        var now = time.GetUtcNow();
        var ended = await EndRowAsync(
            db.HatidShares.Where(s => s.Id == id && s.OwnerId == ownerId && s.ExpiresAt > now), reason, now, cancellationToken);
        return ended ? ServiceResult.Ok() : ServiceResult.Fail(ServiceError.NotFound, NotShared);
    }

    public async Task<int> EndAllAsync(Guid ownerId, CancellationToken cancellationToken = default)
    {
        var now = time.GetUtcNow();
        var ids = await db.HatidShares.Where(s => s.OwnerId == ownerId && s.ExpiresAt > now)
            .Select(s => s.Id)
            .ToListAsync(cancellationToken);
        var ended = 0;
        foreach (var id in ids)
        {
            var result = await EndAsync(ownerId, id, HatidEndReason.Stopped, cancellationToken);
            ended += result.Succeeded ? 1 : 0;
        }

        return ended;
    }

    public async Task<ServiceResult<HatidLink>> ViewAsync(string id, string? viewer, CancellationToken cancellationToken = default)
    {
        var now = time.GetUtcNow();
        var share = await db.HatidShares.SingleOrDefaultAsync(s => s.Id == id, cancellationToken);
        if (share is null || share.ExpiresAt <= now)
        {
            var ended = share is null
                ? await EndedNoteAsync(id, now, cancellationToken)
                : new HatidEndedView(HatidEndReason.Expired, share.ExpiresAt.ToUnixTimeMilliseconds(), share.NameCiphertext);
            return ended is null
                ? ServiceResult<HatidLink>.Fail(ServiceError.NotFound, NotShared)
                : ServiceResult<HatidLink>.Ok(new HatidLink(null, ended));
        }

        await CountViewerAsync(share, viewer, cancellationToken);
        return ServiceResult<HatidLink>.Ok(new HatidLink(new HatidViewerView(
            share.LastSequence,
            share is { Iv: { } iv, Ciphertext: { } ct } ? new HatidPosition(iv, ct) : null,
            share.RouteCiphertext,
            (share.DeadlineAt ?? share.ExpiresAt).ToUnixTimeMilliseconds(),
            share.GraceSeconds,
            share.BeatAt?.ToUnixTimeMilliseconds(),
            HatidTiming.CheckIn(share, now).Alert,
            share.ExpiresAt.ToUnixTimeMilliseconds()), null));
    }

    public async Task RemoveExpiredAsync(CancellationToken cancellationToken = default)
    {
        var now = time.GetUtcNow();
        var expired = await db.HatidShares.Where(s => s.ExpiresAt <= now)
            .Select(s => new { s.Id, s.ExpiresAt })
            .ToListAsync(cancellationToken);
        foreach (var share in expired)
        {
            await EndRowAsync(
                db.HatidShares.Where(s => s.Id == share.Id && s.ExpiresAt <= now), HatidEndReason.Expired, share.ExpiresAt, cancellationToken);
        }

        await db.HatidEnded.Where(e => e.PurgeAt <= now).ExecuteDeleteAsync(cancellationToken);
    }

    /// <summary>The owner's own running share, when the phone also sent the right token.</summary>
    private IQueryable<HatidShare> Writable(Guid ownerId, string id, string token)
    {
        var now = time.GetUtcNow();
        var hash = Hash(token);
        return db.HatidShares.Where(s => s.Id == id && s.OwnerId == ownerId && s.WriteTokenHash == hash && s.ExpiresAt > now);
    }

    private async Task<ServiceResult<HatidWalkerView>> WalkerViewAsync(
        Guid ownerId, string id, string token, bool stale, CancellationToken cancellationToken)
    {
        var share = await Writable(ownerId, id, token).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (share is null)
        {
            return ServiceResult<HatidWalkerView>.Fail(ServiceError.NotFound, NotShared);
        }

        var checkIn = HatidTiming.CheckIn(share, time.GetUtcNow());
        return ServiceResult<HatidWalkerView>.Ok(new HatidWalkerView(
            checkIn.Ask,
            checkIn.TellAt?.ToUnixTimeMilliseconds(),
            checkIn.Alert is not null,
            share.Viewers.Count,
            (share.DeadlineAt ?? share.ExpiresAt).ToUnixTimeMilliseconds(),
            share.ExpiresAt.ToUnixTimeMilliseconds(),
            share.LastSequence,
            stale));
    }

    /// <summary>Deletes one share (its position and route go with it) and keeps the note, both or neither.</summary>
    private async Task<bool> EndRowAsync(
        IQueryable<HatidShare> one, HatidEndReason reason, DateTimeOffset endedAt, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var share = await one.Select(s => new { s.Id, s.NameCiphertext }).SingleOrDefaultAsync(cancellationToken);
        if (share is null || await one.ExecuteDeleteAsync(cancellationToken) == 0)
        {
            return false;
        }

        db.HatidEnded.Add(new HatidEnded
        {
            Id = share.Id,
            Reason = reason,
            EndedAt = endedAt,
            NameCiphertext = share.NameCiphertext,
            PurgeAt = endedAt + HatidTiming.EndedNote
        });
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private async Task<HatidEndedView?> EndedNoteAsync(string id, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var note = await db.HatidEnded.AsNoTracking().SingleOrDefaultAsync(e => e.Id == id && e.PurgeAt > now, cancellationToken);
        return note is null ? null : new HatidEndedView(note.Reason, note.EndedAt.ToUnixTimeMilliseconds(), note.NameCiphertext);
    }

    /// <summary>Remembers a short hash, so the same browser is counted once and cannot be recognised in another share.</summary>
    private async Task CountViewerAsync(HatidShare share, string? viewer, CancellationToken cancellationToken)
    {
        if (viewer is null || !ViewerId().IsMatch(viewer) || share.Viewers.Count >= MostViewers)
        {
            return;
        }

        var hash = Hash($"{share.Id}:{viewer}")[..12];
        if (share.Viewers.Contains(hash))
        {
            return;
        }

        share.Viewers.Add(hash);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            // A position arrived at the same moment. This browser asks again in seconds and is counted then.
        }
    }

    /// <summary>Null when the phone moved, stood still only briefly, or does not know.</summary>
    private static DateTimeOffset? StillFrom(int? seconds, DateTimeOffset now) =>
        seconds is { } still && still >= HatidTiming.ShortStop.TotalSeconds ? now.AddSeconds(-still) : null;

    /// <summary>A plain SHA-256 is enough: the token is 32 random bytes, not something a person chose.</summary>
    private static string Hash(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    [GeneratedRegex(HatidText.Id)]
    private static partial Regex ViewerId();
}
