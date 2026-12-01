namespace PedaleraVirtual.Dsp.Effects;

/// <summary>Puerta de ruido: silencia el zumbido cuando no tocas.</summary>
public sealed class NoiseGate : EffectBase
{
    private readonly Parameter _threshold, _release;
    private EnvelopeFollower _env;
    private float _gain, _gainAtk, _gainRel;
    private bool _open;

    public NoiseGate() : base("gate", "Noise Gate", "Dinámica", "#2F3B45",
        "Puerta de ruido. Elimina el zumbido entre frases; útil con mucha ganancia.")
    {
        _threshold = AddParam("threshold", "Umbral", -80, -20, -50, "dB");
        _release = AddParam("release", "Liberación", 20, 800, 120, "ms");
    }

    protected override void OnPrepare(float fs)
    {
        _env.Setup(fs, 0.5f, 40f);
        _gainAtk = DspMath.TimeCoeff(0.002f, fs);
        _gainRel = DspMath.TimeCoeff(_release.Value / 1000f, fs);
    }

    public override void Reset() { _env.Reset(); _gain = 1; _open = true; }

    public override void Process(Span<float> buf)
    {
        var openThr = DspMath.DbToLin(_threshold.Value);
        var closeThr = openThr * 0.5f; // histéresis de 6 dB
        _gainRel = DspMath.TimeCoeff(_release.Value / 1000f, SampleRate);
        for (int i = 0; i < buf.Length; i++)
        {
            var e = _env.Next(buf[i]);
            if (_open && e < closeThr) _open = false;
            else if (!_open && e > openThr) _open = true;
            var target = _open ? 1f : 0f;
            var c = target > _gain ? _gainAtk : _gainRel;
            _gain = target + (_gain - target) * c;
            buf[i] *= _gain;
        }
    }
}

/// <summary>Compresor con rodilla suave, estilo pedal de estudio.</summary>
public sealed class Compressor : EffectBase
{
    private readonly Parameter _threshold, _ratio, _attack, _release, _makeup, _mix;
    private float _env, _atk, _rel;

    public Compressor() : base("comp", "Compressor", "Dinámica", "#3D6B8E",
        "Compresor. Iguala el volumen, alarga el sustain y da 'chasquido' a los limpios.")
    {
        _threshold = AddParam("threshold", "Umbral", -40, 0, -18, "dB");
        _ratio = AddParam("ratio", "Ratio", 1, 20, 4, ":1");
        _attack = AddParam("attack", "Ataque", 0.1f, 60, 6, "ms");
        _release = AddParam("release", "Liberación", 20, 600, 120, "ms");
        _makeup = AddParam("makeup", "Ganancia", 0, 24, 6, "dB");
        _mix = AddParam("mix", "Mezcla", 0, 1, 1);
    }

    protected override void OnPrepare(float fs) { }
    public override void Reset() { _env = 0; }

    public override void Process(Span<float> buf)
    {
        var fs = SampleRate;
        _atk = DspMath.TimeCoeff(_attack.Value / 1000f, fs);
        _rel = DspMath.TimeCoeff(_release.Value / 1000f, fs);
        var thr = _threshold.Value;
        var ratio = _ratio.Value;
        var slope = 1f - 1f / ratio;
        const float knee = 6f;
        var makeup = DspMath.DbToLin(_makeup.Value);
        var mix = _mix.Value;

        for (int i = 0; i < buf.Length; i++)
        {
            var x = buf[i];
            var a = MathF.Abs(x);
            var c = a > _env ? _atk : _rel;
            _env = a + (_env - a) * c;
            var lvl = DspMath.LinToDb(_env);
            float over = lvl - thr;
            float gr;
            if (over <= -knee / 2) gr = 0;
            else if (over >= knee / 2) gr = over * slope;
            else { var t = over + knee / 2; gr = slope * t * t / (2 * knee); }
            var g = DspMath.DbToLin(-gr) * makeup;
            buf[i] = x * (1 - mix) + x * g * mix;
        }
    }
}

/// <summary>Booster limpio con un toque de calidez.</summary>
public sealed class Booster : EffectBase
{
    private readonly Parameter _gain, _tone;
    private Biquad _lp;
    private float _lastTone = -1;

    public Booster() : base("boost", "Clean Boost", "Ganancia", "#C9A227",
        "Booster limpio. Empuja el amplificador para que sature más sin cambiar el carácter.")
    {
        _gain = AddParam("gain", "Ganancia", 0, 30, 12, "dB");
        _tone = AddParam("tone", "Tono", 0, 1, 0.6f);
    }

    protected override void OnPrepare(float fs) { _lastTone = -1; }
    public override void Reset() { _lp.Reset(); }

    public override void Process(Span<float> buf)
    {
        if (_tone.Value != _lastTone)
        {
            _lastTone = _tone.Value;
            _lp.LowPass(SampleRate, 1500f * MathF.Pow(2f, _lastTone * 3.5f));
        }
        var g = DspMath.DbToLin(_gain.Value);
        for (int i = 0; i < buf.Length; i++)
        {
            var y = _lp.Process(buf[i]) * g;
            buf[i] = DspMath.SoftClip(y * 0.5f) * 2f; // casi lineal salvo a niveles extremos
        }
    }
}
