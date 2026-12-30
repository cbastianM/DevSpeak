using InglesMaster.Core;

namespace InglesMaster.Tests;

public class CalendarTests
{
    // Miércoles: el plan empieza el lunes de esa semana.
    private static readonly StudyCalendar Calendar = new(new DateOnly(2026, 1, 7), StudyPlan.Lessons);

    private static CalendarDay Day(int month, int day) =>
        Calendar.Day(new DateOnly(2026, month, day), lesson => lesson.Id == "d03" ? 0 : 90);

    [Fact]
    public void WeekdaysFollowThePlanInOrder()
    {
        Assert.Equal(new DateOnly(2026, 1, 5), Calendar.Start);
        Assert.Equal("d01", Day(1, 5).Lesson!.Id);
        Assert.Equal("d06", Day(1, 12).Lesson!.Id);
        Assert.Equal(new DateOnly(2026, 1, 12), Calendar.DateOf(5));
    }

    [Fact]
    public void WeekendsReviewTheWeakestReadingOfThatWeek()
    {
        var saturday = Day(1, 10);

        Assert.True(saturday.IsReview);
        Assert.Equal("d03", saturday.Lesson!.Id);
    }

    [Fact]
    public void NothingBeforeTheStartOrAfterTwelveWeeks()
    {
        Assert.Null(Day(1, 4).Lesson);
        Assert.Equal("d60", Day(3, 27).Lesson!.Id);
        Assert.Null(Day(3, 30).Lesson);
    }

    [Fact]
    public void AReadingIsCompleteWhenEveryPartPasses()
    {
        var progress = PlanProgress.Load(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString()));
        var lesson = StudyPlan.Lessons[0];
        var today = new DateOnly(2026, 1, 5);

        progress.Record(lesson.PartId(0), 90, today);
        Assert.Equal((1, false, 23), (progress.PassedParts(lesson), progress.IsCompleted(lesson), progress.Score(lesson)));

        for (var part = 1; part < lesson.Parts.Count; part++)
            progress.Record(lesson.PartId(part), 90, today);
        Assert.True(progress.IsCompleted(lesson));
    }
}
