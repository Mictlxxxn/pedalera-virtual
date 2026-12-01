using System.Diagnostics;
using System.IO;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using PedaleraVirtual.Dsp;

namespace PedaleraVirtual.Audio;

public enum AudioBackend { Wasapi, Asio }
public enum InputChannelMode { Left, Right, Mix }

public sealed record DeviceInfo(string Id, string Name)
{
    public override string ToString() => Name;
}

public sealed class EngineSettings
{
    public AudioBackend Backend { get; set; } = AudioBackend.Wasapi;
    public string? InputDeviceId { get; set; }
    public string? OutputDeviceId { get; set; }
    public string? AsioDriver { get; set; }
    public int BufferMs { get; set; } = 10;
    public bool Exclusive { get; set; } = true;
    public InputChannelMode InputChannel { get; set; } = InputChannelMode.Left;
    public int PreferredSampleRate { get; set; } = 48000;
}

/// <summary>
/// Motor de audio en tiempo real. Captura la guitarra, la pasa por la cadena de efectos y la reproduce.
/// Backends: WASAPI (exclusivo o compartido) y ASIO.
/// </summary>
public sealed class AudioEngine : IDisposable
{
    private static readonly Guid FloatSubtype = new("00000003-0000-0010-8000-00aa00389b71");

    public SignalChain Chain { get; } = new();
    public DemoRiff Demo { get; } = new();
    public Tuner Tuner { get; } = new();
    public Recorder Recorder { get; } = new();
    public Metronome Metronome { get; } = new();
    public DrumMachine Drums { get; }
    public Looper Looper { get; } = new();
    private float[] _dryCopy = new float[4096];
    private float[] _drumBuf = new float[4096];
    private float[] _mixBuf = new float[4096];
    private float[] _loopBuf = new float[4096];

    public AudioEngine()
    {
        Drums = new DrumMachine(Metronome.Bpm);
    }

    private volatile bool _useDemo;
    private volatile float[]? _diLoop;
    private int _diPos;
    private volatile bool _useDi;

    // WASAPI
    private WasapiCapture? _capture;
    private WasapiOut? _output;
    private RingBuffer _ring = new(1 << 16);
    private int _inputRate;
    private double _resamplePos;
    private float _lastIn;
    private float[] _captureScratch = new float[8192];
    private volatile int _prefill;
    private volatile bool _primed;
    private long _samplesSincePrime;
    private InputChannelMode _inputChannelMode;

    // ASIO
    private AsioOut? _asio;
    private float[] _asioIn = new float[4096];
    private float[] _asioMono = new float[4096];

    private float[] _mono = new float[4096];
    private int _sampleRate = 48000;
    private long _processedTicks, _processedSamples;
    private int _underruns;

    public bool IsRunning { get; private set; }
    public int SampleRate => _sampleRate;
    public int Underruns => _underruns;
    public float LatencyMs { get; private set; }
    public string ModeDescription { get; private set; } = "";

    /// <summary>Fracción del tiempo de audio gastada en procesar (0..1) desde la última lectura.</summary>
    public double CpuLoad
    {
        get
        {
            var ticks = Interlocked.Exchange(ref _processedTicks, 0);
            var samples = Interlocked.Exchange(ref _processedSamples, 0);
            if (samples == 0) return 0;
            var audioSeconds = samples / (double)_sampleRate;
            var cpuSeconds = ticks / (double)Stopwatch.Frequency;
            return Math.Clamp(cpuSeconds / audioSeconds, 0, 1);
        }
    }

    public bool UseDemoInput
    {
        get => _useDemo;
        set { _useDemo = value; if (value) Demo.Reset(); }
    }

    public bool UseDiInput
    {
        get => _useDi;
        set { _useDi = value; _diPos = 0; }
    }

    public string? DiFilePath { get; private set; }

    public void LoadDiFile(string path)
    {
        _diLoop = WavLoader.LoadMono(path, _sampleRate, 60f);
        DiFilePath = path;
        _diPos = 0;
    }

