namespace PedaleraVirtual.Audio;

/// <summary>
/// Guitarra sintetizada (Karplus-Strong) que toca un riff en bucle.
/// Sirve para probar la cadena de efectos sin tener una guitarra conectada.
/// </summary>
public sealed class DemoRiff
{
    private sealed class Voice
    {
        public float[] Buf = new float[2];
        public int Len, Pos;
        public float Decay, Damp, Level;
        public float Prev;
        public bool Active;
        public float Age;
    }

    private readonly record struct Note(float Beat, int[] Midi, float Dur, float Vel, bool Mute);

    private static readonly Note[] Pattern = BuildPattern();
    private readonly Voice[] _voices = Enumerable.Range(0, 8).Select(_ => new Voice()).ToArray();
    private readonly Random _rng = new(7);
    private float _fs = 48000;
    private double _beat;
    private int _nextNote;
    private const float Bpm = 96f;
    private const float LoopBeats = 16f;

    public float Volume { get; set; } = 0.5f;

    private static Note[] BuildPattern()
    {
        var list = new List<Note>();
        // Compás 1-2: power chords de Mi y acordes con palm mute (E2=40, G2=43, A2=45, D3=50)
        list.Add(new(0f, new[] { 40, 47, 52 }, 1.5f, 1f, false));
        for (int i = 0; i < 4; i++) list.Add(new(1.5f + i * 0.5f, new[] { 40, 47 }, 0.4f, 0.8f, true));
        list.Add(new(3.5f, new[] { 43, 50 }, 0.5f, 0.9f, false));
        list.Add(new(4f, new[] { 43, 50, 55 }, 1.0f, 1f, false));
        list.Add(new(5f, new[] { 45, 52, 57 }, 1.0f, 1f, false));
        for (int i = 0; i < 4; i++) list.Add(new(6f + i * 0.5f, new[] { 40, 47 }, 0.4f, 0.75f, true));
        // Compás 3-4: lick en pentatónica de Mi menor (E4=64 G4=67 A4=69 B4=71 D5=74 E5=76)
        int[] lick = { 64, 67, 69, 71, 74, 76, 74, 71, 69, 67, 64, 62 };
        for (int i = 0; i < lick.Length; i++) list.Add(new(8f + i * 0.5f, new[] { lick[i] }, 0.7f, 0.9f, false));
        list.Add(new(14f, new[] { 64, 71 }, 2.0f, 1f, false));
        return list.OrderBy(n => n.Beat).ToArray();
    }

    public void Prepare(float fs)
    {
        _fs = fs;
        Reset();
    }

    public void Reset()
    {
        _beat = 0; _nextNote = 0;
        foreach (var v in _voices) v.Active = false;
    }

    private void Pluck(int midi, float vel, bool mute)
    {
        var v = _voices.FirstOrDefault(x => !x.Active) ?? _voices.OrderByDescending(x => x.Age).First();
        var freq = 440f * MathF.Pow(2f, (midi - 69) / 12f);
        int len = Math.Max(2, (int)(_fs / freq));
        if (v.Buf.Length < len) v.Buf = new float[len];
        v.Len = len; v.Pos = 0; v.Prev = 0; v.Age = 0;
        // Excitación: ruido filtrado (más oscuro para graves, como una pastilla)
        float lp = 0;
        for (int i = 0; i < len; i++)
        {
            var n = (float)(_rng.NextDouble() * 2 - 1);
            lp += (n - lp) * 0.6f;
            v.Buf[i] = lp * vel;
        }
        v.Decay = mute ? 0.975f : 0.9965f;
        v.Damp = midi < 50 ? 0.35f : 0.5f;
        v.Level = midi < 50 ? 0.55f : 0.45f;
        v.Active = true;
    }

    public void Generate(Span<float> buf)
    {
        var beatsPerSample = Bpm / 60.0 / _fs;
        var vol = Volume;
        for (int i = 0; i < buf.Length; i++)
        {
            while (_nextNote < Pattern.Length && Pattern[_nextNote].Beat <= _beat)
            {
                var n = Pattern[_nextNote];
                foreach (var m in n.Midi) Pluck(m, n.Vel, n.Mute);
                _nextNote++;
            }
            float s = 0;
            foreach (var v in _voices)
            {
                if (!v.Active) continue;
                var cur = v.Buf[v.Pos];
                // Filtro de Karplus-Strong: promedio con la muestra anterior y decaimiento
                var nxt = (cur * (1f - v.Damp) + v.Prev * v.Damp) * v.Decay;
                v.Prev = cur;
                v.Buf[v.Pos] = nxt;
                v.Pos++; if (v.Pos >= v.Len) v.Pos = 0;
                s += cur * v.Level;
                v.Age += 1f / _fs;
                if (v.Age > 6f || (v.Age > 0.3f && MathF.Abs(cur) < 1e-4f && MathF.Abs(nxt) < 1e-4f)) v.Active = false;
            }
            buf[i] = s * vol;
            _beat += beatsPerSample;
            if (_beat >= LoopBeats) { _beat -= LoopBeats; _nextNote = 0; }
        }
    }
}
