using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PedaleraVirtual.Audio;

/// <summary>
/// Patrón de batería en rejilla de semicorcheas: 16 pasos por compás, de 1 a 4 compases.
/// Cada pista es una cadena con un carácter por paso: '.' silencio, 'x' golpe, 'X' golpe acentuado.
/// </summary>
public sealed class DrumPattern
{
    public string Name { get; set; } = "Nuevo ritmo";
    public string Category { get; set; } = "Mis ritmos";
    public float Bpm { get; set; } = 120;
    public int Bars { get; set; } = 1;
    public float Swing { get; set; }
    public Dictionary<string, string> Tracks { get; set; } = new();

    [JsonIgnore] public bool IsFactory { get; set; }
    [JsonIgnore] public string? FilePath { get; set; }
    [JsonIgnore] public int Steps => Math.Clamp(Bars, 1, 4) * 16;
    [JsonIgnore] public string Subtitle => $"{Category} · {Bpm:0} BPM · {Bars} {(Bars == 1 ? "compás" : "compases")}";

    public override string ToString() => Name;

    public int Velocity(string track, int step)
    {
        if (!Tracks.TryGetValue(track, out var s) || step >= s.Length) return 0;
        return s[step] switch { 'X' => 2, 'x' => 1, _ => 0 };
    }

    public DrumPattern Clone() => new()
    {
        Name = Name, Category = Category, Bpm = Bpm, Bars = Bars, Swing = Swing,
        Tracks = Tracks.ToDictionary(k => k.Key, v => v.Value), IsFactory = IsFactory, FilePath = FilePath,
    };
}

public static class DrumLibrary
{
    public static readonly string[] TrackIds = { "kick", "snare", "hhc", "hho", "tomh", "toml", "crash", "ride" };
    public static readonly string[] TrackNames = { "Bombo", "Caja", "Hi-hat", "Hi-hat ab.", "Tom agudo", "Tom grave", "Crash", "Ride" };

