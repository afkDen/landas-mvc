using Landas.Web.Services.Mapathons;

namespace Landas.Tests.Mapathons;

public class CheckQuestionsTests
{
    [Test]
    public void There_are_seven_questions_and_each_ends_with_not_sure()
    {
        // Act and assert
        Assert.That(CheckQuestions.Ids, Has.Count.EqualTo(7));
        foreach (var question in CheckQuestions.Ids)
        {
            Assert.That(CheckQuestions.AnswersFor(question)[^1], Is.EqualTo(CheckQuestions.Unsure), question);
        }
    }

    [Test]
    public void Unknown_questions_and_answers_are_dropped()
    {
        // Arrange
        var raw = new Dictionary<string, string>
        {
            ["sidewalk"] = "both", ["lighting"] = "bright", ["weather"] = "sunny", ["curbs"] = ""
        };

        // Act
        var clean = CheckQuestions.Clean(raw);

        // Assert
        Assert.That(clean, Is.EquivalentTo(new Dictionary<string, string> { ["sidewalk"] = "both" }));
        Assert.That(CheckQuestions.Clean(null), Is.Empty);
    }

    [Test]
    public void A_check_is_complete_only_when_all_seven_questions_have_a_known_answer()
    {
        // Act
        var all = CheckQuestions.Ids.ToDictionary(question => question, question => CheckQuestions.AnswersFor(question)[0]);

        // Assert
        Assert.That(CheckQuestions.IsComplete(all), Is.True);
        all.Remove("ramps");
        Assert.That(CheckQuestions.IsComplete(all), Is.False);
        all["ramps"] = "steep";
        Assert.That(CheckQuestions.IsComplete(all), Is.False);
    }
}
