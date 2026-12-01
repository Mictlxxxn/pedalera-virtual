using System.ComponentModel;
using PedaleraVirtual.Dsp;

namespace PedaleraVirtual.Audio;

/// <summary>Una sección tocable: una rejilla de pasos con su número de repeticiones.</summary>
public sealed class DrumSection
{
    public string Name { get; set; } = "Sección";
    public string PatternName { get; set; } = "";
    public byte[] Grid { get; } = new byte[DrumMachine.TrackCount * DrumMachine.MaxSteps];
    public int Steps { get; set; } = 16;
    public int Repeats { get; set; } = 1;
    public int Bars => Steps / 16;

    public void LoadPattern(DrumPattern p)
    {
        Array.Clear(Grid);
        Steps = p.Steps;
        PatternName = p.Name;
        for (int t = 0; t < DrumMachine.TrackCount; t++)
            for (int s = 0; s < Steps; s++)
                Grid[t * DrumMachine.MaxSteps + s] = (byte)p.Velocity(DrumLibrary.TrackIds[t], s);
    }

    public DrumPattern ToPattern(string name, float bpm, float swing)
    {
        var p = new DrumPattern { Name = name, Bpm = bpm, Bars = Bars, Swing = swing };
        for (int t = 0; t < DrumMachine.TrackCount; t++)
        {
            var chars = new char[Steps];
            for (int s = 0; s < Steps; s++) chars[s] = Grid[t * DrumMachine.MaxSteps + s] switch { 2 => 'X', 1 => 'x', _ => '.' };
            p.Tracks[DrumLibrary.TrackIds[t]] = new string(chars);
        }
        return p;
    }
}

/// <summary>
/// Caja de ritmos: batería sintetizada (sin muestras) tocada por un secuenciador de 16 pasos por compás.
/// Dos modos: ritmo en bucle (una sección) o canción (lista de secciones con repeticiones).
/// También puede reproducir en bucle un archivo WAV. Se mezcla en la salida, fuera de la cadena de efectos.
/// El tempo se comparte con el metrónomo.
/// </summary>
public sealed class DrumMachine : INotifyPropertyChanged
{
    public const int TrackCount = 8; // kick, snare, hhc, hho, tomh, toml, crash, ride
    public const int MaxSteps = 64;

    public Parameter Bpm { get; }
    public Parameter Volume { get; } = new("vol", "Volumen", 0, 1, 0.7f);
    public Parameter Swing { get; } = new("swing", "Swing", 0, 1, 0);

    /// <summary>Sección única del modo "ritmo en bucle".</summary>
    public DrumSection PatternSection { get; } = new() { Name = "Ritmo", Repeats = 1 };
    private volatile DrumSection[] _songSections = Array.Empty<DrumSection>();
    private volatile bool _songMode;
    private volatile bool _loopSong = true;

    private volatile bool _playing;
    private float _fs = 48000;
    private double _counter;
    private int _step = -1, _sectionIdx, _repeatIdx;
    private volatile int _stepForUi = -1, _sectionForUi = -1, _repeatForUi;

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
    private float _hpZ1, _hpZ2, _lpSnare;

    // Loop de archivo
    private volatile float[]? _loop;
    private int _loopPos;
    private volatile bool _useLoop;

    public DrumMachine(Parameter sharedBpm) { Bpm = sharedBpm; }

    // ---------- Transporte ----------
    public bool Playing
    {
        get => _playing;
        set
        {
            if (_playing == value) return;
            if (value) ResetTransport(0);
            _playing = value;
            if (!value) { _stepForUi = -1; _sectionForUi = -1; }
            Raise(nameof(Playing));
        }
    }

    /// <summary>Empieza a tocar desde una sección concreta de la canción.</summary>
    public void PlayFrom(int sectionIndex)
    {
        ResetTransport(sectionIndex);
        _playing = true;
        Raise(nameof(Playing));
    }

    private void ResetTransport(int sectionIndex)
    {
        _counter = 0; _step = -1; _pendingCount = 0; _loopPos = 0;
        _sectionIdx = Math.Max(0, sectionIndex); _repeatIdx = 0;
        _sectionForUi = -1; _repeatForUi = 0;
    }

    public bool SongMode
    {
        get => _songMode;
        set { if (_songMode == value) return; _songMode = value; ResetTransport(0); Raise(nameof(SongMode)); }
    }

