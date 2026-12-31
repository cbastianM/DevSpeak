using System.Text.RegularExpressions;

namespace InglesMaster.Core;

/// <summary>Lo encontrado al consultar una palabra o expresión.</summary>
/// <param name="Term">Forma de diccionario ("hand over").</param>
/// <param name="Meaning">Significado en español; null si no está en el glosario.</param>
/// <param name="Form">Tal como aparece en el texto ("handed it over").</param>
/// <param name="Start">Posición en el texto donde empieza.</param>
public sealed record GlossaryMatch(string Term, string? Meaning, string Form, int Start, bool IsPhrasalVerb);

/// <summary>Phrasal verbs y vocabulario del plan, incluidos en el programa.</summary>
public static partial class Glossary
{
    /// <remarks>Basic: vocabulario de A1 a B1. Se consulta al hacer clic, pero no se resalta.</remarks>
    private sealed record Entry(string Term, string[] Words, string Meaning, bool Separable, bool IsPhrasalVerb, bool Basic = false);

    private readonly record struct Token(string Text, int Start)
    {
        public int End => Start + Text.Length;
    }

    private const int MaxObjectWords = 3; // "hand the whole thing over"

    [GeneratedRegex(@"[\p{L}\p{N}]+(?:['’\-][\p{L}\p{N}]+)*")]
    private static partial Regex WordPattern();

    // Aquí la preposición pertenece a otra expresión: "tries on his own" no es "try on".
    [GeneratedRegex(@"\G(?:on (?:my|your|his|her|its|our|their) own|on (?:Mon|Tues|Wednes|Thurs|Fri|Satur|Sun)days?|on premises|on top of|in advance|out of step|over and over)\b",
        RegexOptions.IgnoreCase)]
    private static partial Regex NotAParticle();

    // Qué puede haber en medio de un verbo separable: "hand it over", "hand the report over".
    private static readonly HashSet<string> Pronouns = new(StringComparer.OrdinalIgnoreCase)
    {
        "it", "them", "him", "her", "me", "us", "you", "this", "that", "these", "those",
        "one", "something", "anything", "everything", "myself", "yourself", "himself", "herself", "ourselves"
    };

    private static readonly HashSet<string> Determiners = new(StringComparer.OrdinalIgnoreCase)
    {
        "the", "a", "an", "my", "your", "his", "her", "its", "our", "their",
        "this", "that", "these", "those", "some", "any", "each", "every"
    };

    // Partículas que rara vez abren un complemento: tras un nombre siguen siendo del verbo.
    private static readonly HashSet<string> ClearParticles = new(StringComparer.OrdinalIgnoreCase)
    {
        "up", "off", "out", "down", "back", "away", "over", "across"
    };

    private static readonly Dictionary<string, string> Irregular = """
        ate:eat bore:bear borne:bear bent:bend bit:bite bitten:bite blew:blow blown:blow broke:break broken:break
        brought:bring built:build burnt:burn bought:buy caught:catch chose:choose chosen:choose came:come
        crept:creep dealt:deal dug:dig did:do done:do does:do drew:draw drawn:draw drove:drive driven:drive
        fell:fall fallen:fall felt:feel fought:fight found:find flew:fly forgot:forget froze:freeze frozen:freeze
        got:get gotten:get gave:give given:give goes:go went:go gone:go grew:grow grown:grow hung:hang had:have
        has:have heard:hear held:hold kept:keep knew:know known:know laid:lay led:lead left:leave lent:lend
        lit:light lost:lose made:make meant:mean met:meet paid:pay ran:run rang:ring rose:rise risen:rise said:say
        saw:see seen:see sold:sell sent:send shook:shake shaken:shake shone:shine showed:show shown:show
        sat:sit slept:sleep spoke:speak spoken:speak spent:spend spun:spin split:split stood:stand stole:steal
        stuck:stick swept:sweep took:take taken:take taught:teach tore:tear torn:tear told:tell thought:think
        threw:throw thrown:throw understood:understand woke:wake woken:wake wore:wear worn:wear won:win
        wound:wind wrote:write written:write was:be were:be been:be is:be are:be am:be
        """
        .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
        .Select(pair => pair.Split(':'))
        .ToDictionary(pair => pair[0], pair => pair[1]);

    private static readonly List<Entry> Entries = Load();

