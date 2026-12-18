using System;
using System.IO;

namespace StepSignal
{
    internal sealed class Mix
    {
        internal readonly int Steps, Wind, Peaks, Volume;
        internal readonly bool Bypass;
        internal Mix(int steps, int wind, int peaks, int volume, bool bypass = false)
        {
            Steps = Percent(steps);
            Wind = Percent(wind);
            Peaks = Percent(peaks);
            Volume = Percent(volume);
            Bypass = bypass;
        }
        static int Percent(int v) => Math.Max(0, Math.Min(100, v));

        internal static readonly Mix[] Presets = {
            new Mix(45, 40, 35, 65), new Mix(80, 65, 60, 65), new Mix(65, 91, 50, 65)
        };

        internal int PresetIndex => Array.FindIndex(Presets,
            p => Steps == p.Steps && Wind == p.Wind && Peaks == p.Peaks);
    }

    // Normalized biquads. The response plot uses these same coefficients.
    internal struct Filter
    {
        readonly double b0, b1, b2, a1, a2;
        Filter(double n0, double n1, double n2, double d0, double d1, double d2)
        {
            b0 = n0 / d0; b1 = n1 / d0; b2 = n2 / d0;
            a1 = d1 / d0; a2 = d2 / d0;
        }

        static Filter Bell(double hz, double gain, double q, int rate)
        {
            double w = 2 * Math.PI * hz / rate, a = Math.Pow(10, gain / 40);
            double alpha = Math.Sin(w) / (2 * q), x = -2 * Math.Cos(w);
            return new Filter(1 + alpha * a, x, 1 - alpha * a, 1 + alpha / a, x, 1 - alpha / a);
        }

        static Filter LowShelf(double hz, double gain, int rate)
        {
            double w = 2 * Math.PI * hz / rate, a = Math.Pow(10, gain / 40);
            double p = a + 1, m = a - 1, h = Math.Sin(w) * Math.Sqrt(2 * a), c = Math.Cos(w);
            return new Filter(a * (p - m * c + h), 2 * a * (m - p * c), a * (p - m * c - h),
                              p + m * c + h, -2 * (m + p * c), p + m * c - h);
        }

        internal static void Configure(Filter[] bands, int rate, double steps, double wind)
        {
            bands[0] = LowShelf(155, -0.16 * wind, rate);
            bands[1] = Bell(340, -0.04 * wind, 0.85, rate);
            bands[2] = Bell(810, 0.038 * steps, 1.25, rate);
            bands[3] = Bell(2350, 0.068 * steps, 1.05, rate);
            bands[4] = Bell(7900, -0.032 * wind, 0.7, rate);
        }

        static double Power(double a, double b, double c, double w)
        {
            double real = a + b * Math.Cos(w) + c * Math.Cos(2 * w);
            double imag = b * Math.Sin(w) + c * Math.Sin(2 * w);
            return real * real + imag * imag;
        }

        internal double GainDb(double hz, int rate)
        {
            double w = 2 * Math.PI * hz / rate;
            return 10 * Math.Log10(Power(b0, b1, b2, w) / Power(1, a1, a2, w));
        }

        internal struct History { internal double X1, X2, Y1, Y2; }

        internal double Tick(double x, ref History h)
        {
            double y = b0 * x + b1 * h.X1 + b2 * h.X2 - a1 * h.Y1 - a2 * h.Y2;
            h.X2 = h.X1; h.X1 = x; h.Y2 = h.Y1; h.Y1 = Math.Abs(y) < 1e-24 ? 0 : y;
            return h.Y1;
        }
    }

    internal sealed class Processor
    {
        readonly Filter[] bands = new Filter[5];
        readonly Filter.History[] left = new Filter.History[5], right = new Filter.History[5];
        readonly int rate;
        readonly double recovery, smoothing;
        double steps, wind, volume, wet, peaks, gain = 1, limiter = 1;
        int untilUpdate;
        double threshold;
        internal const double Ceiling = 0.84;

        internal Processor(int rate, Mix mix)
        {
            if (rate < 32000 || rate > 192000) throw new ArgumentOutOfRangeException(nameof(rate));
            this.rate = rate;
            recovery = 1 - Math.Exp(-1.0 / (0.105 * rate));
            smoothing = 1 - Math.Exp(-1.0 / (0.007 * rate));
            steps = mix.Steps; wind = mix.Wind; peaks = mix.Peaks;
            wet = mix.Bypass ? 0 : 1;
            volume = mix.Volume / 100.0;
            Filter.Configure(bands, rate, steps, wind);
            threshold = Math.Pow(10, (-6 - 0.18 * peaks) / 20);
        }

        static double Clean(float v) => float.IsNaN(v) || float.IsInfinity(v) ? 0 : Math.Max(-8, Math.Min(8, v));

        // Stereo-linked, instantaneous peak control keeps directional level differences intact.
        internal void Apply(float[] samples, int frames, Mix target)
        {
            double targetWet = target.Bypass ? 0 : 1;
            double targetVolume = target.Volume / 100.0;
            for (int i = 0; i < frames * 2; i += 2)
            {
                if (untilUpdate-- <= 0)
                {
                    untilUpdate = 63;
                    if (steps != target.Steps || wind != target.Wind)
                    {
                        steps += Math.Sign(target.Steps - steps);
                        wind += Math.Sign(target.Wind - wind);
                        Filter.Configure(bands, rate, steps, wind);
                    }
                    if (peaks != target.Peaks)
                    {
                        peaks += Math.Sign(target.Peaks - peaks);
                        threshold = Math.Pow(10, (-6 - 0.18 * peaks) / 20);
                    }
                }
                double l = Clean(samples[i]), r = Clean(samples[i + 1]);
                double a = l, b = r;
                for (int j = 0; j < bands.Length; j++)
                {
                    a = bands[j].Tick(a, ref left[j]);
                    b = bands[j].Tick(b, ref right[j]);
                }

                double peak = Math.Max(Math.Abs(a), Math.Abs(b));
                double desired = peak > threshold ? 1 - (0.009 * peaks) * (1 - threshold / peak) : 1;
                gain = Math.Min(desired, gain + (1 - gain) * recovery);
                wet += (targetWet - wet) * smoothing;
                volume += (targetVolume - volume) * smoothing;
                if (Math.Abs(targetVolume - volume) < 1e-7) volume = targetVolume;
                if (Math.Abs(targetWet - wet) < 1e-7) wet = targetWet;
                l += (a * gain - l) * wet;
                r += (b * gain - r) * wet;
                double level = Math.Max(Math.Abs(l), Math.Abs(r));
                // Hold and recover the shared gain instead of clipping each transient sample.
                double limit = level > Ceiling ? Ceiling / level : 1;
                limiter = Math.Min(limit, limiter + (1 - limiter) * recovery);
                samples[i] = (float)(l * limiter * volume);
                samples[i + 1] = (float)(r * limiter * volume);
            }
        }
    }

    internal static class FieldTest
    {
        internal const int Rate = 48000;
        internal static float[] Load()
        {
            using (var stream = typeof(FieldTest).Assembly.GetManifestResourceStream("StepSignal.Field.wav"))
            using (var reader = new BinaryReader(stream))
            {
                // Embedded eight-second PCM16 stereo fixture, with a 44-byte RIFF header.
                stream.Position = 44;
                var audio = new float[Rate * 8 * 2];
                for (int i = 0; i < audio.Length; i++) audio[i] = reader.ReadInt16() / 32768f;
                return audio;
            }
        }
    }
}
