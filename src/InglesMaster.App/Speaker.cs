using System.IO;
using System.Speech.Synthesis;
using NAudio.Wave;

namespace InglesMaster.App;

/// <summary>Una voz para elegir. Sin número de Kokoro es la voz de Windows.</summary>
public sealed record VoiceOption(string Label, int? KokoroId)
{
    public override string ToString() => Label;
}

/// <summary>Lee frases en voz alta con Kokoro o con la voz de Windows.</summary>
public sealed class Speaker : IDisposable
{
    private readonly KokoroVoice _kokoro = new();
    private readonly SpeechSynthesizer _windows = new();
    private readonly bool _hasWindowsVoice;

    public Speaker()
    {
        var english = _windows.GetInstalledVoices()
            .FirstOrDefault(v => v.Enabled && v.VoiceInfo.Culture?.TwoLetterISOLanguageName == "en");

        if (english is not null)
        {
            _windows.SelectVoice(english.VoiceInfo.Name!);
            _hasWindowsVoice = true;
        }

        List<VoiceOption> voices =
        [
            new("Bella (EE. UU., mujer)", 1),
            new("Sarah (EE. UU., mujer)", 3),
            new("Michael (EE. UU., hombre)", 6),
            new("Adam (EE. UU., hombre)", 5),
            new("Emma (británica, mujer)", 7),
            new("George (británico, hombre)", 9)
        ];
        if (_hasWindowsVoice)
            voices.Add(new("Voz de Windows", null));
        Voices = voices;
    }

    public IReadOnlyList<VoiceOption> Voices { get; }

    /// <param name="speed">1 es la velocidad normal.</param>
    public async Task SpeakAsync(IReadOnlyList<string> parts, VoiceOption voice, float speed, CancellationToken cancel)
    {
        if (voice.KokoroId is not { } id)
        {
            await SpeakWithWindowsAsync(string.Join(" ", parts), speed, cancel);
            return;
        }

        // Mientras suena una frase se prepara la siguiente, para no dejar huecos.
        Task<Speech>? next = null;
        for (var i = 0; i < parts.Count; i++)
        {
            var speech = await (next ?? _kokoro.SynthesizeAsync(parts[i], id, speed, cancel));
            next = i + 1 < parts.Count ? _kokoro.SynthesizeAsync(parts[i + 1], id, speed, cancel) : null;
            cancel.ThrowIfCancellationRequested();
            await PlayAsync(speech, cancel);
        }
    }

    private static async Task PlayAsync(Speech speech, CancellationToken cancel)
    {
        var pcm = new byte[speech.Samples.Length * 2];
        for (var i = 0; i < speech.Samples.Length; i++)
        {
            var sample = (short)(Math.Clamp(speech.Samples[i], -1f, 1f) * short.MaxValue);
            BitConverter.TryWriteBytes(pcm.AsSpan(i * 2), sample);
        }

        using var source = new RawSourceWaveStream(new MemoryStream(pcm), new WaveFormat(speech.SampleRate, 16, 1));
        using var output = new WaveOut();
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        output.PlaybackStopped += (_, e) =>
        {
            if (e.Exception is null)
                finished.TrySetResult();
            else
                finished.TrySetException(e.Exception);
        };

        output.Init(source);
        output.Play();

        using (cancel.Register(output.Stop))
            await finished.Task;

        cancel.ThrowIfCancellationRequested();
    }

    private async Task SpeakWithWindowsAsync(string text, float speed, CancellationToken cancel)
    {
        var finished = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var prompt = new Prompt(text);
        void Completed(object? sender, SpeakCompletedEventArgs e)
        {
            if (e.Prompt == prompt)
                finished.TrySetResult();
        }

        _windows.SpeakCompleted += Completed;
        try
        {
            _windows.Rate = Math.Clamp((int)Math.Round((speed - 1) * 10), -10, 10);
            _windows.SpeakAsync(prompt);
            using (cancel.Register(_windows.SpeakAsyncCancelAll))
                await finished.Task;
            cancel.ThrowIfCancellationRequested();
        }
        finally
        {
            _windows.SpeakCompleted -= Completed;
        }
    }

    public void Dispose()
    {
        _windows.Dispose();
        _kokoro.Dispose();
    }
}