    public void ClearDiFile() { _diLoop = null; DiFilePath = null; _useDi = false; }

    // ---------- Enumeración ----------
    public static IReadOnlyList<DeviceInfo> GetInputDevices() => Enumerate(DataFlow.Capture);
    public static IReadOnlyList<DeviceInfo> GetOutputDevices() => Enumerate(DataFlow.Render);

    private static IReadOnlyList<DeviceInfo> Enumerate(DataFlow flow)
    {
        var list = new List<DeviceInfo>();
        try
        {
            using var en = new MMDeviceEnumerator();
            foreach (var d in en.EnumerateAudioEndPoints(flow, DeviceState.Active))
                list.Add(new DeviceInfo(d.ID, d.FriendlyName));
        }
        catch { }
        return list;
    }

    public static IReadOnlyList<string> GetAsioDrivers()
    {
        try { return AsioOut.GetDriverNames(); } catch { return Array.Empty<string>(); }
    }

    // ---------- Arranque / parada ----------
    public void Start(EngineSettings s)
    {
        Stop();
        _underruns = 0;
        if (s.Backend == AudioBackend.Asio) StartAsio(s);
        else StartWasapi(s);
        IsRunning = true;
    }

    public void Stop()
    {
        IsRunning = false;
        Recorder.Stop();
        try { _capture?.StopRecording(); } catch { }
        try { _output?.Stop(); } catch { }
        try { _asio?.Stop(); } catch { }
        try { _capture?.Dispose(); } catch { }
        try { _output?.Dispose(); } catch { }
        try { _asio?.Dispose(); } catch { }
        _capture = null; _output = null; _asio = null;
    }

    public bool CanShowAsioPanel => _asio != null;
    public void ShowAsioControlPanel() => _asio?.ShowControlPanel();

    private void PrepareDsp(int sampleRate)
    {
        bool rateChanged = sampleRate != _sampleRate;
        _sampleRate = sampleRate;
        Chain.Prepare(sampleRate);
        Demo.Prepare(sampleRate);
        Tuner.Prepare(sampleRate);
        Metronome.Prepare(sampleRate);
        Drums.Prepare(sampleRate);
        Looper.Prepare(sampleRate);
        if (rateChanged && DiFilePath != null && File.Exists(DiFilePath))
        {
            try { _diLoop = WavLoader.LoadMono(DiFilePath, sampleRate, 60f); } catch { }
        }
    }

    private static MMDevice? FindDevice(string? id, DataFlow flow)
    {
        var en = new MMDeviceEnumerator();
        if (!string.IsNullOrEmpty(id))
        {
            try { return en.GetDevice(id); } catch { }
        }
        try { return en.GetDefaultAudioEndpoint(flow, Role.Multimedia); } catch { return null; }
    }