    public bool LoopSong
    {
        get => _loopSong;
        set { _loopSong = value; Raise(nameof(LoopSong)); }
    }

    public IReadOnlyList<DrumSection> SongSections => _songSections;
    public void SetSongSections(IEnumerable<DrumSection> sections)
    {
        _songSections = sections.ToArray();
        if (_sectionIdx >= _songSections.Length) { _sectionIdx = 0; _repeatIdx = 0; }
    }

    /// <summary>Paso actual (0..Steps-1) o -1 si está parada.</summary>
    public int CurrentStep => _stepForUi;
    /// <summary>Índice, dentro del último bloque generado, donde empezó un compás; -1 si ninguno. Lo usa el looper para sincronizar.</summary>
    public int LastBarStartIndex { get; private set; } = -1;
    /// <summary>Índice de la sección que suena (modo canción) o -1.</summary>
    public int CurrentSection => _sectionForUi;
    public int CurrentRepeat => _repeatForUi;

    // ---------- Loop de archivo ----------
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
        ResetTransport(0);
    }

    // ---------- Rejilla (modo ritmo) ----------
    public void LoadPattern(DrumPattern p)
    {
        PatternSection.LoadPattern(p);
        Swing.Value = p.Swing;
        if (p.Bpm > 0) Bpm.Value = p.Bpm;
        if (!_songMode) ResetTransport(0);
        Raise(nameof(Steps));
    }

    public int Steps => PatternSection.Steps;
    public void SetBars(int bars) { PatternSection.Steps = Math.Clamp(bars, 1, 4) * 16; Raise(nameof(Steps)); }

    public static int GetStep(DrumSection s, int track, int step) => s.Grid[track * MaxSteps + step];
    public static void SetStep(DrumSection s, int track, int step, int velocity) => s.Grid[track * MaxSteps + step] = (byte)Math.Clamp(velocity, 0, 2);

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
        LastBarStartIndex = -1;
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

        var sections = _songMode ? _songSections : null;
        if (_songMode && (sections == null || sections.Length == 0)) { _playing = false; _stepForUi = -1; Raise(nameof(Playing)); return false; }

        var samplesPerStep = fs * 60.0 / Math.Max(40f, Bpm.Value) / 4.0;
        var swingDelay = (int)(Swing.Value * samplesPerStep * 0.667);
        var dt = 1f / fs;

        for (int i = 0; i < buf.Length; i++)
        {
            // Secuenciador
            if (_counter <= 0)
            {
                _counter += samplesPerStep;
                if (sections != null && _sectionIdx >= sections.Length) { _sectionIdx = 0; _repeatIdx = 0; }
                var cur = sections != null ? sections[_sectionIdx] : PatternSection;
                _step++;
                if (_step >= cur.Steps)
                {
                    _step = 0;
                    _repeatIdx++;
                    if (_repeatIdx >= Math.Max(1, cur.Repeats))
                    {
                        _repeatIdx = 0;
                        if (sections != null)
                        {
                            _sectionIdx++;
                            if (_sectionIdx >= sections.Length)
                            {
                                _sectionIdx = 0;
                                if (!_loopSong)
                                {
                                    // Fin de la canción: paramos.
                                    _playing = false; _stepForUi = -1; _sectionForUi = -1;
                                    Raise(nameof(Playing));
                                    return true;
                                }
                            }
                            cur = sections[_sectionIdx];
                        }
                    }
                }
                _stepForUi = _step;
                _sectionForUi = sections != null ? _sectionIdx : -1;
                _repeatForUi = _repeatIdx;
                if (_step % 16 == 0 && LastBarStartIndex < 0) LastBarStartIndex = i;
                bool swung = swingDelay > 0 && (_step % 4) == 2;
                var grid = cur.Grid;
                for (int t = 0; t < TrackCount; t++)
                {
                    int v = grid[t * MaxSteps + _step];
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
            _hpZ1 += (noise - _hpZ1) * 0.55f; var hpNoise = noise - _hpZ1;   // ruido brillante (hi-hats)
            _hpZ2 += (noise - _hpZ2) * 0.30f; var midNoise = noise - _hpZ2;  // ruido medio (crash)
            _lpSnare += (noise - _lpSnare) * 0.5f;                           // ruido oscuro (bordón de caja)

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