    private static readonly ILookup<string, Entry> ByFirstWord = Entries.ToLookup(entry => entry.Words[0]);

    public static int PhrasalVerbCount => Entries.Count(e => e.IsPhrasalVerb);

    private static List<Entry> Load()
    {
        using var stream = typeof(Glossary).Assembly.GetManifestResourceStream("phrasal-verbs.txt")
            ?? throw new InvalidOperationException("Falta el glosario en el programa.");
        using var reader = new StreamReader(stream);

        var entries = reader.ReadToEnd()
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => line.Split('=', 2))
            .Select(pair =>
            {
                var separable = pair[0].EndsWith('*');
                var term = pair[0].TrimEnd('*');
                return new Entry(term, term.Split(' '), pair[1], separable, IsPhrasalVerb: true);
            })
            .ToList();

        var known = entries.Select(e => e.Term).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var phrasalVerbs = entries.ToLookup(e => e.Words[0]);

        // El vocabulario del plan completa el glosario. Primero el avanzado, para que siga resaltándose.
        var vocabulary = StudyPlan.Lessons
            .SelectMany(l => l.Vocabulary.Select(item => (item, basic: l.Level is "A1" or "A2" or "B1")))
            .OrderBy(entry => entry.basic);

        foreach (var (item, basic) in vocabulary)
        {
            var words = WordPattern().Matches(item.Term.ToLowerInvariant()).Select(m => m.Value).ToArray();

            // "setting up" o "point it out" ya están como phrasal verb: no deben taparlo.
            var tokens = WordPattern().Matches(item.Term).Select(m => new Token(m.Value, m.Index)).ToList();
            // Si la expresión es más larga ("get on top of"), sí se añade y tiene preferencia.
            var isPhrasalVerb = BaseForms(words[0])
                .SelectMany(verb => phrasalVerbs[verb])
                .Any(entry => Match(item.Term, tokens, 0, entry) is { } positions && positions[^1] == tokens.Count - 1);

            if (!isPhrasalVerb && known.Add(item.Term))
            {
                entries.Add(new Entry(item.Term, words, item.Meaning, Separable: false, IsPhrasalVerb: false, basic));
            }
        }

