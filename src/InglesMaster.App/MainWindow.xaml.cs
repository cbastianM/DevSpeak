using System.ComponentModel;
using System.IO;
using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using InglesMaster.Core;

namespace InglesMaster.App;

public partial class MainWindow : Window
{
    private readonly Recorder _recorder = new();
    private readonly SpeechRecognizer _recognizer = new();
    private readonly VoskEngine _vosk = new();
    private VoskEngine.Session? _session; // solo mientras se graba con Vosk
    private byte[]? _lastRecording;
    private SoundPlayer? _player;
    private bool _busy;

    public MainWindow()
    {
        InitializeComponent();
        SetUpGlossary();
        _recorder.AudioAvailable += Recorder_AudioAvailable;
        ClearResult();
        SetUpVoices();
        RefreshReview();
        SetUpPlan();
    }

    private void SourceText_TextChanged(object sender, TextChangedEventArgs e)
    {
        ClearResult();
        _practicing = null;
        _sentenceIndex = -1;
        _lesson = null;
        PartNav.Visibility = Visibility.Collapsed;
        LessonTitle.Text = "Texto propio";
        LessonSubtitle.Text = "Escribe o pega cualquier texto en inglés.";
    }

    private void NewText_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || _recorder.IsRecording)
            return;

        StopSpeaking();
        SourceText.Clear();
        SourceText.Focus();
    }

    private void ShowScore(int score)
    {
        var passed = score >= LessonProgress.PassingScore;
        ScoreBadge.Background = passed ? Brush(0x1E, 0x4D, 0x33) : Brush(0x4D, 0x3A, 0x1A);
        ScoreText.Foreground = passed ? Brush(0x8E, 0xF0, 0xB4) : Brush(0xF8, 0xCD, 0x7C);
        ScoreText.Text = $"{score} / 100";
        ScoreBadge.Visibility = Visibility.Visible;
    }

    private void Edit_Click(object sender, RoutedEventArgs e)
    {
        ShowEditor();
        SourceText.Focus();
    }

    private void ShowEditor()
    {
        ResultView.Visibility = EditButton.Visibility = Visibility.Collapsed;
        SourceText.Visibility = Visibility.Visible;
    }

    private void ClearResult()
    {
        ResultText.Inlines.Clear();
        ScoreBadge.Visibility = Visibility.Collapsed;
        ShowEditor();
        ShowHint("Aquí aparecerá lo que digas al grabar.");
    }

    private void ShowHint(string hint)
    {
        SpokenText.Inlines.Clear();
        SpokenText.Inlines.Add(new Run(hint) { Foreground = Brush(0x9A, 0x9A, 0x9A), FontSize = 15 });
    }

    private void ShowSpoken(IReadOnlyList<SpokenWord> spoken)
    {
        if (spoken.Count == 0)
        {
            ShowHint("Te escucho…");
            return;
        }

        SpokenText.Inlines.Clear();
        foreach (var word in spoken)
        {
            // Lo que coincide va en blanco; lo que no está en el texto, en rojo.
            SpokenText.Inlines.Add(new Run(word.Text + " ")
            {
                Foreground = word.Matched ? Brush(0xF2, 0xF2, 0xF2) : Brush(0xFF, 0x7B, 0x7B)
            });
        }

        SpokenView.ScrollToEnd();
    }

    private static SolidColorBrush Brush(byte red, byte green, byte blue) => new(Color.FromRgb(red, green, blue));

    private async void Record_Click(object sender, RoutedEventArgs e)
    {
        if (_busy)
            return;

        _busy = true;
        try
        {
            if (_recorder.IsRecording)
                await StopAndEvaluateAsync();
            else
                await StartRecordingAsync();
        }
        catch (Exception ex)
        {
            Status.Text = $"Algo falló: {ex.Message}";
        }
        finally
        {
            _busy = false;
            RecordButton.IsEnabled = true;
            RecordButton.Tag = _recorder.IsRecording ? "recording" : null;
            RecordIcon.Text = _recorder.IsRecording ? "\uE71A" : "\uE720";
            RecordLabel.Text = _recorder.IsRecording ? "Detener" : "Grabar";
            SourceText.IsReadOnly = _recorder.IsRecording;
            Engine.IsEnabled = !_recorder.IsRecording;
            EditButton.Visibility = !_recorder.IsRecording && ResultView.Visibility == Visibility.Visible
                ? Visibility.Visible
                : Visibility.Collapsed;
        }
    }

    private async Task StartRecordingAsync()
    {
        if (string.IsNullOrWhiteSpace(SourceText.Text))
        {
            Status.Text = "Escribe o pega primero un texto en inglés.";
            return;
        }

        var useVosk = Engine.SelectedIndex == 0;
        var ready = useVosk ? VoskEngine.IsModelDownloaded : SpeechRecognizer.IsModelDownloaded;
        if (!ready && !await DownloadModelAsync(useVosk))
            return;

        StopSpeaking();
        _player?.Stop();
        ClearResult();
        ShowHint(useVosk ? "Te escucho…" : "Whisper mostrará lo que dijiste cuando pulses Detener.");

        if (useVosk)
        {
            RecordButton.IsEnabled = false;
            Status.Text = "Preparando el reconocedor…";
            var session = await Task.Run(_vosk.CreateSession);
            Show(ReadingEvaluator.Evaluate(SourceText.Text, [], stillReading: true));
            _session = session;
        }

        try
        {
            _recorder.Start();
        }
        catch
        {
            _session?.Dispose();
            _session = null;
            throw;
        }

        Status.Text = "Grabando… lee el texto y pulsa Detener.";
    }

    private void Recorder_AudioAvailable(byte[] audio, int length)
    {
        var session = _session;
        if (session is null)
            return;

        var heard = session.Accept(audio, length);

        Dispatcher.BeginInvoke(() =>
        {
            // Puede llegar después de pulsar Detener; entonces manda el resultado final.
            if (_session == session && !_busy)
                Show(ReadingEvaluator.Evaluate(SourceText.Text, heard, stillReading: true));
        });
    }

    private async Task<bool> DownloadModelAsync(bool useVosk)
    {
        var model = useVosk
            ? "de Vosk para inglés (unos 40 MB, desde alphacephei.com)"
            : "Whisper base.en (unos 148 MB, desde Hugging Face)";
        var answer = MessageBox.Show(this,
            $"Para reconocer tu voz hay que descargar una sola vez el modelo {model}. " +
            "Después funciona sin internet.\n\n¿Descargarlo ahora?",
            "Modelo de voz", MessageBoxButton.YesNo, MessageBoxImage.Question);

        if (answer != MessageBoxResult.Yes)
            return false;

        RecordButton.IsEnabled = false;
        var progress = new Progress<long>(bytes => Status.Text = $"Descargando modelo… {bytes / 1_000_000} MB");
        if (useVosk)
            await VoskEngine.DownloadModelAsync(progress);
        else
            await SpeechRecognizer.DownloadModelAsync(progress);
        return true;
    }

    private async Task StopAndEvaluateAsync()
    {
        RecordButton.IsEnabled = false;
        _lastRecording = await _recorder.StopAsync();
        ReplayButton.IsEnabled = true;
        Status.Text = "Analizando…";

        var text = SourceText.Text;
        var recording = _lastRecording;
        IReadOnlyList<Word> heard;

        if (_session is { } session)
        {
            // La grabación ya terminó, así que no quedan bloques de audio por entrar.
            _session = null;
            using (session)
                heard = session.Finish();
        }
        else
        {
            heard = await Task.Run(() => _recognizer.RecognizeAsync(recording));
        }

        if (heard.Count == 0)
        {
            ClearResult();
            Status.Text = "No entendí ninguna palabra. Revisa el micrófono con «Mi grabación».";
            return;
        }

        var result = ReadingEvaluator.Evaluate(text, heard);
        Show(result);
        ShowScore(result.Score);
        Status.Text = $"Puntuación: {result.Score} de 100.{RecordLesson(result.Score)}{UpdateReview(text, result)}";
    }

    private void Show(ReadingResult result)
    {
        ResultText.Inlines.Clear();
        SourceText.Visibility = Visibility.Collapsed;
        ResultView.Visibility = EditButton.Visibility = Visibility.Visible;
        ShowSpoken(result.Spoken);

        var text = SourceText.Text;
        var position = 0;
        var terms = Glossary.FindTerms(text);
        var highlight = (System.Windows.Media.Brush)FindResource("TermHighlight");

        foreach (var word in result.Words)
        {
            // Las palabras vienen en orden, así que se localizan una detrás de otra.
            var start = Math.Max(position, text.IndexOf(word.Word, position, StringComparison.Ordinal));

            // Lo que había entre palabra y palabra se copia tal cual: espacios, guiones, saltos de línea.
            var insideTerm = terms.Any(t => t.Start < position && t.Start + t.Length > start);
            ResultText.Inlines.Add(new Run(text[position..start]) { Background = insideTerm ? highlight : null });
            position = start + word.Word.Length;

            var hasMeaning = terms.Any(t => t.Start < position && t.Start + t.Length > start);
            var link = new Hyperlink(new Run(word.Word) { Background = hasMeaning ? highlight : null })
            {
                Foreground = word.Status switch
                {
                    WordStatus.Correct => Brush(0x5F, 0xD0, 0x8A),
                    WordStatus.Doubtful => Brush(0xF0, 0xB4, 0x55),
                    WordStatus.Pending => Brush(0x9A, 0x9A, 0x9A),
                    _ => Brush(0xFF, 0x7B, 0x7B)
                },
                TextDecorations = word.Status == WordStatus.Missing ? TextDecorations.Underline : null,
                ToolTip = word.Status switch
                {
                    WordStatus.Correct => "Bien",
                    WordStatus.Doubtful => "Se entendió, pero con poca seguridad",
                    WordStatus.Wrong => $"Se entendió «{word.Heard}»",
                    WordStatus.Pending => "Todavía sin leer",
                    _ => "No se oyó"
                }
            };
            link.Click += (_, _) =>
            {
                Speak([word.Word], WordSpeed);
                LookUp(text, start + 1, 0);
                if (word.Status == WordStatus.Wrong)
                    Status.Text = $"«{word.Word}»: se entendió «{word.Heard}».";
            };

            ResultText.Inlines.Add(link);
        }

        ResultText.Inlines.Add(new Run(text[Math.Min(position, text.Length)..]));
    }

    private void Replay_Click(object sender, RoutedEventArgs e)
    {
        if (_recorder.IsRecording || _lastRecording is null)
            return;

        StopSpeaking();
        _player?.Stop();
        _player = new SoundPlayer(new MemoryStream(_lastRecording));
        _player.Play();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (_deck.Cards.Count > 0)
            SaveDeck(); // por si quedó un significado a medio escribir

        _recorder.Dispose();
        StopSpeaking();
        _speaker.Dispose();
        _player?.Dispose();

        // Liberar un modelo mientras se está usando puede cerrar el proceso de golpe.
        if (!_busy && _session is null)
        {
            _recognizer.Dispose();
            _vosk.Dispose();
        }

        base.OnClosing(e);
    }
}
