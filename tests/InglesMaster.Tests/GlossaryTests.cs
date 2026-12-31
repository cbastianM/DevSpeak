using InglesMaster.Core;

namespace InglesMaster.Tests;

public class GlossaryTests
{
    // Consulta poniendo el cursor dentro de la palabra indicada.
    private static GlossaryMatch Click(string text, string word) =>
        Glossary.Lookup(text, text.IndexOf(word, StringComparison.Ordinal) + 1, 0)!;

    [Theory]
    [InlineData("I would like to hand over anything urgent.", "hand", "hand over", "hand over")]
    [InlineData("I would like to hand over anything urgent.", "over", "hand over", "hand over")]
    [InlineData("She handed it over yesterday.", "over", "hand over", "handed it over")]
    [InlineData("We are setting up the server.", "setting", "set up", "setting up")]
    [InlineData("He wrapped up the task.", "wrapped", "wrap up", "wrapped up")]
    [InlineData("The team ran out of time.", "out", "run out of", "ran out of")]
    [InlineData("I look forward to hearing from you.", "forward", "look forward to", "look forward to")]
    [InlineData("She carries on with the tests.", "carries", "carry on", "carries on")]
    public void FindsPhrasalVerbsInAnyForm(string text, string clicked, string term, string form)
    {
        var match = Click(text, clicked);

        Assert.Equal((term, form, true), (match.Term, match.Form, match.IsPhrasalVerb));
        Assert.NotNull(match.Meaning);
    }

    [Fact]
    public void SelectingTheWholePhraseFindsIt()
    {
        const string text = "Please point it out to me.";

        var match = Glossary.Lookup(text, text.IndexOf("point", StringComparison.Ordinal), "point it out".Length)!;

        Assert.Equal("point out", match.Term);
    }

    [Fact]
    public void TheObjectInTheMiddleIsNotPartOfTheVerb()
    {
        var match = Click("She handed the report over.", "report");

        Assert.Equal(("report", null), (match.Term, match.Meaning));
    }

    [Theory]
    [InlineData("Turn around. Off we go.", "Turn", "turn around")]
    [InlineData("I will take it, on Friday.", "take", "take")]
    public void PunctuationBreaksAPhrasalVerb(string text, string clicked, string term)
    {
        Assert.Equal(term, Click(text, clicked).Term);
    }

    [Fact]
    public void FindsVocabularyFromThePlan()
    {
        var match = Click("The factor of safety is low.", "safety");

        Assert.Equal(("factor of safety", false), (match.Term, match.IsPhrasalVerb));
    }

    [Theory]
    [InlineData("I would like to hand over anything urgent.", "hand over")]
    [InlineData("She handed it over yesterday.", "handed|over")] // el objeto no se resalta
    [InlineData("We wrapped up, then we set up the server.", "wrapped up|set up")]
    [InlineData("The sky is blue.", "")]
    public void FindTermsMarksWhatHasAMeaning(string text, string expected)
    {
        var terms = Glossary.FindTerms(text).Select(t => text.Substring(t.Start, t.Length));

        Assert.Equal(expected, string.Join('|', terms));
    }

    [Theory]
    [InlineData("He tries on his own.", "")]
    [InlineData("We have a call on Fridays.", "")]
    [InlineData("Agree on breaks in advance.", "")]
    [InlineData("I put a proposal on the table.", "")]
    [InlineData("It took place in the lobby.", "")]
    [InlineData("It can take days to track down.", "track down")]
    [InlineData("It is easy to fall into the trap.", "fall into the trap")]
    [InlineData("Can you get an idea across?", "get|across")]
    [InlineData("They do the same thing over and over.", "")]
    public void FindTermsIgnoresLookAlikes(string text, string expected)
    {
        var terms = Glossary.FindTerms(text).Select(t => text.Substring(t.Start, t.Length));

        Assert.Equal(expected, string.Join('|', terms));
    }

    [Fact]
    public void EveryMarkedTermHasAMeaningWhenClicked()
    {
        foreach (var text in StudyPlan.Lessons.Select(l => l.Text))
        {
            foreach (var (start, _) in Glossary.FindTerms(text))
                Assert.NotNull(Glossary.Lookup(text, start + 1, 0)?.Meaning);
        }
    }

    [Fact]
    public void BasicVocabularyCanBeLookedUpButIsNotHighlighted()
    {
        const string text = "It rained yesterday.";

        Assert.NotNull(Click(text, "yesterday").Meaning);
        Assert.Empty(Glossary.FindTerms(text));
    }

    [Fact]
    public void NothingWhereThereIsNoWord()
    {
        Assert.Null(Glossary.Lookup("one  two", 4, 0));
        Assert.True(Glossary.PhrasalVerbCount > 350);
    }
}
