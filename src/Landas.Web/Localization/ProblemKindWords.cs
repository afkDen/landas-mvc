using Landas.Web.Models.Entities;

namespace Landas.Web.Localization;

/// <summary>Problem kinds are edited by admins, so their words are in the database in both languages.</summary>
public static class ProblemKindWords
{
    public static string Name(this ProblemKind kind) => TranslationFiles.IsFilipino ? kind.NameFil : kind.NameEn;

    public static string Hint(this ProblemKind kind) => TranslationFiles.IsFilipino ? kind.HintFil : kind.HintEn;
}