    private void StartWasapi(EngineSettings s)
    {
        int bufferMs = Math.Clamp(s.BufferMs, 3, 200);
        int rate = s.PreferredSampleRate;
        bool exclusiveUsed = false;

        // --- Salida (intenta exclusivo y cae a compartido) ---
        WasapiOut? output = null;
        Exception? lastErr = null;
        foreach (var exclusive in s.Exclusive ? new[] { true, false } : new[] { false })
        {
            MMDevice? outDev = null;
            try
            {
                outDev = FindDevice(s.OutputDeviceId, DataFlow.Render) ?? throw new InvalidOperationException("No se encontró el dispositivo de salida.");
                var mode = exclusive ? AudioClientShareMode.Exclusive : AudioClientShareMode.Shared;
                var outRate = exclusive ? rate : outDev.AudioClient.MixFormat.SampleRate;
                output = new WasapiOut(outDev, mode, true, bufferMs);
                var provider = new EngineSampleProvider(this, WaveFormat.CreateIeeeFloatWaveFormat(outRate, 2));
                output.Init(provider);
                _sampleRate = outRate;
                exclusiveUsed = exclusive;
                break;
            }
            catch (Exception ex)
            {
                lastErr = ex;
                try { output?.Dispose(); } catch { }
                output = null;
                try { outDev?.Dispose(); } catch { }
            }
        }
        if (output == null) throw new InvalidOperationException("No se pudo abrir la salida WASAPI: " + lastErr?.Message, lastErr);
        _output = output;

        // --- Entrada ---
        WasapiCapture? capture = null;
        lastErr = null;
        foreach (var exclusive in exclusiveUsed ? new[] { true, false } : new[] { false })
        {
            MMDevice? inDev = null;
            try
            {
                inDev = FindDevice(s.InputDeviceId, DataFlow.Capture) ?? throw new InvalidOperationException("No se encontró el dispositivo de entrada.");
                capture = new WasapiCapture(inDev, true, bufferMs)
                {
                    ShareMode = exclusive ? AudioClientShareMode.Exclusive : AudioClientShareMode.Shared
                };
                if (exclusive)
                {
                    WaveFormat? chosen = null;
                    foreach (var fmt in new[]
                    {
                        new WaveFormat(_sampleRate, 24, 2), new WaveFormat(_sampleRate, 16, 2),
                        WaveFormat.CreateIeeeFloatWaveFormat(_sampleRate, 2),
                        new WaveFormat(_sampleRate, 24, 1), new WaveFormat(_sampleRate, 16, 1),
                    })
                    {
                        if (inDev.AudioClient.IsFormatSupported(AudioClientShareMode.Exclusive, fmt)) { chosen = fmt; break; }
                    }
                    if (chosen == null) throw new InvalidOperationException("La entrada no soporta ningún formato exclusivo a " + _sampleRate + " Hz");
                    capture.WaveFormat = chosen;
                }
                capture.DataAvailable += OnCaptureData;
                capture.RecordingStopped += (_, e) => { if (e.Exception != null) Error?.Invoke("Captura detenida: " + e.Exception.Message); };
                _capture = capture;
                _inputRate = capture.WaveFormat.SampleRate;
                capture.StartRecording();
                break;
            }
            catch (Exception ex)
            {
                lastErr = ex;
                _capture = null;
                try { capture?.Dispose(); } catch { }
                capture = null;
                try { inDev?.Dispose(); } catch { }
            }
        }
        if (capture == null)
        {
            try { _output.Dispose(); } catch { }
            _output = null;
            throw new InvalidOperationException("No se pudo abrir la entrada WASAPI: " + lastErr?.Message, lastErr);
        }

        _resamplePos = 0; _lastIn = 0;
        _ring.Clear();
        _prefill = Math.Max(64, _sampleRate * bufferMs / 1000);
        _primed = false;
        _samplesSincePrime = 0;
        _inputChannelMode = s.InputChannel;

        PrepareDsp(_sampleRate);
        _output.Play();
        var exclusiveTxt = exclusiveUsed ? "exclusivo" : "compartido";
        ModeDescription = $"WASAPI {exclusiveTxt} · {_sampleRate} Hz · buffer {bufferMs} ms";
        LatencyMs = bufferMs * (exclusiveUsed ? 2.2f : 3f);
    }

