using System.ComponentModel;
using System.IO;

namespace PedaleraVirtual.Dsp.Cabs;

/// <summary>
/// Simulador de gabinete + microfoneo. Dos micrófonos mezclables, posición
/// (centro ↔ borde del cono), distancia (pegado ↔ lejos) y sala.
/// Opcionalmente usa una respuesta al impulso (IR) cargada por el usuario.
/// </summary>
public sealed class CabinetSimulator : INotifyPropertyChanged
{
    private volatile CabinetModel _cab = CabinetLibrary.All[4];
    private volatile MicModel _micA = MicLibrary.All[0];
    private volatile MicModel _micB = MicLibrary.All[3];
    private volatile bool _enabled = true;
    private volatile string? _irPath;
    private volatile bool _useIr;
    private float _fs = 48000;

    public Parameter Blend { get; } = new("blend", "Mezcla A/B", 0, 1, 0.3f);
    public Parameter Position { get; } = new("position", "Posición", 0, 1, 0.35f);
    public Parameter Distance { get; } = new("distance", "Distancia", 0, 1, 0.2f);
    public Parameter Room { get; } = new("room", "Sala", 0, 1, 0.15f);
    public Parameter Level { get; } = new("level", "Nivel", -12, 12, 0, "dB");
    public IReadOnlyList<Parameter> Parameters { get; }

    private readonly Convolver _convolver = new();
    private readonly MicChannel _chA = new(), _chB = new();
    private Biquad _hp, _lowBump, _midDip, _presence, _lp1, _lp2;
    private readonly DelayLine _room = new();
    private OnePole _roomLp;
    private CabinetModel? _preparedCab;

    public CabinetSimulator()
    {
        Parameters = new[] { Blend, Position, Distance, Room, Level };
    }

    public CabinetModel Cabinet
    {
        get => _cab;
        set { if (value == null || ReferenceEquals(value, _cab)) return; _cab = value; Notify(nameof(Cabinet)); }
    }
    public MicModel MicA
    {
        get => _micA;
        set { if (value == null || ReferenceEquals(value, _micA)) return; _micA = value; Notify(nameof(MicA)); }
    }
    public MicModel MicB
    {
        get => _micB;
        set { if (value == null || ReferenceEquals(value, _micB)) return; _micB = value; Notify(nameof(MicB)); }
    }
    public bool Enabled
    {
        get => _enabled;
        set { if (_enabled == value) return; _enabled = value; Notify(nameof(Enabled)); }
    }

    /// <summary>Ruta de la IR cargada, o nulo si se usa el gabinete sintetizado.</summary>
    public string? IrPath => _irPath;
    public bool UsingIr => _useIr;
    public string IrDisplay => _irPath == null ? "Gabinete sintetizado" : Path.GetFileName(_irPath);

    public void LoadImpulse(string path, float[] monoAtEngineRate)
    {
        _convolver.SetImpulse(monoAtEngineRate);
        _irPath = path;
        _useIr = true;
        Notify(nameof(IrPath)); Notify(nameof(UsingIr)); Notify(nameof(IrDisplay));
    }

    public void ClearImpulse()
    {
        _useIr = false;
        _irPath = null;
        Notify(nameof(IrPath)); Notify(nameof(UsingIr)); Notify(nameof(IrDisplay));
    }

    public void Prepare(float fs)
    {
        _fs = fs;
        _chA.Prepare(fs); _chB.Prepare(fs);
        _room.Allocate((int)(fs * 0.08f));
        _roomLp.SetLowPass(fs, 4000f);
        _preparedCab = null;
        Reset();
    }

    public void Reset()
    {
        _hp.Reset(); _lowBump.Reset(); _midDip.Reset(); _presence.Reset(); _lp1.Reset(); _lp2.Reset();
        _chA.Reset(); _chB.Reset(); _room.Clear(); _roomLp.Reset(); _convolver.Clear();
    }

    private void UpdateCab(CabinetModel c)
    {
        if (ReferenceEquals(_preparedCab, c)) return;
        _preparedCab = c;
        var fs = _fs;
        _hp.HighPass(fs, c.HpHz, c.HpQ);
        _lowBump.Peak(fs, c.LowBumpHz, 1.2f, c.LowBumpDb);
        _midDip.Peak(fs, c.MidDipHz, 0.8f, c.MidDipDb);
        _presence.Peak(fs, c.PresenceHz, c.PresenceQ, c.PresenceDb);
        _lp1.LowPass(fs, c.LpHz, c.LpQ);
        _lp2.LowPass(fs, c.LpHz * 1.35f, 0.6f);
    }

