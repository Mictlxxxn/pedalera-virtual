using System.Diagnostics;
using System.IO;
using System.Text;
using PedaleraVirtual.Audio;
using PedaleraVirtual.Dsp;
using PedaleraVirtual.Dsp.Effects;
using PedaleraVirtual.Presets;

namespace PedaleraVirtual;

/// <summary>
/// Autoprueba sin tarjeta de sonido: pasa el riff sintetizado por cada preset de fábrica
/// y por cada pedal individual, y comprueba niveles, silencio y valores inválidos.
/// Uso: PedaleraVirtual.exe --selftest salida.txt
/// </summary>
public static class SelfTest
{
    public static int Run(string outFile)
    {
        var sb = new StringBuilder();
        const int fs = 48000, block = 480;
        const float seconds = 4f;
        int failures = 0;

        sb.AppendLine($"Autoprueba Mictlxn Guitar Amp — {DateTime.Now:yyyy-MM-dd HH:mm}");
        sb.AppendLine($"fs={fs} Hz, bloque={block}, duración={seconds}s por caso");
        sb.AppendLine();
        sb.AppendLine($"{"Preset",-34} {"PicoIn",7} {"PicoOut",8} {"RMSout",8} {"NaN",4} {"CPU%",6}  Estado");

        var buf = new float[block];
        foreach (var preset in FactoryPresets.All)
        {
            var chain = new SignalChain();
            chain.Prepare(fs);
            var pedals = PresetManager.Apply(preset, chain);
            chain.SetPedals(pedals);
            var demo = new DemoRiff();
            demo.Prepare(fs);
            var (pin, pout, rms, nan, cpu) = Measure(chain, demo, buf, fs, seconds);
            var status = Verdict(pin, pout, rms, nan, ref failures);
            sb.AppendLine($"{Trunc(preset.Name, 34),-34} {pin,7:0.000} {pout,8:0.000} {rms,8:0.0000} {nan,4} {cpu,6:0.0}  {status}");
        }

        sb.AppendLine();
        sb.AppendLine("Pedales individuales (ampli y gabinete en bypass):");
        foreach (var info in EffectFactory.Catalog)
        {
            var chain = new SignalChain();
            chain.Prepare(fs);
            chain.Amp.Enabled = false; chain.Cab.Enabled = false;
            var e = EffectFactory.Create(info.TypeId);
            chain.SetPedals(new[] { e });
            var demo = new DemoRiff();
            demo.Prepare(fs);
            var (pin, pout, rms, nan, cpu) = Measure(chain, demo, buf, fs, 3f);
            var status = Verdict(pin, pout, rms, nan, ref failures);
            sb.AppendLine($"{Trunc(info.Name, 34),-34} {pin,7:0.000} {pout,8:0.000} {rms,8:0.0000} {nan,4} {cpu,6:0.0}  {status}");
        }

        sb.AppendLine();
        sb.AppendLine("Afinador (sintético):");
        foreach (var (name, freq) in new[] { ("E2", 82.41f), ("A2", 110f), ("D3", 146.83f), ("G3", 196f), ("B3", 246.94f), ("E4", 329.63f) })
        {
            var tuner = new Tuner();
            tuner.Prepare(fs);
            var sig = new float[fs / 2];
            for (int i = 0; i < sig.Length; i++)
                sig[i] = 0.3f * MathF.Sin(2 * MathF.PI * freq * i / fs) + 0.15f * MathF.Sin(2 * MathF.PI * 2 * freq * i / fs) + 0.05f * MathF.Sin(2 * MathF.PI * 3 * freq * i / fs);
            tuner.Feed(sig);
            var r = tuner.Analyze();
            bool ok = r.Valid && r.Note + r.Octave == name && MathF.Abs(r.Cents) < 5;
            if (!ok) failures++;
            sb.AppendLine($"  {name,-4} esperado {freq,7:0.00} Hz → {r.Note}{r.Octave} {r.Frequency,7:0.00} Hz ({r.Cents:+0.0;-0.0} cent)  {(ok ? "OK" : "FALLO")}");
        }

        sb.AppendLine();
        sb.AppendLine("Metrónomo:");
        {
            var m = new Metronome();
            m.Prepare(fs);
            m.Bpm.Value = 120; m.Meter.Value = 2; // 4/4
            m.Enabled = true;
            var sig = new float[fs * 2];
            m.Mix(sig);
            // Contamos los ataques: un nuevo clic es un nivel > 0.1 al menos 100 ms después del anterior
            int clicks = 0; int lastOnset = -fs;
            for (int i = 0; i < sig.Length; i++)
            {
                if (MathF.Abs(sig[i]) > 0.1f && i - lastOnset > fs / 10) { clicks++; lastOnset = i; }
            }
            bool ok = clicks == 4 && m.BeatsInBar == 4;
            if (!ok) failures++;
            sb.AppendLine($"  120 BPM, 4/4, 2 s → {clicks} clics (esperados 4), pico {sig.Max(MathF.Abs):0.00}  {(ok ? "OK" : "FALLO")}");
        }

        sb.AppendLine();
        sb.AppendLine("Grabador:");
        {
            var rec = new Recorder();
            var tmpPreset = "autoprueba " + Guid.NewGuid().ToString("N")[..6];
            var mixPath = rec.Start(fs, tmpPreset, withMix: true);
            var dry = new float[block]; var wet = new float[block]; var mix = new float[block];
            int blocks = fs / block; // 1 segundo
            for (int b = 0; b < blocks; b++)
            {
                for (int i = 0; i < block; i++) { dry[i] = 0.5f * MathF.Sin(2 * MathF.PI * 220 * (b * block + i) / fs); wet[i] = dry[i] * 0.5f; mix[i] = wet[i] + 0.1f; }
                rec.Feed(dry, wet, mix);
            }
            rec.Stop();
            var wetPath = mixPath.Replace(" (mezcla con batería).wav", " (guitarra).wav");
            var dryPath = mixPath.Replace(" (mezcla con batería).wav", " (limpia).wav");
            long wetLen = new FileInfo(wetPath).Length, dryLen = new FileInfo(dryPath).Length, mixLen = new FileInfo(mixPath).Length;
            long expected = (long)fs * 3 + 44; // 24 bits mono + cabecera
            bool ok = Math.Abs(wetLen - expected) < 200 && Math.Abs(dryLen - expected) < 200 && Math.Abs(mixLen - expected) < 200 && rec.DroppedSamples == 0;
            if (!ok) failures++;
            sb.AppendLine($"  1 s a {fs} Hz → guitarra {wetLen}, limpia {dryLen}, mezcla {mixLen} bytes (esperado ≈{expected}), perdidas {rec.DroppedSamples}  {(ok ? "OK" : "FALLO")}");
            try { File.Delete(wetPath); File.Delete(dryPath); File.Delete(mixPath); } catch { }
        }

        sb.AppendLine();
        sb.AppendLine("Batería:");
        {
            int bad = 0;
            foreach (var p in DrumLibrary.Factory)
                foreach (var kv in p.Tracks)
                    if (kv.Value.Length != p.Steps || !DrumLibrary.TrackIds.Contains(kv.Key)) { bad++; sb.AppendLine($"  patrón '{p.Name}': pista {kv.Key} con {kv.Value.Length} pasos (esperados {p.Steps})"); }
            if (bad > 0) failures++;
            sb.AppendLine($"  {DrumLibrary.Factory.Count} patrones de fábrica, {bad} con pistas mal formadas  {(bad == 0 ? "OK" : "FALLO")}");

            var dm = new DrumMachine(new Parameter("bpm", "Tempo", 40, 240, 120, "BPM"));
            dm.Prepare(fs);
            dm.LoadPattern(DrumLibrary.Factory[0]); // Rock básico, 110 BPM, 2 compases
            dm.Playing = true;
            var tmp = new float[block];
            float peak = 0; int nan = 0; long n = 0; double sq = 0;
            int total = (int)(4f * fs / block);
            for (int b = 0; b < total; b++)
            {
                dm.Generate(tmp);
                foreach (var s in tmp) { if (float.IsNaN(s) || float.IsInfinity(s)) nan++; else { peak = MathF.Max(peak, MathF.Abs(s)); sq += s * s; n++; } }
            }
            int expectedStep = (int)(4.0 * 110 / 60 * 4) % 32; // pasos avanzados en 4 s
            bool ok = nan == 0 && peak > 0.1f && peak <= 1f && Math.Abs(dm.CurrentStep - expectedStep) <= 1;
            if (!ok) failures++;
            sb.AppendLine($"  Rock básico 4 s → pico {peak:0.00}, RMS {Math.Sqrt(sq / Math.Max(1, n)):0.000}, NaN {nan}, paso actual {dm.CurrentStep} (esperado ≈{expectedStep})  {(ok ? "OK" : "FALLO")}");

            // Modo canción: 2 secciones de 1 compás × 2 repeticiones a 120 BPM = 8 s; sin bucle debe parar sola.
            var song = new DrumMachine(new Parameter("bpm", "Tempo", 40, 240, 120, "BPM"));
            song.Prepare(fs);
            var secA = new DrumSection { Name = "A", Repeats = 2 }; secA.LoadPattern(DrumLibrary.Factory.First(p => p.Name == "Bombo y caja (práctica)"));
            var secB = new DrumSection { Name = "B", Repeats = 2 }; secB.LoadPattern(DrumLibrary.Factory.First(p => p.Name == "Solo hi-hat (práctica)"));
            song.SetSongSections(new[] { secA, secB });
            song.SongMode = true; song.LoopSong = false;
            song.Playing = true;
            int secAt3s = -9, blocksTotal = (int)(9f * fs / block), stoppedAt = -1;
            for (int bi = 0; bi < blocksTotal; bi++)
            {
                song.Generate(tmp);
                if (bi == (int)(3f * fs / block)) secAt3s = song.CurrentSection;
                if (!song.Playing && stoppedAt < 0) stoppedAt = bi;
            }
            double stopSec = stoppedAt < 0 ? -1 : stoppedAt * block / (double)fs;
            bool okSong = secAt3s == 0 && stoppedAt > 0 && Math.Abs(stopSec - 8.0) < 0.3;
            if (!okSong) failures++;
            sb.AppendLine($"  Canción A×2 + B×2 a 120 BPM → sección a los 3 s = {secAt3s} (esperada 0), paró a los {stopSec:0.00} s (esperado 8.00)  {(okSong ? "OK" : "FALLO")}");
            sb.AppendLine($"  {DrumLibrary.FactorySongs.Count} canciones de demostración: {string.Join(", ", DrumLibrary.FactorySongs.Select(s => $"{s.Name} ({s.Sections.Count} secciones)"))}");
        }

        sb.AppendLine();
        sb.AppendLine("Looper:");
        {
            var lp = new Looper();
            lp.Prepare(fs);
            var inp = new float[block]; var outp = new float[block];
            int blocks1s = fs / block;
            // 1) Grabar 1 s de seno de 220 Hz (sin batería: sin cuantizar)
            lp.TapRecord();
            float outWhileRec = 0;
            for (int b = 0; b < blocks1s; b++)
            {
                for (int i = 0; i < block; i++) inp[i] = 0.5f * MathF.Sin(2 * MathF.PI * 220 * (b * block + i) / fs);
                lp.Process(inp, outp, -1, false);
                foreach (var s in outp) outWhileRec = MathF.Max(outWhileRec, MathF.Abs(s));
            }
            lp.TapRecord(); // cerrar
            // 2) Reproducir 1 s con entrada en silencio y comparar con lo grabado (tras el fundido inicial)
            Array.Clear(inp);
            float maxErr = 0, peakOut = 0;
            for (int b = 0; b < blocks1s; b++)
            {
                lp.Process(inp, outp, -1, false);
                for (int i = 0; i < block; i++)
                {
                    int n = b * block + i;
                    peakOut = MathF.Max(peakOut, MathF.Abs(outp[i]));
                    if (n > fs / 4) maxErr = MathF.Max(maxErr, MathF.Abs(outp[i] - 0.8f * 0.5f * MathF.Sin(2 * MathF.PI * 220 * n / fs)));
                }
            }
            bool ok1 = lp.State == LooperState.Playing && MathF.Abs(lp.LengthSeconds - 1f) < 0.02f && lp.Layers == 1 && outWhileRec == 0 && maxErr < 0.01f;
            // 3) Sobregrabar una capa y deshacerla
            lp.TapRecord(); lp.Process(inp, outp, -1, false); // entra en sobregrabación
            for (int b = 0; b < blocks1s; b++) lp.Process(inp, outp, -1, false);
            lp.TapRecord(); lp.Process(inp, outp, -1, false); // fin de capa
            int layersAfter = lp.Layers; bool hasUndo = lp.HasUndo;
            lp.Undo();
            bool ok2 = layersAfter == 2 && hasUndo && lp.Layers == 1 && !lp.HasUndo;
            if (!ok1 || !ok2) failures++;
            sb.AppendLine($"  Grabar 1 s → longitud {lp.LengthSeconds:0.000} s, salida durante grabación {outWhileRec:0.000}, error de reproducción {maxErr:0.0000}  {(ok1 ? "OK" : "FALLO")}");
            sb.AppendLine($"  Sobregrabar → capas {layersAfter} (esperadas 2), deshacer → capas {lp.Layers} (esperada 1)  {(ok2 ? "OK" : "FALLO")}");
        }

        sb.AppendLine();
        sb.AppendLine(failures == 0 ? "RESULTADO: TODO OK" : $"RESULTADO: {failures} fallo(s)");
        File.WriteAllText(outFile, sb.ToString());
        return failures == 0 ? 0 : 1;
    }