    private void OnCaptureData(object? sender, WaveInEventArgs e)
    {
        var fmt = (sender as WasapiCapture)?.WaveFormat;
        if (fmt == null) return;
        int ch = fmt.Channels;
        int bytesPerSample = fmt.BitsPerSample / 8;
        if (bytesPerSample == 0) return;
        int frames = e.BytesRecorded / (bytesPerSample * ch);
        int needed = (int)(frames * Math.Max(1.0, (double)_sampleRate / Math.Max(1, _inputRate))) + 16;
        if (_captureScratch.Length < needed) _captureScratch = new float[needed * 2];
        var span = e.Buffer.AsSpan(0, e.BytesRecorded);
        int n = 0;
        bool isFloat = fmt.Encoding == WaveFormatEncoding.IeeeFloat || (fmt is WaveFormatExtensible wfe && wfe.SubFormat == FloatSubtype);
        var mode = _inputChannelMode;
        var step = (double)_inputRate / _sampleRate;
        for (int f = 0; f < frames; f++)
        {
            float l = ReadSample(span, (f * ch) * bytesPerSample, bytesPerSample, isFloat);
            float r = ch > 1 ? ReadSample(span, (f * ch + 1) * bytesPerSample, bytesPerSample, isFloat) : l;
            float m = mode switch
            {
                InputChannelMode.Right => r,
                InputChannelMode.Mix => (l + r) * 0.5f,
                _ => l,
            };
            if (_inputRate == _sampleRate)
            {
                _captureScratch[n++] = m;
            }
            else
            {
                while (_resamplePos < 1.0 && n < _captureScratch.Length)
                {
                    _captureScratch[n++] = (float)(_lastIn + (m - _lastIn) * _resamplePos);
                    _resamplePos += step;
                }
                _resamplePos -= 1.0;
                _lastIn = m;
            }
        }
        _ring.Write(_captureScratch.AsSpan(0, n));
        // Si la salida se atrasa, descartamos lo más viejo para que la latencia no crezca.
        _ring.Trim(_prefill * 3);
    }

    private static float ReadSample(ReadOnlySpan<byte> b, int offset, int bytes, bool isFloat)
    {
        switch (bytes)
        {
            case 4 when isFloat: return BitConverter.ToSingle(b.Slice(offset, 4));
            case 4: return BitConverter.ToInt32(b.Slice(offset, 4)) / 2147483648f;
            case 3: return ((b[offset] << 8) | (b[offset + 1] << 16) | (b[offset + 2] << 24)) / 2147483648f;
            case 2: return BitConverter.ToInt16(b.Slice(offset, 2)) / 32768f;
            default: return 0;
        }
    }

    /// <summary>Produce 'frames' muestras mono procesadas en _mono[0..frames).</summary>
    private void Render(int frames)
    {
        var t0 = Stopwatch.GetTimestamp();
        if (_mono.Length < frames) _mono = new float[frames];
        var mono = _mono.AsSpan(0, frames);

        if (!_primed)
        {
            if (_ring.Count >= _prefill) _primed = true;
            else mono.Clear();
        }
        if (_primed)
        {
            int got = _ring.Read(mono);
            _samplesSincePrime += frames;
            if (got < frames)
            {
                mono.Slice(got).Clear();
                // Los primeros instantes tras arrancar son irregulares; no los contamos como cortes.
                if (IsRunning && _samplesSincePrime > _sampleRate) _underruns++;
            }
        }

        if (_useDemo)
        {
            Demo.Generate(mono);
        }
        else if (_useDi && _diLoop is { Length: > 0 } di)
        {
            for (int i = 0; i < frames; i++)
            {
                mono[i] = di[_diPos];
                _diPos++; if (_diPos >= di.Length) _diPos = 0;
            }
        }

        Tuner.Feed(mono);
        bool rec = Recorder.IsRecording;
        if (rec)
        {
            if (_dryCopy.Length < frames) _dryCopy = new float[frames];
            mono.CopyTo(_dryCopy);
        }
        Chain.Process(mono);

        // Batería: se genera aparte y se suma después de la cadena de efectos.
        if (_drumBuf.Length < frames) { _drumBuf = new float[frames]; _mixBuf = new float[frames]; _loopBuf = new float[frames]; }
        var drums = _drumBuf.AsSpan(0, frames);
        bool hasDrums = Drums.Generate(drums);

        // Looper: graba la guitarra procesada y devuelve el loop, sincronizado al compás de la batería.
        var loop = _loopBuf.AsSpan(0, frames);
        if (Looper.Process(mono, loop, Drums.LastBarStartIndex, Drums.Playing))
            for (int i = 0; i < frames; i++) mono[i] += loop[i];

        if (rec)
        {
            var mix = _mixBuf.AsSpan(0, frames);
            for (int i = 0; i < frames; i++) mix[i] = mono[i] + drums[i];
            Recorder.Feed(_dryCopy.AsSpan(0, frames), mono, mix);
        }
        if (hasDrums) for (int i = 0; i < frames; i++) mono[i] += drums[i];
        Metronome.Mix(mono);

        Interlocked.Add(ref _processedTicks, Stopwatch.GetTimestamp() - t0);
        Interlocked.Add(ref _processedSamples, frames);
    }

