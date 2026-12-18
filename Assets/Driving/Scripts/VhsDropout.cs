using UnityEngine;

namespace Driving
{
    [RequireComponent(typeof(Camera)), DisallowMultipleComponent]
    public sealed class VhsDropout : MonoBehaviour
    {
        internal enum Style { Freeze, SignalLoss, Shutdown, Rewind }
        internal const float Duration = 3f;
        static readonly int Tape = Shader.PropertyToID("_Tape");
        static readonly int Still = Shader.PropertyToID("_Still");
        Material material;
        RenderTexture still;
        Style style;
        float elapsed, seed;
        bool preview;

        internal void Play(float variation, bool preview = false, Style style = Style.Rewind)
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
            ReleaseStill();
            this.style = style;
            this.preview = preview;
            seed = variation;
            elapsed = 0;
            enabled = true;
        }

        // Only an explicit preview on a paused frame runs on the real-time clock.
        void Update() => Advance(preview ? Time.unscaledDeltaTime : Time.deltaTime);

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
            // Let the impact play out before holding a single frame. The live frame
            // stays available to dissolve back to gameplay without pausing physics.
            if (style == Style.Freeze)
            {
                if (elapsed >= .65f && !still)
                {
                    still = RenderTexture.GetTemporary(source.width, source.height, 0, source.format);
                    Graphics.Blit(source, still);
                }
                material.SetTexture(Still, still ? still : source);
            }
            material.SetVector(Tape, new Vector4(elapsed / Duration, seed, Mathf.Floor(elapsed * 50f), (int)style));
            Graphics.Blit(source, destination, material);
        }

        void ReleaseStill()
        {
            if (material) material.SetTexture(Still, null);
            if (!still) return;
            RenderTexture.ReleaseTemporary(still);
            still = null;
        }

        // A parked scene should resume with a clean picture.
        void OnDisable()
        {
            ReleaseStill();
            if (!gameObject.activeInHierarchy) enabled = false;
        }

        void OnDestroy()
        {
            ReleaseStill();
            if (!material) return;
            if (Application.isPlaying) Destroy(material);
            else DestroyImmediate(material);
        }
    }
}
