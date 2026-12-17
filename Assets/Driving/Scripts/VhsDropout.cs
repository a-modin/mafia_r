using UnityEngine;

namespace Driving
{
    [RequireComponent(typeof(Camera)), DisallowMultipleComponent]
    public sealed class VhsDropout : MonoBehaviour
    {
        internal const float Duration = 3f;
        static readonly int Tape = Shader.PropertyToID("_Tape");
        Material material;
        float elapsed, seed;

        internal void Play(float variation)
        {
            if (!material)
            {
                var shader = Resources.Load<Shader>("VhsDropout");
                if (!shader || !shader.isSupported)
                {
                    enabled = false;
                    return;
                }
                material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            }
            seed = variation;
            elapsed = 0;
            enabled = true;
        }

        void Update() => Advance(Time.deltaTime);

        internal void Advance(float seconds)
        {
            elapsed += seconds;
            // Leave the camera's normal render path untouched between dropouts.
            if (elapsed >= Duration) enabled = false;
        }

        internal void OnRenderImage(RenderTexture source, RenderTexture destination)
        {
            if (!material)
            {
                Graphics.Blit(source, destination);
                return;
            }
            material.SetVector(Tape, new Vector4(elapsed / Duration, seed, Mathf.Floor(elapsed * 50f), 0));
            Graphics.Blit(source, destination, material);
        }

        // A parked scene should resume with a clean picture.
        void OnDisable()
        {
            if (!gameObject.activeInHierarchy) enabled = false;
        }

        void OnDestroy()
        {
            if (!material) return;
            if (Application.isPlaying) Destroy(material);
            else DestroyImmediate(material);
        }
    }
}
