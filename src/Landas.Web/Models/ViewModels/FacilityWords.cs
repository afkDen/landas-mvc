using Landas.Web.Localization;
using Landas.Web.Models.Entities;
using Landas.Web.Services.Stations;
using Microsoft.Extensions.Localization;

namespace Landas.Web.Models.ViewModels;

/// <summary>Plain words, icons and colours for station facilities, shared by the station pages.</summary>
public static class FacilityWords
{
    public static string KindKey(FacilityKind kind) => kind switch
    {
        FacilityKind.Elevator => "station_facility_elevator",
        FacilityKind.Escalator => "station_facility_escalator",
        FacilityKind.Ramp => "station_facility_ramp",
        _ => "station_facility_toilet"
    };

    public static string Icon(FacilityKind kind) => kind.ToString().ToLowerInvariant();

    public static string? Tone(FacilityState state) => state switch
    {
        FacilityState.Working => "jade",
        FacilityState.NotWorking or FacilityState.ClosedForRepairs => "warn",
        _ => null
    };

    /// <summary>"Elevator 2 · Northbound side"</summary>
    public static string Name(FacilityView facility, IStringLocalizer text)
    {
        var name = $"{text[KindKey(facility.Kind)]} {facility.Key.Split('-')[^1]}";
        return facility.Label is null ? name : $"{name} · {facility.Label}";
    }

    public static string State(FacilityView facility, IStringLocalizer text) => facility.State switch
    {
        FacilityState.Working => text["station_status_working"],
        FacilityState.NotWorking => text["station_status_not_working"],
        FacilityState.ClosedForRepairs => text["station_status_closed", new { date = facility.PlannedUntil!.Value.ToPhilippineDate() }],
        FacilityState.NotCheckedToday => text["station_status_stale"],
        _ => text["station_status_unknown"]
    };

    /// <summary>One line about a whole station: problems first, then what nobody has checked today.</summary>
    public static (string Words, string? Tone) Summary(IReadOnlyList<FacilityView> facilities, IStringLocalizer text)
    {
        if (facilities.Count == 0)
        {
            return (text["venue_station_nothing"], null);
        }

        var problems = facilities.Count(f => f.State is FacilityState.NotWorking or FacilityState.ClosedForRepairs);
        if (problems > 0)
        {
            return (text["venue_station_problems", new { count = problems }], "warn");
        }

        var notChecked = facilities.Count(f => f.State != FacilityState.Working);
        return notChecked > 0
            ? (text["venue_station_unchecked", new { count = notChecked }], null)
            : (text["venue_station_working"], "jade");
    }
}
