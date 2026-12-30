using System.Text.Json;

namespace InglesMaster.Core;

/// <summary>Convierte las respuestas JSON de Vosk en palabras.</summary>
public static class VoskOutput
{
    /// <summary>Un bloque ya cerrado: trae cada palabra con su confianza.</summary>
    public static IReadOnlyList<Word> ParseResult(string json)
    {
        using var document = JsonDocument.Parse(json);

        if (!document.RootElement.TryGetProperty("result", out var result))
            return [];

        return result.EnumerateArray()
            .SelectMany(item => Words.Split(
                item.GetProperty("word").GetString() ?? "",
                item.GetProperty("conf").GetSingle()))
            .ToList();
    }

    /// <summary>Lo que se va oyendo y todavía puede cambiar.</summary>
    public static IReadOnlyList<Word> ParsePartial(string json)
    {
        using var document = JsonDocument.Parse(json);

        return document.RootElement.TryGetProperty("partial", out var partial)
            ? Words.Split(partial.GetString() ?? "")
            : [];
    }
}