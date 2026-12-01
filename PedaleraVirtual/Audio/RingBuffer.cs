namespace PedaleraVirtual.Audio;

/// <summary>Buffer circular de un productor / un consumidor, sin bloqueos, para muestras float.</summary>
public sealed class RingBuffer
{
    private readonly float[] _buf;
    private readonly int _mask;
    private long _write, _read;

    public RingBuffer(int capacityPow2)
    {
        int size = 1;
        while (size < capacityPow2) size <<= 1;
        _buf = new float[size];
        _mask = size - 1;
    }

    public int Capacity => _buf.Length;
    public int Count => (int)(Volatile.Read(ref _write) - Volatile.Read(ref _read));

    public void Clear()
    {
        Volatile.Write(ref _read, Volatile.Read(ref _write));
    }

    public int Write(ReadOnlySpan<float> src)
    {
        var w = Volatile.Read(ref _write);
        var free = _buf.Length - (int)(w - Volatile.Read(ref _read));
        int n = Math.Min(free, src.Length);
        for (int i = 0; i < n; i++) _buf[(int)((w + i) & _mask)] = src[i];
        Volatile.Write(ref _write, w + n);
        return n;
    }

    public int Read(Span<float> dst)
    {
        var r = Volatile.Read(ref _read);
        var avail = (int)(Volatile.Read(ref _write) - r);
        int n = Math.Min(avail, dst.Length);
        for (int i = 0; i < n; i++) dst[i] = _buf[(int)((r + i) & _mask)];
        Volatile.Write(ref _read, r + n);
        return n;
    }

    /// <summary>Descarta las muestras más antiguas dejando como máximo 'keep'.</summary>
    public void Trim(int keep)
    {
        var w = Volatile.Read(ref _write);
        var r = Volatile.Read(ref _read);
        var count = (int)(w - r);
        if (count > keep) Volatile.Write(ref _read, w - keep);
    }
}
