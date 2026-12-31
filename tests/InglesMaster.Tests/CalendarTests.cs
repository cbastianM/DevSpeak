using InglesMaster.Core;

namespace InglesMaster.Tests;

public class CalendarTests
{
    // Miércoles: el plan empieza el lunes de esa semana.
    private static readonly IReadOnlyList<Lesson> Advanced = StudyPlan.For("B2", "C1");
    private static readonly StudyCalendar Calendar = new(new DateOnly(2026, 1, 7), Advanced);

    private static CalendarDay Day(int month, int day) =>
        Calendar.Day(new DateOnly(2026, month, day), lesson => lesson.Id == "d103" ? 0 : 90);

    [Fact]
    public void WeekdaysFollowThePlanInOrder()
    {
        Assert.Equal(new DateOnly(2026, 1, 5), Calendar.Start);
        Assert.Equal("d101", Day(1, 5).Lesson!.Id);
        Assert.Equal("d106", Day(1, 12).Lesson!.Id);
        Assert.Equal(new DateOnly(2026, 1, 12), Calendar.DateOf(5));
    }

    [Fact]
    public void WeekendsReviewTheWeakestReadingOfThatWeek()
    {
        var saturday = Day(1, 10);

        Assert.True(saturday.IsReview);
        Assert.Equal("d103", saturday.Lesson!.Id);
    }

    [Fact]
    public void NothingBeforeTheStartOrAfterTwelveWeeks()
    {
        Assert.Null(Day(1, 4).Lesson);
        Assert.Equal("d160", Day(3, 27).Lesson!.Id);
        Assert.Null(Day(3, 30).Lesson);
    }

    // Jueves 31 de diciembre de 2026: lunes, miércoles y viernes, con las dos primeras ya hechas.
    private static readonly PlanSettings Personal = new(
        new DateOnly(2026, 12, 31),
        PlanSettings.Bit(DayOfWeek.Monday) | PlanSettings.Bit(DayOfWeek.Wednesday) | PlanSettings.Bit(DayOfWeek.Friday),
        Done: 0b11);

    [Fact]
    public void PendingReadingsStartOnTheChosenDateAndUseOnlyTheChosenDays()
    {
        var calendar = new StudyCalendar(Personal, Advanced);

        Assert.Equal(new DateOnly(2027, 1, 1), calendar.DateOf(2));  // viernes
        Assert.Equal(new DateOnly(2027, 1, 4), calendar.DateOf(3));  // lunes
        Assert.Equal(new DateOnly(2027, 1, 6), calendar.DateOf(4));  // miércoles
        Assert.Null(calendar.Day(new DateOnly(2027, 1, 5), _ => 0).Lesson); // martes libre
        Assert.Equal(calendar.DateOf(59), calendar.End);
    }

    [Fact]
    public void FinishedReadingsStayBeforeTheChosenDate()
    {
        var calendar = new StudyCalendar(Personal, Advanced);

        Assert.Equal(new DateOnly(2026, 12, 28), calendar.DateOf(0));
        Assert.Equal(new DateOnly(2026, 12, 30), calendar.DateOf(1));
        Assert.Equal(calendar.DateOf(0), calendar.First);
    }

    [Fact]
    public void ThePlanIsSavedAndFitsWhatTheDatabaseAccepts()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory().FullName, "calendario.json");
        var plan = new PlanSettings(new DateOnly(2026, 12, 31), 127, From: "A1", To: "C1")
            .WithDone(StudyPlan.Lessons.Select(l => l.Id));

        PlanStart.Save(path, plan);

        Assert.Equal(plan, PlanStart.LoadSettings(path));
        Assert.True(File.ReadAllText(path).Length <= 200);
    }

    [Fact]
    public void APlanSavedBeforeChoosingDaysIsStillMondayToFriday()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory().FullName, "calendario.json");
        File.WriteAllText(path, """{ "Start": "2026-01-05" }""");

        Assert.Equal(new PlanSettings(new DateOnly(2026, 1, 5)), PlanStart.LoadSettings(path));
    }

    [Fact]
    public void EveryLessonCanBeRememberedAsDone()
    {
        var plan = new PlanSettings(new DateOnly(2026, 1, 5)).WithDone(["d101", "d160", "d201", "d260"]);

        Assert.Equal(["d201", "d260", "d101", "d160"], StudyPlan.Lessons.Select(l => l.Id).Where(plan.IsDone));
    }

    [Fact]
    public void AReadingIsCompleteWhenEveryPartPasses()
    {
        var progress = PlanProgress.Load(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString()));
        var lesson = Advanced[0];
        var today = new DateOnly(2026, 1, 5);

        progress.Record(lesson.PartId(0), 90, today);
        Assert.Equal((1, false, 23), (progress.PassedParts(lesson), progress.IsCompleted(lesson), progress.Score(lesson)));

        for (var part = 1; part < lesson.Parts.Count; part++)
            progress.Record(lesson.PartId(part), 90, today);
        Assert.True(progress.IsCompleted(lesson));
    }
}
