using UnityEngine;

namespace Driving
{
    [DisallowMultipleComponent, RequireComponent(typeof(SnowFootprints))]
    public sealed class FootstepAudio : MonoBehaviour
    {
        internal enum Surface { None, Packed, Loose }
        WalkingPlayer walker;
        SnowFootprints footprints;
        AudioSource source;
        static AudioClip[] packed, loose;
        int lastPacked = -1, lastLoose = -1;
        [Range(0f, 1f)] public float volume = .6f;

        void OnEnable()
        {
            walker = GetComponent<WalkingPlayer>();
            footprints = GetComponent<SnowFootprints>();
            footprints.FootPlanted += PlayStep;
        }
        void OnDisable()
        {
            if (footprints) footprints.FootPlanted -= PlayStep;
            if (source) source.Stop();
        }
        internal static Surface SurfaceAt(DeformableSnow snow, Vector3 contact)
        {
            if (!snow || !DeformableSnow.Covers(contact)) return Surface.None;
            float depth = snow.FootstepDepthAt(contact);
            if (depth < .006f) return Surface.None;
            return depth < .055f ? Surface.Packed : Surface.Loose;
        }
        void PlayStep(Vector3 contact)
        {
            if (!Application.isPlaying || SceneModeSwitch.IsPaused || !walker || !walker.IsWalking ||
                walker.ControlsLocked || walker.IsFallen || !walker.controller ||
                !walker.controller.enabled || !walker.controller.isGrounded || walker.MovementAmount <= .01f)
                return;
            var surface = SurfaceAt(DeformableSnow.Active, contact);
            if (surface == Surface.None) return;
            var clips = surface == Surface.Loose
                ? loose ??= Resources.LoadAll<AudioClip>("SnowFootsteps/Loose")
                : packed ??= Resources.LoadAll<AudioClip>("SnowFootsteps/Packed");
            if (clips.Length == 0) return;
            ref int last = ref (surface == Surface.Loose ? ref lastLoose : ref lastPacked);
            int index = NextTake(clips.Length, last);
            last = index;
            if (!source)
            {
                var emitter = new GameObject("Footstep audio");
                emitter.transform.SetParent(transform, false);
                source = emitter.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 1f;
                source.dopplerLevel = 0f;
                source.minDistance = 8f;
                source.maxDistance = 55f;
                source.rolloffMode = AudioRolloffMode.Linear;
            }
            source.transform.position = contact;
            source.pitch = Random.Range(.97f, 1.03f);
            source.PlayOneShot(clips[index], volume * (walker.IsRunning ? 1f : .78f));
        }
        internal static int NextTake(int count, int last)
        {
            int index = Random.Range(0, last >= 0 && count > 1 ? count - 1 : count);
            return count > 1 && last >= 0 && index >= last ? index + 1 : index;
        }
        void LateUpdate()
        {
            if (source && (SceneModeSwitch.IsPaused || !walker || !walker.IsWalking ||
                walker.ControlsLocked || walker.IsFallen)) source.Stop();
        }
    }
}
