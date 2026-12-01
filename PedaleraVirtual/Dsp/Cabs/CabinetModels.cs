namespace PedaleraVirtual.Dsp.Cabs;

/// <summary>Gabinete + altavoz, descrito por su respuesta en frecuencia característica.</summary>
public sealed record CabinetModel(
    string Id, string Name, string Inspiration, string Description,
    float HpHz, float HpQ,
    float LowBumpHz, float LowBumpDb,
    float MidDipHz, float MidDipDb,
    float PresenceHz, float PresenceDb, float PresenceQ,
    float LpHz, float LpQ,
    float Size)
{
    public override string ToString() => Name;
}

public enum MicKind { Dinámico, Cinta, Condensador }

/// <summary>Micrófono, descrito como curva de coloración.</summary>
public sealed record MicModel(
    string Id, string Name, string Inspiration, MicKind Kind, string Description,
    float HpHz,
    float LowShelfHz, float LowShelfDb,
    float PresenceHz, float PresenceDb, float PresenceQ,
    float AirHz, float AirDb,
    float LpHz,
    float ProximityDb)
{
    public override string ToString() => Name;
}

public static class CabinetLibrary
{
    public static readonly IReadOnlyList<CabinetModel> All = new List<CabinetModel>
    {
        new("1x12_bf", "1x12 Blackface", "Fender Deluxe c/ Jensen C12N",
            "Abierto por detrás, ligero y brillante. Limpios chispeantes y crunch de blues.",
            95, 0.8f, 130, 2.5f, 450, -1.5f, 3200, 3.5f, 1.2f, 6200, 0.9f, 0.3f),
        new("1x12_blue", "1x12 Alnico Blue", "Vox AC15 c/ Celestion Blue",
            "Campanilleo de alnico, medios altos dulces y compresión de altavoz.",
            100, 0.8f, 150, 2f, 600, -1f, 2600, 4f, 1.0f, 5800, 1.0f, 0.3f),
        new("2x12_open", "2x12 Open Back", "Vox AC30 / Celestion Greenback",
            "Abierto, aireado, con medios cremosos. Clásico del brit-pop y el rock de los 60.",
            85, 0.75f, 120, 3f, 500, -2f, 2800, 3f, 1.1f, 5200, 0.9f, 0.45f),
        new("2x12_closed", "2x12 Closed V30", "Mesa Rectifier 2x12 c/ Vintage 30",
            "Cerrado, apretado, con el característico pico de los Vintage 30 en 2-3 kHz.",
            80, 0.9f, 110, 3.5f, 700, -2.5f, 2400, 4.5f, 1.4f, 5000, 1.1f, 0.5f),
        new("4x12_green", "4x12 Vintage Greenback", "Marshall 1960 c/ Celestion G12M",
            "El gabinete del rock clásico: graves gordos, medios cálidos y agudos redondeados.",
            70, 0.9f, 105, 4f, 550, -3f, 2200, 3f, 1.0f, 4600, 1.0f, 0.75f),
        new("4x12_v30", "4x12 Modern V30", "Marshall / Mesa 4x12 c/ Vintage 30",
            "Pegada y definición para alta ganancia; el estándar del metal moderno.",
            72, 1.0f, 100, 4.5f, 750, -3.5f, 2500, 5f, 1.3f, 5100, 1.2f, 0.8f),
        new("4x12_recto", "4x12 Oversized", "Mesa Rectifier Oversized 4x12",
            "Gabinete sobredimensionado: graves aún más profundos y medios más recortados.",
            62, 1.1f, 90, 5.5f, 650, -4f, 2600, 4f, 1.3f, 4900, 1.2f, 0.9f),
        new("4x10_tweed", "4x10 Tweed Bassman", "Fender Bassman c/ Jensen P10R",
            "Cuatro altavoces de 10: respuesta rápida, medios abiertos y graves controlados.",
            90, 0.8f, 140, 2f, 400, -1f, 3000, 3.5f, 1.0f, 6000, 0.9f, 0.55f),
        new("1x12_gold", "1x12 Boutique Gold", "Celestion Gold en caja boutique",
            "Dulce y equilibrado, con brillo sedoso. Para limpios de jazz y lead cantarín.",
            95, 0.8f, 140, 2f, 500, -1.5f, 2900, 3f, 0.9f, 6500, 0.8f, 0.3f),
    };

    public static CabinetModel Get(string id) => All.FirstOrDefault(c => c.Id == id) ?? All[4];
}

public static class MicLibrary
{
    public static readonly IReadOnlyList<MicModel> All = new List<MicModel>
    {
        new("sm57", "SM57", "Shure SM57", MicKind.Dinámico,
            "El estándar: medios agresivos y presencia marcada. Corta en la mezcla.",
            110, 180, -1f, 5500, 5f, 1.0f, 10000, 1f, 12500, 3f),
        new("md421", "MD421", "Sennheiser MD 421-II", MicKind.Dinámico,
            "Más cuerpo que un 57 y agudos más extendidos; graves con pegada.",
            70, 150, 2f, 4200, 4f, 1.1f, 11000, 2f, 15000, 3.5f),
        new("e609", "e609", "Sennheiser e609 Silver", MicKind.Dinámico,
            "Pensado para colgar del gabinete. Más suave arriba, medios compactos.",
            90, 160, 0.5f, 3600, 3f, 1.0f, 9000, 0f, 11500, 2.5f),
        new("r121", "R-121 (cinta)", "Royer R-121", MicKind.Cinta,
            "Cinta: oscuro, cálido y gordo. Suaviza cualquier distorsión chillona.",
            50, 220, 3f, 5000, -2f, 1.0f, 7000, -2f, 7500, 4f),
        new("m160", "M160 (cinta)", "Beyerdynamic M160", MicKind.Cinta,
            "Cinta hipercardioide, algo más brillante y enfocada que la R-121.",
            60, 200, 2f, 4500, -1f, 1.0f, 8000, -1f, 9000, 3f),
        new("u87", "U87 (condensador)", "Neumann U87", MicKind.Condensador,
            "Condensador de diafragma grande: plano, detallado y con aire arriba.",
            50, 150, 0f, 7000, 1.5f, 1.0f, 11000, 2.5f, 18000, 2f),
        new("c414", "C414 (condensador)", "AKG C414", MicKind.Condensador,
            "Condensador con brillo marcado en agudos. Detalle y chispa.",
            55, 150, -0.5f, 8000, 3f, 1.1f, 12000, 3f, 18500, 1.5f),
    };

    public static MicModel Get(string id) => All.FirstOrDefault(m => m.Id == id) ?? All[0];
}
