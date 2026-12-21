using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Landas.Web.Services.Hatid;

/// <summary>The shapes of ids and secrets. All are random bytes written as letters, digits, "-" and "_".</summary>
public static class HatidText
{
    public const string Id = @"^[A-Za-z0-9_-]{22}\z";
    public const string Token = @"^[A-Za-z0-9_-]{43}\z";
    public const string Iv = @"^[A-Za-z0-9_-]{16}\z";
    public const string Letters = @"^[A-Za-z0-9_-]+\z";
}

/// <summary>Something the walker's phone encrypted. The server only passes it on.</summary>
public class SealedRoute
{
    [Required, RegularExpression(HatidText.Iv)]
    public string Iv { get; set; } = "";

    [Required, StringLength(43_900), RegularExpression(HatidText.Letters)]
    public string Ct { get; set; } = "";

    public string Packed => $"{Iv}.{Ct}";
}

public class SealedName
{
    [Required, RegularExpression(HatidText.Iv)]
    public string Iv { get; set; } = "";

    [Required, StringLength(560), RegularExpression(HatidText.Letters)]
    public string Ct { get; set; } = "";

    public string Packed => $"{Iv}.{Ct}";
}

public class StartHatidRequest
{
    /// <summary>Picked by the phone, because the route is sealed for this id before it is sent.</summary>
    [Required, RegularExpression(HatidText.Id)]
    public string Id { get; set; } = "";

    /// <summary>Milliseconds since 1970, like every time in this API.</summary>
    [JsonPropertyName("arrive_by"), Range(0, 253_402_300_799_999)]
    public long ArriveBy { get; set; }

    [JsonPropertyName("grace_s"), Range(300, 3600)]
    public int GraceSeconds { get; set; } = HatidTiming.DefaultGraceSeconds;

    [Required]
    public SealedRoute? Route { get; set; }

    /// <summary>The walker's name on its own, so the link can still say who arrived after the route is deleted.</summary>
    public SealedName? Name { get; set; }
}

public class HatidBeatRequest
{
    [Required, RegularExpression(HatidText.Token)]
    public string Token { get; set; } = "";

    /// <summary>Seconds the phone has stood still, or null when it does not know where it is.</summary>
    [JsonPropertyName("still_s"), Range(0, 3600)]
    public int? StillSeconds { get; set; }
}

public class HatidPositionRequest : HatidBeatRequest
{
    /// <summary>Goes up by one with each position, so an old one can never replace a newer one.</summary>
    [JsonPropertyName("seq"), Range(1, int.MaxValue)]
    public int Sequence { get; set; }

    [Required, RegularExpression(HatidText.Iv)]
    public string Iv { get; set; } = "";

    [Required, StringLength(2800), RegularExpression(HatidText.Letters)]
    public string Ct { get; set; } = "";
}

/// <summary>What the walker says to "Are you OK?".</summary>
public enum HatidAnswer
{
    Ok,

    /// <summary>Adds 15 minutes.</summary>
    More,

    /// <summary>Tell my contacts now.</summary>
    Tell
}

public class HatidAnswerRequest
{
    [Required, RegularExpression(HatidText.Token)]
    public string Token { get; set; } = "";

    [Required]
    public HatidAnswer? Action { get; set; }
}

public class EndHatidRequest
{
    /// <summary>"arrived" or "stopped".</summary>
    [Required, RegularExpression(@"^(arrived|stopped)\z")]
    public string Reason { get; set; } = "";
}
