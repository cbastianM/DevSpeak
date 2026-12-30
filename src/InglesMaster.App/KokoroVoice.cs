using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using SherpaOnnx;

namespace InglesMaster.App;

/// <summary>Audio sintetizado: muestras entre -1 y 1.</summary>
public sealed record Speech(float[] Samples, int SampleRate);

/// <summary>Voz neuronal Kokoro, que se ejecuta en la PC.</summary>
public sealed class KokoroVoice : IDisposable
{
    private const string ModelName = "kokoro-en-v0_19";
    private const string ModelUrl =
        $"https://github.com/k2-fsa/sherpa-onnx/releases/download/tts-models/{ModelName}.tar.bz2";
    private const string ModelSha256 = "912804855a04745fa77a30be545b3f9a5d15c4d66db00b88cbcd4921df605ac7";

    private readonly SemaphoreSlim _gate = new(1, 1); // el motor atiende una frase a la vez
    private OfflineTts? _tts;

    public static string ModelPath => Path.Combine(ModelStore.Folder, ModelName);

    public static bool IsModelDownloaded => File.Exists(Path.Combine(ModelPath, "model.onnx"));

    public static async Task DownloadModelAsync(IProgress<long> downloadedBytes)
    {
        Directory.CreateDirectory(ModelStore.Folder);
        var archive = Path.Combine(ModelStore.Folder, ModelName + ".tar.bz2.part");
        var unpacked = Path.Combine(ModelStore.Folder, ModelName + ".part");

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) })
        using (var response = await http.GetAsync(ModelUrl, HttpCompletionOption.ResponseHeadersRead))
        {
            response.EnsureSuccessStatusCode();
            await using var source = await response.Content.ReadAsStreamAsync();
            await using var target = File.Create(archive);

            var buffer = new byte[81920];
            long total = 0;
            int read;
            while ((read = await source.ReadAsync(buffer)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read));
                hash.AppendData(buffer, 0, read);
                total += read;
                downloadedBytes.Report(total);
            }
        }

        if (!Convert.ToHexString(hash.GetHashAndReset()).Equals(ModelSha256, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(archive);
            throw new InvalidDataException("La descarga de la voz llegó dañada. Inténtalo de nuevo.");
        }

        if (Directory.Exists(unpacked))
            Directory.Delete(unpacked, recursive: true);
        Directory.CreateDirectory(unpacked);

        await ExtractAsync(archive, unpacked);

        if (Directory.Exists(ModelPath))
            Directory.Delete(ModelPath, recursive: true);
        Directory.Move(Path.Combine(unpacked, ModelName), ModelPath);
        Directory.Delete(unpacked, recursive: true);
        File.Delete(archive);
    }

    // .NET no abre .tar.bz2; Windows 10 y 11 traen tar.exe.
    private static async Task ExtractAsync(string archive, string folder)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "tar.exe"))
        {
            WorkingDirectory = folder,
            CreateNoWindow = true,
            UseShellExecute = false
        };
        start.ArgumentList.Add("-xf");
        start.ArgumentList.Add(Path.GetRelativePath(folder, archive));

        using var tar = Process.Start(start)!;
        await tar.WaitForExitAsync();

        if (tar.ExitCode != 0)
            throw new IOException($"No se pudo descomprimir la voz (tar terminó con código {tar.ExitCode}).");
    }

    public async Task<Speech> SynthesizeAsync(string text, int voice, float speed, CancellationToken cancel)
    {
        await _gate.WaitAsync(cancel);
        try
        {
            return await Task.Run(() =>
            {
                _tts ??= Load();
                var audio = _tts.Generate(text, speed, voice);
                try
                {
                    // Si el motor no pudo cargar, no lanza nada: solo devuelve audio vacío.
                    if (audio.Handle == IntPtr.Zero || audio.NumSamples == 0)
                        throw new InvalidOperationException("La voz Kokoro no generó audio.");

                    return new Speech(audio.Samples, audio.SampleRate);
                }
                finally
                {
                    audio.Dispose(); // no implementa IDisposable, pero libera memoria nativa
                }
            }, cancel);
        }
        finally
        {
            _gate.Release();
        }
    }

    private static OfflineTts Load()
    {
        var config = new OfflineTtsConfig();
        config.Model.Kokoro.Model = Path.Combine(ModelPath, "model.onnx");
        config.Model.Kokoro.Voices = Path.Combine(ModelPath, "voices.bin");
        config.Model.Kokoro.Tokens = Path.Combine(ModelPath, "tokens.txt");
        config.Model.Kokoro.DataDir = Path.Combine(ModelPath, "espeak-ng-data");
        config.Model.NumThreads = Math.Clamp(Environment.ProcessorCount / 2, 1, 4);
        config.Model.Provider = "cpu";
        return new OfflineTts(config);
    }

    public void Dispose()
    {
        // Liberar el motor mientras genera puede cerrar el proceso de golpe.
        if (_gate.Wait(0))
            _tts?.Dispose();
    }
}
