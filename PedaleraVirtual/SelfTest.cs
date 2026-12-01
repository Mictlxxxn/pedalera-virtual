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

        sb.AppendLine($"Autoprueba Pedalera Virtual — {DateTime.Now:yyyy-MM-dd HH:mm}");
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
            var wetPath = rec.Start(fs, tmpPreset);
            var dry = new float[block]; var wet = new float[block];
            int blocks = fs / block; // 1 segundo
            for (int b = 0; b < blocks; b++)
            {
                for (int i = 0; i < block; i++) { dry[i] = 0.5f * MathF.Sin(2 * MathF.PI * 220 * (b * block + i) / fs); wet[i] = dry[i] * 0.5f; }
                rec.Feed(dry, wet);
            }
            rec.Stop();
            var dryPath = wetPath.Replace(".wav", " (limpia).wav");
            long wetLen = new FileInfo(wetPath).Length, dryLen = new FileInfo(dryPath).Length;
            long expected = (long)fs * 3 + 44; // 24 bits mono + cabecera
            bool ok = Math.Abs(wetLen - expected) < 200 && Math.Abs(dryLen - expected) < 200 && rec.DroppedSamples == 0;
            if (!ok) failures++;
            sb.AppendLine($"  1 s a {fs} Hz → procesada {wetLen} bytes, limpia {dryLen} bytes (esperado ≈{expected}), perdidas {rec.DroppedSamples}  {(ok ? "OK" : "FALLO")}");
            try { File.Delete(wetPath); File.Delete(dryPath); } catch { }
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