    public void Process(Span<float> buf)
    {
        var c = _cab;
        UpdateCab(c);
        var fs = _fs;
        var pos = Position.Value;
        var dist = Distance.Value;
        var room = Room.Value;
        var blend = Blend.Value;
        var level = DspMath.DbToLin(Level.Value);
        _chA.Update(_micA, pos, dist, fs);
        _chB.Update(_micB, pos, dist, fs);

        bool ir = _useIr && _convolver.IsReady;
        if (ir)
        {
            _convolver.Process(buf);
        }
        else
        {
            for (int i = 0; i < buf.Length; i++)
            {
                var y = _hp.Process(buf[i]);
                y = _lowBump.Process(y);
                y = _midDip.Process(y);
                y = _presence.Process(y);
                y = _lp2.Process(_lp1.Process(y));
                buf[i] = y;
            }
        }

        // Microfoneo: dos canales con coloración distinta
        var roomAmt = room * (0.3f + dist * 0.7f) * 0.6f;
        var d1 = (0.007f + c.Size * 0.004f) * fs;
        var d2 = (0.0113f + c.Size * 0.006f) * fs;
        var d3 = (0.0171f + c.Size * 0.009f) * fs;
        for (int i = 0; i < buf.Length; i++)
        {
            var x = buf[i];
            var a = _chA.Process(x);
            var b = _chB.Process(x);
            var y = a * (1f - blend) + b * blend;
            if (roomAmt > 0.001f)
            {
                _room.Write(y);
                var refl = _room.Read(d1) * 0.5f + _room.Read(d2) * 0.35f - _room.Read(d3) * 0.25f;
                y += _roomLp.Low(refl) * roomAmt;
            }
            buf[i] = y * level;
        }
    }

    private void Notify(string n) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Un micrófono con su posición y distancia aplicadas.</summary>
    private sealed class MicChannel
    {
        private Biquad _hp, _lowShelf, _presence, _air, _lp, _position, _proximity;
        private readonly DelayLine _dist = new();
        private MicModel? _mic;
        private float _lastPos = -1, _lastDist = -1;
        private float _distSamples;

        public void Prepare(float fs) { _dist.Allocate((int)(fs * 0.01f)); _mic = null; }
        public void Reset()
        {
            _hp.Reset(); _lowShelf.Reset(); _presence.Reset(); _air.Reset(); _lp.Reset(); _position.Reset(); _proximity.Reset(); _dist.Clear();
        }

        public void Update(MicModel mic, float pos, float dist, float fs)
        {
            bool micChanged = !ReferenceEquals(mic, _mic);
            if (micChanged)
            {
                _mic = mic;
                _hp.HighPass(fs, mic.HpHz);
                _lowShelf.LowShelf(fs, mic.LowShelfHz, mic.LowShelfDb);
                _presence.Peak(fs, mic.PresenceHz, mic.PresenceQ, mic.PresenceDb);
                _air.HighShelf(fs, mic.AirHz, mic.AirDb);
                _lp.LowPass(fs, mic.LpHz, 0.8f);
                _lastPos = _lastDist = -1;
            }
            if (pos != _lastPos)
            {
                _lastPos = pos;
                // Centro del cono: más brillo y aspereza. Borde: más oscuro y suave.
                _position.HighShelf(fs, 2800f, 4f - pos * 11f);
            }
            if (dist != _lastDist)
            {
                _lastDist = dist;
                // Efecto proximidad: más graves cuanto más pegado.
                _proximity.LowShelf(fs, 140f, (mic?.ProximityDb ?? 3f) * (1f - dist) - dist * 2f);
                _distSamples = 1f + dist * fs * 0.0025f; // hasta ~2.5 ms (≈ 85 cm)
            }
        }

        public float Process(float x)
        {
            var y = _hp.Process(x);
            y = _lowShelf.Process(y);
            y = _presence.Process(y);
            y = _air.Process(y);
            y = _position.Process(y);
            y = _proximity.Process(y);
            y = _lp.Process(y);
            _dist.Write(y);
            return _dist.Read(_distSamples);
        }
    }
}
