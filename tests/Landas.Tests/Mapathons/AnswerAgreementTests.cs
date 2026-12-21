using Landas.Web.Models.Entities;
using Landas.Web.Services.Mapathons;

namespace Landas.Tests.Mapathons;

public class AnswerAgreementTests
{
    private static readonly IReadOnlyDictionary<string, string> First = new Dictionary<string, string>
    {
        ["sidewalk"] = "both", ["surface"] = "smooth", ["lighting"] = "lit", ["crossings"] = "unsure"
    };

    private static IReadOnlyDictionary<string, string> Answers(params (string Question, string Answer)[] pairs) =>
        pairs.ToDictionary(p => p.Question, p => p.Answer);

    [Test]
    public void The_same_answers_are_verified_and_not_sure_is_neither_verified_nor_a_disagreement()
    {
        // Arrange
        var second = Answers(("sidewalk", "both"), ("surface", "smooth"), ("lighting", "lit"), ("crossings", "signal"));

        // Act
        var comparison = AnswerAgreement.Compare(First, second);

        // Assert
        Assert.That(comparison.Conflicts, Is.Empty);
        Assert.That(comparison.Agreed.Keys, Is.EquivalentTo(new[] { "sidewalk", "surface", "lighting" }));
        Assert.That(AnswerAgreement.StatusAfter([First, second]), Is.EqualTo(StreetTaskStatus.Agreed));
    }

    [Test]
    public void Two_different_definite_answers_are_a_disagreement_in_the_order_asked()
    {
        // Arrange
        var second = Answers(("lighting", "dark"), ("sidewalk", "none"), ("surface", "smooth"));

        // Act
        var comparison = AnswerAgreement.Compare(First, second);

        // Assert
        Assert.That(comparison.Conflicts, Is.EqualTo(new[] { "sidewalk", "lighting" }));
        Assert.That(AnswerAgreement.StatusAfter([First, second]), Is.EqualTo(StreetTaskStatus.Disputed));
    }

    [Test]
    public void A_question_only_one_person_answered_is_left_unverified()
    {
        // Arrange
        var second = Answers(("sidewalk", "both"));

        // Act
        var comparison = AnswerAgreement.Compare(First, second);

        // Assert
        Assert.That(comparison.Agreed.Keys, Is.EquivalentTo(new[] { "sidewalk" }));
        Assert.That(comparison.Conflicts, Is.Empty);
    }

    [Test]
    public void The_status_follows_how_many_people_have_checked()
    {
        // Act
        var other = Answers(("sidewalk", "none"));

        // Assert
        Assert.That(AnswerAgreement.StatusAfter([]), Is.EqualTo(StreetTaskStatus.Open));
        Assert.That(AnswerAgreement.StatusAfter([First]), Is.EqualTo(StreetTaskStatus.One));
        Assert.That(AnswerAgreement.StatusAfter([First, other]), Is.EqualTo(StreetTaskStatus.Disputed));
        Assert.That(AnswerAgreement.StatusAfter([First, other], decided: true), Is.EqualTo(StreetTaskStatus.Resolved));
    }

    [Test]
    public void A_third_person_never_changes_the_outcome()
    {
        // Act
        var other = Answers(("sidewalk", "none"));

        // Assert
        Assert.That(AnswerAgreement.StatusAfter([First, other, First]), Is.EqualTo(StreetTaskStatus.Disputed));
    }

    [Test]
    public void Only_agreed_and_resolved_streets_are_done()
    {
        // Act and assert
        Assert.That(AnswerAgreement.IsDone(StreetTaskStatus.Agreed), Is.True);
        Assert.That(AnswerAgreement.IsDone(StreetTaskStatus.Resolved), Is.True);
        Assert.That(AnswerAgreement.IsDone(StreetTaskStatus.Open), Is.False);
        Assert.That(AnswerAgreement.IsDone(StreetTaskStatus.One), Is.False);
        Assert.That(AnswerAgreement.IsDone(StreetTaskStatus.Disputed), Is.False);
    }

    [Test]
    public void A_decision_names_one_of_the_two_answers_for_every_disagreement_and_nothing_else()
    {
        // Act
        var second = Answers(("sidewalk", "none"), ("surface", "smooth"), ("lighting", "dark"));

        // Assert
        Assert.That(AnswerAgreement.DecisionFits([First, second], Answers(("sidewalk", "none"), ("lighting", "unsure"))), Is.True);
        Assert.That(AnswerAgreement.DecisionFits([First, second], Answers(("sidewalk", "both"), ("lighting", "dark"))), Is.True);
        Assert.That(AnswerAgreement.DecisionFits([First, second], Answers(("sidewalk", "one_side"), ("lighting", "lit"))), Is.False, "nobody gave that answer");
        Assert.That(AnswerAgreement.DecisionFits([First, second], Answers(("sidewalk", "none"))), Is.False, "every disagreement needs a decision");
        Assert.That(AnswerAgreement.DecisionFits([First, second], Answers(("sidewalk", "none"), ("lighting", "lit"), ("surface", "rough"))), Is.False, "nothing else may change");
        Assert.That(AnswerAgreement.DecisionFits([First, First], Answers(("sidewalk", "both"))), Is.False, "nothing to decide");
        Assert.That(AnswerAgreement.DecisionFits([First], Answers(("sidewalk", "both"))), Is.False, "one check is not enough");
    }

    [Test]
    public void The_verified_answers_are_what_they_agreed_on_plus_the_decision()
    {
        // Arrange
        var second = Answers(("sidewalk", "none"), ("surface", "smooth"), ("lighting", "dark"));
        var decision = Answers(("sidewalk", "none"), ("lighting", "unsure"));

        // Act
        var verified = AnswerAgreement.FinalAnswers([First, second], decision);

        // Assert
        Assert.That(verified, Is.EquivalentTo(new Dictionary<string, string> { ["surface"] = "smooth", ["sidewalk"] = "none" }));
    }

    [Test]
    public void A_decision_cannot_add_an_answer_nobody_gave()
    {
        // Arrange
        var second = Answers(("sidewalk", "none"));

        // Act
        var verified = AnswerAgreement.FinalAnswers([First, second], Answers(("sidewalk", "one_side")));

        // Assert
        Assert.That(verified, Is.Empty);
    }

    [Test]
    public void One_check_has_no_verified_answers()
    {
        // Act and assert
        Assert.That(AnswerAgreement.FinalAnswers([First]), Is.Empty);
    }
}
