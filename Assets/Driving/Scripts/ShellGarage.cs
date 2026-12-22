using UnityEngine;

namespace Driving
{
    [DisallowMultipleComponent]
    internal sealed class ShellGarage : MonoBehaviour
    {
        internal const float DefaultWear = .25f;
        [SerializeField] internal MeshRenderer steel;
        MaterialPropertyBlock block;
        internal float Wear { get; private set; } = DefaultWear;

        internal void SetWear(float value)
        {
            Wear = Mathf.Clamp01(value);
            block ??= new MaterialPropertyBlock();
            steel.GetPropertyBlock(block);
            block.SetFloat("_Wear", Wear);
            steel.SetPropertyBlock(block);
        }

        internal bool DrawWear(GUIStyle label, out float value)
        {
            GUILayout.Label($"Износ и ржавчина · {Wear:P0}", label);
            value = GUILayout.HorizontalSlider(Wear, 0, 1);
            return !Mathf.Approximately(value, Wear);
        }

        // Envelope of the outer ribs at 10 cm intervals along the curved lid, starting at z = .4 m.
        static readonly float[] Lid = {
            1.800f, 1.789f, 1.774f, 1.761f, 1.745f, 1.723f, 1.697f, 1.668f,
            1.634f, 1.595f, 1.552f, 1.501f, 1.439f, 1.368f, 1.291f, 1.189f, 1.074f
        };

        internal static float RoofHeight(float z)
        {
            if (z < -.59f)
            {
                float slope = 1.972f + .427f*z;
                return Mathf.Lerp(slope, 1.805f, Mathf.SmoothStep(0, 1, (z + .76f)/.17f));
            }
            float sample = Mathf.Clamp((z - .4f)*10, 0, Lid.Length - 1);
            int i = Mathf.Min((int)sample, Lid.Length - 2);
            return Mathf.Lerp(Lid[i], Lid[i+1], sample-i);
        }
    }
}
