namespace PedaleraVirtual.Presets;

/// <summary>
/// Presets de fábrica inspirados en guitarristas y bandas famosas.
/// Los nombres de artistas y canciones son referencias descriptivas del sonido buscado.
/// </summary>
public static class FactoryPresets
{
    private sealed class B
    {
        private readonly Preset _p;
        public B(string name, string artist, string song, string category, string description)
        {
            _p = new Preset { Name = name, Artist = artist, Song = song, Category = category, Description = description, IsFactory = true };
        }

        public B Pedal(string type, bool enabled = true, bool? postAmp = null, params (string id, float v)[] prms)
        {
            var st = new PedalState { Type = type, Enabled = enabled };
            st.PostAmp = postAmp ?? type is "chorus" or "flanger" or "phaser" or "trem" or "delay" or "reverb";
            foreach (var (id, v) in prms) st.Params[id] = v;
            _p.Pedals.Add(st);
            return this;
        }

        public B Amp(string model, float gain, float bass, float mid, float treble, float presence, float master, bool bright = false)
        {
            _p.Amp = new AmpState { Model = model, Enabled = true };
            _p.Amp.Params["gain"] = gain; _p.Amp.Params["bass"] = bass; _p.Amp.Params["mid"] = mid;
            _p.Amp.Params["treble"] = treble; _p.Amp.Params["presence"] = presence; _p.Amp.Params["master"] = master;
            _p.Amp.Params["bright"] = bright ? 1 : 0;
            return this;
        }

        public B Cab(string cab, string micA, string micB, float blend = 0.3f, float position = 0.35f, float distance = 0.2f, float room = 0.15f, float level = 0)
        {
            _p.Cab = new CabState { Cabinet = cab, MicA = micA, MicB = micB, Enabled = true };
            _p.Cab.Params["blend"] = blend; _p.Cab.Params["position"] = position; _p.Cab.Params["distance"] = distance;
            _p.Cab.Params["room"] = room; _p.Cab.Params["level"] = level;
            return this;
        }

        public B Levels(float input, float output) { _p.InputGain = input; _p.OutputVolume = output; return this; }

        public Preset Build() => _p;
    }

