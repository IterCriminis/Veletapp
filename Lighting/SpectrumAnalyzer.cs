using System;

namespace Veletapp.Lighting;

/// <summary>Mono samples in, 0..1 level per logarithmic frequency band out. Not thread-safe.</summary>
internal sealed class SpectrumAnalyzer
{
    private const int N = 2048;
    private readonly float[] _ring = new float[N]; private int _pos;
    private readonly double[] _re = new double[N], _im = new double[N], _win = new double[N];
    private readonly int[] _edge; private double _peakDb = -30;

    public SpectrumAnalyzer(int sampleRate, int bands)
    {
        for (int i = 0; i < N; i++) _win[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (N - 1));
        double lo = 45, hi = Math.Min(13000, sampleRate * 0.45);
        _edge = new int[bands + 1];
        for (int b = 0; b <= bands; b++)
        {
            int bin = (int)Math.Round(lo * Math.Pow(hi / lo, b / (double)bands) * N / sampleRate);
            _edge[b] = b == 0 ? Math.Max(1, bin) : Math.Max(_edge[b - 1] + 1, bin);
        }
    }

    public void Add(float s) { _ring[_pos] = float.IsFinite(s) ? s : 0; _pos = (_pos + 1) % N; }

    /// <param name="dt">Seconds since the previous call, for the automatic level.</param>
    public void Compute(float[] bands, double dt)
    {
        for (int i = 0; i < N; i++) { _re[i] = _ring[(_pos + i) % N] * _win[i]; _im[i] = 0; }
        Fft(_re, _im);

        double top = -120;
        for (int b = 0; b < bands.Length; b++)
        {
            double m = 0;
            for (int k = _edge[b]; k < _edge[b + 1] && k < N / 2; k++) m = Math.Max(m, _re[k] * _re[k] + _im[k] * _im[k]);
            // +3 dB per octave-ish tilt: music carries far less energy in the treble.
            double db = 10 * Math.Log10(m / (N * N / 16.0) + 1e-12) + 14.0 * b / bands.Length;
            bands[b] = (float)db; if (db > top) top = db;
        }
        // The loudest recent band defines "full", so it works at any volume; the floor keeps
        // near-silence dark instead of amplifying noise.
        _peakDb = Math.Max(Math.Max(top, -45), _peakDb - 4 * dt);
        for (int b = 0; b < bands.Length; b++) bands[b] = (float)Math.Clamp((bands[b] - (_peakDb - 32)) / 32, 0, 1);
    }

    private static void Fft(double[] re, double[] im)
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
            double a = -2 * Math.PI / len, wr = Math.Cos(a), wi = Math.Sin(a);
            for (int i = 0; i < n; i += len)
            {
                double cr = 1, ci = 0;
                for (int k = 0; k < len / 2; k++)
                {
                    int p = i + k, q = p + len / 2;
                    double xr = re[q] * cr - im[q] * ci, xi = re[q] * ci + im[q] * cr;
                    re[q] = re[p] - xr; im[q] = im[p] - xi; re[p] += xr; im[p] += xi;
                    (cr, ci) = (cr * wr - ci * wi, cr * wi + ci * wr);
                }
            }
        }
    }
}
