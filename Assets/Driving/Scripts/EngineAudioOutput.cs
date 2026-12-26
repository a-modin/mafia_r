using UnityEngine;

namespace Driving
{
    [DisallowMultipleComponent]
    internal sealed class EngineAudioOutput : MonoBehaviour
    {
        internal volatile EngineLoopMixer mixer;

        internal static AudioClip CreateCarrier(int rate)
        {
            var samples = new float[1024];
            System.Array.Fill(samples, 1f);
            var clip = AudioClip.Create("Engine RPM and load", samples.Length, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        void OnAudioFilterRead(float[] data, int channels)
        {
            // Render at the DSP clock. The carrier contains the source's channel gains.
            mixer?.Render(data, channels, true);
        }
    }
}
