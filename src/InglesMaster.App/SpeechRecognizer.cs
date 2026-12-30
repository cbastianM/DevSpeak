using System.IO;
using InglesMaster.Core;
using Whisper.net;
using Whisper.net.Ggml;

namespace InglesMaster.App;

/// <summary>Reconocimiento de voz local con Whisper: el audio no sale de la PC.</summary>
public sealed class SpeechRecognizer : IDisposable
{
    private WhisperFactory? _factory;

    public static string ModelPath => Path.Combine(ModelStore.Folder, "ggml-base.en.bin");

    public static bool IsModelDownloaded => File.Exists(ModelPath);

    public static async Task DownloadModelAsync(IProgress<long> downloadedBytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(ModelPath)!);

        // Se escribe en un archivo temporal para no dejar un modelo a medias si se corta la descarga.
        var partial = ModelPath + ".part";
        await using (var source = await WhisperGgmlDownloader.Default.GetGgmlModelAsync(GgmlType.BaseEn))
        await using (var target = File.Create(partial))
        {
            var buffer = new byte[81920];
            long total = 0;
            int read;
            while ((read = await source.ReadAsync(buffer)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read));
                total += read;
                downloadedBytes.Report(total);
            }
        }

        File.Move(partial, ModelPath, overwrite: true);
    }

    /// <param name="wav">Audio WAV mono de 16 kHz y 16 bits.</param>
    public async Task<IReadOnlyList<Word>> RecognizeAsync(byte[] wav)
    {
        _factory ??= WhisperFactory.FromPath(ModelPath);

        // A propósito no se le pasa el texto esperado: Whisper "oiría" lo que debería oír.
        await using var processor = _factory.CreateBuilder()
            .WithLanguage("en")
            .WithProbabilities()
            .Build();

        var tokens = new List<SpeechToken>();
        using var stream = new MemoryStream(wav);

        await foreach (var segment in processor.ProcessAsync(stream))
        {
            // Marcas como [BLANK_AUDIO] o (music) no son palabras dichas.
            var text = segment.Text.Trim();
            if (text.StartsWith('[') || text.StartsWith('('))
                continue;

            tokens.AddRange(segment.Tokens.Select(t => new SpeechToken(t.Text ?? "", t.Probability)));
        }

        return Words.FromTokens(tokens);
    }

    public void Dispose() => _factory?.Dispose();
}
