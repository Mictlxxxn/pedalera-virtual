using System.ComponentModel;

namespace PedaleraVirtual.Dsp;

/// <summary>
/// Base de todos los pedales. Procesa audio mono en bloques, in-place.
/// </summary>
public abstract class EffectBase : INotifyPropertyChanged
{
    private volatile bool _enabled = true;
    private volatile bool _postAmp;
    private readonly List<Parameter> _params = new();

    protected EffectBase(string typeId, string name, string category, string color, string description)
    {
        TypeId = typeId; Name = name; Category = category; Color = color; Description = description;
        // Modulación y tiempo van por defecto en el loop de efectos (después del ampli).
        _postAmp = category is "Modulación" or "Tiempo";
    }

    /// <summary>Identificador estable usado en presets JSON.</summary>
    public string TypeId { get; }
    public string Name { get; }
    public string Category { get; }
    public string Description { get; }
    /// <summary>Color hexadecimal del chasis del pedal en la interfaz.</summary>
    public string Color { get; }
    public IReadOnlyList<Parameter> Parameters => _params;
    protected float SampleRate { get; private set; } = 48000;

    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (_enabled == value) return;
            _enabled = value;
            if (value) Reset();
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Enabled)));
        }
    }

    /// <summary>Verdadero si el pedal va en el loop de efectos (después del amplificador).</summary>
    public bool PostAmp
    {
        get => _postAmp;
        set
        {
            if (_postAmp == value) return;
            _postAmp = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PostAmp)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PositionText)));
        }
    }

    public string PositionText => _postAmp ? "LOOP (post-ampli)" : "ENTRADA (pre-ampli)";

    protected Parameter AddParam(string id, string name, float min, float max, float def, string unit = "", string[]? options = null)
    {
        var p = new Parameter(id, name, min, max, def, unit, options);
        _params.Add(p);
        return p;
    }

    public Parameter? FindParam(string id) => _params.FirstOrDefault(p => p.Id == id);

    /// <summary>Se llama antes de empezar a procesar o al cambiar la frecuencia de muestreo.</summary>
    public void Prepare(float sampleRate)
    {
        SampleRate = sampleRate;
        OnPrepare(sampleRate);
        Reset();
    }

    protected abstract void OnPrepare(float sampleRate);
    /// <summary>Limpia estados internos (buffers, filtros) sin tocar parámetros.</summary>
    public abstract void Reset();
    /// <summary>Procesa el bloque in-place. Solo se invoca si Enabled es verdadero.</summary>
    public abstract void Process(Span<float> buffer);

    public event PropertyChangedEventHandler? PropertyChanged;
}
