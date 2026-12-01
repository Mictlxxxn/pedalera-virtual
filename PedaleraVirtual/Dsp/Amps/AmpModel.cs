namespace PedaleraVirtual.Dsp.Amps;

public enum ClipType { Tube, Crunch, Modern, SolidState }

/// <summary>Descripción paramétrica de un amplificador. El simulador la interpreta en tiempo real.</summary>
public sealed record AmpModel(
    string Id,
    string Name,
    string Inspiration,
    string Description,
    string Style,
    float InputHp,
    float BrightHz,
    float BrightDb,
    float PreGainMax,
    int Stages,
    float Bias,
    ClipType Clip,
    float BassHz,
    float MidHz,
    float MidQ,
    float MidScoopDb,
    float TrebleHz,
    float PresenceHz,
    float Sag,
    float OutputLp,
    float Tightness,
    string Color)
{
    public override string ToString() => Name;
}

public static class AmpLibrary
{
    public static readonly IReadOnlyList<AmpModel> All = new List<AmpModel>
    {
        new("twin", "American Clean '65", "Fender Twin Reverb",
            "Limpio cristalino con muchísimo headroom, graves profundos y medios recortados. El lienzo perfecto para pedales.",
            "Limpio", 40, 2500, 5, 18, 1, 0.08f, ClipType.Tube, 90, 500, 0.7f, -3, 2800, 4500, 0.15f, 11000, 60, "#C9B98A"),

        new("deluxe", "Blackface Deluxe", "Fender Deluxe Reverb",
            "Limpio cálido que rompe pronto al subir el volumen. Blues, indie y country con carácter.",
            "Limpio / Crunch", 50, 2200, 4, 45, 1, 0.12f, ClipType.Tube, 100, 550, 0.8f, -2, 2600, 4000, 0.4f, 9000, 70, "#1F1F1F"),

        new("tweed", "Tweed '57", "Fender '57 Deluxe (tweed)",
            "Poco headroom, saturación temprana, grasa y granulada. Neil Young, Billy Gibbons y el rock garage.",
            "Crunch", 60, 1800, 3, 90, 2, 0.2f, ClipType.Tube, 120, 650, 0.8f, 1, 2400, 3500, 0.6f, 7500, 90, "#A8793B"),

        new("bassman", "Bassman '59", "Fender Bassman 5F6-A",
            "El padre del Plexi: graves gordos, crunch abierto y respuesta dinámica enorme.",
            "Crunch", 45, 2000, 3, 80, 2, 0.15f, ClipType.Tube, 110, 600, 0.75f, 0, 2500, 3800, 0.5f, 8500, 80, "#B89B6B"),

        new("ac30", "British Chime", "Vox AC30 Top Boost",
            "Brillo campanilleante, medios altos cantarines y compresión de válvulas EL84. Beatles, Queen, U2, Radiohead.",
            "Limpio / Crunch", 55, 3000, 6, 60, 2, 0.1f, ClipType.Tube, 100, 1200, 0.9f, 2, 3200, 5000, 0.45f, 9500, 100, "#3B2A1E"),

        new("plexi", "Plexi Super Lead", "Marshall 1959 Super Lead",
            "El rugido del rock clásico: medios grandes, crunch dinámico que limpia al tocar suave. Hendrix, Page, AC/DC.",
            "Crunch", 70, 2000, 3, 110, 2, 0.15f, ClipType.Crunch, 110, 750, 0.8f, 2, 2200, 3800, 0.35f, 8000, 110, "#2B2B2B"),

        new("jcm800", "British 800", "Marshall JCM800 2203",
            "Más ganancia y mordida que el Plexi; el sonido del hard rock y el metal de los 80. Slash, Zakk Wylde.",
            "Hi-gain clásico", 80, 1800, 2, 220, 3, 0.18f, ClipType.Crunch, 110, 800, 0.85f, 3, 2300, 4000, 0.3f, 7800, 130, "#1A1A1A"),

        new("slo", "Lead 100 Boutique", "Soldano SLO-100",
            "Alta ganancia suave y cremosa, ideal para solos cantarines y rock melódico. Van Halen, Satriani.",
            "Lead", 85, 1800, 2, 300, 3, 0.1f, ClipType.Crunch, 100, 700, 0.8f, 1, 2400, 4200, 0.2f, 8000, 140, "#4B2E2E"),

        new("recto", "Dual Rectifier", "Mesa/Boogie Dual Rectifier",
            "Graves enormes, medios recortados y agudos afilados: el sonido del nu-metal y el metal moderno.",
            "Hi-gain moderno", 90, 1500, 1, 420, 3, 0.05f, ClipType.Modern, 90, 650, 0.9f, -5, 2800, 4500, 0.25f, 7500, 160, "#2D2D2D"),

        new("5150", "Block Letter 5150", "Peavey 5150 / EVH 5150III",
            "Ganancia extrema, apretada y agresiva con medios que cortan. Metalcore, thrash y Eddie Van Halen.",
            "Hi-gain moderno", 100, 1500, 1, 500, 3, 0.08f, ClipType.Modern, 100, 900, 0.9f, -2, 2600, 4800, 0.15f, 7800, 180, "#3A3A3A"),

        new("orange", "Citrus Rockerverb", "Orange Rockerverb 50",
            "Grueso, pastoso y saturado, con graves mantecosos. Stoner, doom y rock alternativo.",
            "Hi-gain clásico", 65, 1600, 2, 260, 3, 0.22f, ClipType.Crunch, 120, 550, 0.7f, 2, 2100, 3600, 0.4f, 7000, 90, "#E07A1F"),

        new("hiwatt", "Hiwatt Custom 100", "Hiwatt DR103",
            "Limpio enorme, firme y con pegada, que no se desmorona con pedales encima. David Gilmour, The Who.",
            "Limpio", 35, 2500, 3, 25, 1, 0.05f, ClipType.Tube, 85, 600, 0.7f, 0, 3000, 5000, 0.2f, 11500, 50, "#6B6B6B"),

        new("jc120", "Jazz Chorus 120", "Roland JC-120",
            "Transistores: ultra limpio, plano y brillante. El limpio de referencia para el chorus de los 80.",
            "Limpio", 30, 3000, 2, 10, 1, 0f, ClipType.SolidState, 80, 700, 0.7f, 0, 3500, 6000, 0f, 14000, 40, "#1C1C1C"),
    };

    public static AmpModel Get(string id) => All.FirstOrDefault(a => a.Id == id) ?? All[0];
}
