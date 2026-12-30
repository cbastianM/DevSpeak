using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using InglesMaster.Core;

namespace InglesMaster.App;

/// <summary>El calendario del plan, la lectura de cada día y la práctica por partes.</summary>
public partial class MainWindow
{
    private sealed record DayCell(
        DateOnly Date, string Number, string Title, string Status, Brush StatusBrush,
        Brush Border, Brush Background, double Opacity, string? Tip);

    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");

    private static readonly string ProgressPath = Path.Combine(
        Path.GetDirectoryName(ModelStore.Folder)!, "datos", "progreso.json");

    private static readonly string StartPath = Path.Combine(
        Path.GetDirectoryName(ModelStore.Folder)!, "datos", "calendario.json");

    private readonly PlanProgress _progress = PlanProgress.Load(ProgressPath);
    private StudyCalendar _calendar = null!;
    private const int WeeksShown = 5;

    private DateOnly _page;     // lunes de la primera semana que se ve
    private DateOnly _selected; // día elegido en el calendario
    private Lesson? _lesson;    // la lectura que está en el editor, si no se ha cambiado
    private int _part;

    private Lesson? SelectedLesson => _calendar.Day(_selected, _progress.Score).Lesson;

    private void SetUpPlan()
    {
        var start = PlanStart.Load(StartPath);
        if (start is null)
        {
            start = StudyCalendar.MondayOf(Today);
            SaveStart(start.Value);
        }

        _calendar = new StudyCalendar(start.Value, StudyPlan.Lessons);
        SelectDay(Today);

        // Se abre lo más atrasado; si se va al día, lo de hoy.
        var pending = StudyPlan.Lessons
            .Where((lesson, i) => _calendar.DateOf(i) <= Today && !_progress.IsCompleted(lesson))
            .FirstOrDefault();
        var lessonToOpen = pending ?? _calendar.Day(Today, _progress.Score).Lesson ?? StudyPlan.Lessons[0];
        OpenLesson(lessonToOpen, FirstPendingPart(lessonToOpen));
    }

    private void SaveStart(DateOnly start)
    {
        try
        {
            PlanStart.Save(StartPath, start);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status.Text = $"No se pudo guardar la fecha de inicio: {ex.Message}";
        }
    }

    private void SelectDay(DateOnly date)
    {
        _selected = date;
        // Se ve la semana anterior (si ya es parte del plan), la elegida y las siguientes.
        var previousWeek = StudyCalendar.MondayOf(date).AddDays(-7);
        _page = previousWeek < _calendar.Start ? StudyCalendar.MondayOf(date) : previousWeek;
        RefreshCalendar();
        ShowDay();
    }

    private void RefreshCalendar()
    {
        var last = _page.AddDays(WeeksShown * 7 - 1);
        var from = _page.ToString("MMMM yyyy", Spanish);
        var to = last.ToString("MMMM yyyy", Spanish);
        var title = from == to ? from : $"{from} – {to}";
        MonthTitle.Text = char.ToUpper(title[0], Spanish) + title[1..];

        CalendarGrid.ItemsSource = Enumerable.Range(0, WeeksShown * 7)
            .Select(i => CellFor(_page.AddDays(i)))
            .ToList();

        var completed = StudyPlan.Lessons.Count(_progress.IsCompleted);
        var parts = StudyPlan.Lessons.Sum(l => l.Parts.Count);
        var passed = StudyPlan.Lessons.Sum(_progress.PassedParts);
        PlanBar.Maximum = parts;
        PlanBar.Value = passed;
        PlanSummary.Text = $"{completed} de {StudyPlan.Lessons.Count} lecturas completadas · {passed} de {parts} partes superadas";
    }

    private DayCell CellFor(DateOnly date)
    {
        var day = _calendar.Day(date, _progress.Score);
        var title = "";
        var status = "";
        var statusBrush = Brush(0x8D, 0x95, 0xAA);
        var background = Brush(0x18, 0x1C, 0x27);

        if (day.Lesson is { } lesson)
        {
            title = day.IsReview ? $"↻ {lesson.Title}" : lesson.Title;
            background = day.IsReview ? Brush(0x1C, 0x20, 0x2D) : Brush(0x23, 0x28, 0x38);

            if (!day.IsReview)
            {
                if (_progress.IsCompleted(lesson))
                {
                    status = "✓";
                    statusBrush = Brush(0x5F, 0xD0, 0x8A);
                    background = Brush(0x1A, 0x3A, 0x2B);
                }
                else if (_progress.IsStarted(lesson))
                {
                    status = $"{_progress.PassedParts(lesson)}/{lesson.Parts.Count}";
                    statusBrush = Brush(0xF0, 0xB4, 0x55);
                }
                else if (date < Today)
                {
                    status = "!";
                    statusBrush = Brush(0xF0, 0xB4, 0x55);
                }
            }
        }

        var border = date == _selected ? Brush(0x4F, 0x7D, 0xF3)
            : date == Today ? Brush(0x8D, 0x95, 0xAA)
            : Brushes.Transparent;

        // El nombre del mes aparece en la primera casilla y cada día 1.
        var number = date == _page || date.Day == 1 ? date.ToString("d MMM", Spanish) : date.Day.ToString();

        return new DayCell(date, number, title, status, statusBrush, border, background,
            date < Today && date != _selected ? 0.75 : 1,
            day.Lesson is null ? null : $"{day.Lesson.Title} · doble clic para practicar");
    }

