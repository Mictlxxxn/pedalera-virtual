using System.IO;
using System.Text.Json;
using PedaleraVirtual.Dsp;
using PedaleraVirtual.Dsp.Amps;
using PedaleraVirtual.Dsp.Cabs;
using PedaleraVirtual.Dsp.Effects;

namespace PedaleraVirtual.Presets;

/// <summary>Carga, guarda y aplica presets (de fábrica y del usuario).</summary>
public sealed class PresetManager
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    public string UserFolder { get; }
    public List<Preset> All { get; } = new();

    public PresetManager()
    {
        UserFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "PedaleraVirtual", "Presets");
        Directory.CreateDirectory(UserFolder);
        Reload();
    }

    public void Reload()
    {
        All.Clear();
        foreach (var p in FactoryPresets.All) { p.IsFactory = true; All.Add(p); }
        foreach (var file in Directory.EnumerateFiles(UserFolder, "*.json").OrderBy(f => f))
        {
            try
            {
                var p = JsonSerializer.Deserialize<Preset>(File.ReadAllText(file), JsonOpts);
                if (p == null) continue;
                p.FilePath = file; p.IsFactory = false;
                if (string.IsNullOrWhiteSpace(p.Category)) p.Category = "Mis presets";
                All.Add(p);
            }
            catch { /* archivo corrupto: lo ignoramos */ }
        }
    }

    public Preset Save(Preset p)
    {
        p.IsFactory = false;
        if (string.IsNullOrWhiteSpace(p.Category) || p.Category != "Mis presets") p.Category = "Mis presets";
        var safe = string.Concat(p.Name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim();
        if (safe.Length == 0) safe = "preset";
        p.FilePath ??= Path.Combine(UserFolder, safe + ".json");
        File.WriteAllText(p.FilePath, JsonSerializer.Serialize(p, JsonOpts));
        var existing = All.FirstOrDefault(x => x.FilePath == p.FilePath);
        if (existing != null) All.Remove(existing);
        All.Add(p);
        return p;
    }

    public void Delete(Preset p)
    {
        if (p.IsFactory) return;
        if (p.FilePath != null && File.Exists(p.FilePath)) File.Delete(p.FilePath);
        All.Remove(p);
    }

    // ---------- Captura y aplicación ----------

    public static Preset Capture(string name, SignalChain chain)
    {
        var p = new Preset
        {
            Name = name,
            InputGain = chain.InputGain.Value,
            OutputVolume = chain.OutputVolume.Value,
        };
        foreach (var e in chain.Pedals)
        {
            var st = new PedalState { Type = e.TypeId, Enabled = e.Enabled, PostAmp = e.PostAmp };
            foreach (var prm in e.Parameters) st.Params[prm.Id] = prm.Value;
            p.Pedals.Add(st);
        }
        p.Amp.Model = chain.Amp.Model.Id;
        p.Amp.Enabled = chain.Amp.Enabled;
        foreach (var prm in chain.Amp.Parameters) p.Amp.Params[prm.Id] = prm.Value;
        p.Cab.Cabinet = chain.Cab.Cabinet.Id;
        p.Cab.MicA = chain.Cab.MicA.Id;
        p.Cab.MicB = chain.Cab.MicB.Id;
        p.Cab.Enabled = chain.Cab.Enabled;
        p.Cab.IrPath = chain.Cab.IrPath;
        foreach (var prm in chain.Cab.Parameters) p.Cab.Params[prm.Id] = prm.Value;
        return p;
    }

    /// <summary>Construye los pedales del preset y configura ampli y gabinete. Devuelve los pedales nuevos.</summary>
    public static List<EffectBase> Apply(Preset p, SignalChain chain, Func<string, float[]?>? irLoader = null)
    {
        var pedals = new List<EffectBase>();
        foreach (var st in p.Pedals)
        {
            if (!EffectFactory.Exists(st.Type)) continue;
            var e = EffectFactory.Create(st.Type);
            e.Enabled = st.Enabled;
            e.PostAmp = st.PostAmp;
            foreach (var kv in st.Params)
            {
                var prm = e.FindParam(kv.Key);
                if (prm != null) prm.Value = kv.Value;
            }
            pedals.Add(e);
        }

        chain.InputGain.Value = p.InputGain;
        chain.OutputVolume.Value = p.OutputVolume;

        chain.Amp.Model = AmpLibrary.Get(p.Amp.Model);
        chain.Amp.Enabled = p.Amp.Enabled;
        foreach (var prm in chain.Amp.Parameters)
            prm.Value = p.Amp.Params.TryGetValue(prm.Id, out var v) ? v : prm.Default;

        chain.Cab.Cabinet = CabinetLibrary.Get(p.Cab.Cabinet);
        chain.Cab.MicA = MicLibrary.Get(p.Cab.MicA);
        chain.Cab.MicB = MicLibrary.Get(p.Cab.MicB);
        chain.Cab.Enabled = p.Cab.Enabled;
        foreach (var prm in chain.Cab.Parameters)
            prm.Value = p.Cab.Params.TryGetValue(prm.Id, out var v) ? v : prm.Default;
        if (!string.IsNullOrEmpty(p.Cab.IrPath) && File.Exists(p.Cab.IrPath) && irLoader != null)
        {
            var ir = irLoader(p.Cab.IrPath);
            if (ir != null) chain.Cab.LoadImpulse(p.Cab.IrPath, ir);
        }
        else chain.Cab.ClearImpulse();

        return pedals;
    }
}
