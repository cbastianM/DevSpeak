using InglesMaster.Core;

namespace InglesMaster.Tests;

public class StudyPlanTests
{
    private static readonly DateOnly Today = new(2026, 1, 10);

    [Fact]
    public void PlanHasOneLongReadingForEachWeekdayOfTwelveWeeks()
    {
        var lessons = StudyPlan.Lessons;

        Assert.Equal(60, lessons.Count);
        Assert.Equal(Enumerable.Range(0, 60).Select(i => (i / 5 + 1, i % 5 + 1)), lessons.Select(l => (l.Week, l.Day)));
        Assert.Equal(["B2", "B2+", "C1"], lessons.Select(l => l.Level).Distinct());
        Assert.All(lessons, l =>
        {
            Assert.Equal(4, l.Parts.Count);
            Assert.True(l.WordCount >= 270, $"{l.Title}: {l.WordCount} palabras");
            Assert.Equal(6, l.Vocabulary.Count);
        });
    }

    [Fact]
    public void ReadingsCoverEveryGeoFlixTopicOfGeotechnicsTwoAndThree()
    {
        var topics = StudyPlan.Lessons.Select(l => l.Topic).Distinct().ToList();

        Assert.Equal(7, topics.Count(t => t.StartsWith("Geotecnia II · ")));
        Assert.Equal(6, topics.Count(t => t.StartsWith("Geotecnia III · ")));
        Assert.Equal(13, topics.Count);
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
