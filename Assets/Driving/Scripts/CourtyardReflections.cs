using UnityEngine;

namespace Driving
{
    // A few separate outdoor paths. Only the direct signal goes into the delay
    // line, so the last reflection dies out without a reverberant tail.
    [DisallowMultipleComponent, DefaultExecutionOrder(200)]
    internal sealed class CourtyardReflections : MonoBehaviour
    {
        // Measure from the camera to the emitter, not from the player or the
        // source's minDistance (some clips have a deliberately long plateau).
        internal static float Perspective(Vector3 offset)
        {
            float far = Mathf.InverseLerp(5f, 45f, offset.magnitude);
            float above = Mathf.InverseLerp(5f, 23f, offset.y);
            return Mathf.SmoothStep(0f, 1f, Mathf.Lerp(far, 1f, .75f * above));
        }

        internal static float Gain(float amount) => Mathf.Pow(.12f, amount);
        internal static float Cutoff(float amount) => 22000f * Mathf.Pow(.043f, amount);

        AudioSource source;
        int rate;
        float obstruction;
        static RaycastHit[] hits = new RaycastHit[16];
        // Apply gain after synthesis, independently of throttle, ignition
        // fades, one-shot volumes and the player's mixer settings.
        volatile float gain = 1f, smoothing = 1f;
        readonly float[] filtered = new float[8];

        internal const bool DefaultBypass = true;
        static volatile bool bypassed = DefaultBypass;
        internal static bool Bypassed
        {
            get => bypassed;
            set
            {
                if (bypassed == value) return;
                bypassed = value;
                // Only scan when switching. Keep playing loops and one-shots
                // at their current playheads, even if they started in bypass.
                foreach (var effect in FindObjectsByType<CourtyardReflections>(
                    FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (value) effect.enabled = false;
                    else if (!effect.source || effect.source.isPlaying || AudioListener.pause)
                        effect.Activate(true);
                }
            }
        }

        internal static void Begin(AudioSource emitter, bool overlap)
        {
            if (!emitter.TryGetComponent<CourtyardReflections>(out var effect))
            {
                effect = emitter.gameObject.AddComponent<CourtyardReflections>();
                effect.source = emitter;
            }
            if (bypassed) effect.enabled = false;
            else effect.Activate(!overlap || !emitter.isPlaying);
        }

        void Activate(bool clear)
        {
            if (history == null) Prepare(AudioSettings.outputSampleRate);
            if (clear) ResetHistory();
            if (source) FollowCamera(1f);
            enabled = true;
        }

        void LateUpdate()
        {
            // GunfireCry updates its own native band-pass alongside this effect.
            if (!source || AudioListener.pause) return;
            if (!source.isPlaying)
            {
                enabled = false;
                return;
            }
            if (!source.isVirtual && source.volume > 0f)
                FollowCamera(1f - Mathf.Exp(-20f * Time.unscaledDeltaTime));
        }

        void FollowCamera(float blend)
        {
            var camera = Camera.main;
            SetPerspective(camera ? camera.transform.position : transform.position, blend);
        }

        static bool HouseBetween(Vector3 origin, Vector3 offset)
        {
            float distance = offset.magnitude;
            if (distance < .01f) return false;
            // A car or a pedestrian may be closer than the facade. Check all
            // hits along the finite 3D path, including past a full hit buffer.
            while (true)
            {
                int count = Physics.RaycastNonAlloc(origin, offset / distance, hits, distance,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                {
                    if (hits[i].collider is not BoxCollider wall) continue;
                    // The generated shell is a direct child of the workshop.
                    // Doors and benches have their own colliders below it.
                    var parent = wall.transform.parent;
                    if (parent && parent.TryGetComponent<KhrushchevkaWorkshop>(out _)) return true;
                }
                if (count < hits.Length) return false;
                System.Array.Resize(ref hits, hits.Length * 2);
            }
        }

        internal float SetPerspective(Vector3 listener, float blend, bool nativeDistanceFilter = false)
        {
            Vector3 origin = transform.position;
            Vector3 offset = listener - origin;
            float amount = Mathf.Lerp(mix, Perspective(offset), blend);
            obstruction = Mathf.Lerp(obstruction, HouseBetween(origin, offset) ? 1f : 0f, blend);

            // Keep the existing distance response on a clear path. Behind a
            // house leave mainly the low frequencies that carry around corners.
            gain = (nativeDistanceFilter ? 1f : Gain(amount)) * Mathf.Pow(.22f, obstruction);
            float pole = nativeDistanceFilter ? 0f : Mathf.Exp(-2f * Mathf.PI * Cutoff(amount) / rate) * amount;
            float muffled = Mathf.Exp(-2f * Mathf.PI * 480f / rate);
            smoothing = 1f - Mathf.Lerp(pole, muffled, obstruction);
            mix = amount;
            return amount;
        }

        internal volatile float mix;
        volatile bool reset;
        float[] history;
        int cursor;
        int sill, opposite, side, corner, rear, block;

        internal void Prepare(int sampleRate)
        {
            rate = sampleRate;
            // Extra travel times in seconds, independent of the output device.
            sill = Mathf.RoundToInt(.007f * sampleRate);
            opposite = Mathf.RoundToInt(.023f * sampleRate);
            side = Mathf.RoundToInt(.037f * sampleRate);
            corner = Mathf.RoundToInt(.053f * sampleRate);
            rear = Mathf.RoundToInt(.079f * sampleRate);
            block = Mathf.RoundToInt(.109f * sampleRate);
            history = new float[block + 1];
        }

        internal void ResetHistory() => reset = true;

        float Read(int delay)
        {
            int index = cursor - delay;
            return history[index < 0 ? index + history.Length : index];
        }

        internal void OnAudioFilterRead(float[] data, int channels)
        {
            if (bypassed || history == null) return;
            if (reset)
            {
                reset = false;
                System.Array.Clear(history, 0, history.Length);
                System.Array.Clear(filtered, 0, filtered.Length);
            }

            float wet = mix, level = gain, alpha = smoothing;
            bool filter = alpha < 1f && channels <= filtered.Length;
            for (int i = 0; i < data.Length; i += channels)
            {
                float mono = 0f;
                for (int c = 0; c < channels; c++)
                {
                    if (filter)
                    {
                        filtered[c] += alpha * (data[i + c] - filtered[c]);
                        data[i + c] = filtered[c];
                    }
                    mono += data[i + c];
                }
                history[cursor] = mono / channels;
                // Keep the original 3D direction. Side walls return sound
                // from slightly different bearings on stereo output.
                float centre = .2f * Read(sill) + .28f * Read(opposite);
                float left = .30f * Read(side) + .18f * Read(rear);
                float right = .23f * Read(corner) + .13f * Read(block);
                float common = wet * (centre + left + right);
                float width = channels == 2 ? wet * .45f * (left - right) : 0f;
                for (int c = 0; c < channels; c++)
                    data[i + c] = level * (data[i + c] + common + (c == 0 ? width : -width));
                if (++cursor == history.Length) cursor = 0;
            }
        }
    }
}
