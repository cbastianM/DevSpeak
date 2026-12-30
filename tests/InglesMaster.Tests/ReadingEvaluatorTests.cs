using InglesMaster.Core;

namespace InglesMaster.Tests;

public class ReadingEvaluatorTests
{
    private static ReadingResult Evaluate(string expected, string heard) =>
        ReadingEvaluator.Evaluate(expected, Words.Split(heard));

    [Fact]
    public void IgnoresCaseAndPunctuation()
    {
        var result = Evaluate("Clear the cache, then restart.", "clear the cache then restart");

        Assert.All(result.Words, w => Assert.Equal(WordStatus.Correct, w.Status));
        Assert.Equal(100, result.Score);
    }

    [Fact]
    public void ReportsWhatWasHeardInstead()
    {
        var result = Evaluate("Clear the cache now", "clear the catch now");

        Assert.Equal(WordStatus.Wrong, result.Words[2].Status);
        Assert.Equal("catch", result.Words[2].Heard);
        Assert.Equal(75, result.Score);
    }

    [Fact]
    public void SkippedWordDoesNotShiftTheRest()
    {
        var result = Evaluate("push the new branch", "push the branch");

        Assert.Equal(
            [WordStatus.Correct, WordStatus.Correct, WordStatus.Missing, WordStatus.Correct],
            result.Words.Select(w => w.Status));
    }

    [Fact]
    public void ExtraWordIsIgnored()
    {
        var result = Evaluate("run the tests", "run the the tests");

        Assert.Equal(100, result.Score);
    }

    [Fact]
    public void KeepsEverythingSaidAndMarksWhatDoesNotMatch()
    {
        var result = Evaluate("run the tests", "um run the test");

        Assert.Equal(
            [new SpokenWord("um", false), new SpokenWord("run", true), new SpokenWord("the", true), new SpokenWord("test", false)],
            result.Spoken);
    }

    [Theory]
    [InlineData("open the login page", "open the log in page")]
    [InlineData("ask my teammates", "ask my team mates")]
    public void CompoundWordHeardAsTwoStillCounts(string expected, string heard)
    {
        Assert.Equal(100, Evaluate(expected, heard).Score);
    }

    [Fact]
    public void WordsThatAreBothInTheTextAreNotJoined()
    {
        Assert.Equal(100, Evaluate("set up the setup", "set up the setup").Score);
    }

    [Fact]
    public void NothingHeardMeansEverythingMissing()
    {
        var result = Evaluate("run the tests", "");

        Assert.All(result.Words, w => Assert.Equal(WordStatus.Missing, w.Status));
        Assert.Equal(0, result.Score);
    }

    [Fact]
    public void DigitsMatchNumberWords()
    {
        Assert.Equal(100, Evaluate("retry three times", "retry 3 times").Score);
    }

    [Fact]
    public void LowConfidenceMatchIsDoubtful()
    {
        var heard = Words.FromTokens([new(" the", 0.9f), new(" queue", 0.2f)]);

        var result = ReadingEvaluator.Evaluate("the queue", heard);

        Assert.Equal(WordStatus.Doubtful, result.Words[1].Status);
        Assert.Equal(75, result.Score);
    }

    [Fact]
    public void TokensAreJoinedIntoWords()
    {
        var words = Words.FromTokens(
        [
            new("[_BEG_]", 1f), new(" de", 0.8f), new("ploy", 0.6f), new(".", 0.1f)
        ]);

        var word = Assert.Single(words);
        Assert.Equal("deploy", word.Key);
        Assert.Equal(0.6f, word.Confidence);
    }
}
