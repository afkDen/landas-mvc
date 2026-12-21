using Landas.Web.Models.Entities;
using Microsoft.Extensions.Localization;

namespace Landas.Web.Services.Walkers;

/// <summary>One limit in plain words: what it is, its value, and where it comes from (shown behind "Why?").</summary>
public record LimitLine(string Icon, string Title, string Value, string Source);

/// <summary>Writes limits in words for a page, in the language of the request.</summary>
public static class LimitWords
{
    public static IReadOnlyList<LimitLine> Lines(WalkingBase walkingBase, WalkingLimits limits, IStringLocalizer text)
    {
        var ready = WalkingStandards.For(walkingBase);
        var normal = ready.Limits;
        var none = text["atlas_needs_unlimited"].Value;
        return
        [
            new("steps", text["atlas_needs_stairs"],
                text[limits.StairsAllowed ? "atlas_needs_allowed" : "atlas_needs_avoid"],
                Source(limits.StairsAllowed == normal.StairsAllowed, ready.Stairs, text)),
            new("ramp", text["atlas_needs_slope"],
                limits.MaxInclinePermille is { } rise ? text["atlas_needs_rise", new { rise = rise / 10.0 }] : none,
                Source(limits.MaxInclinePermille == normal.MaxInclinePermille, ready.Incline, text)),
            new("lanes", text["atlas_needs_width"],
                limits.MinWidthCm is { } width ? text["atlas_needs_cm", new { length = width }] : none,
                Source(limits.MinWidthCm == normal.MinWidthCm, ready.Width, text)),
            new("curb-high", text["atlas_needs_curb"],
                limits.MaxKerbMm is { } kerb ? text["atlas_needs_cm", new { length = kerb / 10.0 }] : none,
                Source(limits.MaxKerbMm == normal.MaxKerbMm, ready.Kerb, text)),
            new("profile-standard", text["atlas_needs_speed"],
                text["atlas_needs_pace", new { speed = limits.SpeedMps }],
                Source(Math.Abs(limits.SpeedMps - normal.SpeedMps) < 0.0001, ready.Speed, text))
        ];
    }

    private static string Source(bool isReadyMade, LimitSource source, IStringLocalizer text)
    {
        if (!isReadyMade)
        {
            return text["needs_personal"];
        }

        var name = text[source.NameKey].Value;
        return source.Page is { } page ? text["needs_page", new { source = name, page }] : name;
    }
}
