using System.ComponentModel;
using System.IO;
using NAudio.Wave;

namespace PedaleraVirtual.Audio;

/// <summary>
/// Grabador a WAV (24 bits, mono). Graba la guitarra procesada y, opcionalmente, la señal limpia
/// y la mezcla con la batería, cada una en su archivo. El hilo de audio solo copia muestras a
/// buffers circulares; un hilo de escritura las vuelca al disco.
/// </summary>
public sealed class Recorder : INotifyPropertyChanged, IDisposable
{
    private readonly RingBuffer _wet = new(1 << 19);
    private readonly RingBuffer _dry = new(1 << 19);
    private readonly RingBuffer _mix = new(1 << 19);
    private readonly float[] _scratch = new float[1 << 15];
    private volatile bool _recording;
    private volatile bool _stopRequested;
    private Thread? _writer;
    private WaveFileWriter? _wetWriter, _dryWriter, _mixWriter;
    private long _samples;
    private int _fs = 48000;
    private int _dropped;

    public string Folder { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Mictlxn Guitar Amp", "Grabaciones");

    public bool IsRecording => _recording;
    /// <summary>Guardar también la guitarra sin efectos.</summary>
    public bool SaveClean { get; set; } = true;
    /// <summary>Guardar también la mezcla guitarra + batería (solo si la batería está sonando al empezar).</summary>
    public bool SaveMix { get; set; } = true;
    public bool RecordingMix => _mixWriter != null;

    private string _lastFile = "";
    public string LastFile { get => _lastFile; private set { _lastFile = value; Raise(nameof(LastFile)); Raise(nameof(HasLastFile)); } }
    public bool HasLastFile => !string.IsNullOrEmpty(_lastFile);

    public TimeSpan Elapsed => TimeSpan.FromSeconds(Interlocked.Read(ref _samples) / (double)_fs);
    public int DroppedSamples => _dropped;

    public event Action<string>? Error;

    public string Start(int sampleRate, string presetName, bool withMix)
    {
        if (_recording) return LastFile;
        _fs = sampleRate;
        Directory.CreateDirectory(Folder);
        var safe = string.Concat(presetName.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim();
        if (safe.Length == 0) safe = "sin preset";
        var stamp = DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss");
        var baseName = $"{stamp} - {safe}";
        var fmt = new WaveFormat(sampleRate, 24, 1);
        var wetPath = Path.Combine(Folder, baseName + (withMix && SaveMix ? " (guitarra).wav" : ".wav"));
        _wetWriter = new WaveFileWriter(wetPath, fmt);
        _dryWriter = SaveClean ? new WaveFileWriter(Path.Combine(Folder, baseName + " (limpia).wav"), fmt) : null;
        _mixWriter = withMix && SaveMix ? new WaveFileWriter(Path.Combine(Folder, baseName + " (mezcla con batería).wav"), fmt) : null;
        _wet.Clear(); _dry.Clear(); _mix.Clear();
        Interlocked.Exchange(ref _samples, 0);
        _dropped = 0;
        _stopRequested = false;
        _writer = new Thread(WriterLoop) { IsBackground = true, Name = "Grabador WAV", Priority = ThreadPriority.BelowNormal };
        _recording = true;
        _writer.Start();
        LastFile = _mixWriter != null ? Path.Combine(Folder, baseName + " (mezcla con batería).wav") : wetPath;
        Raise(nameof(IsRecording)); Raise(nameof(RecordingMix));
        return LastFile;
    }

    public void Stop()
    {
        if (!_recording) return;
        _recording = false;
        _stopRequested = true;
        _writer?.Join(3000);
        _writer = null;
        Raise(nameof(IsRecording)); Raise(nameof(RecordingMix));
    }

    /// <summary>Llamado desde el hilo de audio con el mismo bloque: limpia, guitarra procesada y mezcla con batería.</summary>
    public void Feed(ReadOnlySpan<float> dry, ReadOnlySpan<float> wet, ReadOnlySpan<float> mix)
    {
        if (!_recording) return;
        int w = _wet.Write(wet);
        if (w < wet.Length) _dropped += wet.Length - w;
        if (_dryWriter != null) _dry.Write(dry);
        if (_mixWriter != null) _mix.Write(mix);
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
            try { _mixWriter?.Dispose(); } catch { }
            _wetWriter = null; _dryWriter = null; _mixWriter = null;
        }
    }

    private bool Drain()
    {
        bool any = false;
        any |= DrainOne(_wet, _wetWriter);
        any |= DrainOne(_dry, _dryWriter);
        any |= DrainOne(_mix, _mixWriter);
        if (any) { _wetWriter?.Flush(); _dryWriter?.Flush(); _mixWriter?.Flush(); }
        return any;
    }

    private bool DrainOne(RingBuffer ring, WaveFileWriter? writer)
    {
        if (writer == null) return false;
        bool any = false; int n;
        while ((n = ring.Read(_scratch)) > 0) { writer.WriteSamples(_scratch, 0, n); any = true; }
        return any;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Raise(string n) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));

    public void Dispose() => Stop();
}
