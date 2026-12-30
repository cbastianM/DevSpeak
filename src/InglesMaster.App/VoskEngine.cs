using System.IO;
using System.IO.Compression;
using System.Net.Http;
using InglesMaster.Core;
using Vosk;

namespace InglesMaster.App;

/// <summary>Reconocimiento local con Vosk: entrega palabras mientras se habla.</summary>
public sealed class VoskEngine : IDisposable
{
    private const string ModelName = "vosk-model-small-en-us-0.15";
    private const string ModelUrl = $"https://alphacephei.com/vosk/models/{ModelName}.zip";


    private Model? _model;

    public static string ModelPath => Path.Combine(ModelStore.Folder, ModelName);

    public static bool IsModelDownloaded => Directory.Exists(ModelPath);

    public static async Task DownloadModelAsync(IProgress<long> downloadedBytes)
    {
        Directory.CreateDirectory(ModelStore.Folder);
        var zip = Path.Combine(ModelStore.Folder, ModelName + ".zip.part");
        var unpacked = Path.Combine(ModelStore.Folder, ModelName + ".part");

        using (var http = new HttpClient())
        using (var response = await http.GetAsync(ModelUrl, HttpCompletionOption.ResponseHeadersRead))
        {
            response.EnsureSuccessStatusCode();
            await using var source = await response.Content.ReadAsStreamAsync();
            await using var target = File.Create(zip);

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

        // Se descomprime aparte y se mueve al final, para no dejar un modelo a medias.
        if (Directory.Exists(unpacked))
            Directory.Delete(unpacked, recursive: true);

        await Task.Run(() => ZipFile.ExtractToDirectory(zip, unpacked));
        Directory.Move(Path.Combine(unpacked, ModelName), ModelPath);
        Directory.Delete(unpacked, recursive: true);
        File.Delete(zip);
    }

    /// <summary>Carga el modelo la primera vez; tarda un poco.</summary>
    public Session CreateSession()
    {
        if (_model is null)
        {
            Vosk.Vosk.SetLogLevel(-1);
            _model = new Model(ModelPath);
        }

        return new Session(_model);
    }

    public void Dispose() => _model?.Dispose();

    /// <summary>Una lectura. No es segura entre hilos: se alimenta desde el hilo de grabación.</summary>
    public sealed class Session : IDisposable
    {
        private readonly VoskRecognizer _recognizer;
        private readonly List<Word> _closed = [];

        internal Session(Model model)
        {
            _recognizer = new VoskRecognizer(model, 16000f);
            _recognizer.SetWords(true);
        }

        /// <param name="audio">PCM mono de 16 kHz y 16 bits.</param>
        /// <returns>Todo lo oído hasta ahora.</returns>
        public IReadOnlyList<Word> Accept(byte[] audio, int length)
        {
            if (_recognizer.AcceptWaveform(audio, length))
            {
                _closed.AddRange(VoskOutput.ParseResult(_recognizer.Result()));
                return [.. _closed];
            }

            return [.. _closed, .. VoskOutput.ParsePartial(_recognizer.PartialResult())];
        }

        /// <summary>Cierra lo que quedaba pendiente y devuelve la lectura completa.</summary>
        public IReadOnlyList<Word> Finish()
        {
            _closed.AddRange(VoskOutput.ParseResult(_recognizer.FinalResult()));
            return [.. _closed];
        }

        public void Dispose() => _recognizer.Dispose();
    }
}
