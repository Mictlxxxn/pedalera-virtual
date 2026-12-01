namespace PedaleraVirtual.Dsp.Effects;

/// <summary>Overdrive estilo Tube Screamer: recorte suave de la banda media.</summary>
public sealed class Overdrive : EffectBase
{
    private readonly Parameter _drive, _tone, _level;
    private Biquad _hp, _toneLp, _antiAlias;
    private OnePole _dc;
    private float _lastTone = -1;

    public Overdrive() : base("od", "Overdrive", "Ganancia", "#2E8B57",
        "Overdrive tipo Tube Screamer. Saturación suave con realce de medios; el clásico para blues y rock.")
    {
        _drive = AddParam("drive", "Drive", 0, 1, 0.5f);
        _tone = AddParam("tone", "Tono", 0, 1, 0.5f);
        _level = AddParam("level", "Nivel", 0, 1, 0.7f);
    }

    protected override void OnPrepare(float fs)
    {
        _hp.HighPass(fs, 720f);
        _antiAlias.LowPass(fs, MathF.Min(9000f, fs * 0.4f));
        _dc.SetLowPass(fs, 20f);
        _lastTone = -1;
    }

    public override void Reset() { _hp.Reset(); _toneLp.Reset(); _antiAlias.Reset(); _dc.Reset(); }

    public override void Process(Span<float> buf)
    {
        if (_tone.Value != _lastTone)
        {
            _lastTone = _tone.Value;
            _toneLp.LowPass(SampleRate, 600f * MathF.Pow(2f, _lastTone * 3.6f), 0.8f);
        }
        var gain = 1f + _drive.Value * _drive.Value * 120f;
        var level = _level.Value * _level.Value * 1.4f;
        var comp = 1f / MathF.Sqrt(1f + _drive.Value * 3f);
        for (int i = 0; i < buf.Length; i++)
        {
            var x = buf[i];
            var band = _hp.Process(x);
            var clipped = DspMath.SoftClip(band * gain * 0.5f) * 0.9f;
            var y = x * 0.3f + clipped;
            y = _dc.High(y);
            y = _toneLp.Process(y);
            y = _antiAlias.Process(y);
            buf[i] = y * level * comp;
        }
    }
}

/// <summary>Distorsión estilo DS-1 / RAT: recorte duro y control de filtro.</summary>
public sealed class Distortion : EffectBase
{
    private readonly Parameter _dist, _tone, _level, _mode;
    private Biquad _preHp, _preLp, _postLp, _lpTilt, _hpTilt;
    private OnePole _dc;
    private float _lastTone = -1;

    public Distortion() : base("dist", "Distortion", "Ganancia", "#D9531E",
        "Distorsión de transistor. Recorte duro, agresivo, para rock duro y metal.")
    {
        _dist = AddParam("dist", "Distorsión", 0, 1, 0.6f);
        _tone = AddParam("tone", "Tono", 0, 1, 0.5f);
        _level = AddParam("level", "Nivel", 0, 1, 0.6f);
        _mode = AddParam("mode", "Modo", 0, 1, 0, "", new[] { "Naranja (DS-1)", "Rata (RAT)" });
    }

    protected override void OnPrepare(float fs)
    {
        _preHp.HighPass(fs, 120f);
        _preLp.LowPass(fs, 5500f);
        _postLp.LowPass(fs, MathF.Min(8500f, fs * 0.4f));
        _dc.SetLowPass(fs, 20f);
        _lastTone = -1;
    }

    public override void Reset() { _preHp.Reset(); _preLp.Reset(); _postLp.Reset(); _lpTilt.Reset(); _hpTilt.Reset(); _dc.Reset(); }

    public override void Process(Span<float> buf)
    {
        if (_tone.Value != _lastTone)
        {
            _lastTone = _tone.Value;
            _lpTilt.LowPass(SampleRate, 1000f);
            _hpTilt.HighPass(SampleRate, 1000f);
        }
        bool rat = _mode.ChoiceIndex == 1;
        var gain = 2f + _dist.Value * _dist.Value * (rat ? 400f : 250f);
        var level = _level.Value * _level.Value * 1.2f;
        var t = _tone.Value;
        var lpMix = 1f - t;
        var hpMix = t * 1.6f;
        for (int i = 0; i < buf.Length; i++)
        {
            var x = _preLp.Process(_preHp.Process(buf[i])) * gain;
            float y;
            if (rat)
            {
                // RAT: op-amp saturando + diodos duros
                y = DspMath.HardClip(DspMath.SoftClip(x * 0.3f) * 1.6f, 0.9f);
            }
            else
            {
                y = DspMath.DiodeClip(x * 0.6f) * 1.3f;
                y = DspMath.HardClip(y, 0.95f);
            }
            y = _dc.High(y);
            y = _lpTilt.Process(y) * lpMix + _hpTilt.Process(y) * hpMix;
            y = _postLp.Process(y);
            buf[i] = y * level;
        }
    }
}

