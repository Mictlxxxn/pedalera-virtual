namespace PedaleraVirtual.Dsp.Effects;

public static class EffectFactory
{
    public sealed record EffectInfo(string TypeId, string Name, string Category, string Color, string Description);

    private static readonly Dictionary<string, Func<EffectBase>> Creators = new()
    {
        ["gate"] = () => new NoiseGate(),
        ["comp"] = () => new Compressor(),
        ["boost"] = () => new Booster(),
        ["od"] = () => new Overdrive(),
        ["dist"] = () => new Distortion(),
        ["fuzz"] = () => new Fuzz(),
        ["eq"] = () => new Equalizer(),
        ["wah"] = () => new Wah(),
        ["chorus"] = () => new Chorus(),
        ["flanger"] = () => new Flanger(),
        ["phaser"] = () => new Phaser(),
        ["trem"] = () => new Tremolo(),
        ["delay"] = () => new Delay(),
        ["reverb"] = () => new Reverb(),
    };

    /// <summary>Orden recomendado en una pedalera real.</summary>
    public static readonly string[] Order =
        { "gate", "comp", "wah", "boost", "od", "dist", "fuzz", "eq", "chorus", "flanger", "phaser", "trem", "delay", "reverb" };

    public static EffectBase Create(string typeId)
    {
        if (!Creators.TryGetValue(typeId, out var f))
            throw new ArgumentException($"Tipo de efecto desconocido: {typeId}");
        return f();
    }

    public static bool Exists(string typeId) => Creators.ContainsKey(typeId);

    public static IReadOnlyList<EffectInfo> Catalog { get; } = Order
        .Select(id => { var e = Creators[id](); return new EffectInfo(id, e.Name, e.Category, e.Color, e.Description); })
        .ToList();
}
