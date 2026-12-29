namespace Clarity.Audio;

/// <summary>
/// Second-order IIR biquad filter (Transposed Direct Form II).
/// Zero allocations during audio processing.
/// </summary>
public sealed class BiquadFilter
{
    private double _b0 = 1.0, _b1, _b2, _a1, _a2;
    private double _z1, _z2;

    public void Reset()
    {
        _z1 = 0.0;
        _z2 = 0.0;
    }

    public void ConfigureHighPass(double sampleRate, double cutoffHz, double q = 0.70710678)
    {
        cutoffHz = Math.Clamp(cutoffHz, 20.0, sampleRate * 0.45);
        double w0 = 2.0 * Math.PI * cutoffHz / sampleRate;
        double cosW0 = Math.Cos(w0);
        double sinW0 = Math.Sin(w0);
        double alpha = sinW0 / (2.0 * q);

        double b0 = (1.0 + cosW0) * 0.5;
        double b1 = -(1.0 + cosW0);
        double b2 = (1.0 + cosW0) * 0.5;
        double a0 = 1.0 + alpha;
        double a1 = -2.0 * cosW0;
        double a2 = 1.0 - alpha;

        SetNormalized(b0, b1, b2, a0, a1, a2);
    }

    public void ConfigurePeakingEq(double sampleRate, double centerHz, double q, double gainDb)
    {
        centerHz = Math.Clamp(centerHz, 40.0, sampleRate * 0.45);
        double a = Math.Pow(10.0, gainDb / 40.0);
        double w0 = 2.0 * Math.PI * centerHz / sampleRate;
        double cosW0 = Math.Cos(w0);
        double sinW0 = Math.Sin(w0);
        double alpha = sinW0 / (2.0 * q);

        double b0 = 1.0 + alpha * a;
        double b1 = -2.0 * cosW0;
        double b2 = 1.0 - alpha * a;
        double a0 = 1.0 + alpha / a;
        double a1 = -2.0 * cosW0;
        double a2 = 1.0 - alpha / a;

        SetNormalized(b0, b1, b2, a0, a1, a2);
    }

    private void SetNormalized(double b0, double b1, double b2, double a0, double a1, double a2)
    {
        _b0 = b0 / a0;
        _b1 = b1 / a0;
        _b2 = b2 / a0;
        _a1 = a1 / a0;
        _a2 = a2 / a0;
    }

    public void ProcessInPlace(Span<float> samples)
    {
        double b0 = _b0, b1 = _b1, b2 = _b2, a1 = _a1, a2 = _a2;
        double z1 = _z1, z2 = _z2;

        for (int i = 0; i < samples.Length; i++)
        {
            double x = samples[i];
            if (!double.IsFinite(x))
            {
                x = 0.0;
            }

            double y = b0 * x + z1;
            z1 = b1 * x - a1 * y + z2;
            z2 = b2 * x - a2 * y;

            // Denormal guard
            if (Math.Abs(z1) < 1e-24) z1 = 0.0;
            if (Math.Abs(z2) < 1e-24) z2 = 0.0;

            samples[i] = (float)y;
        }

        _z1 = z1;
        _z2 = z2;
    }
}
