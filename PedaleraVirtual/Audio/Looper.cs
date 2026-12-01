using System.ComponentModel;
using PedaleraVirtual.Dsp;

namespace PedaleraVirtual.Audio;

public enum LooperState { Empty, Recording, Playing, Overdubbing, Stopped }

/// <summary>
/// Looper al final de la cadena: graba la guitarra procesada, la repite y permite sobregrabar capas.
/// Si la batería está sonando y la sincronía está activa, grabar, cerrar y sobregrabar
/// se alinean al inicio del siguiente compás, así el loop queda cuadrado con el ritmo.
/// </summary>
public sealed class Looper : INotifyPropertyChanged
{
    public const float MaxSeconds = 60f;

    public Parameter Volume { get; } = new("vol", "Volumen", 0, 1, 0.8f);

    private float[] _buf = new float[48000 * 60];
    private float[]? _undo;
    private int _length, _pos;
    private volatile LooperState _state = LooperState.Empty;
    private volatile bool _sync = true;
    private volatile bool _pendingRecord, _pendingClose, _pendingOverdub, _pendingEndOverdub, _pendingPlay;
    private volatile int _layers;
    private volatile bool _hasUndo;
    private float _fs = 48000;
    private int _barLen;        // muestras por compás cuando se grabó con sincronía (0 si libre)
    private int _measuredBar;   // compás medido durante la grabación sincronizada
    private float _fadeGain;    // suaviza arranques y paradas para evitar clics

    public LooperState State => _state;
    public bool SyncToDrums { get => _sync; set { _sync = value; Raise(nameof(SyncToDrums)); } }
    public bool HasLoop => _length > 0;
    public bool HasUndo => _hasUndo;
    public int Layers => _layers;
    public float LengthSeconds => _length / _fs;
    public int Bars => _barLen > 0 ? Math.Max(1, (int)Math.Round(_length / (double)_barLen)) : 0;
    /// <summary>Posición normalizada 0..1 dentro del loop, para la barra de progreso.</summary>
    public float Position => _length > 0 ? _pos / (float)_length : (_state == LooperState.Recording ? Math.Min(1f, _pos / (_fs * MaxSeconds)) : 0f);
    public float RecordedSeconds => _pos / _fs;
    public bool IsWaitingForBar => _pendingRecord || _pendingClose || _pendingOverdub || _pendingEndOverdub || _pendingPlay;

    public void Prepare(float fs)
    {
        _fs = fs;
        int n = (int)(fs * MaxSeconds);
        if (_buf.Length < n) _buf = new float[n];
        Clear();
    }

    // ---------- Acciones de la UI ----------
    /// <summary>Botón principal: grabar → cerrar loop → sobregrabar → terminar sobregrabación.</summary>
    public void TapRecord()
    {
        switch (_state)
        {
            case LooperState.Empty: _pendingRecord = true; break;
            case LooperState.Recording: _pendingClose = true; break;
            case LooperState.Playing:
            case LooperState.Stopped:
                // Copia para deshacer, fuera del hilo de audio.
                var snapshot = new float[_length];
                Array.Copy(_buf, snapshot, _length);
                _undo = snapshot; _hasUndo = true;
                _pendingOverdub = true;
                break;
            case LooperState.Overdubbing: _pendingEndOverdub = true; break;
        }
        Raise(nameof(IsWaitingForBar));
    }

    /// <summary>Botón tocar / parar.</summary>
    public void TapPlay()
    {
        switch (_state)
        {
            case LooperState.Playing:
            case LooperState.Overdubbing:
                _pendingEndOverdub = false; _pendingOverdub = false;
                _state = LooperState.Stopped;
                break;
            case LooperState.Stopped: _pendingPlay = true; break;
            case LooperState.Recording: _pendingClose = true; break;
        }
        Raise(nameof(State)); Raise(nameof(IsWaitingForBar));
    }

    public void Undo()
    {
        if (!_hasUndo || _undo == null || _state == LooperState.Overdubbing || _state == LooperState.Recording) return;
        var prev = _undo; _undo = null; _hasUndo = false;
        // Intercambio atómico de la referencia: el hilo de audio sigue leyendo un buffer válido.
        var old = _buf;
        Array.Copy(prev, old, Math.Min(prev.Length, old.Length));
        _layers = Math.Max(1, _layers - 1);
        Raise(nameof(HasUndo)); Raise(nameof(Layers));
    }

    public void Clear()
    {
        _state = LooperState.Empty;
        _pendingRecord = _pendingClose = _pendingOverdub = _pendingEndOverdub = _pendingPlay = false;
        _length = 0; _pos = 0; _layers = 0; _barLen = 0; _undo = null; _hasUndo = false; _fadeGain = 0;
        Raise(nameof(State)); Raise(nameof(HasLoop)); Raise(nameof(Layers)); Raise(nameof(HasUndo));
    }

    // ---------- Audio ----------
    /// <summary>
    /// Procesa un bloque: graba 'input' si toca y escribe la reproducción del loop en 'output' (lo sobrescribe).
    /// 'barStart' es el índice dentro del bloque donde empieza un compás de la batería, o -1.
    /// </summary>
    public bool Process(ReadOnlySpan<float> input, Span<float> output, int barStart, bool drumsPlaying)
    {
        output.Clear();
        bool quantize = _sync && drumsPlaying;
        bool any = false;
        var vol = Volume.Value;

        for (int i = 0; i < input.Length; i++)
        {
            bool boundary = !quantize || i == barStart;
            if (boundary && (i == 0 || i == barStart))
            {
                if (_pendingRecord) { _pendingRecord = false; _state = LooperState.Recording; _pos = 0; _length = 0; _layers = 0; _fadeGain = 0; _measuredBar = 0; }
                else if (_pendingClose && _state == LooperState.Recording && _pos > (int)(_fs * 0.1f))
                {
                    _pendingClose = false; _length = _pos; _pos = 0; _layers = 1; _state = LooperState.Playing;
                    _barLen = quantize ? _measuredBar : 0;
                }
                else if (_pendingOverdub && (_state == LooperState.Playing || _state == LooperState.Stopped))
                {
                    _pendingOverdub = false; if (_state == LooperState.Stopped) _pos = 0; _state = LooperState.Overdubbing; _layers++;
                }
                else if (_pendingEndOverdub && _state == LooperState.Overdubbing) { _pendingEndOverdub = false; _state = LooperState.Playing; }
                else if (_pendingPlay && _state == LooperState.Stopped) { _pendingPlay = false; _pos = 0; _state = LooperState.Playing; }
            }
            // Longitud de un compás, medida en muestras grabadas entre el primer y el segundo inicio de compás.
            if (i == barStart && quantize && _state == LooperState.Recording && _measuredBar == 0 && _pos > 0) _measuredBar = _pos;

            switch (_state)
            {
                case LooperState.Recording:
                    if (_pos < _buf.Length) { _buf[_pos] = input[i]; _pos++; }
                    else { _length = _pos; _pos = 0; _layers = 1; _state = LooperState.Playing; _pendingClose = false; }
                    break;
                case LooperState.Playing:
                case LooperState.Overdubbing:
                    if (_length == 0) break;
                    _fadeGain += (1f - _fadeGain) * 0.002f;
                    var s = _buf[_pos];
                    output[i] = s * vol * _fadeGain;
                    if (_state == LooperState.Overdubbing) _buf[_pos] = DspMath.SoftClip(s + input[i]);
                    _pos++; if (_pos >= _length) _pos = 0;
                    any = true;
                    break;
                default:
                    _fadeGain = 0;
                    break;
            }
        }
        return any;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Raise(string n) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}
