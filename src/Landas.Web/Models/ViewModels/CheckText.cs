using Landas.Web.Models.Entities;
using Landas.Web.Services.Mapathons;

namespace Landas.Web.Models.ViewModels;

/// <summary>The text keys and icons for the questions of a street check and for the status of a street.</summary>
public static class CheckText
{
    private static readonly Dictionary<string, string> Icons = new()
    {
        ["sidewalk"] = "layer-street-details",
        ["surface"] = "hazard-broken-surface",
        ["curbs"] = "curb-ramp",
        ["ramps"] = "ramp",
        ["crossings"] = "crossing",
        ["lighting"] = "layer-lit-streets",
        ["obstacles"] = "hazard-blocked-sidewalk"
    };

    /// <summary>The whole question, "Is there a sidewalk along this street?".</summary>
    public static string Ask(string question) => $"community_q_{question}";

    /// <summary>One word for the topic, "Sidewalk".</summary>
    public static string Label(string question) => $"community_q_{question}_label";

    public static string Answer(string question, string answer) =>
        answer == CheckQuestions.Unsure ? "community_answer_unsure" : $"community_q_{question}_{answer}";

    public static string Hint(string question, string answer) =>
        answer == CheckQuestions.Unsure ? "community_answer_unsure_hint" : $"community_q_{question}_{answer}_hint";

    public static string Icon(string question) => Icons[question];

    /// <summary>A street's status in words.</summary>
    public static string StatusKey(this StreetTaskStatus status) => status switch
    {
        StreetTaskStatus.Open => "console_mapathon_open_label",
        StreetTaskStatus.One => "console_mapathon_one_label",
        StreetTaskStatus.Agreed => "console_mapathon_done_label",
        StreetTaskStatus.Disputed => "console_mapathon_disputed_label",
        _ => "mapathon_status_resolved"
    };
}
