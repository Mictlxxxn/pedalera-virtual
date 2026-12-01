using System.ComponentModel;

namespace PedaleraVirtual.Dsp.Amps;

/// <summary>
/// Simulador de cabezal: etapas de previo con saturación (sobremuestreo 2x),
/// pila de tonos, presencia y etapa de potencia con compresión (sag).
/// </summary>
public sealed class AmpSimulator : INotifyPropertyChanged
{
    private volatile AmpModel _model = AmpLibrary.All[0];
    private volatile bool _enabled = true;
    private float _fs = 48000;

    public Parameter Gain { get; } = new("gain", "Ganancia", 0, 1, 0.4f);
    public Parameter Bass { get; } = new("bass", "Graves", 0, 1, 0.5f);
    public Parameter Mid { get; } = new("mid", "Medios", 0, 1, 0.5f);
    public Parameter Treble { get; } = new("treble", "Agudos", 0, 1, 0.5f);
    public Parameter Presence { get; } = new("presence", "Presencia", 0, 1, 0.4f);
    public Parameter Master { get; } = new("master", "Master", 0, 1, 0.5f);
    public Parameter Bright { get; } = new("bright", "Bright", 0, 1, 0, "", new[] { "Off", "On" });

    public IReadOnlyList<Parameter> Parameters { get; }

    private Biquad _inHp, _bright, _bassF, _midF, _trebleF, _presF, _outLp, _osLp, _antiAlias;
    private readonly Biquad[] _coupling = new Biquad[3];
    private OnePole _dc;
    private EnvelopeFollower _sagEnv;
    private float _lastUp;
    private float _lb = float.NaN, _lm = float.NaN, _lt = float.NaN, _lp = float.NaN, _lg = float.NaN;
    private AmpModel? _prepared;

    public AmpSimulator()
    {
        Parameters = new[] { Gain, Bass, Mid, Treble, Presence, Master, Bright };
    }

    public AmpModel Model
    {
        get => _model;
        set
        {
            if (value == null || ReferenceEquals(value, _model)) return;
            _model = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Model)));
        }
    }

    public bool Enabled
    {
        get => _enabled;
        set { if (_enabled == value) return; _enabled = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Enabled))); }
    }

    public void Prepare(float fs)
    {
        _fs = fs;
        _dc.SetLowPass(fs, 10f);
        _sagEnv.Setup(fs, 5f, 90f);
        _osLp.LowPass(fs * 2, fs * 0.42f, 0.7f);
        _antiAlias.LowPass(fs, MathF.Min(fs * 0.45f, 16000f));
        _prepared = null;
        Reset();
    }

    public void Reset()
    {
        _inHp.Reset(); _bright.Reset(); _bassF.Reset(); _midF.Reset(); _trebleF.Reset(); _presF.Reset(); _outLp.Reset(); _osLp.Reset(); _antiAlias.Reset();
        for (int i = 0; i < _coupling.Length; i++) _coupling[i].Reset();
        _dc.Reset(); _sagEnv.Reset(); _lastUp = 0;
    }

    private void UpdateCoefficients(AmpModel m)
    {
        var fs = _fs;
        if (!ReferenceEquals(_prepared, m))
        {
            _prepared = m;
            _inHp.HighPass(fs, m.InputHp);
            for (int i = 0; i < _coupling.Length; i++) _coupling[i].HighPass(fs * 2, m.Tightness * (1f + i * 0.3f));
            _outLp.LowPass(fs, m.OutputLp, 0.6f);
            _lb = _lm = _lt = _lp = _lg = float.NaN;
        }
        if (Bass.Value != _lb) { _lb = Bass.Value; _bassF.LowShelf(fs, m.BassHz, (_lb - 0.5f) * 22f); }
        if (Mid.Value != _lm) { _lm = Mid.Value; _midF.Peak(fs, m.MidHz, m.MidQ, (_lm - 0.5f) * 18f + m.MidScoopDb); }
        if (Treble.Value != _lt) { _lt = Treble.Value; _trebleF.HighShelf(fs, m.TrebleHz, (_lt - 0.5f) * 20f); }
        if (Presence.Value != _lp) { _lp = Presence.Value; _presF.HighShelf(fs, m.PresenceHz, _lp * 9f - 2f); }
        if (Gain.Value != _lg)
        {
            _lg = Gain.Value;
            // El condensador bright actúa más con poca ganancia, como en un ampli real.
            _bright.HighShelf(fs, m.BrightHz, m.BrightDb * (1f - _lg * 0.7f));
        }
    }

    private static float ClipSample(float x, ClipType type, float bias)
    {
        switch (type)
        {
            case ClipType.Tube: return DspMath.TubeClip(x, bias);
            case ClipType.Crunch: return DspMath.HardClip(DspMath.TubeClip(x * 1.3f, bias) * 1.25f, 1f);
            case ClipType.Modern: return DspMath.HardClip(DspMath.DiodeClip(x * 1.8f) * 1.5f, 1f);
            default: return DspMath.HardClip(DspMath.SoftClip(x * 0.7f) * 1.45f, 1f);
        }
    }

    public void Process(Span<float> buf)
    {
        var m = _model;
        UpdateCoefficients(m);
        var gain = Gain.Value;
        var pre = 1f + gain * gain * m.PreGainMax;
        var stages = Math.Clamp(m.Stages, 1, 3);
        bool bright = Bright.ChoiceIndex == 1;
        var master = Master.Value * Master.Value * 1.6f;
        var sag = m.Sag;
        var bias = m.Bias * (0.5f + gain);
        var clip = m.Clip;
        // Compensamos volumen entre amplis con distinta ganancia.
        var stageTrim = 1f / MathF.Sqrt(stages);

        for (int i = 0; i < buf.Length; i++)
        {
            var x = _inHp.Process(buf[i]);
            if (bright) x = _bright.Process(x);
            x *= pre;

            // --- Sobremuestreo 2x de las etapas no lineales ---
            float y0 = 0, y1 = 0;
            var mid = (_lastUp + x) * 0.5f;
            _lastUp = x;
            for (int os = 0; os < 2; os++)
            {
                var s = os == 0 ? mid : x;
                for (int st = 0; st < stages; st++)
                {
                    s = ClipSample(s, clip, bias);
                    s = _coupling[st].Process(s);
                    if (st < stages - 1) s *= 2.5f; // la siguiente válvula vuelve a amplificar
                }
                s = _osLp.Process(s);
                if (os == 0) y0 = s; else y1 = s;
            }
            var y = y1 * stageTrim;
            _ = y0;

            y = _dc.High(y);
            // Pila de tonos
            y = _trebleF.Process(_midF.Process(_bassF.Process(y)));
            y = _presF.Process(y);

            // Etapa de potencia con sag
            var env = _sagEnv.Next(y * master);
            var sagGain = 1f / (1f + sag * env * 2.5f);
            y = DspMath.SoftClip(y * master * sagGain * 1.3f);
            y = _outLp.Process(y);
            buf[i] = _antiAlias.Process(y);
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}
