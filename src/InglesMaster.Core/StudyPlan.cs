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

    /// <summary>Los niveles que puede elegir cada estudiante. B2 incluye las lecturas B2+.</summary>
    public static IReadOnlyList<string> Levels { get; } = ["A1", "A2", "B1", "B2", "C1"];

    /// <summary>Todas las lecturas, de A1 a C1.</summary>
    public static IReadOnlyList<Lesson> Lessons { get; } = Load();

    /// <summary>Las lecturas desde el nivel actual hasta el deseado (ambos incluidos), numeradas de nuevo.</summary>
    public static IReadOnlyList<Lesson> For(string from, string to)
    {
        var first = IndexOf(from);
        var last = Math.Max(first, IndexOf(to));

        return Lessons
            .Where(l => IndexOf(l.Level.TrimEnd('+')) is var level && level >= first && level <= last)
            .Select((l, i) => l with { Week = i / DaysPerWeek + 1, Day = i % DaysPerWeek + 1 })
            .ToList();
    }

    private static int IndexOf(string level)
    {
        for (var i = 0; i < Levels.Count; i++)
        {
            if (Levels[i] == level)
                return i;
        }

        throw new ArgumentException($"Nivel desconocido: {level}");
    }

    private static List<Lesson> Load()
    {
        var lessons = new List<Lesson>();
        // El código de cada lectura no puede cambiar: con él se guarda el avance.
        // (d01–d60 fueron lecturas anteriores; no se reutilizan.)
        (string Resource, string Level, int FirstId)[] files =
        [
            ("plan-a1.txt", "A1", 201), ("plan-a2.txt", "A2", 221), ("plan-b1.txt", "B1", 241),
            ("plan-b2.txt", "B2", 101), ("plan-b2plus.txt", "B2+", 121), ("plan-c1.txt", "C1", 141)
        ];

        foreach (var (resource, level, firstId) in files)
        {
            using var stream = typeof(StudyPlan).Assembly.GetManifestResourceStream(resource)
                ?? throw new InvalidOperationException($"Falta {resource} en el programa.");
            using var reader = new StreamReader(stream);

            var blocks = reader.ReadToEnd().Replace("\r\n", "\n")
                .Split("\n## ", StringSplitOptions.RemoveEmptyEntries);

            for (var i = 0; i < blocks.Length; i++)
                lessons.Add(Parse(blocks[i], level, firstId + i, lessons.Count));
        }

        return lessons;
    }

    // Título, líneas "focus:", "words:" y "topic:" y, tras una línea vacía, los párrafos.
    private static Lesson Parse(string block, string level, int id, int index)
    {
        var sections = block.Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var header = sections[0].Split('\n');

        var vocabulary = header[2]["words:".Length..]
            .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(pair => pair.Split('=', 2))
            .Select(pair => new VocabularyItem(pair[0].Trim(), pair[1].Trim()))
            .ToList();

        return new Lesson(
            $"d{id}",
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
