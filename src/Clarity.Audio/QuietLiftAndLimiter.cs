using Clarity.Core;

namespace Clarity.Audio;

/// <summary>
/// Combined dynamics processor for Clarity Clean Mode:
/// 1) Quiet/Shy Voice Lift: gentle upward compression for soft speech (-52 to -26 dBFS) without lifting pure silence.
/// 2) Loud/Angry Peak Protection: transparent downward compression + 2 ms lookahead brickwall peak limiter (-1.0 dBFS ceiling).
/// Zero heap allocations during audio processing.
/// </summary>
public sealed class QuietLiftAndLimiter
{
    private const double MinLinear = 1e-7; // -140 dBFS
    private readonly int _sampleRate;
    private readonly float[] _lookaheadBuffer;
    private int _lookaheadPos;

    // Envelope states
    private double _rmsPowerEnv;
    private double _upwardGainDb;
    private double _downwardGainDb;
    private double _limiterGain = 1.0;

    // Time constants
    private readonly double _rmsAttackCoeff;
    private readonly double _rmsReleaseCoeff;
    private readonly double _gainAttackCoeff;
    private readonly double _gainReleaseCoeff;
    private readonly double _limiterReleaseCoeff;

    public int LookaheadSamples => _lookaheadBuffer.Length;
    public double LookaheadMs => (_lookaheadBuffer.Length * 1000.0) / _sampleRate;
    public double LastQuietLiftGainDb { get; private set; }
    public double LastLimiterReductionDb { get; private set; }

    public QuietLiftAndLimiter(int sampleRate = 48000, double lookaheadMs = 2.0)
    {
        _sampleRate = sampleRate;
        int lookaheadSamples = Math.Max(1, (int)Math.Round(sampleRate * lookaheadMs / 1000.0));
        _lookaheadBuffer = new float[lookaheadSamples];

        _rmsAttackCoeff = TimeConstantCoeff(0.015, sampleRate);     // 15 ms
        _rmsReleaseCoeff = TimeConstantCoeff(0.160, sampleRate);    // 160 ms
        _gainAttackCoeff = TimeConstantCoeff(0.025, sampleRate);    // 25 ms
        _gainReleaseCoeff = TimeConstantCoeff(0.180, sampleRate);   // 180 ms
        _limiterReleaseCoeff = TimeConstantCoeff(0.045, sampleRate);// 45 ms
    }

    public void Reset()
    {
        Array.Clear(_lookaheadBuffer);
        _lookaheadPos = 0;
        _rmsPowerEnv = 0.0;
        _upwardGainDb = 0.0;
        _downwardGainDb = 0.0;
        _limiterGain = 1.0;
        LastQuietLiftGainDb = 0.0;
        LastLimiterReductionDb = 0.0;
    }

