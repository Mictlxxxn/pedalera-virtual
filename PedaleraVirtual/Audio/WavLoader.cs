using System.IO;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace PedaleraVirtual.Audio;

public static class WavLoader
{
    /// <summary>Carga un archivo de audio como mono float a la frecuencia indicada.</summary>
    public static float[] LoadMono(string path, int targetRate, float maxSeconds = 0)
    {
        using var reader = new AudioFileReader(path);
        ISampleProvider src = reader;
        if (src.WaveFormat.Channels > 1) src = new StereoToMonoSampleProvider(src) { LeftVolume = 0.5f, RightVolume = 0.5f };
        if (src.WaveFormat.SampleRate != targetRate) src = new WdlResamplingSampleProvider(src, targetRate);
        var list = new List<float>(targetRate * 4);
        var buf = new float[8192];
        int maxSamples = maxSeconds > 0 ? (int)(maxSeconds * targetRate) : int.MaxValue;
        int read;
        while ((read = src.Read(buf, 0, buf.Length)) > 0)
        {
            for (int i = 0; i < read && list.Count < maxSamples; i++) list.Add(buf[i]);
            if (list.Count >= maxSamples) break;
        }
        return list.ToArray();
    }

    /// <summary>Carga una respuesta al impulso: recorta, elimina silencio inicial y normaliza energía.</summary>
    public static float[] LoadImpulse(string path, int targetRate)
    {
        var ir = LoadMono(path, targetRate, 0.25f);
        if (ir.Length == 0) throw new InvalidDataException("La IR está vacía.");
        // Quitar silencio inicial (muchas IR traen unas muestras de retardo)
        float peak = ir.Max(MathF.Abs);
        int start = 0;
        while (start < ir.Length - 1 && MathF.Abs(ir[start]) < peak * 0.01f) start++;
        if (start > 0) ir = ir.Skip(start).ToArray();
        double energy = 0;
        foreach (var s in ir) energy += s * s;
        var scale = energy > 0 ? (float)(1.0 / Math.Sqrt(energy)) : 1f;
        for (int i = 0; i < ir.Length; i++) ir[i] *= scale * 0.9f;
        return ir;
    }
}
