using InglesMaster.Core;

namespace InglesMaster.Tests;

public class StudyPlanTests
{
    private static readonly DateOnly Today = new(2026, 1, 10);

    [Theory]
    [InlineData("A1", 20, 70)]
    [InlineData("A2", 20, 100)]
    [InlineData("B1", 20, 140)]
    [InlineData("B2", 40, 270)]
    [InlineData("C1", 20, 270)]
    public void EachLevelHasItsReadingsAndCoversEveryGeoFlixTopic(string level, int readings, int minimumWords)
    {
        var lessons = StudyPlan.For(level, level);

        Assert.Equal(readings, lessons.Count);
        Assert.Equal(Enumerable.Range(0, readings).Select(i => (i / 5 + 1, i % 5 + 1)), lessons.Select(l => (l.Week, l.Day)));
        Assert.All(lessons, l =>
        {
            Assert.Equal(4, l.Parts.Count);
            Assert.True(l.WordCount >= minimumWords, $"{l.Title}: {l.WordCount} palabras");
            Assert.Equal(6, l.Vocabulary.Count);
        });

    }

    // B2 y C1 recorren los temas entre los dos; cada nivel anterior, por sí solo.
    [Theory]
    [InlineData("A1", "A1")]
    [InlineData("A2", "A2")]
    [InlineData("B1", "B1")]
    [InlineData("B2", "C1")]
    public void CoversEveryGeoFlixTopicOfGeotechnicsTwoAndThree(string from, string to)
    {
        var topics = StudyPlan.For(from, to).Select(l => l.Topic).Distinct().ToList();

        Assert.Equal(7, topics.Count(t => t.StartsWith("Geotecnia II · ")));
        Assert.Equal(6, topics.Count(t => t.StartsWith("Geotecnia III · ")));
    }

    [Fact]
    public void APlanGoesFromTheCurrentLevelToTheWantedOne()
    {
        var plan = StudyPlan.For("A1", "B2");

        Assert.Equal(["A1", "A2", "B1", "B2", "B2+"], plan.Select(l => l.Level).Distinct());
        Assert.Equal((100, "d201"), (plan.Count, plan[0].Id));
        Assert.Equal(StudyPlan.Lessons.Count, StudyPlan.Lessons.Select(l => l.Id).Distinct().Count());
    }

    [Fact]
    public void EveryVocabularyTermAppearsInItsText()
    {
        var missing = StudyPlan.Lessons
            .SelectMany(l => l.Vocabulary
                .Where(v => !l.Text.Contains(v.Term, StringComparison.OrdinalIgnoreCase))
                .Select(v => $"{l.Id}: {v.Term}"))
            .ToList();

        Assert.Empty(missing);
    }

    [Fact]
    public void KeepsTheBestScoreAndCountsAttempts()
    {
        var folder = Directory.CreateTempSubdirectory().FullName;
        var path = Path.Combine(folder, "progreso.json");
        var progress = PlanProgress.Load(path);

        progress.Record("s01a", 85, Today);
        progress.Record("s01a", 60, Today);
        progress.Save();

        var saved = PlanProgress.Load(path).Get("s01a")!;
        Assert.Equal((85, 2, true), (saved.Best, saved.Attempts, saved.Passed));
        Directory.Delete(folder, recursive: true);
    }

    [Theory]
    [InlineData("we will wrap up the task", true)]
    [InlineData("we will wrap the task up", false)]
    [InlineData("we will rap up the task", false)]
    public void PhraseCountsOnlyWhenSaidTogether(string heard, bool expected)
    {
        var result = ReadingEvaluator.Evaluate("We will wrap up the task.", Words.Split(heard));

        Assert.Equal(expected, result.Said("wrap up"));
    }

    [Fact]
    public void AddingVocabularyDoesNotResetAnExistingCard()
    {
        var deck = ReviewDeck.Load(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString()));

        Assert.True(deck.AddVocabulary("wrap up", "Wrap up the task.", "terminar", Today));
        deck.Cards[0].Pass(Today);
        Assert.False(deck.AddVocabulary("Wrap up", "Other.", "otra cosa", Today));

        var card = Assert.Single(deck.Cards);
        Assert.Equal(("terminar", 1), (card.Meaning, card.Successes));
    }
}
