using System;
using UnityEngine;

namespace Driving
{
    public sealed class EngineSoundBank : ScriptableObject
    {
        [SerializeField] float[] rpms, loads;
        [SerializeField] AudioClip[] loops;
        float[][] samples;
        internal float Idle => rpms[0];
        internal float Limit => rpms[^1];
        internal int Count => loops.Length;
        internal AudioClip Loop(int i) => loops[i];
        internal string LoopTitle(int i) => $"{rpms[i / loads.Length]} об/мин  ·  {loads[i % loads.Length] * 100:0}%";

        internal EngineLoopMixer CreateMixer()
        {
            if (samples == null)
            {
                var decoded = new float[loops.Length][];
                for (int i = 0; i < loops.Length; i++)
                {
                    var clip = loops[i];
                    decoded[i] = new float[clip.samples];
                    if (clip.channels != 1 || clip.frequency != EngineLoopMixer.SampleRate ||
                        !clip.GetData(decoded[i], 0))
                        throw new InvalidOperationException("Cannot decode mono engine loop: " + clip.name);
                }
                samples = decoded;
            }
            return new EngineLoopMixer(rpms, loads, samples);
        }
    }
}
