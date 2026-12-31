namespace InglesMaster.Core;

public sealed record VocabularyItem(string Term, string Meaning);

/// <summary>Una lectura del plan: una por día de estudio, dividida en partes (sus párrafos).</summary>
/// <param name="Topic">Curso y tema de GeoFlix al que corresponde.</param>
public sealed record Lesson(
    string Id,
    int Week,
    int Day,
    string Level,
    string Topic,
    string Title,
    string Focus,
    IReadOnlyList<string> Parts,
    IReadOnlyList<VocabularyItem> Vocabulary)
{
    public string Text => string.Join("\n\n", Parts);

    public int WordCount => Parts.Sum(part => Words.Split(part).Count);

    /// <summary>Con este nombre se guarda el avance de cada parte.</summary>
    public string PartId(int part) => $"{Id}/{part + 1}";

    /// <summary>La frase del texto donde aparece un término.</summary>
    public string SentenceWith(string term) =>
        Sentences.Split(Text)
            .Select(s => s.Text)
            .FirstOrDefault(s => s.Contains(term, StringComparison.OrdinalIgnoreCase))
        ?? Text;
}

/// <summary>Las lecturas de geotecnia en inglés, de B2 a C1, incluidas en el programa.</summary>
public static class StudyPlan
{
    private const int DaysPerWeek = 5;

    public static IReadOnlyList<Lesson> Lessons { get; } = Load();

    private static List<Lesson> Load()
    {
        var lessons = new List<Lesson>();
        (string Resource, string Level)[] files = [("plan-b2.txt", "B2"), ("plan-b2plus.txt", "B2+"), ("plan-c1.txt", "C1")];

        foreach (var (resource, level) in files)
        {
            using var stream = typeof(StudyPlan).Assembly.GetManifestResourceStream(resource)
                ?? throw new InvalidOperationException($"Falta {resource} en el programa.");
            using var reader = new StreamReader(stream);

            var blocks = reader.ReadToEnd().Replace("\r\n", "\n")
                .Split("\n## ", StringSplitOptions.RemoveEmptyEntries);

            foreach (var block in blocks)
                lessons.Add(Parse(block, level, lessons.Count));
        }

        return lessons;
    }

    // Título, líneas "focus:", "words:" y "topic:" y, tras una línea vacía, los párrafos.
    private static Lesson Parse(string block, string level, int index)
    {
        var sections = block.Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var header = sections[0].Split('\n');

        var vocabulary = header[2]["words:".Length..]
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(pair => pair.Split('=', 2))
            .Select(pair => new VocabularyItem(pair[0].Trim(), pair[1].Trim()))
            .ToList();

        // Desde d101: d01–d60 fueron las lecturas anteriores y su avance guardado no debe contar para estas.
        return new Lesson(
            $"d{index + 101}",
            index / DaysPerWeek + 1,
            index % DaysPerWeek + 1,
            level,
            header[3]["topic:".Length..].Trim(),
            header[0].TrimStart('#', ' '),
            header[1]["focus:".Length..].Trim(),
            sections[1..],
            vocabulary);
    }
}