    /// <summary>Proveedor estéreo (float) para WasapiOut / AsioOut.</summary>
    private sealed class EngineSampleProvider : ISampleProvider, IWaveProvider
    {
        private readonly AudioEngine _e;
        private float[] _tmp = new float[8192];
        public WaveFormat WaveFormat { get; }
        public EngineSampleProvider(AudioEngine e, WaveFormat fmt) { _e = e; WaveFormat = fmt; }

        public int Read(float[] buffer, int offset, int count)
        {
            int frames = count / 2;
            _e.Render(frames);
            var mono = _e._mono;
            for (int i = 0; i < frames; i++)
            {
                buffer[offset + i * 2] = mono[i];
                buffer[offset + i * 2 + 1] = mono[i];
            }
            return frames * 2;
        }

        public int Read(byte[] buffer, int offset, int count)
        {
            int samples = count / 4;
            if (_tmp.Length < samples) _tmp = new float[samples];
            int n = Read(_tmp, 0, samples);
            Buffer.BlockCopy(_tmp, 0, buffer, offset, n * 4);
            return n * 4;
        }
    }

    // ---------- ASIO ----------
    private void StartAsio(EngineSettings s)
    {
        if (string.IsNullOrEmpty(s.AsioDriver)) throw new InvalidOperationException("Selecciona un driver ASIO.");
        var asio = new AsioOut(s.AsioDriver);
        int rate = s.PreferredSampleRate;
        try
        {
            if (!asio.IsSampleRateSupported(rate)) rate = asio.IsSampleRateSupported(44100) ? 44100 : 48000;
        }
        catch { }
        asio.InputChannelOffset = s.InputChannel == InputChannelMode.Right ? 1 : 0;
        asio.AudioAvailable += OnAsioAudio;
        var provider = new EngineSampleProvider(this, WaveFormat.CreateIeeeFloatWaveFormat(rate, 2));
        asio.InitRecordAndPlayback(provider, 1, rate);
        _asio = asio;
        _ring.Clear();
        _primed = true; _prefill = 0; _samplesSincePrime = 0;
        _inputChannelMode = s.InputChannel;
        PrepareDsp(rate);
        asio.Play();
        ModeDescription = $"ASIO {s.AsioDriver} · {rate} Hz · {asio.FramesPerBuffer} muestras";
        LatencyMs = asio.FramesPerBuffer * 2000f / rate;
    }

    private void OnAsioAudio(object? sender, AsioAudioAvailableEventArgs e)
    {
        int ch = e.InputBuffers.Length;
        int n = e.SamplesPerBuffer * ch;
        if (_asioIn.Length < n) _asioIn = new float[n];
        if (_asioMono.Length < e.SamplesPerBuffer) _asioMono = new float[e.SamplesPerBuffer];
        e.GetAsInterleavedSamples(_asioIn);
        for (int i = 0; i < e.SamplesPerBuffer; i++) _asioMono[i] = _asioIn[i * ch];
        _ring.Write(_asioMono.AsSpan(0, e.SamplesPerBuffer));
        // NAudio leerá nuestro proveedor justo después, en este mismo callback.
        e.WrittenToOutputBuffers = false;
    }

    public event Action<string>? Error;

    public void Dispose() => Stop();
}