    public static string UserFolder { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PedaleraVirtual", "Ritmos");
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    private static DrumPattern P(string name, string category, float bpm, float swing = 0, params (string track, string steps)[] tracks)
    {
        var p = new DrumPattern { Name = name, Category = category, Bpm = bpm, Swing = swing, IsFactory = true };
        int len = tracks.Max(t => t.steps.Length);
        p.Bars = Math.Clamp((len + 15) / 16, 1, 4);
        foreach (var (track, steps) in tracks) p.Tracks[track] = steps.PadRight(p.Steps, '.');
        return p;
    }

    // Ayudas para escribir patrones: un compás = 16 caracteres.
    private const string HH8 = "x.x.x.x.x.x.x.x.";
    private const string HH16 = "xxxxxxxxxxxxxxxx";
    private const string SN24 = "....X.......X...";
    private const string EMPTY = "................";

    public static readonly IReadOnlyList<DrumPattern> Factory = new List<DrumPattern>
    {
        P("Rock básico", "Rock", 110, 0,
            ("kick", "X.......X.X....." + "X.......X.X....."),
            ("snare", SN24 + SN24),
            ("hhc", HH8 + HH8),
            ("crash", "X..............." + EMPTY)),

        P("Rock pesado", "Rock", 120, 0,
            ("kick", "X..X..X...X.X..." + "X..X..X...X.X..."),
            ("snare", SN24 + SN24),
            ("hhc", HH8 + HH8),
            ("crash", "X..............." + EMPTY)),

        P("Rock con relleno (4 compases)", "Rock", 118, 0,
            ("kick", "X.......X.X....." + "X.......X.X....." + "X.......X.X....." + "X.......X......."),
            ("snare", SN24 + SN24 + SN24 + "....X.......xxxx"),
            ("hhc", HH8 + HH8 + HH8 + "x.x.x.x.x.x....."),
            ("tomh", EMPTY + EMPTY + EMPTY + "............xx.."),
            ("toml", EMPTY + EMPTY + EMPTY + "..............xx"),
            ("crash", "X..............." + EMPTY + EMPTY + EMPTY)),

        P("Half-time pesado", "Metal", 88, 0,
            ("kick", "X.......X.X....." + "X.....X.X.X....."),
            ("snare", "........X......." + "........X......."),
            ("ride", HH8 + HH8),
            ("crash", "X..............." + EMPTY)),

        P("Metal doble bombo", "Metal", 160, 0,
            ("kick", HH16 + HH16),
            ("snare", SN24 + SN24),
            ("hhc", HH8 + HH8),
            ("crash", "X..............." + EMPTY)),

        P("Thrash (skank)", "Metal", 185, 0,
            ("kick", "x.x.x.x.x.x.x.x." + "x.x.x.x.x.x.x.x."),
            ("snare", "..X...X...X...X." + "..X...X...X...X."),
            ("hhc", HH8 + HH8),
            ("crash", "X..............." + EMPTY)),

        P("Groove metal", "Metal", 100, 0,
            ("kick", "X..X..X.X..X..X." + "X..X..X.X..X.XX."),
            ("snare", SN24 + SN24),
            ("hhc", HH8 + HH8),
            ("crash", "X..............." + EMPTY)),

        P("Blast beat", "Metal", 200, 0,
            ("kick", "x.x.x.x.x.x.x.x."),
            ("snare", ".X.X.X.X.X.X.X.X"),
            ("hhc", HH8)),

        P("Breakdown", "Metal", 80, 0,
            ("kick", "X.X.....X.X.X..." + "X.X.....X.X.X.X."),
            ("snare", "........X......." + "........X......."),
            ("hho", "x...x...x...x..." + "x...x...x...x..."),
            ("crash", "X..............." + "X...............")),

        P("Punk", "Punk", 190, 0,
            ("kick", "X...X...X...X..." + "X...X...X...X..."),
            ("snare", "..X...X...X...X." + "..X...X...X...X."),
            ("hhc", HH8 + HH8),
            ("crash", "X..............." + EMPTY)),

        P("Blues shuffle", "Blues", 96, 0.65f,
            ("kick", "X.......X......." + "X.......X.x....."),
            ("snare", SN24 + SN24),
            ("hhc", HH8 + HH8),
            ("ride", EMPTY + EMPTY)),

        P("Blues lento 12/8", "Blues", 60, 0.9f,
            ("kick", "X.......X.......x..." .Substring(0, 16) + "X.......X......."),
            ("snare", SN24 + SN24),
            ("ride", HH8 + HH8)),

        P("Balada", "Pop", 72, 0,
            ("kick", "X.....X.X......." + "X.....X.X.....x."),
            ("snare", SN24 + SN24),
            ("hhc", HH8 + HH8),
            ("crash", "X..............." + EMPTY)),

        P("Pop", "Pop", 100, 0,
            ("kick", "X.....X...X....." + "X.....X...X....."),
            ("snare", SN24 + SN24),
            ("hhc", HH16 + HH16)),

        P("Funk", "Funk", 104, 0.15f,
            ("kick", "X..X.....X..X..." + "X..X.....X.X...."),
            ("snare", "....X..x....X..x" + "....X..x..x.X..."),
            ("hhc", "XxxxXxxxXxxxXxxx" + "XxxxXxxxXxxxXxxx"),
            ("hho", EMPTY + "..............x.")),

        P("Reggae (one drop)", "Reggae", 76, 0.2f,
            ("kick", "........X......." + "........X......."),
            ("snare", "........X......." + "........X......."),
            ("hhc", HH8 + "x.x.x.x.x.x.x.xx")),

        P("Solo hi-hat (práctica)", "Práctica", 100, 0,
            ("hhc", "X.x.x.x.X.x.x.x.")),

        P("Bombo y caja (práctica)", "Práctica", 100, 0,
            ("kick", "X.......X......."),
            ("snare", SN24)),
    };

    public static List<DrumPattern> LoadUser()
    {
        var list = new List<DrumPattern>();
        try
        {
            Directory.CreateDirectory(UserFolder);
            foreach (var f in Directory.EnumerateFiles(UserFolder, "*.json").OrderBy(x => x))
            {
                try
                {
                    var p = JsonSerializer.Deserialize<DrumPattern>(File.ReadAllText(f), JsonOpts);
                    if (p == null) continue;
                    p.FilePath = f; p.IsFactory = false;
                    if (string.IsNullOrWhiteSpace(p.Category)) p.Category = "Mis ritmos";
                    list.Add(p);
                }
                catch { }
            }
        }
        catch { }
        return list;
    }

    public static DrumPattern SaveUser(DrumPattern p)
    {
        Directory.CreateDirectory(UserFolder);
        p.IsFactory = false;
        p.Category = "Mis ritmos";
        var safe = string.Concat(p.Name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim();
        if (safe.Length == 0) safe = "ritmo";
        p.FilePath ??= Path.Combine(UserFolder, safe + ".json");
        File.WriteAllText(p.FilePath, JsonSerializer.Serialize(p, JsonOpts));
        return p;
    }

    public static void DeleteUser(DrumPattern p)
    {
        if (p.IsFactory || p.FilePath == null) return;
        try { File.Delete(p.FilePath); } catch { }
    }
}
