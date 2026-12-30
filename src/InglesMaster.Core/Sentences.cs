using System.Text.RegularExpressions;

namespace InglesMaster.Core;

/// <summary>Una frase y la posición donde empieza dentro del texto original.</summary>
public readonly record struct Sentence(string Text, int Start);

public static partial class Sentences
{
    // Desde el primer carácter visible hasta el punto (con sus comillas de cierre, si las hay)
    // seguido de espacio, o hasta el fin de línea.
    [GeneratedRegex("""\S(?:[^\r\n]*?(?:[.!?]["'”’)]?(?=\s|$)|(?=[\r\n]|$)))""")]
    private static partial Regex Pattern();

    public static IReadOnlyList<Sentence> Split(string text) =>
        Pattern().Matches(text)
            .Select(match => new Sentence(match.Value.TrimEnd(), match.Index))
            .ToList();
}