    public static readonly IReadOnlyList<Preset> All = new List<Preset>
    {
        // ------------------- PUNTOS DE PARTIDA -------------------
        new B("Limpio americano", "", "Punto de partida", "Básicos",
            "Twin limpio con un toque de reverb. Base neutra para construir tu propio sonido.")
            .Pedal("reverb", true, true, ("size", 0.45f), ("mix", 0.22f))
            .Amp("twin", 0.35f, 0.55f, 0.5f, 0.6f, 0.4f, 0.6f, true)
            .Cab("1x12_bf", "sm57", "u87", 0.4f, 0.4f, 0.3f, 0.2f).Build(),

        new B("Crunch británico", "", "Punto de partida", "Básicos",
            "Plexi al borde de la saturación: limpia al tocar suave, ruge al atacar fuerte.")
            .Amp("plexi", 0.55f, 0.55f, 0.6f, 0.6f, 0.5f, 0.65f)
            .Cab("4x12_green", "sm57", "r121", 0.35f).Build(),

        new B("Hi-gain moderno", "", "Punto de partida", "Básicos",
            "Rectifier con puerta de ruido y Tube Screamer apretando los graves. Listo para riffs.")
            .Pedal("gate", true, false, ("threshold", -48f), ("release", 90f))
            .Pedal("od", true, false, ("drive", 0.15f), ("tone", 0.55f), ("level", 1f))
            .Amp("recto", 0.75f, 0.6f, 0.35f, 0.65f, 0.6f, 0.55f)
            .Cab("4x12_v30", "sm57", "md421", 0.4f, 0.25f, 0.1f, 0.05f).Build(),

        // ------------------- ROCK CLÁSICO -------------------
        new B("Purple Haze", "Jimi Hendrix", "Purple Haze", "Rock clásico",
            "Fuzz Face de germanio contra un Super Lead a tope. Grueso, desbordado y vivo. Baja el volumen de la guitarra para limpiar.")
            .Pedal("fuzz", true, false, ("fuzz", 0.75f), ("volume", 0.6f), ("bias", 0.55f))
            .Pedal("wah", false, false, ("mode", 0), ("position", 0.5f))
            .Amp("plexi", 0.6f, 0.6f, 0.6f, 0.6f, 0.5f, 0.7f)
            .Cab("4x12_green", "sm57", "r121", 0.45f, 0.35f, 0.3f, 0.25f).Build(),

        new B("Woman Tone", "Eric Clapton", "Sunshine of Your Love (Cream)", "Rock clásico",
            "Plexi con el tono de la guitarra cerrado: medios gordos, agudos redondos, sustain de violín.")
            .Amp("plexi", 0.75f, 0.6f, 0.75f, 0.25f, 0.3f, 0.7f)
            .Cab("4x12_green", "r121", "sm57", 0.3f, 0.6f, 0.3f, 0.2f).Build(),

        new B("Back in Black", "Angus Young (AC/DC)", "Back in Black", "Rock clásico",
            "Nada entre la guitarra y el Plexi. Crunch dinámico, medios grandes y pegada. Toca fuerte.")
            .Amp("plexi", 0.5f, 0.55f, 0.65f, 0.65f, 0.55f, 0.8f)
            .Cab("4x12_green", "sm57", "md421", 0.3f, 0.25f, 0.15f, 0.1f).Build(),

        new B("Brown Sound", "Eddie Van Halen", "Eruption / Ain't Talkin' 'Bout Love", "Rock clásico",
            "Plexi con variac y master al máximo, phaser MXR y eco de cinta. El sonido que cambió el rock en 1978.")
            .Pedal("phaser", true, false, ("rate", 0.4f), ("depth", 0.6f), ("feedback", 0.25f), ("stages", 0), ("mix", 0.5f))
            .Pedal("delay", true, true, ("time", 310f), ("feedback", 0.3f), ("mix", 0.22f), ("tone", 0.4f), ("mode", 2))
            .Pedal("reverb", true, true, ("size", 0.35f), ("mix", 0.15f))
            .Amp("plexi", 0.9f, 0.6f, 0.65f, 0.6f, 0.6f, 0.9f)
            .Cab("4x12_green", "sm57", "r121", 0.35f, 0.3f, 0.2f, 0.15f).Build(),

        new B("Bohemian Rhapsody", "Brian May (Queen)", "Bohemian Rhapsody", "Rock clásico",
            "Treble booster contra un AC30 saturado. Cantarín, orquestal y con sustain infinito.")
            .Pedal("boost", true, false, ("gain", 20f), ("tone", 0.9f))
            .Pedal("delay", true, true, ("time", 420f), ("feedback", 0.25f), ("mix", 0.18f), ("mode", 1))
            .Amp("ac30", 0.85f, 0.5f, 0.65f, 0.6f, 0.5f, 0.75f)
            .Cab("2x12_open", "r121", "u87", 0.4f, 0.45f, 0.35f, 0.25f).Build(),

        new B("Iron Man", "Tony Iommi (Black Sabbath)", "Iron Man", "Rock clásico",
            "Treble booster Rangemaster y un Laney a tope. El nacimiento del heavy metal: oscuro y pesado.")
            .Pedal("boost", true, false, ("gain", 16f), ("tone", 0.8f))
            .Amp("plexi", 0.8f, 0.7f, 0.7f, 0.5f, 0.45f, 0.75f)
            .Cab("4x12_green", "sm57", "r121", 0.5f, 0.5f, 0.3f, 0.2f).Build(),

        new B("Comfortably Numb", "David Gilmour (Pink Floyd)", "Comfortably Numb", "Rock clásico",
            "Compresor, Big Muff y un Hiwatt limpio enorme, con eco de cinta y reverb. Cada nota flota.")
            .Pedal("comp", true, false, ("threshold", -22f), ("ratio", 4f), ("attack", 8f), ("release", 150f), ("makeup", 6f))
            .Pedal("fuzz", true, false, ("fuzz", 0.65f), ("volume", 0.55f), ("bias", 0.45f))
            .Pedal("delay", true, true, ("time", 440f), ("feedback", 0.45f), ("mix", 0.35f), ("tone", 0.45f), ("mode", 2))
            .Pedal("reverb", true, true, ("size", 0.7f), ("damp", 0.5f), ("mix", 0.3f), ("predelay", 20f))
            .Amp("hiwatt", 0.5f, 0.6f, 0.55f, 0.6f, 0.5f, 0.7f)
            .Cab("4x12_green", "u87", "r121", 0.5f, 0.5f, 0.45f, 0.3f).Build(),

        new B("Stairway (solo)", "Jimmy Page (Led Zeppelin)", "Stairway to Heaven", "Rock clásico",
            "Telecaster en un Supro pequeño empujado: crunch nasal, medioso y lleno de armónicos.")
            .Amp("tweed", 0.7f, 0.5f, 0.7f, 0.6f, 0.5f, 0.7f)
            .Cab("1x12_blue", "sm57", "md421", 0.3f, 0.4f, 0.25f, 0.2f).Build(),

        new B("Europa", "Carlos Santana", "Europa", "Rock clásico",
            "Boogie 1x12 saturando con suavidad. Lead cremoso, redondo, sustain eterno y feedback musical.")
            .Pedal("delay", true, true, ("time", 380f), ("feedback", 0.28f), ("mix", 0.2f), ("mode", 1))
            .Pedal("reverb", true, true, ("size", 0.55f), ("mix", 0.28f))
            .Amp("slo", 0.7f, 0.55f, 0.65f, 0.4f, 0.35f, 0.65f)
            .Cab("1x12_gold", "r121", "u87", 0.35f, 0.7f, 0.4f, 0.3f).Build(),

        // ------------------- BLUES -------------------
        new B("Pride and Joy", "Stevie Ray Vaughan", "Pride and Joy", "Blues",
            "Tube Screamer suave en un Fender a volumen de concierto. Grueso, con pegada y cuerdas gordas.")
            .Pedal("od", true, false, ("drive", 0.35f), ("tone", 0.55f), ("level", 0.85f))
            .Pedal("reverb", true, true, ("size", 0.4f), ("mix", 0.18f))
            .Amp("twin", 0.65f, 0.65f, 0.55f, 0.6f, 0.5f, 0.75f, true)
            .Cab("4x10_tweed", "sm57", "md421", 0.35f, 0.3f, 0.25f, 0.2f).Build(),

        new B("The Thrill Is Gone", "B.B. King", "The Thrill Is Gone", "Blues",
            "Limpio redondo con brillo y reverb. Vibrato de mano izquierda y notas que cantan solas.")
            .Pedal("reverb", true, true, ("size", 0.5f), ("mix", 0.25f))
            .Amp("twin", 0.45f, 0.5f, 0.6f, 0.55f, 0.4f, 0.65f, true)
            .Cab("1x12_bf", "sm57", "u87", 0.5f, 0.45f, 0.35f, 0.25f).Build(),

        new B("Slow Dancing", "John Mayer", "Slow Dancing in a Burning Room", "Blues",
            "Compresor transparente, overdrive tipo Klon a poco y un Two-Rock cristalino con reverb de muelles.")
            .Pedal("comp", true, false, ("threshold", -20f), ("ratio", 3f), ("attack", 10f), ("release", 120f), ("makeup", 4f))
            .Pedal("od", true, false, ("drive", 0.2f), ("tone", 0.6f), ("level", 0.9f))
            .Pedal("reverb", true, true, ("size", 0.45f), ("damp", 0.4f), ("mix", 0.3f), ("predelay", 25f))
            .Amp("twin", 0.4f, 0.55f, 0.5f, 0.6f, 0.45f, 0.65f, true)
            .Cab("1x12_gold", "u87", "r121", 0.4f, 0.5f, 0.35f, 0.3f).Build(),

        new B("La Grange", "Billy Gibbons (ZZ Top)", "La Grange", "Blues",
            "Tweed a punto de romper con un fuzz suave. Boogie tejano: sucio, elástico y con swing.")
            .Pedal("fuzz", true, false, ("fuzz", 0.35f), ("volume", 0.5f), ("bias", 0.5f))
            .Amp("tweed", 0.65f, 0.55f, 0.6f, 0.65f, 0.5f, 0.7f)
            .Cab("4x10_tweed", "sm57", "r121", 0.4f, 0.35f, 0.3f, 0.2f).Build(),

        // ------------------- HARD ROCK / 80s -------------------
        new B("Sweet Child O' Mine", "Slash (Guns N' Roses)", "Sweet Child O' Mine", "Hard rock",
            "Les Paul en un JCM800 modificado. Medios cantarines, saturación cremosa y un poco de delay.")
            .Pedal("delay", true, true, ("time", 380f), ("feedback", 0.25f), ("mix", 0.15f), ("mode", 0))
            .Amp("jcm800", 0.7f, 0.6f, 0.65f, 0.55f, 0.5f, 0.7f)
            .Cab("4x12_green", "sm57", "md421", 0.35f, 0.3f, 0.2f, 0.15f).Build(),

        new B("Basket Case", "Billie Joe Armstrong (Green Day)", "Basket Case", "Punk / Alternativo",
            "Plexi modificado, sin pedales. Power chords apretados, brillantes y directos.")
            .Amp("plexi", 0.75f, 0.6f, 0.6f, 0.7f, 0.6f, 0.75f)
            .Cab("4x12_green", "sm57", "md421", 0.3f, 0.25f, 0.15f, 0.1f).Build(),

        new B("Blitzkrieg Bop", "Johnny Ramone (Ramones)", "Blitzkrieg Bop", "Punk / Alternativo",
            "Mosrite en un Marshall a tope. Crudo, rápido y sin adornos. Solo acordes.")
            .Amp("plexi", 0.85f, 0.55f, 0.6f, 0.75f, 0.65f, 0.85f)
            .Cab("4x12_green", "sm57", "sm57", 0f, 0.2f, 0.15f, 0.1f).Build(),

        // ------------------- METAL -------------------
        new B("Master of Puppets", "James Hetfield (Metallica)", "Master of Puppets", "Metal",
            "Mesa Mark con los medios recortados, puerta de ruido y TS apretando. Thrash de precisión.")
            .Pedal("gate", true, false, ("threshold", -45f), ("release", 70f))
            .Pedal("od", true, false, ("drive", 0.1f), ("tone", 0.55f), ("level", 1f))
            .Amp("recto", 0.8f, 0.6f, 0.2f, 0.7f, 0.6f, 0.55f)
            .Cab("4x12_v30", "sm57", "md421", 0.4f, 0.2f, 0.1f, 0.05f).Build(),

        new B("Cowboys from Hell", "Dimebag Darrell (Pantera)", "Cowboys from Hell", "Metal",
            "Ganancia extrema con los medios hundidos y agudos afilados. Groove metal con dientes.")
            .Pedal("gate", true, false, ("threshold", -42f), ("release", 60f))
            .Pedal("eq", true, false, ("bass", 2f), ("mid", -6f), ("midfreq", 800f), ("treble", 4f), ("level", 0f))
            .Amp("5150", 0.9f, 0.65f, 0.35f, 0.7f, 0.7f, 0.55f)
            .Cab("4x12_v30", "sm57", "sm57", 0f, 0.15f, 0.1f, 0.05f).Build(),

        new B("Pull Me Under", "John Petrucci (Dream Theater)", "Pull Me Under", "Metal",
            "Hi-gain apretado y definido con delay digital. Para riffs técnicos y leads largos.")
            .Pedal("gate", true, false, ("threshold", -50f), ("release", 100f))
            .Pedal("delay", true, true, ("time", 400f), ("feedback", 0.3f), ("mix", 0.2f), ("mode", 0))
            .Pedal("reverb", true, true, ("size", 0.4f), ("mix", 0.12f))
            .Amp("recto", 0.75f, 0.55f, 0.4f, 0.65f, 0.6f, 0.6f)
            .Cab("4x12_v30", "sm57", "md421", 0.45f, 0.3f, 0.15f, 0.1f).Build(),

        new B("Bulls on Parade", "Tom Morello (Rage Against the Machine)", "Bulls on Parade", "Metal",
            "JCM800 con wah y delay digital. Riffs secos y percusivos; el wah es el protagonista.")
            .Pedal("wah", true, false, ("mode", 0), ("position", 0.5f), ("q", 6f))
            .Pedal("delay", true, true, ("time", 500f), ("feedback", 0.35f), ("mix", 0.25f), ("mode", 0))
            .Amp("jcm800", 0.6f, 0.6f, 0.6f, 0.6f, 0.55f, 0.75f)
            .Cab("4x12_green", "sm57", "md421", 0.3f, 0.3f, 0.2f, 0.1f).Build(),

        new B("Black Sabbath moderno", "Stoner / Doom", "Sleep, Electric Wizard", "Metal",
            "Fuzz enorme en un Orange grueso y pastoso. Lento, pesado y con graves interminables.")
            .Pedal("fuzz", true, false, ("fuzz", 0.85f), ("volume", 0.6f), ("bias", 0.6f))
            .Amp("orange", 0.7f, 0.75f, 0.55f, 0.45f, 0.4f, 0.7f)
            .Cab("4x12_recto", "r121", "sm57", 0.4f, 0.55f, 0.35f, 0.25f).Build(),

        // ------------------- ALTERNATIVO / GRUNGE -------------------
        new B("Smells Like Teen Spirit", "Kurt Cobain (Nirvana)", "Smells Like Teen Spirit", "Punk / Alternativo",
            "DS-1 contra un ampli limpio, con chorus para la parte tranquila. Enciende y apaga el DS-1 con el pie.")
            .Pedal("dist", true, false, ("dist", 0.7f), ("tone", 0.45f), ("level", 0.6f), ("mode", 0))
            .Pedal("chorus", false, true, ("rate", 0.6f), ("depth", 0.6f), ("mix", 0.6f))
            .Amp("twin", 0.3f, 0.55f, 0.5f, 0.6f, 0.5f, 0.65f)
            .Cab("4x12_v30", "sm57", "md421", 0.3f, 0.3f, 0.2f, 0.15f).Build(),

        new B("Paranoid Android", "Jonny Greenwood (Radiohead)", "Paranoid Android", "Punk / Alternativo",
            "RAT a medio camino en un AC30. Distorsión áspera y nerviosa con brillo británico.")
            .Pedal("dist", true, false, ("dist", 0.65f), ("tone", 0.5f), ("level", 0.55f), ("mode", 1))
            .Pedal("trem", false, true, ("rate", 6f), ("depth", 0.7f), ("shape", 2))
            .Amp("ac30", 0.5f, 0.5f, 0.6f, 0.6f, 0.5f, 0.7f)
            .Cab("2x12_open", "sm57", "r121", 0.3f, 0.6f, 0.3f, 0.2f).Build(),

        new B("Seven Nation Army", "Jack White (The White Stripes)", "Seven Nation Army", "Punk / Alternativo",
            "Big Muff en un ampli viejo y barato. Crudo, con graves gordos y mucho carácter.")
            .Pedal("fuzz", true, false, ("fuzz", 0.7f), ("volume", 0.55f), ("bias", 0.5f))
            .Amp("tweed", 0.8f, 0.7f, 0.55f, 0.5f, 0.4f, 0.75f)
            .Cab("2x12_open", "sm57", "md421", 0.3f, 0.4f, 0.3f, 0.2f).Build(),

        new B("Only Shallow", "Kevin Shields (My Bloody Valentine)", "Only Shallow", "Punk / Alternativo",
            "Fuzz, reverb inmensa y trémolo. Shoegaze: una pared de sonido que se mueve.")
            .Pedal("fuzz", true, false, ("fuzz", 0.8f), ("volume", 0.5f), ("bias", 0.4f))
            .Pedal("trem", true, true, ("rate", 4.5f), ("depth", 0.5f), ("shape", 0))
            .Pedal("reverb", true, true, ("size", 0.95f), ("damp", 0.3f), ("mix", 0.55f), ("predelay", 40f))
            .Amp("ac30", 0.6f, 0.55f, 0.5f, 0.6f, 0.5f, 0.7f)
            .Cab("4x12_green", "u87", "r121", 0.5f, 0.5f, 0.6f, 0.5f).Build(),

        // ------------------- POP / LIMPIOS / AMBIENTE -------------------
        new B("Where the Streets Have No Name", "The Edge (U2)", "Where the Streets Have No Name", "Limpio / Ambiente",
            "Compresor, delay en corcheas con puntillo y AC30 limpio. Arpegios que se convierten en paisaje.")
            .Pedal("comp", true, false, ("threshold", -24f), ("ratio", 4f), ("attack", 5f), ("release", 100f), ("makeup", 5f))
            .Pedal("delay", true, true, ("time", 455f), ("feedback", 0.5f), ("mix", 0.5f), ("tone", 0.6f), ("mode", 0))
            .Pedal("reverb", true, true, ("size", 0.6f), ("mix", 0.25f))
            .Amp("ac30", 0.35f, 0.5f, 0.55f, 0.65f, 0.5f, 0.6f)
            .Cab("2x12_open", "u87", "r121", 0.4f, 0.45f, 0.4f, 0.3f).Build(),

        new B("Message in a Bottle", "Andy Summers (The Police)", "Message in a Bottle", "Limpio / Ambiente",
            "Compresor, chorus y delay analógico sobre un crunch suave. El sonido limpio-sucio de los 80.")
            .Pedal("comp", true, false, ("threshold", -22f), ("ratio", 4f), ("attack", 6f), ("release", 110f), ("makeup", 5f))
            .Pedal("chorus", true, true, ("rate", 0.6f), ("depth", 0.6f), ("mix", 0.6f), ("tone", 0.7f))
            .Pedal("delay", true, true, ("time", 380f), ("feedback", 0.35f), ("mix", 0.3f), ("mode", 1))
            .Amp("plexi", 0.42f, 0.55f, 0.55f, 0.65f, 0.5f, 0.6f)
            .Cab("4x12_green", "u87", "sm57", 0.4f, 0.45f, 0.35f, 0.25f).Build(),

        new B("Sultans of Swing", "Mark Knopfler (Dire Straits)", "Sultans of Swing", "Limpio / Ambiente",
            "Strat con los dedos en un ampli limpio y brillante, compresor y un toque de reverb.")
            .Pedal("comp", true, false, ("threshold", -24f), ("ratio", 3f), ("attack", 4f), ("release", 90f), ("makeup", 4f))
            .Pedal("reverb", true, true, ("size", 0.4f), ("mix", 0.2f))
            .Amp("twin", 0.38f, 0.5f, 0.55f, 0.65f, 0.5f, 0.65f, true)
            .Cab("1x12_bf", "u87", "sm57", 0.35f, 0.4f, 0.35f, 0.25f).Build(),

        new B("Limpio con Chorus 80s", "Jazz Chorus", "Pop / New Wave", "Limpio / Ambiente",
            "Roland JC-120: transistores ultra limpios con chorus estéreo. The Cure, The Smiths, Metallica (limpios).")
            .Pedal("comp", true, false, ("threshold", -20f), ("ratio", 3f), ("makeup", 3f))
            .Pedal("chorus", true, true, ("rate", 0.9f), ("depth", 0.7f), ("mix", 0.7f), ("tone", 0.8f))
            .Pedal("reverb", true, true, ("size", 0.5f), ("mix", 0.2f))
            .Amp("jc120", 0.3f, 0.5f, 0.5f, 0.6f, 0.5f, 0.6f, true)
            .Cab("2x12_closed", "u87", "c414", 0.5f, 0.4f, 0.35f, 0.25f).Build(),

        new B("Funk Wah", "Funk / Soul", "Shaft, Superstition", "Limpio / Ambiente",
            "Auto-wah y compresor en un limpio brillante. Toca percusivo y deja que el filtro responda a tu mano.")
            .Pedal("comp", true, false, ("threshold", -22f), ("ratio", 5f), ("attack", 3f), ("release", 80f), ("makeup", 5f))
            .Pedal("wah", true, false, ("mode", 1), ("sens", 0.65f), ("q", 6f))
            .Amp("twin", 0.3f, 0.5f, 0.5f, 0.65f, 0.5f, 0.6f, true)
            .Cab("1x12_bf", "sm57", "u87", 0.4f, 0.35f, 0.25f, 0.15f).Build(),

        new B("Ambiente etéreo", "Post-rock / Ambient", "Explosions in the Sky, Sigur Rós", "Limpio / Ambiente",
            "Delays largos, reverb gigante y trémolo lento sobre un limpio enorme. Para capas y texturas.")
            .Pedal("comp", true, false, ("threshold", -24f), ("ratio", 3f), ("makeup", 4f))
            .Pedal("trem", true, true, ("rate", 1.8f), ("depth", 0.4f), ("shape", 0))
            .Pedal("delay", true, true, ("time", 620f), ("feedback", 0.6f), ("mix", 0.5f), ("tone", 0.4f), ("mode", 2))
            .Pedal("reverb", true, true, ("size", 1f), ("damp", 0.35f), ("mix", 0.6f), ("predelay", 60f))
            .Amp("hiwatt", 0.3f, 0.55f, 0.5f, 0.6f, 0.45f, 0.6f)
            .Cab("2x12_open", "u87", "r121", 0.5f, 0.5f, 0.6f, 0.5f).Build(),
    };
}