    private void ShowDay()
    {
        var day = _calendar.Day(_selected, _progress.Score);
        var date = _selected.ToString("dddd d 'de' MMMM", Spanish).ToUpper(Spanish);

        DetailPanel.Visibility = day.Lesson is null ? Visibility.Collapsed : Visibility.Visible;
        if (day.Lesson is not { } lesson)
        {
            DetailDate.Text = $"{date} · SIN LECTURA (FUERA DEL PLAN)";
            return;
        }

        DetailDate.Text = day.IsReview ? $"{date} · REPASO DE LA SEMANA" : date;
        DetailTitle.Text = lesson.Title;
        DetailMeta.Text = $"Semana {lesson.Week} · Nivel {lesson.Level} · {lesson.WordCount} palabras · " +
            $"{_progress.PassedParts(lesson)} de {lesson.Parts.Count} partes superadas\n{lesson.Focus}";
        DetailText.Text = lesson.Text;
        DetailVocabulary.ItemsSource = lesson.Vocabulary;
        VocabularyNote.Text = "";
        LessonScroll.ScrollToTop();
    }

    private int FirstPendingPart(Lesson lesson)
    {
        for (var i = 0; i < lesson.Parts.Count; i++)
        {
            if (_progress.Get(lesson.PartId(i))?.Passed != true)
                return i;
        }

        return 0;
    }

    private void OpenLesson(Lesson lesson, int part)
    {
        SourceText.Text = lesson.Parts[part];
        ClearResult(); // por si ya era el texto actual
        _practicing = null;
        _sentenceIndex = -1;
        _lesson = lesson; // después de cambiar el texto, que anula la lectura anterior
        _part = part;

        LessonTitle.Text = lesson.Title;
        LessonSubtitle.Text = $"Semana {lesson.Week}, día {lesson.Day} · Nivel {lesson.Level} · {lesson.Focus}";
        PartNav.Visibility = Visibility.Visible;
        PartLabel.Text = $"Parte {part + 1} de {lesson.Parts.Count}";
        PreviousPartButton.IsEnabled = part > 0;
        NextPartButton.IsEnabled = part < lesson.Parts.Count - 1;
    }

    private void PreviousPart_Click(object sender, RoutedEventArgs e) => ChangePart(-1);

    private void NextPart_Click(object sender, RoutedEventArgs e) => ChangePart(1);

    private void ChangePart(int step)
    {
        if (_lesson is null || _busy || _recorder.IsRecording)
            return;

        StopSpeaking();
        OpenLesson(_lesson, Math.Clamp(_part + step, 0, _lesson.Parts.Count - 1));
        Status.Text = "Escúchala primero y después pulsa Grabar.";
    }

    /// <summary>Guarda la puntuación si se estaba leyendo una parte del plan. Devuelve el aviso.</summary>
    private string RecordLesson(int score)
    {
        if (_lesson is null)
            return "";

        _progress.Record(_lesson.PartId(_part), score, Today);
        try
        {
            _progress.Save();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return $" No se pudo guardar el avance: {ex.Message}";
        }

        RefreshCalendar();
        ShowDay();

        if (_progress.IsCompleted(_lesson))
            return " Lectura completada.";

        return score >= LessonProgress.PassingScore
            ? " Parte superada: sigue con la siguiente."
            : $" Para superar la parte necesitas {LessonProgress.PassingScore} puntos.";
    }

    private void Day_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: DayCell cell })
            return;

        _selected = cell.Date;
        RefreshCalendar();
        ShowDay();
    }

    private void Day_DoubleClick(object sender, MouseButtonEventArgs e) => PracticeSelected();

    private void PreviousPage_Click(object sender, RoutedEventArgs e) => ChangePage(-1);

    private void NextPage_Click(object sender, RoutedEventArgs e) => ChangePage(1);

    private void ChangePage(int step)
    {
        _page = _page.AddDays(step * WeeksShown * 7);
        RefreshCalendar();
    }

    private void Today_Click(object sender, RoutedEventArgs e) => SelectDay(Today);

    private void Restart_Click(object sender, RoutedEventArgs e)
    {
        var answer = MessageBox.Show(this,
            "La primera lectura pasará al lunes de esta semana. Tus puntuaciones se conservan.\n\n¿Cambiar la fecha?",
            "Calendario", MessageBoxButton.YesNo, MessageBoxImage.Question);

        if (answer != MessageBoxResult.Yes)
            return;

        var start = StudyCalendar.MondayOf(Today);
        SaveStart(start);
        _calendar = new StudyCalendar(start, StudyPlan.Lessons);
        SelectDay(Today);
    }

    private void PracticeLesson_Click(object sender, RoutedEventArgs e) => PracticeSelected();

    private void PracticeSelected()
    {
        if (SelectedLesson is not { } lesson)
            return;

        MainTabs.SelectedIndex = 0;
        if (_busy || _recorder.IsRecording)
        {
            Status.Text = "Termina primero la grabación actual.";
            return;
        }

        StopSpeaking();
        OpenLesson(lesson, FirstPendingPart(lesson));
        Status.Text = "Escúchala primero y después pulsa Grabar.";
    }

    private void ListenAll_Click(object sender, RoutedEventArgs e)
    {
        if (_speech is not null)
        {
            StopSpeaking();
            return;
        }

        if (SelectedLesson is { } lesson)
            Speak(Sentences.Split(lesson.Text).Select(s => s.Text).ToList());
    }

    private void AddVocabulary_Click(object sender, RoutedEventArgs e)
    {
        if (SelectedLesson is not { } lesson)
            return;

        var added = lesson.Vocabulary.Count(item =>
            _deck.AddVocabulary(item.Term, lesson.SentenceWith(item.Term), item.Meaning, Today));

        SaveDeck();
        RefreshReview();
        VocabularyNote.Text = added == 0
            ? "Este vocabulario ya estaba en el repaso."
            : $"Términos añadidos al repaso: {added}.";
    }
}
