namespace InglesMaster.Core;

/// <summary>Lo que toca un día: una lectura, el repaso de una de la semana o nada.</summary>
public sealed record CalendarDay(DateOnly Date, Lesson? Lesson, bool IsReview);

/// <summary>El plan que cada estudiante calcula para sí.</summary>
/// <param name="Start">Desde qué día se reparten las lecturas pendientes.</param>
/// <param name="Days">Días de estudio, un bit por día: 1 = lunes … 64 = domingo.</param>
/// <param name="Done">Lecturas completadas al calcularlo, entre d101 y d160, un bit por lectura.</param>
/// <param name="From">Nivel actual del estudiante; null si todavía no lo ha dicho.</param>
/// <param name="To">Nivel al que quiere llegar.</param>
/// <param name="DoneBasic">Como <paramref name="Done"/>, para d201–d260 (A1 a B1).</param>
/// <remarks>Se guarda como texto de 200 caracteres como máximo (lo exigen las reglas de la base de datos).</remarks>
public sealed record PlanSettings(
    DateOnly Start, int Days = PlanSettings.Weekdays, long Done = 0,
    string? From = null, string? To = null, long DoneBasic = 0)
{
    public const int Weekdays = 0b0011111;

    public static int Bit(DayOfWeek day) => 1 << (((int)day + 6) % 7);

    /// <summary>Las lecturas del plan. Sin niveles elegidos, de B2 a C1.</summary>
    public IReadOnlyList<Lesson> Lessons() => StudyPlan.For(From ?? "B2", To ?? "C1");

    public bool IsDone(string lessonId) => Number(lessonId) switch
    {
        >= 101 and <= 160 and var n => (Done & (1L << (n - 101))) != 0,
        >= 201 and <= 260 and var n => (DoneBasic & (1L << (n - 201))) != 0,
        _ => false
    };

    /// <summary>El mismo plan, recordando qué lecturas están ya completadas.</summary>
    public PlanSettings WithDone(IEnumerable<string> lessonIds)
    {
        long done = 0, basic = 0;
        foreach (var n in lessonIds.Select(Number))
        {
            if (n is >= 101 and <= 160)
                done |= 1L << (n - 101);
            else if (n is >= 201 and <= 260)
                basic |= 1L << (n - 201);
        }

        return this with { Done = done, DoneBasic = basic };
    }

    private static int Number(string lessonId) => int.Parse(lessonId.AsSpan(1));

    /// <summary>Si no hay ningún día marcado se usan los laborables.</summary>
    public bool Studies(DayOfWeek day) => (((Days & 0b1111111) == 0 ? Weekdays : Days) & Bit(day)) != 0;
}

/// <summary>Reparte las lecturas en días reales según el plan del estudiante.</summary>
public sealed class StudyCalendar
{
    private readonly PlanSettings _plan;
    private readonly DateOnly[] _dates;
    private readonly Dictionary<DateOnly, Lesson> _lessons = [];

    /// <summary>De lunes a viernes, a partir del lunes de la semana indicada.</summary>
    public StudyCalendar(DateOnly start, IReadOnlyList<Lesson> lessons)
        : this(new PlanSettings(MondayOf(start)), lessons)
    {
    }

    public StudyCalendar(PlanSettings plan, IReadOnlyList<Lesson> lessons)
    {
        _plan = plan;
        _dates = new DateOnly[lessons.Count];

        bool WasDone(int i) => plan.IsDone(lessons[i].Id);

        // Las pendientes, en orden, desde la fecha elegida.
        var date = plan.Start;
        for (var i = 0; i < lessons.Count; i++)
        {
            if (!WasDone(i))
                date = Place(i, date, 1);
        }

        // Las ya completadas quedan antes, para poder volver a ellas.
        date = plan.Start.AddDays(-1);
        for (var i = lessons.Count - 1; i >= 0; i--)
        {
            if (WasDone(i))
                date = Place(i, date, -1);
        }

        First = _lessons.Count > 0 ? _lessons.Keys.Min() : plan.Start;
        End = _lessons.Count > 0 ? _lessons.Keys.Max() : plan.Start;

        DateOnly Place(int index, DateOnly day, int step)
        {
            while (!plan.Studies(day.DayOfWeek))
                day = day.AddDays(step);

            _dates[index] = day;
            _lessons[day] = lessons[index];
            return day.AddDays(step);
        }
    }

    public DateOnly Start => _plan.Start;

    /// <summary>El primer y el último día con lectura.</summary>
    public DateOnly First { get; }

    public DateOnly End { get; }

    public static DateOnly MondayOf(DateOnly date) => date.AddDays(-(((int)date.DayOfWeek + 6) % 7));

    public DateOnly DateOf(int lessonIndex) => _dates[lessonIndex];

    /// <param name="score">Para elegir qué repasar el fin de semana: las lecturas con menor puntuación.</param>
    public CalendarDay Day(DateOnly date, Func<Lesson, int> score)
    {
        if (_lessons.TryGetValue(date, out var lesson))
            return new CalendarDay(date, lesson, false);

        var weekend = date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
        if (!weekend || _plan.Studies(date.DayOfWeek))
            return new CalendarDay(date, null, false);

        // Si quedan libres los dos días: el sábado, la más floja de la semana; el domingo, la siguiente.
        var position = date.DayOfWeek == DayOfWeek.Sunday && !_plan.Studies(DayOfWeek.Saturday) ? 1 : 0;
        var monday = MondayOf(date);
        var review = Enumerable.Range(0, 7)
            .Select(i => _lessons.GetValueOrDefault(monday.AddDays(i)))
            .OfType<Lesson>()
            .OrderBy(score)
            .ElementAtOrDefault(position);

        return new CalendarDay(date, review, review is not null);
    }
}
