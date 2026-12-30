using InglesMaster.Core;

namespace InglesMaster.Tests;

public class SentencesTests
{
    [Fact]
    public void SplitsBySentenceAndLineKeepingPositions()
    {
        const string text = "  Open node.js now. Is it v1.5?\r\nno final dot\n\nx";

        var sentences = Sentences.Split(text);

        Assert.Equal(["Open node.js now.", "Is it v1.5?", "no final dot", "x"], sentences.Select(s => s.Text));
        Assert.All(sentences, s => Assert.Equal(s.Text, text.Substring(s.Start, s.Text.Length)));
    }

    [Fact]
    public void ClosingQuotesStayWithTheirSentence()
    {
        const string text = "He said \"wait here.\" Then he left.";

        Assert.Equal(["He said \"wait here.\"", "Then he left."], Sentences.Split(text).Select(s => s.Text));
    }

    [Fact]
    public void BlankTextHasNoSentences()
    {
        Assert.Empty(Sentences.Split(" \r\n "));
    }
}
