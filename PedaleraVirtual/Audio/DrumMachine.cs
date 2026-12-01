using System.ComponentModel;
using PedaleraVirtual.Dsp;

namespace PedaleraVirtual.Audio;

/// <summary>
/// Caja de ritmos: batería sintetizada (sin muestras) tocada por un secuenciador de 16 pasos por compás.
/// También puede reproducir en bucle un archivo WAV de batería. Se mezcla en la salida, fuera de la cadena de efectos.
/// El tempo se comparte con el metrónomo.
/// </summary>
public sealed class DrumMachine : INotifyPropertyChanged
{
    public const int TrackCount = 8; // kick, snare, hhc, hho, tomh, toml, crash, ride
    public const int MaxSteps = 64;

    public Parameter Bpm { get; }
    public Parameter Volume { get; } = new("vol", "Volumen", 0, 1, 0.7f);
    public Parameter Swing { get; } = new("swing", "Swing", 0, 1, 0);

    private readonly byte[] _grid = new byte[TrackCount * MaxSteps];
    private volatile int _steps = 16;
    private volatile bool _playing;
    private float _fs = 48000;
    private double _counter;
    private int _step = -1;
    private volatile int _stepForUi = -1;

    // Disparos pendientes (para el swing)
    private readonly int[] _pendingTrack = new int[32];
    private readonly int[] _pendingDelay = new int[32];
    private readonly float[] _pendingVel = new float[32];
    private int _pendingCount;

    // Estado de cada voz
    private readonly float[] _t = new float[TrackCount];
    private readonly bool[] _active = new bool[TrackCount];
    private readonly float[] _vel = new float[TrackCount];
    private readonly float[] _phase = new float[TrackCount];
    private uint _rng = 0x9E3779B9;
    private float _hpZ1, _hpZ2, _hpZ3, _lpSnare, _bodyLp;

    // Loop de archivo
    private volatile float[]? _loop;
    private int _loopPos;
    private volatile bool _useLoop;

    public DrumMachine(Parameter sharedBpm) { Bpm = sharedBpm; }

    public bool Playing
    {
        get => _playing;
        set
        {
            if (_playing == value) return;
            if (value) { _counter = 0; _step = -1; _pendingCount = 0; _loopPos = 0; }
            _playing = value;
            if (!value) _stepForUi = -1;
            Raise(nameof(Playing));
        }
    }

    public int Steps => _steps;
    public int Bars => _steps / 16;
    /// <summary>Paso actual (0..Steps-1) o -1 si está parada.</summary>
    public int CurrentStep => _stepForUi;

    public string? LoopFilePath { get; private set; }
    public bool UseLoopFile
    {
        get => _useLoop;
        set { _useLoop = value && _loop != null; _loopPos = 0; Raise(nameof(UseLoopFile)); }
    }
    public string LoopDisplay => LoopFilePath == null ? "Ningún loop" : System.IO.Path.GetFileName(LoopFilePath);

    public void SetLoop(string path, float[] samples)
    {
        _loop = samples; LoopFilePath = path; _loopPos = 0; _useLoop = true;
        Raise(nameof(LoopFilePath)); Raise(nameof(LoopDisplay)); Raise(nameof(UseLoopFile));
    }

    public void ClearLoop()
    {
        _useLoop = false; _loop = null; LoopFilePath = null;
        Raise(nameof(LoopFilePath)); Raise(nameof(LoopDisplay)); Raise(nameof(UseLoopFile));
    }

    public void Prepare(float fs)
    {
        _fs = fs;
        for (int i = 0; i < TrackCount; i++) _active[i] = false;
        _counter = 0; _step = -1; _pendingCount = 0;
    }

    // ---------- Rejilla ----------
    public void SetBars(int bars)
    {
        _steps = Math.Clamp(bars, 1, 4) * 16;
        Raise(nameof(Bars)); Raise(nameof(Steps));
    }

    public int GetStep(int track, int step) => _grid[track * MaxSteps + step];
    public void SetStep(int track, int step, int velocity) => _grid[track * MaxSteps + step] = (byte)Math.Clamp(velocity, 0, 2);
    public void ClearGrid() => Array.Clear(_grid);

    public void LoadPattern(DrumPattern p)
    {
        Array.Clear(_grid);
        _steps = p.Steps;
        for (int t = 0; t < TrackCount; t++)
            for (int s = 0; s < _steps; s++)
                _grid[t * MaxSteps + s] = (byte)p.Velocity(DrumLibrary.TrackIds[t], s);
        Swing.Value = p.Swing;
        if (p.Bpm > 0) Bpm.Value = p.Bpm;
        _counter = 0; _step = -1; _pendingCount = 0;
        Raise(nameof(Bars)); Raise(nameof(Steps));
    }

    public DrumPattern Capture(string name)
    {
        var p = new DrumPattern { Name = name, Bpm = Bpm.Value, Bars = Bars, Swing = Swing.Value };
        for (int t = 0; t < TrackCount; t++)
        {
            var chars = new char[_steps];
            for (int s = 0; s < _steps; s++) chars[s] = _grid[t * MaxSteps + s] switch { 2 => 'X', 1 => 'x', _ => '.' };
            p.Tracks[DrumLibrary.TrackIds[t]] = new string(chars);
        }
        return p;
    }

    // ---------- Audio ----------
    private float Noise()
    {
        _rng ^= _rng << 13; _rng ^= _rng >> 17; _rng ^= _rng << 5;
        return (_rng & 0xFFFFFF) / 8388608f - 1f;
    }

    private void Trigger(int track, float vel)
    {
        _active[track] = true; _t[track] = 0; _vel[track] = vel; _phase[track] = 0;
        if (track == 2) _active[3] = false; // el hi-hat cerrado apaga el abierto
    }

