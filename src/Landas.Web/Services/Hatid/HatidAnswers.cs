using System.Text.Json.Serialization;
using Landas.Web.Models.Entities;

namespace Landas.Web.Services.Hatid;

/// <param name="Token">Lets this phone send updates. Shown once; only its hash is stored.</param>
public sealed record HatidStarted(
    string Id,
    string Token,
    [property: JsonPropertyName("expires_at")] long ExpiresAt,
    [property: JsonPropertyName("grace_s")] int GraceSeconds);

/// <summary>What the walker's phone hears back after each update.</summary>
/// <param name="Stale">True when the server already had a newer position and ignored this one.</param>
public sealed record HatidWalkerView(
    HatidAlert? Ask,
    [property: JsonPropertyName("tell_at")] long? TellAt,
    bool Told,
    int Viewers,
    [property: JsonPropertyName("deadline_at")] long DeadlineAt,
    [property: JsonPropertyName("expires_at")] long ExpiresAt,
    [property: JsonPropertyName("seq")] int Sequence,
    bool Stale);

/// <summary>What the link shows: either a walk in progress or how it ended, never both.</summary>
public sealed record HatidLink(HatidViewerView? Live, HatidEndedView? Ended);

/// <summary>A walk in progress. The position and route are still encrypted.</summary>
public sealed record HatidViewerView(
    [property: JsonPropertyName("seq")] int Sequence,
    HatidPosition? Pos,
    string? Route,
    [property: JsonPropertyName("deadline_at")] long DeadlineAt,
    [property: JsonPropertyName("grace_s")] int GraceSeconds,
    [property: JsonPropertyName("beat_at")] long? BeatAt,
    HatidAlert? Alert,
    [property: JsonPropertyName("expires_at")] long ExpiresAt);

public sealed record HatidPosition(string Iv, string Ct);

/// <summary>All that is left after the end: why, when, and the encrypted name.</summary>
public sealed record HatidEndedView(HatidEndReason Reason, long At, string? Name);
