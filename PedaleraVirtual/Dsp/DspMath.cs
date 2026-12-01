using System.Runtime.CompilerServices;

namespace PedaleraVirtual.Dsp;

public static class DspMath
{
    public const float TwoPi = 6.28318530717958647692f;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float DbToLin(float db) => MathF.Pow(10f, db / 20f);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float LinToDb(float lin) => 20f * MathF.Log10(MathF.Max(lin, 1e-9f));

    /// <summary>Saturación suave tipo válvula (aproximación racional de tanh, barata).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float SoftClip(float x)
    {
        if (x > 3f) return 1f;
        if (x < -3f) return -1f;
        var x2 = x * x;
        return x * (27f + x2) / (27f + 9f * x2);
    }

    /// <summary>Recorte de diodo: más duro que SoftClip pero con rodilla redondeada.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float DiodeClip(float x) => x / (1f + MathF.Abs(x));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float HardClip(float x, float limit = 1f)
    {
        if (x > limit) return limit;
        if (x < -limit) return -limit;
        return x;
    }

    /// <summary>Saturación asimétrica de triodo: comprime más un semiciclo que el otro.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float TubeClip(float x, float bias)
    {
        var y = x + bias;
        y = y >= 0 ? SoftClip(y) : SoftClip(y * 0.8f) * 1.25f;
        return y - SoftClip(bias);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float Lerp(float a, float b, float t) => a + (b - a) * t;

    /// <summary>Coeficiente de un filtro de un polo para un tiempo dado en segundos.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static float TimeCoeff(float seconds, float sampleRate)
        => seconds <= 0 ? 0f : MathF.Exp(-1f / (seconds * sampleRate));
}

/// <summary>Suavizador de parámetros para evitar clics al mover knobs.</summary>
public struct Smoother
{
    private float _current;
    private float _coeff;

    public void Setup(float sampleRate, float ms = 20f, float initial = 0f)
    {
        _coeff = DspMath.TimeCoeff(ms / 1000f, sampleRate);
        _current = initial;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float Next(float target)
    {
        _current = target + (_current - target) * _coeff;
        return _current;
    }

    public void Snap(float v) => _current = v;
    public float Current => _current;
}

/// <summary>Filtro biquad en forma directa II transpuesta.</summary>
public struct Biquad
{
    private float _b0, _b1, _b2, _a1, _a2;
    private float _z1, _z2;

    public void Reset() { _z1 = _z2 = 0; }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float Process(float x)
    {
        var y = _b0 * x + _z1;
        _z1 = _b1 * x - _a1 * y + _z2;
        _z2 = _b2 * x - _a2 * y;
        return y;
    }

    public void Bypass() { _b0 = 1; _b1 = _b2 = _a1 = _a2 = 0; }

    private void Set(float b0, float b1, float b2, float a0, float a1, float a2)
    {
        var inv = 1f / a0;
        _b0 = b0 * inv; _b1 = b1 * inv; _b2 = b2 * inv; _a1 = a1 * inv; _a2 = a2 * inv;
    }

    public void LowPass(float fs, float fc, float q = 0.7071f)
    {
        fc = Math.Clamp(fc, 10f, fs * 0.49f);
        var w = DspMath.TwoPi * fc / fs; var cs = MathF.Cos(w); var alpha = MathF.Sin(w) / (2 * q);
        Set((1 - cs) / 2, 1 - cs, (1 - cs) / 2, 1 + alpha, -2 * cs, 1 - alpha);
    }

    public void HighPass(float fs, float fc, float q = 0.7071f)
    {
        fc = Math.Clamp(fc, 5f, fs * 0.49f);
        var w = DspMath.TwoPi * fc / fs; var cs = MathF.Cos(w); var alpha = MathF.Sin(w) / (2 * q);
        Set((1 + cs) / 2, -(1 + cs), (1 + cs) / 2, 1 + alpha, -2 * cs, 1 - alpha);
    }

    public void BandPass(float fs, float fc, float q)
    {
        fc = Math.Clamp(fc, 10f, fs * 0.49f);
        var w = DspMath.TwoPi * fc / fs; var cs = MathF.Cos(w); var sn = MathF.Sin(w); var alpha = sn / (2 * q);
        Set(alpha, 0, -alpha, 1 + alpha, -2 * cs, 1 - alpha);
    }

    public void Peak(float fs, float fc, float q, float gainDb)
    {
        fc = Math.Clamp(fc, 10f, fs * 0.49f);
        var a = MathF.Pow(10f, gainDb / 40f);
        var w = DspMath.TwoPi * fc / fs; var cs = MathF.Cos(w); var alpha = MathF.Sin(w) / (2 * q);
        Set(1 + alpha * a, -2 * cs, 1 - alpha * a, 1 + alpha / a, -2 * cs, 1 - alpha / a);
    }

