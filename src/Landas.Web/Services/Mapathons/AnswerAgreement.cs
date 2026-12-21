using Landas.Web.Models.Entities;

namespace Landas.Web.Services.Mapathons;

/// <summary>What two people's answers about a street mean together.</summary>
/// <param name="Conflicts">Questions where two definite answers differ, in the order they are asked.</param>
/// <param name="Agreed">Questions both people answered the same way. "Not sure" never counts.</param>
public sealed record Comparison(IReadOnlyList<string> Conflicts, IReadOnlyDictionary<string, string> Agreed);

/// <summary>
/// The agreement rules. Two people check every street:
/// the same answer is verified; "not sure" from either side leaves that question unverified and nobody has to decide;
/// different answers send the street to a moderator, who picks one of the two answers or leaves the question unverified.
/// A third person never changes the outcome: only the first two checks count.
/// </summary>
public static class AnswerAgreement
{
    public const int PeoplePerStreet = 2;

    public static Comparison Compare(IReadOnlyDictionary<string, string> first, IReadOnlyDictionary<string, string> second)
    {
        var conflicts = new List<string>();
        var agreed = new Dictionary<string, string>();
        foreach (var question in CheckQuestions.Ids)
        {
            if (!first.TryGetValue(question, out var a) || !second.TryGetValue(question, out var b)
                || a == CheckQuestions.Unsure || b == CheckQuestions.Unsure)
            {
                continue;
            }

            if (a == b)
            {
                agreed[question] = a;
            }
            else
            {
                conflicts.Add(question);
            }
        }

        return new Comparison(conflicts, agreed);
    }

    /// <summary>The status after these checks (oldest first). A moderator's decision settles a dispute for good.</summary>
    public static StreetTaskStatus StatusAfter(IReadOnlyList<IReadOnlyDictionary<string, string>> checks, bool decided = false)
    {
        if (decided)
        {
            return StreetTaskStatus.Resolved;
        }

        return checks.Count switch
        {
            0 => StreetTaskStatus.Open,
            1 => StreetTaskStatus.One,
            _ => Compare(checks[0], checks[1]).Conflicts.Count > 0 ? StreetTaskStatus.Disputed : StreetTaskStatus.Agreed
        };
    }

    /// <summary>True when two people have answered and nothing is left to decide.</summary>
    public static bool IsDone(StreetTaskStatus status) => status is StreetTaskStatus.Agreed or StreetTaskStatus.Resolved;

    /// <summary>
    /// The verified answers: what both people agreed on, plus the moderator's choice for each question they disagreed on.
    /// A decision can only name one of the two answers given. Anything else is ignored.
    /// </summary>
    public static Dictionary<string, string> FinalAnswers(
        IReadOnlyList<IReadOnlyDictionary<string, string>> checks, IReadOnlyDictionary<string, string>? decision = null)
    {
        if (checks.Count < PeoplePerStreet)
        {
            return [];
        }

        var comparison = Compare(checks[0], checks[1]);
        var verified = new Dictionary<string, string>(comparison.Agreed);
        if (decision is null)
        {
            return verified;
        }

        foreach (var question in comparison.Conflicts)
        {
            if (decision.TryGetValue(question, out var pick) && pick != CheckQuestions.Unsure
                && (pick == checks[0][question] || pick == checks[1][question]))
            {
                verified[question] = pick;
            }
        }

        return verified;
    }

    /// <summary>
    /// True when the decision answers exactly the disputed questions, each with one of the two given answers or with
    /// "not sure" to leave it unverified.
    /// </summary>
    public static bool DecisionFits(
        IReadOnlyList<IReadOnlyDictionary<string, string>> checks, IReadOnlyDictionary<string, string> decision)
    {
        if (checks.Count < PeoplePerStreet)
        {
            return false;
        }

        var conflicts = Compare(checks[0], checks[1]).Conflicts;
        if (conflicts.Count == 0 || decision.Count != conflicts.Count || !conflicts.All(decision.ContainsKey))
        {
            return false;
        }

        return conflicts.All(question =>
            decision[question] == CheckQuestions.Unsure
            || decision[question] == checks[0][question]
            || decision[question] == checks[1][question]);
    }
}
