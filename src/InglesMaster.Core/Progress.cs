using System.Text.Json;

namespace InglesMaster.Core;

public sealed record LessonProgress(int Best, int Attempts, DateOnly LastPractice)
{
    /// <summary>Puntuación a partir de la cual un texto cuenta como superado.</summary>
    public const int PassingScore = 80;

    public bool Passed => Best >= PassingScore;
}

/// <summary>El avance en el plan, guardado en un archivo JSON.</summary>
public sealed class PlanProgress
{
    private readonly string _path;
    private readonly Dictionary<string, LessonProgress> _lessons;

    private PlanProgress(string path, Dictionary<string, LessonProgress> lessons)
    {
        _path = path;
        _lessons = lessons;
    }

    public static PlanProgress Load(string path) =>
        new(path, JsonFile.Load<Dictionary<string, LessonProgress>>(path) ?? []);

    public void Save() => JsonFile.Save(_path, _lessons);

    public LessonProgress? Get(string lessonId) => _lessons.GetValueOrDefault(lessonId);

    public int PassedParts(Lesson lesson) =>
        Enumerable.Range(0, lesson.Parts.Count).Count(i => Get(lesson.PartId(i))?.Passed == true);

    public bool IsCompleted(Lesson lesson) => PassedParts(lesson) == lesson.Parts.Count;

    public bool IsStarted(Lesson lesson) =>
        Enumerable.Range(0, lesson.Parts.Count).Any(i => Get(lesson.PartId(i)) is not null);

    /// <summary>Media de las mejores puntuaciones; una parte sin practicar cuenta como 0.</summary>
    public int Score(Lesson lesson) =>
        (int)Math.Round(
            Enumerable.Range(0, lesson.Parts.Count).Average(i => (double)(Get(lesson.PartId(i))?.Best ?? 0)),
            MidpointRounding.AwayFromZero);

    public void Record(string lessonId, int score, DateOnly today)
    {
        var previous = Get(lessonId);
        _lessons[lessonId] = new LessonProgress(
            Math.Max(score, previous?.Best ?? 0),
            (previous?.Attempts ?? 0) + 1,
            today);
    }
}

/// <summary>El plan del calendario: fecha de inicio y días de estudio.</summary>
public static class PlanStart
{
    public static DateOnly? Load(string path) => LoadSettings(path)?.Start;

    public static PlanSettings? LoadSettings(string path) => JsonFile.Load<PlanSettings>(path);

    public static void Save(string path, DateOnly start) => Save(path, new PlanSettings(start));

    public static void Save(string path, PlanSettings plan) => JsonFile.Save(path, plan);
}

internal static class JsonFile
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    /// <summary>Si el archivo está dañado se aparta, para no sobrescribirlo.</summary>
    public static T? Load<T>(string path) where T : class
    {
        if (!File.Exists(path))
            return null;

        try
        {
            return JsonSerializer.Deserialize<T>(File.ReadAllText(path), Options);
        }
        catch (JsonException)
        {
            File.Move(path, $"{path}.{DateTime.Now:yyyyMMddHHmmss}.dañado");
            return null;
        }
    }

    public static void Save<T>(string path, T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(value, Options));
        File.Move(temporary, path, overwrite: true);
    }
}
