using System.ComponentModel;
using PedaleraVirtual.Dsp;

namespace PedaleraVirtual.Audio;

/// <summary>
/// Metrónomo sintetizado que se mezcla en la salida (fuera de la cadena de efectos).
/// Acento en el primer tiempo, varios sonidos, tap tempo e indicador de pulso para la UI.
/// </summary>
public sealed class Metronome : INotifyPropertyChanged
{
    public Parameter Bpm { get; } = new("bpm", "Tempo", 40, 240, 100, "BPM");
    public Parameter Volume { get; } = new("vol", "Volumen", 0, 1, 0.6f);
    public Parameter Meter { get; } = new("meter", "Compás", 0, 3, 2, "", new[] { "2/4", "3/4", "4/4", "6/8" });
    public Parameter Sound { get; } = new("sound", "Sonido", 0, 2, 0, "", new[] { "Clic", "Madera", "Bip" });

    private static readonly int[] BeatsPerMeter = { 2, 3, 4, 6 };

    private volatile bool _enabled;
    private float _fs = 48000;
    private double _counter;      // muestras hasta el siguiente pulso
    private int _beat = -1;       // pulso actual dentro del compás
    private volatile int _beatForUi = -1;
    private volatile int _pulseCounter;
    private float _env, _phase, _freq, _decay;
    private float _noise;
    private readonly Random _rng = new(3);
    private readonly List<DateTime> _taps = new();

    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (_enabled == value) return;
            _enabled = value;
            if (value) Reset();
            else _beatForUi = -1;
            Raise(nameof(Enabled));
        }
    }

    public int BeatsInBar => BeatsPerMeter[Math.Clamp(Meter.ChoiceIndex, 0, 3)];
    /// <summary>Índice del pulso actual (0 = acento) o -1 si está apagado.</summary>
    public int CurrentBeat => _beatForUi;
    /// <summary>Se incrementa en cada pulso; la UI lo usa para animar.</summary>
    public int PulseCounter => _pulseCounter;

    public void Prepare(float fs) { _fs = fs; Reset(); }

    public void Reset()
    {
        _counter = 0; _beat = -1; _env = 0; _phase = 0;
    }

    /// <summary>Tap tempo: llama en cada golpe; calcula el BPM con los últimos golpes.</summary>
    public void Tap()
    {
        var now = DateTime.UtcNow;
        if (_taps.Count > 0 && (now - _taps[^1]).TotalSeconds > 2.5) _taps.Clear();
        _taps.Add(now);
        if (_taps.Count > 6) _taps.RemoveAt(0);
        if (_taps.Count >= 2)
        {
            var avg = (_taps[^1] - _taps[0]).TotalSeconds / (_taps.Count - 1);
            if (avg > 0) Bpm.Value = (float)Math.Round(60.0 / avg);
        }
        // Reiniciamos la cuenta para que el pulso caiga con el golpe.
        _counter = 0; _beat = -1;
    }

    /// <summary>Mezcla el clic sobre el bloque de salida.</summary>
    public void Mix(Span<float> buf)
    {
        if (!_enabled) return;
        var fs = _fs;
        var samplesPerBeat = fs * 60.0 / Math.Max(40f, Bpm.Value);
        int beats = BeatsInBar;
        var vol = Volume.Value * Volume.Value * 0.8f;
        int sound = Sound.ChoiceIndex;
        for (int i = 0; i < buf.Length; i++)
        {
            if (_counter <= 0)
            {
                _counter += samplesPerBeat;
                _beat = (_beat + 1) % beats;
                _beatForUi = _beat;
                _pulseCounter++;
                bool accent = _beat == 0;
                _env = accent ? 1f : 0.7f;
                _phase = 0;
                switch (sound)
                {
                    case 1: _freq = accent ? 2600f : 1900f; _decay = DspMath.TimeCoeff(0.004f, fs); break;  // madera: muy corto
                    case 2: _freq = accent ? 1320f : 880f; _decay = DspMath.TimeCoeff(0.060f, fs); break;   // bip: tono largo
                    default: _freq = accent ? 1800f : 1200f; _decay = DspMath.TimeCoeff(0.018f, fs); break; // clic
                }
            }
            _counter -= 1;
            if (_env > 0.0005f)
            {
                _phase += DspMath.TwoPi * _freq / fs;
                if (_phase > DspMath.TwoPi) _phase -= DspMath.TwoPi;
                float s = MathF.Sin(_phase);
                if (sound == 1)
                {
                    _noise = (float)(_rng.NextDouble() * 2 - 1) * 0.5f + _noise * 0.3f;
                    s = s * 0.6f + _noise;
                }
                buf[i] += s * _env * vol;
                _env *= _decay;
            }
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Raise(string n) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}
