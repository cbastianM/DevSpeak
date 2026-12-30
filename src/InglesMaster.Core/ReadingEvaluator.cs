namespace InglesMaster.Core;

public enum WordStatus
{
    Correct,
    Doubtful,
    Wrong,
    Missing,
    Pending
}

/// <summary>Resultado de una palabra del texto. <paramref name="Heard"/> es lo que se entendió en su lugar.</summary>
public sealed record WordResult(string Word, WordStatus Status, string? Heard);

/// <summary>Una palabra de las que se oyeron. <paramref name="Matched"/> indica si coincide con el texto.</summary>
public sealed record SpokenWord(string Text, bool Matched);

public sealed record ReadingResult(IReadOnlyList<WordResult> Words, IReadOnlyList<SpokenWord> Spoken)
{
    /// <summary>Si la palabra o expresión se dijo bien, con sus palabras seguidas.</summary>
    public bool Said(string phrase)
    {
        var keys = InglesMaster.Core.Words.Split(phrase).Select(w => w.Key).ToList();

        return keys.Count > 0 && Enumerable.Range(0, Math.Max(0, Words.Count - keys.Count + 1))
            .Any(start => keys.Select((key, i) => (key, word: Words[start + i])).All(pair =>
                pair.word.Status == WordStatus.Correct && InglesMaster.Core.Words.Normalize(pair.word.Word) == pair.key));
    }

    /// <summary>De 0 a 100. Una palabra dudosa vale la mitad.</summary>
    public int Score => Words.Count == 0
        ? 0
        : (int)Math.Round(100 * Words.Sum(w => w.Status switch
        {
            WordStatus.Correct => 1.0,
            WordStatus.Doubtful => 0.5,
            _ => 0.0
        }) / Words.Count);
}

public static class ReadingEvaluator
{
    public const float DefaultMinConfidence = 0.5f;

    /// <summary>
    /// Alinea el texto esperado con lo reconocido (distancia de edición por palabras),
    /// para que una palabra saltada o repetida no desplace todas las siguientes.
    /// </summary>
    /// <param name="stillReading">
    /// Si es true, las palabras a las que aún no se ha llegado quedan pendientes en vez de no oídas.
    /// </param>
    public static ReadingResult Evaluate(
        string expectedText,
        IReadOnlyList<Word> heard,
        float minConfidence = DefaultMinConfidence,
        bool stillReading = false)
    {
        var expected = Words.Split(expectedText);
        heard = JoinSplitWords(expected, heard);
        var cost = new int[expected.Count + 1, heard.Count + 1];

        for (var i = 0; i <= expected.Count; i++) cost[i, 0] = i;
        for (var j = 0; j <= heard.Count; j++) cost[0, j] = j;

        for (var i = 1; i <= expected.Count; i++)
        {
            for (var j = 1; j <= heard.Count; j++)
            {
                var replace = cost[i - 1, j - 1] + (expected[i - 1].Key == heard[j - 1].Key ? 0 : 1);
                var skip = cost[i - 1, j] + 1;
                var extra = cost[i, j - 1] + 1;
                cost[i, j] = Math.Min(replace, Math.Min(skip, extra));
            }
        }

        var results = new WordResult[expected.Count];
        var row = expected.Count;
        var column = heard.Count;
        var matched = new bool[heard.Count];

        if (stillReading)
        {
            // Se busca hasta qué palabra del texto llega la lectura; el resto queda pendiente.
            // En caso de empate gana la posición más avanzada: cuenta como palabra cambiada.
            for (var i = expected.Count - 1; i >= 0; i--)
            {
                if (cost[i, column] < cost[row, column])
                    row = i;
            }

            for (var i = row; i < expected.Count; i++)
                results[i] = new WordResult(expected[i].Display, WordStatus.Pending, null);
        }

        while (row > 0)
        {
            var word = expected[row - 1];

            if (column > 0)
            {
                var spoken = heard[column - 1];
                var same = word.Key == spoken.Key;

                if (cost[row, column] == cost[row - 1, column - 1] + (same ? 0 : 1))
                {
                    var status = !same ? WordStatus.Wrong
                        : spoken.Confidence < minConfidence ? WordStatus.Doubtful
                        : WordStatus.Correct;
                    matched[column - 1] = same;
                    results[row - 1] = new WordResult(word.Display, status, same ? null : spoken.Display.Trim('.', ',', ';', ':', '!', '?', '"'));
                    row--;
                    column--;
                    continue;
                }

                if (cost[row, column] == cost[row, column - 1] + 1)
                {
                    column--;
                    continue;
                }
            }

            results[row - 1] = new WordResult(word.Display, WordStatus.Missing, null);
            row--;
        }

        return new ReadingResult(results, heard.Select((word, i) => new SpokenWord(word.Display, matched[i])).ToList());
    }

    // Los reconocedores a veces parten una palabra del texto en dos ("log in" por "login").
    private static List<Word> JoinSplitWords(IReadOnlyList<Word> expected, IReadOnlyList<Word> heard)
    {
        var keys = expected.Select(w => w.Key).ToHashSet();
        var joined = new List<Word>(heard.Count);

        for (var i = 0; i < heard.Count; i++)
        {
            if (i + 1 < heard.Count)
            {
                var (first, second) = (heard[i], heard[i + 1]);

                // Si las dos partes ya están en el texto, se respetan como palabras sueltas.
                if (keys.Contains(first.Key + second.Key) && !(keys.Contains(first.Key) && keys.Contains(second.Key)))
                {
                    joined.Add(new Word($"{first.Display} {second.Display}", first.Key + second.Key,
                        Math.Min(first.Confidence, second.Confidence)));
                    i++;
                    continue;
                }
            }

            joined.Add(heard[i]);
        }

        return joined;
    }
}
