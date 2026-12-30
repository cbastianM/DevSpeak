using InglesMaster.Core;

namespace InglesMaster.Tests;

public class ReviewTests
{
    private static readonly DateOnly Today = new(2026, 1, 10);

    private static IReadOnlyList<FailedWord> Failed(string text, string heard) =>
        Failures.Find(text, ReadingEvaluator.Evaluate(text, Words.Split(heard)));

    [Fact]
    public void KeepsTheSentenceOfEachFailedWord()
    {
        var failures = Failed(
            "Clear the cache. Restart the server.\nCheck the logs.",
            "clear the catch restart the check the logs");

        Assert.Equal(
            [
                new FailedWord("cache", "Clear the cache.", "catch"),
                new FailedWord("server", "Restart the server.", null)
            ],
            failures);
    }

    [Fact]
    public void IgnoresUnreadEndingAndLinkingWords()
    {
        Assert.Empty(Failed("push the new branch and open a pull request", "push new branch"));
    }

    [Fact]
    public void EachSuccessPushesTheReviewFurther()
    {
        var card = new ReviewCard { Word = "queue", Sentence = "Read the queue." };

        var intervals = Enumerable.Range(0, 4).Select(_ =>
        {
            card.Pass(Today);
            return card.IntervalDays;
        });

        Assert.Equal([1, 3, 8, 20], intervals);
        Assert.False(card.IsDue(Today));
    }

    [Fact]
    public void FailingAgainReusesTheCardAndMakesItDue()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString(), "repaso.json");
        var deck = ReviewDeck.Load(path);
        deck.AddFailure(new("Schema", "Update the Schema.", "schemer"), Today);
        deck.Cards[0].Meaning = "esquema";
        deck.Cards[0].Pass(Today);

        deck.AddFailure(new("schema", "Check the schema.", null), Today);
        deck.Save();
        var loaded = ReviewDeck.Load(path);

        var card = Assert.Single(loaded.Due(Today));
        Assert.Equal(("esquema", "Check the schema.", 0), (card.Meaning, card.Sentence, card.Successes));
        Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
    }

    [Fact]
    public void DamagedFileIsSetAsideNotOverwritten()
    {
        var folder = Directory.CreateTempSubdirectory().FullName;
        var path = Path.Combine(folder, "repaso.json");
        File.WriteAllText(path, "{ roto");

        Assert.Empty(ReviewDeck.Load(path).Cards);
        Assert.Single(Directory.GetFiles(folder, "*.dañado"));
        Directory.Delete(folder, recursive: true);
    }
}
