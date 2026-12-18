using UnityEngine;

namespace Driving
{
    [DefaultExecutionOrder(160)] // Observe normal foot plants after SnowFootprints.
    [DisallowMultipleComponent, RequireComponent(typeof(SnowFootprints))]
    public sealed class FootstepAudio : MonoBehaviour
    {
        internal enum Surface { None, Packed, Loose, Asphalt }
        WalkingPlayer walker;
        SnowFootprints footprints;
        // Keep overlapping tails at their original ground contacts as the hero moves.
        readonly AudioSource[] voices = new AudioSource[6];
        readonly Vector3[] contacts = new Vector3[6];
        int nextVoice;
        bool moving;
        Vector3 lastStepPosition;
        float suppressPlantUntil;
        static AudioClip[] packed, loose, snowTakes, asphalt;
        AudioClip[] previousBank;
        int lastTake = -1;
        [Range(0f, 1f)] public float volume = .04f;
        [Range(0f, 1000f)] public float delayMs = 370f;
        bool playerControlled;

        internal void UsePlayerRange()
        {
            playerControlled = true;
            delayMs = GameAudio.StepDelay;
            foreach (var voice in voices)
                if (voice) SetRange(voice);
        }

        void SetRange(AudioSource source)
        {
            // The default overhead listener is about 32 m from the player's feet.
            source.maxDistance = playerControlled ? 75f : 24f;
            source.minDistance = playerControlled ? 12f : 2f;
        }

        void OnEnable()
        {
            walker = GetComponent<WalkingPlayer>();
            footprints = GetComponent<SnowFootprints>();
            asphalt ??= Resources.LoadAll<AudioClip>("AsphaltSteps");
            snowTakes ??= Resources.LoadAll<AudioClip>("SnowTakes");
            if (snowTakes.Length == 0)
            {
                loose ??= Resources.LoadAll<AudioClip>("SnowFootsteps/Loose");
                packed ??= Resources.LoadAll<AudioClip>("SnowFootsteps/Packed");
            }
            if (!voices[0]) CreateVoice(0);
            footprints.FootPlanted += PlayStep;
        }
        void OnDisable()
        {
            if (footprints) footprints.FootPlanted -= PlayStep;
            StopSteps();
        }
        internal static Surface SurfaceAt(DeformableSnow snow, Vector3 contact)
        {
            if (!snow || (!snow.IsStreetGround && !DeformableSnow.Covers(contact))) return Surface.None;
            float depth = snow.FootstepDepthAt(contact);
            if (depth < .006f) return Surface.Asphalt;
            return depth < .055f ? Surface.Packed : Surface.Loose;
        }
        void CreateVoice(int voice)
        {
            var emitter = new GameObject("Footstep audio");
            emitter.transform.SetParent(transform, false);
            var source = voices[voice] = emitter.AddComponent<AudioSource>();
            GameAudio.Route(source, SoundGroup.Steps);
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            SetRange(source);
            source.rolloffMode = AudioRolloffMode.Linear;
            var lowPass = emitter.AddComponent<AudioLowPassFilter>();
            lowPass.cutoffFrequency = 850f;
            lowPass.lowpassResonanceQ = 1f;
        }
        void PlayStep(Vector3 contact)
        {
            if (Time.time < suppressPlantUntil || !Application.isPlaying || SceneModeSwitch.IsPaused || !walker || !walker.IsWalking ||
                walker.ControlsLocked || walker.IsFallen || !walker.controller ||
                !walker.controller.enabled || !walker.controller.isGrounded || walker.MovementAmount <= .01f)
                return;
            var surface = SurfaceAt(footprints.Ground, contact);
            if (surface == Surface.None) return;
            var clips = surface == Surface.Asphalt ? asphalt :
                snowTakes.Length > 0 ? snowTakes : surface == Surface.Loose ? loose : packed;
            if (clips.Length == 0) return;
            int index = NextTake(clips.Length, clips == previousBank ? lastTake : -1);
            previousBank = clips;
            lastTake = index;
            int voice = nextVoice;
            nextVoice = (nextVoice + 1) % voices.Length;
            if (!voices[voice]) CreateVoice(voice);
            var source = voices[voice];
            source.Stop();
            source.transform.position = contacts[voice] = contact;
            source.pitch = Random.Range(.97f, 1.03f);
            source.clip = clips[index];
            source.volume = volume * (walker.IsRunning ? 1f : .78f) * (surface == Surface.Asphalt ? .75f : 1f);
            source.PlayDelayed(delayMs * .001f);
            lastStepPosition = transform.position;
            moving = true;
        }
        internal static int NextTake(int count, int last)
        {
            int index = Random.Range(0, last >= 0 && count > 1 ? count - 1 : count);
            return count > 1 && last >= 0 && index >= last ? index + 1 : index;
        }
        void StopSteps()
        {
            moving = false;
            suppressPlantUntil = 0;
            foreach (var voice in voices)
                if (voice && voice.clip)
                {
                    voice.Stop();
                    voice.clip = null;
                }
        }
        void LateUpdate()
        {
            if (SceneModeSwitch.IsPaused || !walker || !walker.IsWalking ||
                walker.ControlsLocked || walker.IsFallen)
            {
                StopSteps();
                return;
            }
            // Some animation poses keep both soles below the lift threshold. Allow
            // a full stride for real plant events before falling back to travel.
            var controller = walker.controller;
            if (!footprints.isActiveAndEnabled || !controller || !controller.enabled ||
                !controller.isGrounded || walker.MovementAmount <= .01f)
                moving = false;
            else if (walker.GroundVelocity.sqrMagnitude > .0025f)
            {
                var delta = transform.position - lastStepPosition;
                delta.y = 0;
                float stride = walker.IsRunning ? 1.55f : .8f;
                if (!moving || (playerControlled && delta.sqrMagnitude >= stride * stride && delta.sqrMagnitude <= 4f))
                    TryGroundStep(controller);
                else if (delta.sqrMagnitude > 4f) lastStepPosition = transform.position;
            }
            for (int i = 0; i < voices.Length; i++)
                if (voices[i] && voices[i].clip) voices[i].transform.position = contacts[i];
        }

        void TryGroundStep(CharacterController controller)
        {
            var bounds = controller.bounds;
            var origin = new Vector3(bounds.center.x, bounds.min.y + .25f, bounds.center.z);
            if (!Physics.Raycast(origin, Vector3.down, out var hit, .55f, ~0, QueryTriggerInteraction.Ignore)
                || hit.normal.y <= .7f || hit.transform.IsChildOf(transform)) return;
            if (footprints.StreetSnow && !footprints.OnGround(hit)) return;
            int before = nextVoice;
            PlayStep(hit.point);
            if (nextVoice != before) suppressPlantUntil = Time.time + .11f;
        }
    }
}
