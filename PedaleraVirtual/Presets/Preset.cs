using System.Text.Json.Serialization;

namespace PedaleraVirtual.Presets;

public sealed class PedalState
{
    public string Type { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public bool PostAmp { get; set; }
    public Dictionary<string, float> Params { get; set; } = new();
}

public sealed class AmpState
{
    public string Model { get; set; } = "twin";
    public bool Enabled { get; set; } = true;
    public Dictionary<string, float> Params { get; set; } = new();
}

public sealed class CabState
{
    public string Cabinet { get; set; } = "4x12_green";
    public string MicA { get; set; } = "sm57";
    public string MicB { get; set; } = "r121";
    public bool Enabled { get; set; } = true;
    public string? IrPath { get; set; }
    public Dictionary<string, float> Params { get; set; } = new();
}

public sealed class Preset
{
    public string Name { get; set; } = "Nuevo preset";
    public string Artist { get; set; } = "";
    public string Song { get; set; } = "";
    public string Category { get; set; } = "Mis presets";
    public string Description { get; set; } = "";
    public float InputGain { get; set; }
    public float OutputVolume { get; set; } = -6;
    public List<PedalState> Pedals { get; set; } = new();
    public AmpState Amp { get; set; } = new();
    public CabState Cab { get; set; } = new();

    [JsonIgnore] public bool IsFactory { get; set; }
    [JsonIgnore] public string? FilePath { get; set; }

    [JsonIgnore]
    public string Subtitle => string.IsNullOrEmpty(Artist) ? "" : string.IsNullOrEmpty(Song) ? Artist : $"{Artist} · {Song}";

    public override string ToString() => Name;
}
