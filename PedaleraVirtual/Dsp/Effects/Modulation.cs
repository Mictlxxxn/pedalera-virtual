namespace PedaleraVirtual.Dsp.Effects;

/// <summary>Chorus de dos voces, cálido y ancho.</summary>
public sealed class Chorus : EffectBase
{
    private readonly Parameter _rate, _depth, _mix, _tone;
    private readonly DelayLine _delay = new();
    private Lfo _lfo1, _lfo2;
    private OnePole _lp;

    public Chorus() : base("chorus", "Chorus", "Modulación", "#1F8A9E",
        "Chorus analógico de dos voces. Ensancha y da brillo acuoso a los limpios de los 80 y 90.")
    {
        _rate = AddParam("rate", "Velocidad", 0.05f, 6, 0.8f, "Hz");
        _depth = AddParam("depth", "Profundidad", 0, 1, 0.5f);
        _mix = AddParam("mix", "Mezcla", 0, 1, 0.5f);
        _tone = AddParam("tone", "Tono", 0, 1, 0.7f);
    }

    protected override void OnPrepare(float fs)
    {
        _delay.Allocate((int)(fs * 0.06f));
        _lp.SetLowPass(fs, 4000f + _tone.Value * 8000f);
    }

    public override void Reset() { _delay.Clear(); _lfo1.Reset(0); _lfo2.Reset(0.25f); _lp.Reset(); }

    public override void Process(Span<float> buf)
    {
        var fs = SampleRate;
        _lp.SetLowPass(fs, 3000f + _tone.Value * 9000f);
        var rate = _rate.Value;
        var baseMs = 14f;
        var depthMs = 1f + _depth.Value * 7f;
        var mix = _mix.Value;
        for (int i = 0; i < buf.Length; i++)
        {
            var x = buf[i];
            _delay.Write(x);
            var d1 = (baseMs + depthMs * _lfo1.Next(rate, fs)) * fs / 1000f;
            var d2 = (baseMs * 0.8f + depthMs * 0.7f * _lfo2.Next(rate * 1.13f, fs)) * fs / 1000f;
            var wet = _lp.Low((_delay.Read(d1) + _delay.Read(d2)) * 0.6f);
            buf[i] = x * (1f - mix * 0.5f) + wet * mix;
        }
    }
}

/// <summary>Flanger con realimentación: desde 'jet' metálico hasta un chorus tenso.</summary>
public sealed class Flanger : EffectBase
{
    private readonly Parameter _rate, _depth, _feedback, _mix;
    private readonly DelayLine _delay = new();
    private Lfo _lfo;
    private float _fb;

    public Flanger() : base("flanger", "Flanger", "Modulación", "#7A4FBF",
        "Flanger. Barrido metálico de avión a reacción; clásico de Van Halen y el rock de los 70.")
    {
        _rate = AddParam("rate", "Velocidad", 0.02f, 4, 0.3f, "Hz");
        _depth = AddParam("depth", "Profundidad", 0, 1, 0.7f);
        _feedback = AddParam("feedback", "Realimentación", -0.95f, 0.95f, 0.5f);
        _mix = AddParam("mix", "Mezcla", 0, 1, 0.5f);
    }

    protected override void OnPrepare(float fs) { _delay.Allocate((int)(fs * 0.02f)); }
    public override void Reset() { _delay.Clear(); _lfo.Reset(); _fb = 0; }

    public override void Process(Span<float> buf)
    {
        var fs = SampleRate;
        var rate = _rate.Value;
        var depth = _depth.Value;
        var fbAmt = _feedback.Value;
        var mix = _mix.Value;
        for (int i = 0; i < buf.Length; i++)
        {
            var x = buf[i];
            _delay.Write(x + _fb * fbAmt);
            var lfo = 0.5f + 0.5f * _lfo.Next(rate, fs, 1);
            var dMs = 0.6f + depth * 7f * lfo;
            var wet = _delay.Read(dMs * fs / 1000f);
            _fb = DspMath.SoftClip(wet);
            buf[i] = x * (1f - mix * 0.5f) + wet * mix;
        }
    }
}

/// <summary>Phaser de etapas pasa-todo variables.</summary>
public sealed class Phaser : EffectBase
{
    private readonly Parameter _rate, _depth, _feedback, _stages, _mix;
    private readonly float[] _z = new float[8];
    private Lfo _lfo;
    private float _fb;

    public Phaser() : base("phaser", "Phaser", "Modulación", "#C25A8E",
        "Phaser. Barrido de muescas giratorio, el sonido de Gilmour, Van Halen y el funk.")
    {
        _rate = AddParam("rate", "Velocidad", 0.05f, 6, 0.5f, "Hz");
        _depth = AddParam("depth", "Profundidad", 0, 1, 0.7f);
        _feedback = AddParam("feedback", "Realimentación", 0, 0.9f, 0.3f);
        _stages = AddParam("stages", "Etapas", 0, 2, 0, "", new[] { "4 etapas", "6 etapas", "8 etapas" });
        _mix = AddParam("mix", "Mezcla", 0, 1, 0.5f);
    }

