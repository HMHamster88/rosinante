using System;

namespace Rosinante.Tracker.Testing;

/// <summary>
/// Small comparison helpers shared by the mixer tests. Correlation and cosine
/// similarity are scale-invariant, which keeps them useful before the mixer's
/// absolute gain is calibrated against OpenMPT.
/// </summary>
public static class SignalCompare
{
    /// <summary>Cosine similarity of two RMS envelopes, 1 = identical shape.</summary>
    public static double EnvelopeCosine(EnvelopeData a, EnvelopeData b)
    {
        int count = Math.Min(a.Rms.Length, b.Rms.Length);
        if (count == 0)
            return 0;

        double dot = 0, aa = 0, bb = 0;
        for (int i = 0; i < count; i++)
        {
            double x = a.Rms[i];
            double y = b.Rms[i];
            dot += x * y;
            aa += x * x;
            bb += y * y;
        }

        if (aa <= 0 || bb <= 0)
            return 0;
        return dot / Math.Sqrt(aa * bb);
    }

    /// <summary>Pearson correlation over the overlapping prefix of two mono signals.</summary>
    public static double WaveformCorrelation(ReadOnlySpan<short> a, ReadOnlySpan<short> b)
    {
        int count = Math.Min(a.Length, b.Length);
        if (count < 2)
            return 0;

        double meanA = 0, meanB = 0;
        for (int i = 0; i < count; i++)
        {
            meanA += a[i];
            meanB += b[i];
        }
        meanA /= count;
        meanB /= count;

        double cov = 0, varA = 0, varB = 0;
        for (int i = 0; i < count; i++)
        {
            double da = a[i] - meanA;
            double db = b[i] - meanB;
            cov += da * db;
            varA += da * da;
            varB += db * db;
        }

        if (varA <= 0 || varB <= 0)
            return 0;
        return cov / Math.Sqrt(varA * varB);
    }

    /// <summary>RMS level in dBFS (0 dB = full scale 32768).</summary>
    public static double RmsDb(ReadOnlySpan<short> samples)
    {
        if (samples.Length == 0)
            return double.NegativeInfinity;

        double sum = 0;
        foreach (short sample in samples)
            sum += (double)sample * sample;

        double rms = Math.Sqrt(sum / samples.Length);
        return rms <= 0 ? double.NegativeInfinity : 20 * Math.Log10(rms / 32768.0);
    }

    /// <summary>
    /// Difference level in dB relative to the reference, after matching the
    /// candidate's scale to the reference. A perfect render approaches -inf.
    /// </summary>
    public static double NullResidualDb(ReadOnlySpan<short> reference, ReadOnlySpan<short> candidate)
    {
        int count = Math.Min(reference.Length, candidate.Length);
        if (count == 0)
            return double.PositiveInfinity;

        double refEnergy = 0, candEnergy = 0, cross = 0;
        for (int i = 0; i < count; i++)
        {
            refEnergy += (double)reference[i] * reference[i];
            candEnergy += (double)candidate[i] * candidate[i];
            cross += (double)reference[i] * candidate[i];
        }

        if (refEnergy <= 0 || candEnergy <= 0)
            return double.PositiveInfinity;

        double scale = cross / candEnergy;
        double residual = 0;
        for (int i = 0; i < count; i++)
        {
            double diff = reference[i] - candidate[i] * scale;
            residual += diff * diff;
        }

        return 10 * Math.Log10(residual / refEnergy);
    }
}
