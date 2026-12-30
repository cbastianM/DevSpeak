
namespace InglesMaster.Core;

/// <summary>Una palabra fallada, con la frase donde apareció y cuándo toca repasarla.</summary>
public sealed class ReviewCard
{
    public required string Word { get; set; }
    public required string Sentence { get; set; }
    public string? Heard { get; set; }
    public string Meaning { get; set; } = "";
    public int Successes { get; set; }
    public int IntervalDays { get; set; }
    public DateOnly Due { get; set; }

    /// <summary>Se añadió desde el vocabulario del plan, no por un fallo.</summary>
    public bool FromPlan { get; set; }

    /// <summary>Cómo aparece en la frase, si difiere de la palabra ("handed over" por "hand over").</summary>
    public string? Form { get; set; }

    /// <summary>Lo que hay que decir bien al practicar la frase.</summary>
    public string SpokenForm() => Form ?? Word;

    public bool IsDue(DateOnly today) => Due <= today;

    /// <summary>Repetición espaciada: cada acierto aleja el repaso (1, 3, 8, 20… días).</summary>
    public void Pass(DateOnly today)
    {
        Successes++;
        IntervalDays = Successes switch
        {
            1 => 1,
            2 => 3,
            _ => (int)Math.Round(IntervalDays * 2.5, MidpointRounding.AwayFromZero)
        };
        Due = today.AddDays(IntervalDays);
    }

    /// <summary>Un fallo devuelve la palabra al principio y la deja para hoy.</summary>
    public void Fail(DateOnly today)
    {
        Successes = 0;
        IntervalDays = 0;
        Due = today;
    }
}

/// <summary>Un fallo detectado en una lectura.</summary>
public sealed record FailedWord(string Word, string Sentence, string? Heard);

public static class Failures
{
    // Palabras de enlace: se pierden con facilidad y no aportan vocabulario.
    private static readonly HashSet<string> Ignored =
    [
        "a", "an", "the", "to", "of", "in", "on", "at", "is", "are", "am", "be", "and", "or",
        "it", "i", "my", "your", "you", "we", "he", "she", "they", "for", "with", "that", "this", "if"
    ];


    /// <summary>
    /// Palabras mal dichas o saltadas. No cuenta lo que quedó después de la última palabra oída,
    /// porque suele ser texto que no se llegó a leer.
    /// </summary>
    public static IReadOnlyList<FailedWord> Find(string text, ReadingResult result)
    {
        // Una entrada por palabra, en el mismo orden que result.Words.
        var sentences = Sentences.Split(text)
            .SelectMany(sentence => Words.Split(sentence.Text).Select(_ => sentence.Text))
            .ToList();

        var last = result.Words.Count - 1;
        while (last >= 0 && result.Words[last].Status is WordStatus.Missing or WordStatus.Pending)
            last--;

        var failures = new List<FailedWord>();
        var seen = new HashSet<string>();

        for (var i = 0; i <= last; i++)
        {
            var word = result.Words[i];
            if (word.Status is not (WordStatus.Wrong or WordStatus.Missing))
                continue;

            var key = Words.Normalize(word.Word);
            if (!Ignored.Contains(key) && seen.Add(key))
                failures.Add(new FailedWord(Clean(word.Word), sentences[i], word.Heard));
        }

        return failures;
    }

    private static string Clean(string word) => word.Trim('.', ',', ';', ':', '!', '?', '"', '(', ')', '\'');
}

/// <summary>Las tarjetas, guardadas en un archivo JSON.</summary>
public sealed class ReviewDeck
{
    private readonly string _path;
    private readonly List<ReviewCard> _cards;

    private ReviewDeck(string path, List<ReviewCard> cards)
    {
        _path = path;
        _cards = cards;
    }

    public IReadOnlyList<ReviewCard> Cards => _cards;

    public static ReviewDeck Load(string path) => new(path, JsonFile.Load<List<ReviewCard>>(path) ?? []);

    public void Save() => JsonFile.Save(_path, _cards);

    /// <summary>Añade un término para estudiarlo. Devuelve false si ya estaba.</summary>
    public bool AddVocabulary(string term, string sentence, string meaning, DateOnly today, string? form = null)
    {
        var existing = Find(term);
        if (existing is not null)
        {
            if (existing.Meaning.Length == 0)
                existing.Meaning = meaning;
            return false;
        }

        _cards.Add(new ReviewCard
        {
            Word = term, Sentence = sentence, Meaning = meaning, Due = today, FromPlan = true,
            Form = string.Equals(form, term, StringComparison.OrdinalIgnoreCase) ? null : form
        });
        return true;
    }

    public IReadOnlyList<ReviewCard> Due(DateOnly today) =>
        _cards.Where(card => card.IsDue(today)).OrderBy(card => card.Due).ToList();

    public ReviewCard? Find(string word)
    {
        var key = Words.Normalize(word);
        return _cards.FirstOrDefault(card => Words.Normalize(card.Word) == key);
    }

    /// <summary>Añade la palabra o, si ya estaba, la devuelve al principio.</summary>
    public void AddFailure(FailedWord failure, DateOnly today)
    {
        var card = Find(failure.Word);
        if (card is null)
        {
            card = new ReviewCard { Word = failure.Word, Sentence = failure.Sentence };
            _cards.Add(card);
        }

        card.Sentence = failure.Sentence;
        card.Heard = failure.Heard;
        card.Fail(today);
    }

    public void Remove(ReviewCard card) => _cards.Remove(card);
}
