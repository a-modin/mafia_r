using System;

namespace Driving
{
    // Audio-thread mixer. Each recording contains whole four-stroke cycles.
    // A common crank angle keeps exhaust pulses aligned as the throttle moves.
    internal sealed class EngineLoopMixer
    {
        public const int SampleRate = 48000;
        const int Block = 32;
        readonly float[] rpms, loads;
        readonly float[][] samples;
        readonly int[] cycleCounts;
        volatile float targetRpm, targetLoad;
        volatile float targetPitch = 1f;
        float pitch = 1f;

        // Only the phase advance changes. Choose recordings by actual RPM and load.
        internal void SetRadialSpeed(float approaching)
        {
            const float soundSpeed = 343f;
            targetPitch = Math.Abs(approaching) <= 100f ? soundSpeed / (soundSpeed - approaching) : 1f;
        }
        internal volatile int outputRate = SampleRate;
        float rpm, load;
        double cycles;

        public EngineLoopMixer(float[] rpms, float[] loads, float[][] samples)
        {
            this.rpms = rpms;
            this.loads = loads;
            this.samples = samples;
            cycleCounts = new int[samples.Length];
            for (int i = 0; i < samples.Length; i++)
                cycleCounts[i] = Math.Max(1, (int)Math.Round(samples[i].Length * (double)rpms[i / loads.Length] / (120 * SampleRate)));
            targetRpm = rpm = rpms[0];
        }

        public void SetControls(float engineRpm, float throttle)
        {
            targetRpm = Math.Max(rpms[0], Math.Min(rpms[rpms.Length - 1], engineRpm));
            targetLoad = Math.Max(0, Math.Min(1, throttle));
        }

        static int Lower(float[] grid, float value)
        {
            int i = 0;
            while (i + 2 < grid.Length && value >= grid[i + 1]) i++;
            return i;
        }

        static float Fraction(float value, float lo, float hi) =>
            Math.Max(0, Math.Min(1, (value - lo) / (hi - lo)));

        struct Cursor
        {
            public float[] data;
            public double position, step;
            public float Read()
            {
                int i = (int)position;
                int j = i + 1 == data.Length ? 0 : i + 1;
                float sample = data[i] + (data[j] - data[i]) * (float)(position - i);
                position += step;
                if (position >= data.Length) position -= data.Length;
                return sample;
            }
        }

        Cursor At(int i, double cycleStep)
        {
            double size = (double)samples[i].Length / cycleCounts[i];
            return new Cursor { data = samples[i], position = ((cycles % cycleCounts[i]) * size) % samples[i].Length,
                step = cycleStep * size };
        }

        public void Render(float[] output) => Render(output, 1, false);

        internal void Render(float[] output, int channels, bool applyChannelGains)
        {
            int frames = output.Length / channels;
            int rate = outputRate;
            for (int offset = 0; offset < frames; offset += Block)
            {
                int count = Math.Min(Block, frames - offset);
                float nextRpm = rpm + (targetRpm - rpm) * (count / (rate * .025f + count));
                float nextLoad = load + (targetLoad - load) * (count / (rate * .045f + count));
                int row = Lower(rpms, rpm), column = Lower(loads, load);
                int index = row * loads.Length + column;
                pitch += (targetPitch - pitch) * (count / (rate * .05f + count));
                double step = (rpm + nextRpm) * (double)pitch / (240.0 * rate);
                var a = At(index, step);
                var b = At(index + 1, step);
                var c = At(index + loads.Length, step);
                var d = At(index + loads.Length + 1, step);
                float x = Fraction(rpm, rpms[row], rpms[row + 1]);
                float y = Fraction(load, loads[column], loads[column + 1]);
                float dx = (Fraction(nextRpm, rpms[row], rpms[row + 1]) - x) / count;
                float dy = (Fraction(nextLoad, loads[column], loads[column + 1]) - y) / count;
                // The capture engine levels its output. Restore a modest difference
                // between closed-throttle exhaust and the same RPM under power.
                float gain = .58f + .42f * load;
                float dg = .42f * (nextLoad - load) / count;
                for (int j = 0; j < count; j++, x += dx, y += dy)
                {
                    float low = a.Read() * (1 - y) + b.Read() * y;
                    float high = c.Read() * (1 - y) + d.Read() * y;
                    float sample = (low * (1 - x) + high * x) * gain;
                    int frame = (offset + j) * channels;
                    for (int ch = 0; ch < channels; ch++)
                        output[frame + ch] = applyChannelGains ? output[frame + ch] * sample : sample;
                    gain += dg;
                }
                cycles += step * count;
                rpm = nextRpm;
                load = nextLoad;
            }
        }
    }
}
