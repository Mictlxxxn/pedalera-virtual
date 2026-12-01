namespace PedaleraVirtual.Audio;

/// <summary>Afinador cromático basado en el algoritmo YIN (función de diferencia normalizada).</summary>
public sealed class Tuner
{
    private const int Window = 4096;
    private readonly float[] _ring = new float[Window * 2];
    private int _writePos;
    private float _fs = 48000;
    private readonly float[] _frame = new float[Window];
    private readonly float[] _diff = new float[Window / 2];

    public sealed record Reading(string Note, int Octave, float Frequency, float Cents, bool Valid)
    {
        public static readonly Reading None = new("--", 0, 0, 0, false);
    }

    public static readonly string[] NoteNames = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };

    public void Prepare(float fs) { _fs = fs; Array.Clear(_ring); _writePos = 0; }

    /// <summary>Llamado desde el hilo de audio.</summary>
    public void Feed(ReadOnlySpan<float> input)
    {
        for (int i = 0; i < input.Length; i++)
        {
            _ring[_writePos] = input[i];
            _writePos = (_writePos + 1) % _ring.Length;
        }
    }

    /// <summary>Llamado desde un hilo de fondo (uno a la vez). Devuelve la lectura actual.</summary>
    public Reading Analyze()
    {
        int start = (_writePos - Window + _ring.Length) % _ring.Length;
        float rms = 0;
        for (int i = 0; i < Window; i++)
        {
            var s = _ring[(start + i) % _ring.Length];
            _frame[i] = s;
            rms += s * s;
        }
        rms = MathF.Sqrt(rms / Window);
        if (rms < 0.003f) return Reading.None;

        int minLag = Math.Max(2, (int)(_fs / 1200f));
        int maxLag = Math.Min(_diff.Length - 2, (int)(_fs / 60f));
        int n = Window - maxLag - 1;

        // Función de diferencia d(tau)
        for (int tau = minLag; tau <= maxLag; tau++)
        {
            float sum = 0;
            for (int i = 0; i < n; i++)
            {
                var d = _frame[i] - _frame[i + tau];
                sum += d * d;
            }
            _diff[tau] = sum;
        }
        // Normalización acumulativa (CMNDF)
        float running = 0;
        for (int tau = minLag; tau <= maxLag; tau++)
        {
            running += _diff[tau];
            _diff[tau] = running > 0 ? _diff[tau] * (tau - minLag + 1) / running : 1f;
        }
        // Primer mínimo por debajo del umbral
        const float threshold = 0.15f;
        int best = -1;
        for (int tau = minLag + 1; tau < maxLag; tau++)
        {
            if (_diff[tau] < threshold)
            {
                while (tau + 1 < maxLag && _diff[tau + 1] < _diff[tau]) tau++;
                best = tau;
                break;
            }
        }
        if (best < 0)
        {
            float mn = float.MaxValue;
            for (int tau = minLag + 1; tau < maxLag; tau++) if (_diff[tau] < mn) { mn = _diff[tau]; best = tau; }
            if (mn > 0.4f) return Reading.None;
        }
        // Interpolación parabólica alrededor del mínimo
        float period = best;
        var a = _diff[best - 1]; var b = _diff[best]; var c = _diff[best + 1];
        var denom = a - 2 * b + c;
        if (MathF.Abs(denom) > 1e-9f) period = best + 0.5f * (a - c) / denom;

        var freq = _fs / period;
        if (freq < 55 || freq > 1300) return Reading.None;
        var midi = 69f + 12f * MathF.Log2(freq / 440f);
        var nearest = (int)MathF.Round(midi);
        var cents = (midi - nearest) * 100f;
        var name = NoteNames[((nearest % 12) + 12) % 12];
        var octave = nearest / 12 - 1;
        return new Reading(name, octave, freq, cents, true);
    }
}