/// <summary>Fuzz de germanio: saturación extrema, esponjosa y con sustain infinito.</summary>
public sealed class Fuzz : EffectBase
{
    private readonly Parameter _fuzz, _volume, _bias;
    private Biquad _inHp, _outLp, _outHp;
    private OnePole _dc;

    public Fuzz() : base("fuzz", "Fuzz", "Ganancia", "#8E3B46",
        "Fuzz de transistores de germanio. El sonido de Hendrix, Gilmour y el rock psicodélico.")
    {
        _fuzz = AddParam("fuzz", "Fuzz", 0, 1, 0.7f);
        _volume = AddParam("volume", "Volumen", 0, 1, 0.5f);
        _bias = AddParam("bias", "Bias", 0, 1, 0.5f);
    }

    protected override void OnPrepare(float fs)
    {
        _inHp.HighPass(fs, 60f);
        _outLp.LowPass(fs, 4500f, 0.9f);
        _outHp.HighPass(fs, 90f);
        _dc.SetLowPass(fs, 15f);
    }

    public override void Reset() { _inHp.Reset(); _outLp.Reset(); _outHp.Reset(); _dc.Reset(); }

    public override void Process(Span<float> buf)
    {
        var gain = 4f + _fuzz.Value * _fuzz.Value * 300f;
        var bias = (_bias.Value - 0.5f) * 0.9f;
        var vol = _volume.Value * _volume.Value * 1.1f;
        for (int i = 0; i < buf.Length; i++)
        {
            var x = _inHp.Process(buf[i]) * gain;
            var y = DspMath.TubeClip(x * 0.25f, bias);
            y = DspMath.HardClip(y * 1.4f, 1f);
            y = _dc.High(y);
            y = _outHp.Process(_outLp.Process(y));
            buf[i] = y * vol;
        }
    }
}

/// <summary>Ecualizador gráfico-paramétrico de tres bandas más nivel.</summary>
public sealed class Equalizer : EffectBase
{
    private readonly Parameter _bass, _mid, _midFreq, _treble, _level;
    private Biquad _low, _peak, _high;
    private float _lb = float.NaN, _lm = float.NaN, _lf = float.NaN, _lt = float.NaN;

    public Equalizer() : base("eq", "Equalizer", "Tono", "#5B5F97",
        "Ecualizador de 3 bandas con medios paramétricos. Esculpe el tono antes o después del amplificador.")
    {
        _bass = AddParam("bass", "Graves", -12, 12, 0, "dB");
        _mid = AddParam("mid", "Medios", -12, 12, 0, "dB");
        _midFreq = AddParam("midfreq", "Frec. medios", 250, 2500, 800, "Hz");
        _treble = AddParam("treble", "Agudos", -12, 12, 0, "dB");
        _level = AddParam("level", "Nivel", -12, 12, 0, "dB");
    }

    protected override void OnPrepare(float fs) { _lb = float.NaN; }
    public override void Reset() { _low.Reset(); _peak.Reset(); _high.Reset(); }

    public override void Process(Span<float> buf)
    {
        if (_bass.Value != _lb) { _lb = _bass.Value; _low.LowShelf(SampleRate, 110f, _lb); }
        if (_mid.Value != _lm || _midFreq.Value != _lf) { _lm = _mid.Value; _lf = _midFreq.Value; _peak.Peak(SampleRate, _lf, 0.9f, _lm); }
        if (_treble.Value != _lt) { _lt = _treble.Value; _high.HighShelf(SampleRate, 3200f, _lt); }
        var g = DspMath.DbToLin(_level.Value);
        for (int i = 0; i < buf.Length; i++)
            buf[i] = _high.Process(_peak.Process(_low.Process(buf[i]))) * g;
    }
}
