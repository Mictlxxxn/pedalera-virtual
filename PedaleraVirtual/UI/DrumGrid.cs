using System.Collections.ObjectModel;
using System.ComponentModel;
using PedaleraVirtual.Audio;

namespace PedaleraVirtual.UI;

/// <summary>Una pista (bombo, caja…) de la rejilla de batería.</summary>
public sealed class DrumRow
{
    public DrumRow(string name, int track) { Name = name; Track = track; }
    public string Name { get; }
    public int Track { get; }
    public ObservableCollection<DrumCell> Cells { get; } = new();
}

/// <summary>Una celda (paso) de la rejilla de batería.</summary>
public sealed class DrumCell : INotifyPropertyChanged
{
    private readonly Action<DrumCell> _changed;
    private int _velocity;
    private bool _isCurrent;

    public DrumCell(int track, int step, int velocity, Action<DrumCell> changed)
    {
        Track = track; Step = step; _velocity = velocity; _changed = changed;
    }

    public int Track { get; }
    public int Step { get; }
    /// <summary>Primer paso de cada tiempo (negra).</summary>
    public bool IsBeat => Step % 4 == 0;
    /// <summary>Primer paso de cada compás.</summary>
    public bool IsBarStart => Step % 16 == 0;

    public int Velocity
    {
        get => _velocity;
        set
        {
            value = Math.Clamp(value, 0, 2);
            if (_velocity == value) return;
            _velocity = value;
            _changed(this);
            Raise(nameof(Velocity)); Raise(nameof(On)); Raise(nameof(Accent));
        }
    }

    public bool On
    {
        get => _velocity > 0;
        set => Velocity = value ? (IsBeat ? 2 : 1) : 0;
    }

    public bool Accent => _velocity == 2;

    public bool IsCurrent
    {
        get => _isCurrent;
        set { if (_isCurrent == value) return; _isCurrent = value; Raise(nameof(IsCurrent)); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Raise(string n) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}

/// <summary>Una sección de la canción tal como se muestra en la tira de secciones.</summary>
public sealed class SongSectionVM : INotifyPropertyChanged
{
    private bool _isPlaying;

    public SongSectionVM(DrumSection section) { Section = section; }

    public DrumSection Section { get; }

    public string Name
    {
        get => Section.Name;
        set { if (Section.Name == value) return; Section.Name = value; Raise(nameof(Name)); }
    }

    public int Repeats
    {
        get => Section.Repeats;
        set { value = Math.Clamp(value, 1, 64); if (Section.Repeats == value) return; Section.Repeats = value; Raise(nameof(Repeats)); Raise(nameof(Summary)); }
    }

    public string PatternName => Section.PatternName;
    public string Summary => $"{Section.PatternName} · {Section.Bars} {(Section.Bars == 1 ? "compás" : "compases")} × {Section.Repeats}";

    public bool IsPlaying
    {
        get => _isPlaying;
        set { if (_isPlaying == value) return; _isPlaying = value; Raise(nameof(IsPlaying)); }
    }

    public void RefreshPattern() { Raise(nameof(PatternName)); Raise(nameof(Summary)); }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Raise(string n) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}