    private static (float pin, float pout, float rms, int nan, double cpu) Measure(SignalChain chain, DemoRiff demo, float[] buf, int fs, float seconds)
    {
        int blocks = (int)(seconds * fs / buf.Length);
        float pin = 0, pout = 0; double sq = 0; int nan = 0; long n = 0;
        var sw = Stopwatch.StartNew();
        double busy = 0;
        for (int b = 0; b < blocks; b++)
        {
            demo.Generate(buf);
            foreach (var s in buf) pin = MathF.Max(pin, MathF.Abs(s));
            var t0 = Stopwatch.GetTimestamp();
            chain.Process(buf);
            busy += (Stopwatch.GetTimestamp() - t0) / (double)Stopwatch.Frequency;
            foreach (var s in buf)
            {
                if (float.IsNaN(s) || float.IsInfinity(s)) { nan++; continue; }
                pout = MathF.Max(pout, MathF.Abs(s));
                sq += s * s; n++;
            }
        }
        var rms = n > 0 ? (float)Math.Sqrt(sq / n) : 0;
        var cpu = busy / seconds * 100.0;
        return (pin, pout, rms, nan, cpu);
    }

    private static string Verdict(float pin, float pout, float rms, int nan, ref int failures)
    {
        if (nan > 0) { failures++; return "FALLO: NaN/Inf"; }
        if (pout < 0.01f) { failures++; return "FALLO: silencio"; }
        if (pout > 1.0f) { failures++; return "FALLO: clip > 1.0"; }
        if (rms < 0.003f) return "aviso: muy bajo";
        return "OK";
    }

    private static string Trunc(string s, int n) => s.Length <= n ? s : s[..(n - 1)] + "…";
}
