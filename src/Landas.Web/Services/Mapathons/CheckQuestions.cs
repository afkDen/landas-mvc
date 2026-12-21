namespace Landas.Web.Services.Mapathons;

/// <summary>
/// The seven questions of a street check and the answers each one accepts. The words are in Resources:
/// <c>community_q_{question}</c> asks, <c>community_q_{question}_{answer}</c> names an answer and
/// <c>..._hint</c> explains it.
/// </summary>
public static class CheckQuestions
{
    /// <summary>Every question ends with this answer, so nobody is pushed to guess. It is never counted as verified.</summary>
    public const string Unsure = "unsure";

    private static readonly Dictionary<string, string[]> Choices = new()
    {
        ["sidewalk"] = ["both", "one_side", "none", Unsure],
        ["surface"] = ["smooth", "rough", "loose", Unsure],
        ["curbs"] = ["ramped", "high", "no_curbs", Unsure],
        ["ramps"] = ["no_steps", "ramp", "no_ramp", Unsure],
        ["crossings"] = ["signal", "marked", "none", Unsure],
        ["lighting"] = ["lit", "some", "dark", Unsure],
        ["obstacles"] = ["none", "fixed", "moving", Unsure]
    };

    /// <summary>The questions in the order they are asked.</summary>
    public static IReadOnlyList<string> Ids { get; } = [.. Choices.Keys];

    /// <summary>The answers to one question, or an empty list for a question that does not exist.</summary>
    public static IReadOnlyList<string> AnswersFor(string question) =>
        Choices.TryGetValue(question, out var answers) ? answers : [];

    public static bool IsAnswer(string question, string? answer) => answer is not null && AnswersFor(question).Contains(answer);

    /// <summary>Keeps only known questions with known answers. Anything else is dropped, never trusted.</summary>
    public static Dictionary<string, string> Clean(IReadOnlyDictionary<string, string>? raw) =>
        raw is null
            ? []
            : raw.Where(pair => IsAnswer(pair.Key, pair.Value)).ToDictionary(pair => pair.Key, pair => pair.Value);

    /// <summary>True when every question has a known answer.</summary>
    public static bool IsComplete(IReadOnlyDictionary<string, string> answers) =>
        Ids.All(question => answers.TryGetValue(question, out var answer) && IsAnswer(question, answer));
}
