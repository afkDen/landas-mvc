namespace Landas.Web.Models.Entities;

public enum WeatherMode
{
    Rain,
    Typhoon,
    Flood
}

/// <summary>A weather warning set by staff for an area until a given time.</summary>
public class WeatherNotice
{
    public Guid Id { get; set; }
    public string AreaCode { get; set; } = "";
    public Area? Area { get; set; }
    public WeatherMode Mode { get; set; }

    /// <summary>Where the warning comes from, such as "PAGASA".</summary>
    public string Source { get; set; } = "";
    public Guid? SetById { get; set; }
    public ApplicationUser? SetBy { get; set; }
    public DateTimeOffset Until { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public byte[] RowVersion { get; set; } = [];
}
