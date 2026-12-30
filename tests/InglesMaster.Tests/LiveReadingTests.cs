using InglesMaster.Core;

namespace InglesMaster.Tests;

public class LiveReadingTests
{
    private static IEnumerable<WordStatus> Live(string expected, string heard) =>
        ReadingEvaluator.Evaluate(expected, Words.Split(heard), stillReading: true)
            .Words.Select(w => w.Status);

    [Fact]
    public void UnreadWordsArePending()
    {
        Assert.Equal(
            [WordStatus.Correct, WordStatus.Correct, WordStatus.Pending, WordStatus.Pending],
            Live("push the new branch", "push the"));
    }

    [Fact]
    public void EverythingIsPendingBeforeSpeaking()
    {
        Assert.All(Live("run the tests", ""), s => Assert.Equal(WordStatus.Pending, s));
    }

    [Fact]
    public void LastWordSaidWrongIsMarkedRightAway()
    {
        Assert.Equal(
            [WordStatus.Correct, WordStatus.Correct, WordStatus.Wrong, WordStatus.Pending],
            Live("clear the cache now", "clear the catch"));
    }

    [Fact]
    public void SkippedWordIsMissingWhileReading()
    {
        Assert.Equal(
            [WordStatus.Correct, WordStatus.Correct, WordStatus.Missing, WordStatus.Correct, WordStatus.Pending],
            Live("push the new branch now", "push the branch"));
    }

    [Fact]
    public void ParsesVoskResponses()
    {
        var closed = VoskOutput.ParseResult(
            """{"result":[{"conf":0.4,"end":1.0,"start":0.5,"word":"queue"}],"text":"queue"}""");
        var partial = VoskOutput.ParsePartial("""{"partial":"the queue"}""");

        var word = Assert.Single(closed);
        Assert.Equal(("queue", 0.4f), (word.Key, word.Confidence));
        Assert.Equal(["the", "queue"], partial.Select(w => w.Key));
        Assert.Empty(VoskOutput.ParseResult("""{"text":""}"""));
    }
}