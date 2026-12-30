namespace InglesMaster.Core;

/// <summary>Lo que toca un día: la lectura nueva o, en fin de semana, un repaso de la semana.</summary>
public sealed record CalendarDay(DateOnly Date, Lesson? Lesson, bool IsReview);

/// <summary>Reparte las lecturas en días reales, a partir del lunes en que empieza el plan.</summary>
public sealed class StudyCalendar(DateOnly start, IReadOnlyList<Lesson> lessons)
{
    private const int DaysPerWeek = 5;

    public DateOnly Start { get; } = MondayOf(start);

    public static DateOnly MondayOf(DateOnly date) => date.AddDays(-(((int)date.DayOfWeek + 6) % 7));

    public DateOnly DateOf(int lessonIndex) =>
        Start.AddDays(lessonIndex / DaysPerWeek * 7 + lessonIndex % DaysPerWeek);

    /// <param name="score">Para elegir qué repasar el fin de semana: las lecturas con menor puntuación.</param>
    public CalendarDay Day(DateOnly date, Func<Lesson, int> score)
    {
        var offset = date.DayNumber - Start.DayNumber;
        var firstOfWeek = offset / 7 * DaysPerWeek;

        if (offset < 0 || firstOfWeek >= lessons.Count)
            return new CalendarDay(date, null, false);

        var weekday = offset % 7;
        if (weekday < DaysPerWeek)
        {
            var index = firstOfWeek + weekday;
            return new CalendarDay(date, index < lessons.Count ? lessons[index] : null, false);
        }

        // El sábado, la más floja de la semana; el domingo, la siguiente.
        var review = lessons.Skip(firstOfWeek).Take(DaysPerWeek).OrderBy(score)
            .ElementAtOrDefault(weekday - DaysPerWeek);
        return new CalendarDay(date, review, true);
    }
}
