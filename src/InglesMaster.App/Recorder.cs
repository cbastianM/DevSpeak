using System.IO;
using NAudio.Wave;

namespace InglesMaster.App;

/// <summary>Graba del micrófono predeterminado en el formato que necesita Whisper.</summary>
public sealed class Recorder : IDisposable
{
    private static readonly WaveFormat Format = new(16000, 16, 1);

    private WaveIn? _input;
    private MemoryStream? _audio;
    private TaskCompletionSource<byte[]>? _finished;

    public bool IsRecording => _input is not null;

    /// <summary>Cada bloque de audio según llega. Puede ejecutarse fuera del hilo de la ventana.</summary>
    public event Action<byte[], int>? AudioAvailable;

    public void Start()
    {
        var audio = new MemoryStream();
        var input = new WaveIn { WaveFormat = Format };
        var writer = new WaveFileWriter(audio, Format);
        var finished = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);

        input.DataAvailable += (_, e) =>
        {
            writer.Write(e.Buffer, 0, e.BytesRecorded);
            AudioAvailable?.Invoke(e.Buffer, e.BytesRecorded);
        };
        input.RecordingStopped += (_, e) =>
        {
            writer.Dispose(); // completa la cabecera WAV
            if (e.Exception is null)
                finished.TrySetResult(audio.ToArray());
            else
                finished.TrySetException(e.Exception);
        };

        try
        {
            input.StartRecording();
        }
        catch
        {
            input.Dispose();
            writer.Dispose();
            throw;
        }

        _input = input;
        _audio = audio;
        _finished = finished;
    }

    public async Task<byte[]> StopAsync()
    {
        var input = _input ?? throw new InvalidOperationException("No se está grabando.");
        input.StopRecording();
        try
        {
            return await _finished!.Task;
        }
        finally
        {
            input.Dispose();
            _audio?.Dispose();
            _input = null;
        }
    }

    public void Dispose()
    {
        _input?.Dispose();
        _input = null;
    }
}
