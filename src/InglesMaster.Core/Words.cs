using System.Text;

namespace InglesMaster.Core;

/// <summary>Un fragmento (token) devuelto por el reconocedor, con su probabilidad de 0 a 1.</summary>
public readonly record struct SpeechToken(string Text, float Probability);

/// <summary>Una palabra: cómo se muestra, cómo se compara y qué tan seguro estaba el reconocedor.</summary>
public sealed record Word(string Display, string Key, float Confidence = 1f);

public static class Words
{
    private static readonly char[] Separators = [' ', '\t', '\r', '\n', '-', '–', '—', '/'];

    // El reconocedor suele escribir "3" donde el texto dice "three".
    private static readonly string[] Numbers =
    [
        "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten",
        "eleven", "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen",
        "eighteen", "nineteen", "twenty"
    ];

    public static IReadOnlyList<Word> Split(string text, float confidence = 1f) =>
        text.Split(Separators, StringSplitOptions.RemoveEmptyEntries)
            .Select(part => new Word(part, Normalize(part), confidence))
            .Where(word => word.Key.Length > 0)
            .ToList();

    public static string Normalize(string word)
    {
        var key = new StringBuilder(word.Length);
        foreach (var c in word)
        {
            // '#' y '+' se conservan para distinguir C, C# y C++.
            if (char.IsLetterOrDigit(c) || c is '#' or '+')
                key.Append(char.ToLowerInvariant(c));
        }

        var result = key.ToString();
        var number = Array.IndexOf(Numbers, result);
        return number >= 0 ? number.ToString() : result;
    }

    /// <summary>
    /// Une los tokens en palabras. Un token que empieza con espacio inicia una palabra nueva.
    /// La confianza de la palabra es la de su token menos seguro.
    /// </summary>
    public static IReadOnlyList<Word> FromTokens(IEnumerable<SpeechToken> tokens)
    {
        var words = new List<Word>();
        var current = new StringBuilder();
        var confidence = 1f;

        void Flush()
        {
            words.AddRange(Split(current.ToString(), confidence));
            current.Clear();
            confidence = 1f;
        }

        foreach (var token in tokens)
        {
            if (IsSpecial(token.Text))
                continue;

            if (token.Text.StartsWith(' '))
                Flush();

            current.Append(token.Text);

            // La puntuación no debe bajar la confianza de la palabra.
            if (token.Text.Any(char.IsLetterOrDigit))
                confidence = Math.Min(confidence, token.Probability);
        }

        Flush();
        return words;
    }

    private static bool IsSpecial(string text) =>
        text.StartsWith("[_", StringComparison.Ordinal) || text.StartsWith("<|", StringComparison.Ordinal);
}