    public void LowShelf(float fs, float fc, float gainDb)
    {
        fc = Math.Clamp(fc, 10f, fs * 0.49f);
        var a = MathF.Pow(10f, gainDb / 40f);
        var w = DspMath.TwoPi * fc / fs; var cs = MathF.Cos(w); var sn = MathF.Sin(w);
        var beta = sn * MathF.Sqrt(a) * 1.4142136f;
        Set(a * ((a + 1) - (a - 1) * cs + beta), 2 * a * ((a - 1) - (a + 1) * cs), a * ((a + 1) - (a - 1) * cs - beta),
            (a + 1) + (a - 1) * cs + beta, -2 * ((a - 1) + (a + 1) * cs), (a + 1) + (a - 1) * cs - beta);
    }

    public void HighShelf(float fs, float fc, float gainDb)
    {
        fc = Math.Clamp(fc, 10f, fs * 0.49f);
        var a = MathF.Pow(10f, gainDb / 40f);
        var w = DspMath.TwoPi * fc / fs; var cs = MathF.Cos(w); var sn = MathF.Sin(w);
        var beta = sn * MathF.Sqrt(a) * 1.4142136f;
        Set(a * ((a + 1) + (a - 1) * cs + beta), -2 * a * ((a - 1) + (a + 1) * cs), a * ((a + 1) + (a - 1) * cs - beta),
            (a + 1) - (a - 1) * cs + beta, 2 * ((a - 1) - (a + 1) * cs), (a + 1) - (a - 1) * cs - beta);
    }

    public void AllPass(float fs, float fc, float q = 0.7071f)
    {
        fc = Math.Clamp(fc, 10f, fs * 0.49f);
        var w = DspMath.TwoPi * fc / fs; var cs = MathF.Cos(w); var alpha = MathF.Sin(w) / (2 * q);
        Set(1 - alpha, -2 * cs, 1 + alpha, 1 + alpha, -2 * cs, 1 - alpha);
    }

    public void Notch(float fs, float fc, float q)
    {
        fc = Math.Clamp(fc, 10f, fs * 0.49f);
        var w = DspMath.TwoPi * fc / fs; var cs = MathF.Cos(w); var alpha = MathF.Sin(w) / (2 * q);
        Set(1, -2 * cs, 1, 1 + alpha, -2 * cs, 1 - alpha);
    }
}

/// <summary>Filtro de un polo muy barato.</summary>
public struct OnePole
{
    private float _a, _z;
    public void SetLowPass(float fs, float fc) { _a = MathF.Exp(-DspMath.TwoPi * Math.Clamp(fc, 1f, fs * 0.49f) / fs); }
    public void Reset() => _z = 0;
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float Low(float x) { _z = x + (_z - x) * _a; return _z; }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float High(float x) => x - Low(x);
}

/// <summary>Línea de retardo circular con interpolación lineal.</summary>
public sealed class DelayLine
{
    private float[] _buf = new float[2];
    private int _mask = 1, _write;

    public void Allocate(int maxSamples)
    {
        int size = 2;
        while (size < maxSamples + 2) size <<= 1;
        _buf = new float[size];
        _mask = size - 1;
        _write = 0;
    }

    public void Clear() { Array.Clear(_buf); }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Write(float x)
    {
        _buf[_write] = x;
        _write = (_write + 1) & _mask;
    }

    /// <summary>Lee una muestra retrasada 'delay' muestras respecto a la última escrita.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float Read(float delay)
    {
        if (delay < 1f) delay = 1f;
        if (delay > _mask - 1) delay = _mask - 1;
        var pos = _write - delay;
        var i = (int)MathF.Floor(pos);
        var frac = pos - i;
        var a = _buf[i & _mask];
        var b = _buf[(i + 1) & _mask];
        return a + (b - a) * frac;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float ReadInt(int delay)
    {
        if (delay < 1) delay = 1;
        return _buf[(_write - delay) & _mask];
    }
}

/// <summary>Oscilador de baja frecuencia con varias formas de onda.</summary>
public struct Lfo
{
    private float _phase;
    public void Reset(float phase = 0) => _phase = phase;

    /// <summary>Devuelve -1..1. shape: 0 seno, 1 triángulo, 2 cuadrada, 3 diente de sierra.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float Next(float rateHz, float sampleRate, int shape = 0)
    {
        _phase += rateHz / sampleRate;
        if (_phase >= 1f) _phase -= 1f;
        switch (shape)
        {
            case 1: return 4f * MathF.Abs(_phase - 0.5f) - 1f;
            case 2: return _phase < 0.5f ? 1f : -1f;
            case 3: return 2f * _phase - 1f;
            default: return MathF.Sin(DspMath.TwoPi * _phase);
        }
    }
}

/// <summary>Seguidor de envolvente con ataque y liberación independientes.</summary>
public struct EnvelopeFollower
{
    private float _env, _atk, _rel;
    public void Setup(float fs, float attackMs, float releaseMs)
    {
        _atk = DspMath.TimeCoeff(attackMs / 1000f, fs);
        _rel = DspMath.TimeCoeff(releaseMs / 1000f, fs);
    }
    public void Reset() => _env = 0;
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public float Next(float x)
    {
        var a = MathF.Abs(x);
        var c = a > _env ? _atk : _rel;
        _env = a + (_env - a) * c;
        return _env;
    }
    public float Current => _env;
}