    public void ProcessInPlace(Span<float> samples, CleanDspSettings settings)
    {
        bool quietLiftOn = settings.QuietLiftEnabled;
        bool limiterOn = settings.PeakLimiterEnabled;

        double ceilingLin = DbToLinear(settings.LimiterCeilingDb);
        double outputTrimLin = DbToLinear(settings.OutputGainDb);
        double quietThresh = settings.QuietLiftThresholdDb;
        double noiseFloor = settings.QuietLiftNoiseFloorDb;
        double taperTop = Math.Min(quietThresh - 2.0, noiseFloor + 8.0);
        double maxBoost = settings.QuietLiftMaxBoostDb;
        double upSlope = 1.0 - (1.0 / settings.QuietLiftRatio);

        double downThresh = settings.DownwardCompThresholdDb;
        double downSlope = 1.0 - (1.0 / settings.DownwardCompRatio);

        double maxUpDb = 0.0;
        double maxLimRedDb = 0.0;

        for (int i = 0; i < samples.Length; i++)
        {
            double x = samples[i];
            if (!double.IsFinite(x))
            {
                x = 0.0;
            }

            // 1. Track smoothed speech RMS envelope
            double sq = x * x;
            double coeff = sq > _rmsPowerEnv ? _rmsAttackCoeff : _rmsReleaseCoeff;
            _rmsPowerEnv = coeff * _rmsPowerEnv + (1.0 - coeff) * sq;
            double envDb = LinearToDb(Math.Sqrt(_rmsPowerEnv));

            // 2. Quiet/Shy Voice Lift (upward compression with smooth noise-floor fade)
            double targetUpDb = 0.0;
            if (quietLiftOn && envDb < quietThresh && envDb > noiseFloor)
            {
                double rawBoost = (quietThresh - envDb) * upSlope;
                double clampedBoost = Math.Min(rawBoost, maxBoost);

                // Smoothly taper boost down to 0 dB as signal approaches noise floor
                double gateFactor = 1.0;
                if (envDb < taperTop)
                {
                    gateFactor = Math.Clamp((envDb - noiseFloor) / Math.Max(1.0, taperTop - noiseFloor), 0.0, 1.0);
                }

                targetUpDb = clampedBoost * gateFactor;
            }

            double upCoeff = targetUpDb > _upwardGainDb ? _gainAttackCoeff : _gainReleaseCoeff;
            _upwardGainDb = upCoeff * _upwardGainDb + (1.0 - upCoeff) * targetUpDb;
            if (_upwardGainDb > maxUpDb)
            {
                maxUpDb = _upwardGainDb;
            }

            // 3. Downward leveler for loud/intense bursts
            double targetDownDb = 0.0;
            double levelAfterUpDb = envDb + _upwardGainDb;
            if (limiterOn && levelAfterUpDb > downThresh)
            {
                targetDownDb = -(levelAfterUpDb - downThresh) * downSlope;
            }

            double downCoeff = targetDownDb < _downwardGainDb ? _rmsAttackCoeff : _rmsReleaseCoeff;
            _downwardGainDb = downCoeff * _downwardGainDb + (1.0 - downCoeff) * targetDownDb;

            double leveled = x * DbToLinear(_upwardGainDb + _downwardGainDb) * outputTrimLin;

            // 4. Transparent lookahead brickwall peak limiter
            if (limiterOn)
            {
                float delayed = _lookaheadBuffer[_lookaheadPos];
                _lookaheadBuffer[_lookaheadPos] = (float)leveled;
                _lookaheadPos++;
                if (_lookaheadPos >= _lookaheadBuffer.Length)
                {
                    _lookaheadPos = 0;
                }

                // Look at both incoming peak (lookahead) and delayed sample so transients never overshoot ceiling
                double peak = Math.Max(Math.Abs(leveled), Math.Abs(delayed));
                double neededGain = peak > ceilingLin ? ceilingLin / peak : 1.0;

                if (neededGain < _limiterGain)
                {
                    // Instant attack to guarantee zero overshoot
                    _limiterGain = neededGain;
                }
                else
                {
                    _limiterGain = _limiterReleaseCoeff * _limiterGain + (1.0 - _limiterReleaseCoeff) * neededGain;
                }

                double outSample = delayed * _limiterGain;

                // Hard safety clamp strictly within ceiling
                if (outSample > ceilingLin) outSample = ceilingLin;
                else if (outSample < -ceilingLin) outSample = -ceilingLin;

                double totalRedDb = -_downwardGainDb + Math.Max(0.0, -LinearToDb(_limiterGain));
                if (totalRedDb > maxLimRedDb)
                {
                    maxLimRedDb = totalRedDb;
                }

                samples[i] = (float)outSample;
            }
            else
            {
                samples[i] = (float)Math.Clamp(leveled, -1.0, 1.0);
            }
        }

        LastQuietLiftGainDb = maxUpDb;
        LastLimiterReductionDb = maxLimRedDb;
    }

    private static double TimeConstantCoeff(double seconds, int sampleRate) =>
        Math.Exp(-1.0 / (seconds * sampleRate));

    public static double DbToLinear(double db) => Math.Pow(10.0, db / 20.0);

    public static double LinearToDb(double linear) => 20.0 * Math.Log10(Math.Max(linear, MinLinear));
}
