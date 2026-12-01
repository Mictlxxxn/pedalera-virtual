using System.ComponentModel;

namespace PedaleraVirtual.Dsp;

/// <summary>
/// Parámetro de un efecto. El hilo de audio lee <see cref="Value"/> sin bloqueo;
/// la interfaz lo escribe. Las notificaciones solo se disparan desde el hilo de UI.
/// </summary>
public sealed class Parameter : INotifyPropertyChanged
{
    private volatile float _value;

    public Parameter(string id, string name, float min, float max, float def, string unit = "", string[]? options = null)
    {
        Id = id; Name = name; Min = min; Max = max; Default = def; Unit = unit; Options = options;
        _value = def;
    }

    public string Id { get; }
    public string Name { get; }
    public float Min { get; }
    public float Max { get; }
    public float Default { get; }
    public string Unit { get; }
    /// <summary>Si no es nulo, el parámetro es una elección discreta (índice entero).</summary>
    public string[]? Options { get; }
    public bool IsChoice => Options != null;

    public float Value
    {
        get => _value;
        set
        {
            var v = Math.Clamp(value, Min, Max);
            if (Options != null) v = MathF.Round(v);
            if (Math.Abs(v - _value) < 1e-7f) return;
            _value = v;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Value)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DisplayText)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ChoiceIndex)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Normalized)));
        }
    }

    public int ChoiceIndex
    {
        get => (int)MathF.Round(_value);
        set => Value = value;
    }

    /// <summary>Valor normalizado 0..1 (para los knobs).</summary>
    public float Normalized
    {
        get => (Max - Min) <= 0 ? 0 : (_value - Min) / (Max - Min);
        set => Value = Min + Math.Clamp(value, 0f, 1f) * (Max - Min);
    }

    public string DisplayText
    {
        get
        {
            if (Options != null) return Options[Math.Clamp(ChoiceIndex, 0, Options.Length - 1)];
            var v = _value;
            string num = MathF.Abs(v) >= 100 ? v.ToString("0") : MathF.Abs(v) >= 10 ? v.ToString("0.0") : v.ToString("0.00");
            return string.IsNullOrEmpty(Unit) ? num : $"{num} {Unit}";
        }
    }

    public void Reset() => Value = Default;

    public event PropertyChangedEventHandler? PropertyChanged;
}