        return entries;
    }

    /// <summary>
    /// Busca lo que hay en la selección (o la palabra donde está el cursor, si no hay selección).
    /// Si la palabra forma parte de un phrasal verb, devuelve el phrasal verb completo.
    /// </summary>
    public static GlossaryMatch? Lookup(string text, int selectionStart, int selectionLength)
    {
        var tokens = WordPattern().Matches(text).Select(m => new Token(m.Value, m.Index)).ToList();
        var selectionEnd = selectionStart + selectionLength;

        bool Selected(Token t) => selectionLength == 0
            ? t.Start <= selectionStart && selectionStart <= t.End
            : t.Start < selectionEnd && t.End > selectionStart;

        var first = tokens.FindIndex(Selected);
        if (first < 0)
            return null;
        var last = selectionLength == 0 ? first : tokens.FindLastIndex(Selected);

        var best = FindEntry(text, tokens, first, last);
        if (best is { } found)
        {
            var start = tokens[found.From].Start;
            return new GlossaryMatch(found.Entry.Term, found.Entry.Meaning,
                text[start..tokens[found.To].End], start, found.Entry.IsPhrasalVerb);
        }

        var from = tokens[first].Start;
        var form = text[from..tokens[last].End];
        return new GlossaryMatch(form, null, form, from, IsPhrasalVerb: false);
    }

    /// <summary>
    /// Los tramos del texto que tienen significado, para resaltarlos. Coincide con lo que
    /// devuelve <see cref="Lookup"/> al pulsar en cada palabra.
    /// </summary>
    public static IReadOnlyList<(int Start, int Length)> FindTerms(string text)
    {
        var tokens = WordPattern().Matches(text).Select(m => new Token(m.Value, m.Index)).ToList();
        var terms = new List<(int Start, int Length)>();
        (Entry Entry, int From, int To)? previous = null;

        for (var i = 0; i < tokens.Count; i++)
        {
            var found = FindEntry(text, tokens, i, i, highlighting: true);
            if (found is not null)
            {
                // Las palabras seguidas de una misma expresión forman un solo tramo.
                if (found == previous)
                    terms[^1] = (terms[^1].Start, tokens[i].End - terms[^1].Start);
                else
                    terms.Add((tokens[i].Start, tokens[i].Text.Length));
            }

            previous = found;
        }

        return terms;
    }

    private static (Entry Entry, int From, int To)? FindEntry(
        string text, List<Token> tokens, int first, int last, bool highlighting = false)
    {
        (Entry Entry, int From, int To)? best = null;
        var bestScore = 0;

        // La expresión puede empezar antes de lo seleccionado ("over" en "hand it over").
        for (var i = Math.Max(0, first - MaxObjectWords - 3); i <= last; i++)
        {
            foreach (var verb in BaseForms(tokens[i].Text))
            {
                foreach (var entry in ByFirstWord[verb])
                {
                    if (highlighting && entry.Basic)
                        continue;

                    var positions = Match(text, tokens, i, entry);

                    // Debe incluir lo seleccionado, no solo rodearlo (el objeto en medio no cuenta).
                    if (positions is null || !positions.Any(p => p >= first && p <= last))
                        continue;

                    var to = positions[^1];
                    var wholeSelection = first >= i && last <= to;
                    var gap = to - i + 1 - positions.Count;
                    var score = entry.Words.Length * 10 + (wholeSelection ? 100 : 0) - gap;

                    if (wholeSelection || last == first)
                    {
                        if (score > bestScore)
                            (best, bestScore) = ((entry, i, to), score);
                    }
                }
            }
        }

        return best;
    }

    // Posiciones de cada palabra de la entrada, empezando en la posición dada.
    private static List<int>? Match(string text, List<Token> tokens, int start, Entry entry)
    {
        var positions = new List<int> { start };
        var next = start + 1;

        for (var w = 1; w < entry.Words.Length; w++)
        {
            // Solo la primera partícula de un verbo separable admite el objeto en medio.
            var reach = entry.Separable && w == 1 ? MaxObjectWords : 0;
            var found = -1;

            for (var i = next; i < tokens.Count && i <= next + reach; i++)
            {
                if (!SameClause(text, tokens[i - 1], tokens[i]))
                    break;

                if (tokens[i].Text.Equals(entry.Words[w], StringComparison.OrdinalIgnoreCase))
                {
                    found = i;
                    break;
                }
            }

            if (found < 0 || (entry.IsPhrasalVerb && NotAParticle().IsMatch(text, tokens[found].Start)))
                return null;

            if (found > next && !CanBeObject(tokens, next, found))
                return null;

            positions.Add(found);
            next = found + 1;
        }

        return positions;
    }

    // Las palabras entre el verbo y la partícula, ¿son su objeto? En "take days to track down", no.
    private static bool CanBeObject(List<Token> tokens, int from, int particle)
    {
        for (var i = from; i < particle; i++)
        {
            if (tokens[i].Text.Equals("to", StringComparison.OrdinalIgnoreCase))
                return false;
        }

        var first = tokens[from].Text;
        return Pronouns.Contains(first) ||
            (Determiners.Contains(first) && ClearParticles.Contains(tokens[particle].Text));
    }

    private static bool SameClause(string text, Token previous, Token current) =>
        text.AsSpan(previous.End, current.Start - previous.End).IndexOfAny(".,;:!?\n") < 0;

    // Las formas de las que puede venir una palabra conjugada o en plural.
    private static IEnumerable<string> BaseForms(string word)
    {
        var w = word.ToLowerInvariant();
        var forms = new HashSet<string> { w };

        if (Irregular.TryGetValue(w, out var irregular))
            forms.Add(irregular);

        if (w.EndsWith("ies") || w.EndsWith("ied"))
            forms.Add(w[..^3] + "y");

        if (w.EndsWith('s'))
            forms.Add(w[..^1]);

        if (w.EndsWith("es"))
            forms.Add(w[..^2]);

        foreach (var ending in (string[])["ed", "ing"])
        {
            if (w.Length <= ending.Length + 1 || !w.EndsWith(ending))
                continue;

            var stem = w[..^ending.Length];
            forms.Add(stem);
            forms.Add(stem + "e");

            if (stem[^1] == stem[^2])
                forms.Add(stem[..^1]); // "wrapped", "putting"
        }

        return forms;
    }
}
