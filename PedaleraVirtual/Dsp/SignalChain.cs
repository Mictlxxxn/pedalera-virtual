using PedaleraVirtual.Dsp.Amps;
using PedaleraVirtual.Dsp.Cabs;

namespace PedaleraVirtual.Dsp;

/// <summary>
/// Cadena completa: entrada → pedales pre → amplificador → pedales en loop → gabinete → salida.
/// El hilo de audio llama a <see cref="Process"/>; la UI cambia la lista de pedales
/// mediante <see cref="SetPedals"/> (intercambio atómico de referencia).
/// </summary>
public sealed class SignalChain
{
    private volatile EffectBase[] _pedals = Array.Empty<EffectBase>();
    private float _fs = 48000;
    private float _inPeak, _outPeak;
    private Smoother _inGainSmooth, _outGainSmooth;

    public Parameter InputGain { get; } = new("input", "Entrada", -24, 24, 0, "dB");
    public Parameter OutputVolume { get; } = new("output", "Salida", -40, 12, -6, "dB");
    public AmpSimulator Amp { get; } = new();
    public CabinetSimulator Cab { get; } = new();

    public float SampleRate => _fs;
    public IReadOnlyList<EffectBase> Pedals => _pedals;

    /// <summary>Pico de entrada (lineal) desde la última lectura; se resetea al leer.</summary>
    public float ReadInputPeak() => Interlocked.Exchange(ref _inPeak, 0f);
    public float ReadOutputPeak() => Interlocked.Exchange(ref _outPeak, 0f);

    public void Prepare(float fs)
    {
        _fs = fs;
        foreach (var p in _pedals) p.Prepare(fs);
        Amp.Prepare(fs);
        Cab.Prepare(fs);
        _inGainSmooth.Setup(fs, 15f, DspMath.DbToLin(InputGain.Value));
        _outGainSmooth.Setup(fs, 15f, DspMath.DbToLin(OutputVolume.Value));
    }

    public void SetPedals(IEnumerable<EffectBase> pedals)
    {
        var arr = pedals.ToArray();
        var old = _pedals;
        foreach (var p in arr)
            if (Array.IndexOf(old, p) < 0) p.Prepare(_fs);
        _pedals = arr;
    }

    public void Process(Span<float> buf)
    {
        float peak = 0;
        for (int i = 0; i < buf.Length; i++)
        {
            var g = _inGainSmooth.Next(DspMath.DbToLin(InputGain.Value));
            var x = buf[i] * g;
            buf[i] = x;
            var a = MathF.Abs(x); if (a > peak) peak = a;
        }
        UpdatePeak(ref _inPeak, peak);

        var pedals = _pedals;
        foreach (var p in pedals)
            if (p.Enabled && !p.PostAmp) p.Process(buf);

        if (Amp.Enabled) Amp.Process(buf);

        foreach (var p in pedals)
            if (p.Enabled && p.PostAmp) p.Process(buf);

        if (Cab.Enabled) Cab.Process(buf);

        peak = 0;
        for (int i = 0; i < buf.Length; i++)
        {
            var g = _outGainSmooth.Next(DspMath.DbToLin(OutputVolume.Value));
            var y = buf[i] * g;
            // Limitador de seguridad: nunca enviamos más de ±1 a la tarjeta.
            if (y > 0.95f || y < -0.95f) y = DspMath.SoftClip(y);
            if (float.IsNaN(y) || float.IsInfinity(y)) y = 0;
            buf[i] = y;
            var a = MathF.Abs(y); if (a > peak) peak = a;
        }
        UpdatePeak(ref _outPeak, peak);
    }

    private static void UpdatePeak(ref float target, float peak)
    {
        float cur;
        do { cur = Volatile.Read(ref target); if (peak <= cur) return; }
        while (Interlocked.CompareExchange(ref target, peak, cur) != cur);
    }
}
