namespace PedaleraVirtual.Dsp.Effects;

/// <summary>Delay con modos digital, analógico (BBD) y cinta.</summary>
public sealed class Delay : EffectBase
{
    private readonly Parameter _time, _feedback, _mix, _tone, _mode;
    private readonly DelayLine _delay = new();
    private Smoother _timeSmooth;
    private OnePole _fbLp, _fbHp;
    private Lfo _wow;

    public Delay() : base("delay", "Delay", "Tiempo", "#1E5AA8",
        "Delay / eco. Modo Cinta añade ondulación y saturación; Analógico oscurece cada repetición.")
    {
        _time = AddParam("time", "Tiempo", 20, 1500, 380, "ms");
        _feedback = AddParam("feedback", "Repeticiones", 0, 0.95f, 0.4f);
        _mix = AddParam("mix", "Mezcla", 0, 1, 0.35f);
        _tone = AddParam("tone", "Tono", 0, 1, 0.5f);
        _mode = AddParam("mode", "Modo", 0, 2, 0, "", new[] { "Digital", "Analógico", "Cinta" });
    }

    protected override void OnPrepare(float fs)
    {
        _delay.Allocate((int)(fs * 1.6f));
        _timeSmooth.Setup(fs, 120f, _time.Value * fs / 1000f);
        _fbHp.SetLowPass(fs, 90f);
    }

    public override void Reset() { _delay.Clear(); _fbLp.Reset(); _fbHp.Reset(); _timeSmooth.Snap(_time.Value * SampleRate / 1000f); }

    public override void Process(Span<float> buf)
    {
        var fs = SampleRate;
        int mode = _mode.ChoiceIndex;
        var fbAmt = _feedback.Value;
        var mix = _mix.Value;
        var toneHz = mode == 0 ? 2000f + _tone.Value * 14000f : 900f + _tone.Value * 5000f;
        _fbLp.SetLowPass(fs, toneHz);
        var targetSamples = _time.Value * fs / 1000f;
        for (int i = 0; i < buf.Length; i++)
        {
            var x = buf[i];
            var d = _timeSmooth.Next(targetSamples);
            if (mode == 2) d += _wow.Next(0.9f, fs) * fs * 0.0006f; // ondulación de cinta
            var wet = _delay.Read(d);
            var fbIn = _fbHp.High(_fbLp.Low(wet)) * fbAmt;
            if (mode != 0) fbIn = DspMath.SoftClip(fbIn * 1.2f) / 1.2f;
            _delay.Write(x + fbIn);
            buf[i] = x + wet * mix;
        }
    }
}

/// <summary>Reverb algorítmica estilo Freeverb (Schroeder/Moorer).</summary>
public sealed class Reverb : EffectBase
{
    private readonly Parameter _size, _damp, _mix, _predelay, _tone;
    private static readonly int[] CombTunings = { 1116, 1188, 1277, 1356, 1422, 1491, 1557, 1617 };
    private static readonly int[] AllpassTunings = { 556, 441, 341, 225 };
    private readonly float[][] _comb = new float[8][];
    private readonly int[] _combIdx = new int[8];
    private readonly float[] _combFilter = new float[8];
    private readonly float[][] _ap = new float[4][];
    private readonly int[] _apIdx = new int[4];
    private readonly DelayLine _pre = new();
    private OnePole _lp;

    public Reverb() : base("reverb", "Reverb", "Tiempo", "#3A7D6B",
        "Reverb de sala / placa. Añade espacio y profundidad al final de la cadena.")
    {
        _size = AddParam("size", "Tamaño", 0, 1, 0.5f);
        _damp = AddParam("damp", "Amortiguación", 0, 1, 0.5f);
        _mix = AddParam("mix", "Mezcla", 0, 1, 0.25f);
        _predelay = AddParam("predelay", "Pre-delay", 0, 120, 12, "ms");
        _tone = AddParam("tone", "Tono", 0, 1, 0.6f);
    }

    protected override void OnPrepare(float fs)
    {
        var scale = fs / 44100f;
        for (int i = 0; i < 8; i++) _comb[i] = new float[Math.Max(8, (int)(CombTunings[i] * scale))];
        for (int i = 0; i < 4; i++) _ap[i] = new float[Math.Max(8, (int)(AllpassTunings[i] * scale))];
        _pre.Allocate((int)(fs * 0.15f));
    }

    public override void Reset()
    {
        foreach (var c in _comb) if (c != null) Array.Clear(c);
        foreach (var a in _ap) if (a != null) Array.Clear(a);
        Array.Clear(_combFilter); Array.Clear(_combIdx); Array.Clear(_apIdx);
        _pre.Clear(); _lp.Reset();
    }

    public override void Process(Span<float> buf)
    {
        var fs = SampleRate;
        var feedback = 0.7f + _size.Value * 0.28f;
        var damp = _damp.Value * 0.6f;
        var mix = _mix.Value;
        var preSamples = _predelay.Value * fs / 1000f;
        _lp.SetLowPass(fs, 1500f + _tone.Value * 10000f);
        for (int i = 0; i < buf.Length; i++)
        {
            var x = buf[i];
            _pre.Write(x);
            var input = _pre.Read(preSamples + 1) * 0.03f;
            float acc = 0;
            for (int c = 0; c < 8; c++)
            {
                var b = _comb[c];
                var idx = _combIdx[c];
                var o = b[idx];
                _combFilter[c] = o * (1f - damp) + _combFilter[c] * damp;
                b[idx] = input + _combFilter[c] * feedback;
                if (++idx >= b.Length) idx = 0;
                _combIdx[c] = idx;
                acc += o;
            }
            for (int a = 0; a < 4; a++)
            {
                var b = _ap[a];
                var idx = _apIdx[a];
                var bufOut = b[idx];
                var o = -acc + bufOut;
                b[idx] = acc + bufOut * 0.5f;
                if (++idx >= b.Length) idx = 0;
                _apIdx[a] = idx;
                acc = o;
            }
            var wet = _lp.Low(acc);
            buf[i] = x * (1f - mix * 0.4f) + wet * mix * 1.6f;
        }
    }
}
