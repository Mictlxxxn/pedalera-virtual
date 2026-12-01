namespace PedaleraVirtual.Dsp.Cabs;

/// <summary>FFT radix-2 iterativa en punto flotante (in-place).</summary>
public static class Fft
{
    public static void Transform(float[] re, float[] im, bool inverse)
    {
        int n = re.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            int bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); }
        }
        for (int len = 2; len <= n; len <<= 1)
        {
            float ang = 2 * MathF.PI / len * (inverse ? 1 : -1);
            float wr = MathF.Cos(ang), wi = MathF.Sin(ang);
            for (int i = 0; i < n; i += len)
            {
                float cr = 1, ci = 0;
                int half = len >> 1;
                for (int j = 0; j < half; j++)
                {
                    int a = i + j, b = a + half;
                    float ur = re[a], ui = im[a];
                    float vr = re[b] * cr - im[b] * ci;
                    float vi = re[b] * ci + im[b] * cr;
                    re[a] = ur + vr; im[a] = ui + vi;
                    re[b] = ur - vr; im[b] = ui - vi;
                    float ncr = cr * wr - ci * wi;
                    ci = cr * wi + ci * wr;
                    cr = ncr;
                }
            }
        }
        if (inverse)
        {
            float inv = 1f / n;
            for (int i = 0; i < n; i++) { re[i] *= inv; im[i] *= inv; }
        }
    }
}

/// <summary>
/// Convolución particionada uniforme (overlap-save). Latencia = BlockSize muestras.
/// Pensada para respuestas al impulso de gabinete de hasta ~250 ms.
/// </summary>
public sealed class Convolver
{
    public const int BlockSize = 128;
    private const int FftSize = BlockSize * 2;

    private float[][] _hRe = Array.Empty<float[]>(), _hIm = Array.Empty<float[]>();
    private float[][] _xRe = Array.Empty<float[]>(), _xIm = Array.Empty<float[]>();
    private int _parts, _cursor;
    private readonly float[] _inFifo = new float[BlockSize];
    private readonly float[] _outFifo = new float[BlockSize];
    private readonly float[] _prevBlock = new float[BlockSize];
    private readonly float[] _accRe = new float[FftSize], _accIm = new float[FftSize];
    private readonly float[] _tmpRe = new float[FftSize], _tmpIm = new float[FftSize];
    private int _fifoPos;
    private readonly object _swap = new();
    private volatile bool _ready;

    public bool IsReady => _ready;

    /// <summary>Carga una IR (mono, ya a la frecuencia de muestreo del motor).</summary>
    public void SetImpulse(float[] ir)
    {
        int parts = Math.Max(1, (ir.Length + BlockSize - 1) / BlockSize);
        var hRe = new float[parts][]; var hIm = new float[parts][];
        var re = new float[FftSize]; var im = new float[FftSize];
        for (int p = 0; p < parts; p++)
        {
            Array.Clear(re); Array.Clear(im);
            int n = Math.Min(BlockSize, ir.Length - p * BlockSize);
            Array.Copy(ir, p * BlockSize, re, 0, n);
            Fft.Transform(re, im, false);
            hRe[p] = (float[])re.Clone(); hIm[p] = (float[])im.Clone();
        }
        var xRe = new float[parts][]; var xIm = new float[parts][];
        for (int p = 0; p < parts; p++) { xRe[p] = new float[FftSize]; xIm[p] = new float[FftSize]; }
        lock (_swap)
        {
            _hRe = hRe; _hIm = hIm; _xRe = xRe; _xIm = xIm; _parts = parts; _cursor = 0;
            Array.Clear(_prevBlock); Array.Clear(_outFifo); Array.Clear(_inFifo); _fifoPos = 0;
            _ready = true;
        }
    }

    public void Clear()
    {
        lock (_swap)
        {
            foreach (var x in _xRe) Array.Clear(x);
            foreach (var x in _xIm) Array.Clear(x);
            Array.Clear(_prevBlock); Array.Clear(_outFifo); Array.Clear(_inFifo); _fifoPos = 0;
        }
    }

    public void Process(Span<float> buf)
    {
        if (!_ready) return;
        lock (_swap)
        {
            for (int i = 0; i < buf.Length; i++)
            {
                _inFifo[_fifoPos] = buf[i];
                buf[i] = _outFifo[_fifoPos];
                _fifoPos++;
                if (_fifoPos == BlockSize)
                {
                    ProcessBlock();
                    _fifoPos = 0;
                }
            }
        }
    }

    private void ProcessBlock()
    {
        // Espectro de [bloque anterior | bloque actual]
        var xr = _xRe[_cursor]; var xi = _xIm[_cursor];
        Array.Copy(_prevBlock, 0, xr, 0, BlockSize);
        Array.Copy(_inFifo, 0, xr, BlockSize, BlockSize);
        Array.Clear(xi);
        Fft.Transform(xr, xi, false);
        Array.Copy(_inFifo, _prevBlock, BlockSize);

        Array.Clear(_accRe); Array.Clear(_accIm);
        for (int p = 0; p < _parts; p++)
        {
            int idx = _cursor - p; if (idx < 0) idx += _parts;
            var ar = _xRe[idx]; var ai = _xIm[idx]; var br = _hRe[p]; var bi = _hIm[p];
            for (int k = 0; k < FftSize; k++)
            {
                _accRe[k] += ar[k] * br[k] - ai[k] * bi[k];
                _accIm[k] += ar[k] * bi[k] + ai[k] * br[k];
            }
        }
        Array.Copy(_accRe, _tmpRe, FftSize); Array.Copy(_accIm, _tmpIm, FftSize);
        Fft.Transform(_tmpRe, _tmpIm, true);
        Array.Copy(_tmpRe, BlockSize, _outFifo, 0, BlockSize);
        _cursor++; if (_cursor >= _parts) _cursor = 0;
    }
}
