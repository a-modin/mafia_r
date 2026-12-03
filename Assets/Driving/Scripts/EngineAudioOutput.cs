using UnityEngine;

namespace Driving
{
    [DisallowMultipleComponent]
    internal sealed class EngineAudioOutput : MonoBehaviour
    {
        internal volatile EngineLoopMixer mixer;

        void OnAudioFilterRead(float[] data, int channels)
        {
            // Render at the DSP clock. The carrier contains the source's channel gains.
            mixer?.Render(data, channels, true);
        }
    }
}
