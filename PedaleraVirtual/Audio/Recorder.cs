using System.ComponentModel;
using System.IO;
using NAudio.Wave;

namespace PedaleraVirtual.Audio;

/// <summary>
/// Grabador a WAV (24 bits, mono). Graba la señal procesada y, opcionalmente, la señal limpia
/// en un segundo archivo. El hilo de audio solo copia muestras a buffers circulares;
/// un hilo de escritura las vuelca al disco.
/// </summary>
public sealed class Recorder : INotifyPropertyChanged, IDisposable
{
    private readonly RingBuffer _wet = new(1 << 19);
    private readonly RingBuffer _dry = new(1 << 19);
    private readonly float[] _scratch = new float[1 << 15];
    private volatile bool _recording;
    private volatile bool _stopRequested;
    private Thread? _writer;
    private WaveFileWriter? _wetWriter, _dryWriter;
    private long _samples;
    private int _fs = 48000;
    private int _dropped;

    public string Folder { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Pedalera Virtual", "Grabaciones");

    public bool IsRecording => _recording;
    public bool SaveClean { get; set; } = true;

    private string _lastFile = "";
    public string LastFile { get => _lastFile; private set { _lastFile = value; Raise(nameof(LastFile)); Raise(nameof(HasLastFile)); } }
    public bool HasLastFile => !string.IsNullOrEmpty(_lastFile);

    /// <summary>Duración grabada hasta ahora.</summary>
    public TimeSpan Elapsed => TimeSpan.FromSeconds(Interlocked.Read(ref _samples) / (double)_fs);
    public int DroppedSamples => _dropped;

    public event Action<string>? Error;

    public string Start(int sampleRate, string presetName)
    {
        if (_recording) return LastFile;
        _fs = sampleRate;
        Directory.CreateDirectory(Folder);
        var safe = string.Concat(presetName.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim();
        if (safe.Length == 0) safe = "sin preset";
        var stamp = DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss");
        var baseName = $"{stamp} - {safe}";
        var wetPath = Path.Combine(Folder, baseName + ".wav");
        var dryPath = Path.Combine(Folder, baseName + " (limpia).wav");
        var fmt = new WaveFormat(sampleRate, 24, 1);
        _wetWriter = new WaveFileWriter(wetPath, fmt);
        _dryWriter = SaveClean ? new WaveFileWriter(dryPath, fmt) : null;
        _wet.Clear(); _dry.Clear();
        Interlocked.Exchange(ref _samples, 0);
        _dropped = 0;
        _stopRequested = false;
        _writer = new Thread(WriterLoop) { IsBackground = true, Name = "Grabador WAV", Priority = ThreadPriority.BelowNormal };
        _recording = true;
        _writer.Start();
        LastFile = wetPath;
        Raise(nameof(IsRecording));
        return wetPath;
    }

    public void Stop()
    {
        if (!_recording) return;
        _recording = false;
        _stopRequested = true;
        _writer?.Join(3000);
        _writer = null;
        Raise(nameof(IsRecording));
    }

    /// <summary>Llamado desde el hilo de audio: señal limpia y señal procesada del mismo bloque.</summary>
    public void Feed(ReadOnlySpan<float> dry, ReadOnlySpan<float> wet)
    {
        if (!_recording) return;
        int w = _wet.Write(wet);
        if (w < wet.Length) _dropped += wet.Length - w;
        if (_dryWriter != null) _dry.Write(dry);
        Interlocked.Add(ref _samples, wet.Length);
    }

    private void WriterLoop()
    {
        try
        {
            while (true)
            {
                bool wrote = Drain();
                if (_stopRequested && !wrote) break;
                if (!wrote) Thread.Sleep(40);
            }
            Drain();
        }
        catch (Exception ex)
        {
            Error?.Invoke("Error al grabar: " + ex.Message);
        }
        finally
        {
            try { _wetWriter?.Dispose(); } catch { }
            try { _dryWriter?.Dispose(); } catch { }
            _wetWriter = null; _dryWriter = null;
        }
    }

    private bool Drain()
    {
        bool any = false;
        int n;
        while ((n = _wet.Read(_scratch)) > 0)
        {
            _wetWriter?.WriteSamples(_scratch, 0, n);
            any = true;
        }
        if (_dryWriter != null)
        {
            while ((n = _dry.Read(_scratch)) > 0)
            {
                _dryWriter.WriteSamples(_scratch, 0, n);
                any = true;
            }
        }
        if (any) { _wetWriter?.Flush(); _dryWriter?.Flush(); }
        return any;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Raise(string n) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));

    public void Dispose() => Stop();
}