    /// <summary>Genera el bloque de batería en 'buf' (lo sobrescribe). Devuelve falso si no hay nada que mezclar.</summary>
    public bool Generate(Span<float> buf)
    {
        buf.Clear();
        if (!_playing) return false;
        var fs = _fs;
        var vol = Volume.Value * Volume.Value;

        if (_useLoop && _loop is { Length: > 0 } loop)
        {
            for (int i = 0; i < buf.Length; i++)
            {
                buf[i] = loop[_loopPos] * vol;
                _loopPos++; if (_loopPos >= loop.Length) _loopPos = 0;
            }
            return true;
        }

        var samplesPerStep = fs * 60.0 / Math.Max(40f, Bpm.Value) / 4.0;
        var swingDelay = (int)(Swing.Value * samplesPerStep * 0.667);
        int steps = _steps;
        var dt = 1f / fs;

        for (int i = 0; i < buf.Length; i++)
        {
            // Secuenciador
            if (_counter <= 0)
            {
                _counter += samplesPerStep;
                _step = (_step + 1) % steps;
                _stepForUi = _step;
                bool swung = swingDelay > 0 && (_step % 4) == 2;
                for (int t = 0; t < TrackCount; t++)
                {
                    int v = _grid[t * MaxSteps + _step];
                    if (v == 0) continue;
                    float vel = v == 2 ? 1f : 0.7f;
                    if (swung && _pendingCount < _pendingTrack.Length)
                    {
                        _pendingTrack[_pendingCount] = t; _pendingDelay[_pendingCount] = swingDelay; _pendingVel[_pendingCount] = vel; _pendingCount++;
                    }
                    else Trigger(t, vel);
                }
            }
            _counter -= 1;
            for (int p = 0; p < _pendingCount; p++)
            {
                if (--_pendingDelay[p] <= 0)
                {
                    Trigger(_pendingTrack[p], _pendingVel[p]);
                    _pendingCount--;
                    _pendingTrack[p] = _pendingTrack[_pendingCount]; _pendingDelay[p] = _pendingDelay[_pendingCount]; _pendingVel[p] = _pendingVel[_pendingCount];
                    p--;
                }
            }

            // Síntesis
            float s = 0;
            float noise = Noise();
            // ruido pasa-altos compartido (hi-hats, crash, ride)
            _hpZ1 += (noise - _hpZ1) * 0.55f; var hpNoise = noise - _hpZ1;           // ~6 kHz
            _hpZ2 += (noise - _hpZ2) * 0.30f; var midNoise = noise - _hpZ2;          // ~3 kHz
            _lpSnare += (noise - _lpSnare) * 0.5f;                                   // caja: ruido más oscuro

            for (int k = 0; k < TrackCount; k++)
            {
                if (!_active[k]) continue;
                float t = _t[k], v = _vel[k], o = 0;
                switch (k)
                {
                    case 0: // bombo
                    {
                        float f = 48f + 120f * MathF.Exp(-t * 28f);
                        _phase[k] += DspMath.TwoPi * f * dt;
                        o = MathF.Sin(_phase[k]) * MathF.Exp(-t * 7f) * 1.2f + noise * MathF.Exp(-t * 220f) * 0.35f;
                        o = DspMath.SoftClip(o * 1.3f);
                        if (t > 0.9f) _active[k] = false;
                        break;
                    }
                    case 1: // caja
                    {
                        _phase[k] += DspMath.TwoPi * 190f * dt;
                        float body = MathF.Sin(_phase[k]) * MathF.Exp(-t * 20f) * 0.5f;
                        float snares = (_lpSnare * 0.6f + noise * 0.4f) * MathF.Exp(-t * 11f) * 0.9f;
                        o = body + snares;
                        if (t > 0.6f) _active[k] = false;
                        break;
                    }
                    case 2: // hi-hat cerrado
                        o = hpNoise * MathF.Exp(-t * 60f) * 0.6f;
                        if (t > 0.25f) _active[k] = false;
                        break;
                    case 3: // hi-hat abierto
                        o = hpNoise * MathF.Exp(-t * 6f) * 0.5f;
                        if (t > 1.2f) _active[k] = false;
                        break;
                    case 4: // tom agudo
                    {
                        float f = 170f + 90f * MathF.Exp(-t * 18f);
                        _phase[k] += DspMath.TwoPi * f * dt;
                        o = MathF.Sin(_phase[k]) * MathF.Exp(-t * 7f) * 0.9f + noise * MathF.Exp(-t * 120f) * 0.15f;
                        if (t > 0.9f) _active[k] = false;
                        break;
                    }
                    case 5: // tom grave
                    {
                        float f = 95f + 60f * MathF.Exp(-t * 16f);
                        _phase[k] += DspMath.TwoPi * f * dt;
                        o = MathF.Sin(_phase[k]) * MathF.Exp(-t * 6f) * 1.0f + noise * MathF.Exp(-t * 120f) * 0.15f;
                        if (t > 1.1f) _active[k] = false;
                        break;
                    }
                    case 6: // crash
                        o = (midNoise * 0.7f + hpNoise * 0.5f) * MathF.Exp(-t * 1.6f) * 0.45f;
                        if (t > 3.0f) _active[k] = false;
                        break;
                    case 7: // ride
                    {
                        _phase[k] += DspMath.TwoPi * 3600f * dt;
                        o = (hpNoise * 0.35f + MathF.Sin(_phase[k]) * 0.12f) * MathF.Exp(-t * 3.5f) * 0.6f;
                        if (t > 1.6f) _active[k] = false;
                        break;
                    }
                }
                s += o * v;
                _t[k] = t + dt;
            }
            buf[i] = DspMath.SoftClip(s * 0.8f) * vol;
        }
        return true;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Raise(string n) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}