    protected override void OnPrepare(float fs) { }
    public override void Reset() { Array.Clear(_z); _lfo.Reset(); _fb = 0; }

    public override void Process(Span<float> buf)
    {
        var fs = SampleRate;
        int stages = 4 + _stages.ChoiceIndex * 2;
        var rate = _rate.Value;
        var depth = _depth.Value;
        var fbAmt = _feedback.Value;
        var mix = _mix.Value;
        float a = 0;
        for (int i = 0; i < buf.Length; i++)
        {
            if ((i & 7) == 0)
            {
                var lfo = 0.5f + 0.5f * _lfo.Next(rate, fs);
                var f = 220f * MathF.Pow(2f, lfo * (1f + depth * 3.5f));
                var t = MathF.Tan(MathF.PI * MathF.Min(f, fs * 0.45f) / fs);
                a = (1f - t) / (1f + t);
            }
            var x = buf[i];
            var y = x + _fb * fbAmt;
            for (int s = 0; s < stages; s++)
            {
                var o = a * y + _z[s];
                _z[s] = y - a * o;
                y = o;
            }
            _fb = y;
            buf[i] = x * (1f - mix) + (x + y) * 0.5f * mix * 2f;
        }
    }
}

/// <summary>Trémolo de amplitud con varias formas de onda.</summary>
public sealed class Tremolo : EffectBase
{
    private readonly Parameter _rate, _depth, _shape;
    private Lfo _lfo;

    public Tremolo() : base("trem", "Tremolo", "Modulación", "#B8860B",
        "Trémolo. Pulso de volumen clásico de amplificador; surf, country y shoegaze.")
    {
        _rate = AddParam("rate", "Velocidad", 0.5f, 16, 5, "Hz");
        _depth = AddParam("depth", "Profundidad", 0, 1, 0.6f);
        _shape = AddParam("shape", "Forma", 0, 2, 0, "", new[] { "Seno", "Triángulo", "Cuadrada" });
    }

    protected override void OnPrepare(float fs) { }
    public override void Reset() { _lfo.Reset(); }

    public override void Process(Span<float> buf)
    {
        var fs = SampleRate;
        var rate = _rate.Value;
        var depth = _depth.Value;
        int shape = _shape.ChoiceIndex;
        float smooth = 0;
        for (int i = 0; i < buf.Length; i++)
        {
            var lfo = 0.5f + 0.5f * _lfo.Next(rate, fs, shape);
            // suavizamos la cuadrada para evitar clics
            smooth += (lfo - smooth) * 0.05f;
            buf[i] *= 1f - depth * (1f - smooth);
        }
    }
}

/// <summary>Wah-wah manual o automático (envelope filter).</summary>
public sealed class Wah : EffectBase
{
    private readonly Parameter _mode, _position, _sens, _q;
    private Biquad _bp;
    private EnvelopeFollower _env;
    private float _pos;

    public Wah() : base("wah", "Wah", "Filtro", "#444444",
        "Wah-wah. En modo manual mueve el knob de posición; en modo Auto responde a la fuerza con que tocas.")
    {
        _mode = AddParam("mode", "Modo", 0, 1, 0, "", new[] { "Manual", "Auto (envolvente)" });
        _position = AddParam("position", "Posición", 0, 1, 0.5f);
        _sens = AddParam("sens", "Sensibilidad", 0, 1, 0.6f);
        _q = AddParam("q", "Resonancia", 1, 12, 5);
    }

    protected override void OnPrepare(float fs) { _env.Setup(fs, 3f, 120f); }
    public override void Reset() { _bp.Reset(); _env.Reset(); _pos = _position.Value; }

    public override void Process(Span<float> buf)
    {
        var fs = SampleRate;
        bool auto = _mode.ChoiceIndex == 1;
        var q = _q.Value;
        var sens = 2f + _sens.Value * 25f;
        for (int i = 0; i < buf.Length; i++)
        {
            var x = buf[i];
            float target;
            if (auto) target = Math.Clamp(_env.Next(x) * sens, 0f, 1f);
            else target = _position.Value;
            _pos += (target - _pos) * 0.002f;
            if ((i & 15) == 0)
            {
                var f = 380f * MathF.Pow(2f, _pos * 2.6f);
                _bp.BandPass(fs, f, q);
            }
            var wet = _bp.Process(x) * (1f + q * 0.35f);
            buf[i] = x * 0.3f + wet;
        }
    }
}
