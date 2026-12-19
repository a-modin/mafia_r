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
        bool preview, defeat;

        internal void Play(float variation, bool preview = false, Style style = Style.Rewind, bool defeat = false)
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
            this.defeat = defeat;
            seed = variation;
            elapsed = 0;
            enabled = true;
        }

        void Update()
        {
            // SceneModeSwitch drives the defeat effect on its reload timer.
            if (!defeat) Advance(preview ? Time.unscaledDeltaTime : Time.deltaTime);
        }

        internal void Advance(float seconds)
        {
            elapsed += seconds;
            // Leave the camera's normal render path untouched between dropouts.
            if (!defeat && elapsed >= Duration) enabled = false;
        }

        internal void OnRenderImage(RenderTexture source, RenderTexture destination)
        {
            if (!material)
            {
                Graphics.Blit(source, destination);
                return;
            }
            // Only the manual preview captures a still. Death filters each live frame.
            if (style == Style.Freeze)
            {
                if (!defeat && elapsed >= .65f && !still)
                {
                    still = RenderTexture.GetTemporary(source.width, source.height, 0, source.format);
                    Graphics.Blit(source, still);
                }
                material.SetTexture(Still, still ? still : source);
            }
            // A preview dissolves back to live video at 84%. Keep the VHS filter active throughout the fall.
            float progress = defeat ? Mathf.Min(.84f, elapsed / Duration) : elapsed / Duration;
            material.SetVector(Tape, new Vector4(progress, seed, Mathf.Floor(elapsed * 50f), (int)style));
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
