using System.Windows;
using System.Windows.Controls;
using InglesMaster.Core;

namespace InglesMaster.App;

/// <summary>Escuchar el texto: entero, frase por frase o una palabra.</summary>
public partial class MainWindow
{
    private const float WordSpeed = 0.85f; // una palabra suelta se entiende mejor algo más lenta

    private readonly Speaker _speaker = new();
    private CancellationTokenSource? _speech; // la lectura en curso
    private int _sentenceIndex = -1;
    private bool _downloadingVoice;

    private void SetUpVoices()
    {
        Voices.ItemsSource = _speaker.Voices;
        Voices.SelectedIndex = 0;
    }

    private void StopSpeaking() => _speech?.Cancel();

    private async void Speak(IReadOnlyList<string> parts, float speedFactor = 1f)
    {
        // Mientras se graba, la voz de la PC entraría por el micrófono.
        if (_recorder.IsRecording || _busy || parts.Count == 0 || Voices.SelectedItem is not VoiceOption voice)
            return;

        StopSpeaking();
        if (voice.KokoroId is not null && !KokoroVoice.IsModelDownloaded && !await DownloadVoiceAsync())
            return;

        var speech = new CancellationTokenSource();
        _speech = speech;
        ShowListening(true);
        try
        {
            await _speaker.SpeakAsync(parts, voice, (float)SpeedSlider.Value * speedFactor, speech.Token);
        }
        catch (OperationCanceledException)
        {
            // Se pulsó Parar o se pidió otra lectura.
        }
        catch (Exception ex)
        {
            Status.Text = $"No se pudo leer en voz alta: {ex.Message}";
        }
        finally
        {
            if (_speech == speech)
            {
                _speech = null;
                ShowListening(false);
            }

            speech.Dispose();
        }
    }

    private void ShowListening(bool listening)
    {
        ListenIcon.Text = listening ? "\uE71A" : "\uE767";
        ListenLabel.Text = listening ? "Parar" : "Escuchar";
        ListenAllIcon.Text = ListenIcon.Text;
        ListenAllLabel.Text = listening ? "Parar" : "Escuchar completa";
    }

    private async Task<bool> DownloadVoiceAsync()
    {
        if (_downloadingVoice)
            return false;

        var answer = MessageBox.Show(this,
            "La voz Kokoro se descarga una sola vez (unos 305 MB, desde GitHub). " +
            "Después funciona sin internet.\n\n¿Descargarla ahora?",
            "Voz", MessageBoxButton.YesNo, MessageBoxImage.Question);

        if (answer != MessageBoxResult.Yes)
            return false;

        _downloadingVoice = true;
        try
        {
            var progress = new Progress<long>(bytes =>
            {
                if (_downloadingVoice)
                    Status.Text = $"Descargando la voz… {bytes / 1_000_000} MB";
            });
            await KokoroVoice.DownloadModelAsync(progress);
            Status.Text = "Voz descargada.";
            return true;
        }
        catch (Exception ex)
        {
            Status.Text = $"No se pudo descargar la voz: {ex.Message}";
            return false;
        }
        finally
        {
            _downloadingVoice = false;
        }
    }

    private void Listen_Click(object sender, RoutedEventArgs e)
    {
        if (_speech is not null)
        {
            StopSpeaking();
            return;
        }

        Speak(Sentences.Split(SourceText.Text).Select(s => s.Text).ToList());
    }

    private void NextSentence_Click(object sender, RoutedEventArgs e) => SpeakSentence(_sentenceIndex + 1);

    private void RepeatSentence_Click(object sender, RoutedEventArgs e) => SpeakSentence(Math.Max(_sentenceIndex, 0));

    private void SpeakSentence(int index)
    {
        var sentences = Sentences.Split(SourceText.Text);
        if (sentences.Count == 0 || _recorder.IsRecording || _busy)
            return;

        _sentenceIndex = index % sentences.Count;
        var sentence = sentences[_sentenceIndex];

        // Se resalta en el editor; si se están viendo los colores, basta con el aviso de abajo.
        SourceText.Select(sentence.Start, sentence.Text.Length);
        Status.Text = $"Frase {_sentenceIndex + 1} de {sentences.Count}: {sentence.Text}";
        Speak([sentence.Text]);
    }

    private void Speed_Changed(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        // El evento llega también mientras se construye la ventana.
        if (SpeedLabel is not null)
            SpeedLabel.Text = $"{e.NewValue:0.0}×";
    }
}
