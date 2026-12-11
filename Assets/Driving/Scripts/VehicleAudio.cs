using UnityEngine;
namespace Driving
{
    [DisallowMultipleComponent]
    public sealed class VehicleAudio : MonoBehaviour
    {
        public VehicleController vehicle;
        public AudioSource idleEngine;
        public AudioSource loadedEngine;
        public EngineSoundBank engineBank;
        EngineLoopMixer mixer;
        EngineAudioOutput engineOutput;
        AudioClip engineStream, originalClip;
        AudioSource engineStart;
        AudioSource collisionSource, carBodyImpactSource, headlightBreakSource;
        static AudioClip[] lightCollisions, heavyCollisions, headlightBreaks;
        static AudioClip[] lightCarBodyImpacts, heavyCarBodyImpacts;
        int lastLightCollision = -1, lastHeavyCollision = -1, lastCollisionBand;
        int lastHeadlightBreak = -1;
        float nextCollisionAt;
        const float MinimumCollisionSpeed = 1.25f, HeavyCollisionSpeed = 8f;
        internal const float GroundNormalLimit = .75f;
        static AudioClip engineStartClip;
        const float IgnitionGain = 1.15f;
        const float IgnitionCatch = .53f;
        const float EngineRange = 75f;
        // Keys are fractions of maxDistance. The overhead camera normally sits about 30 m away.
        static readonly AnimationCurve EngineGain = new AnimationCurve(
            new Keyframe(0f, 1f), new Keyframe(3f / EngineRange, 1f),
            new Keyframe(30f / EngineRange, .45f, -1.15f, -1.15f), new Keyframe(1f, 0f));
        // Unity stores the cutoff as a fraction of the 10..22000 Hz range.
        static readonly AnimationCurve EngineCutoff = new AnimationCurve(
            new Keyframe(0f, 1f), new Keyframe(3f / EngineRange, 1f),
            new Keyframe(30f / EngineRange, (4500f - 10f) / 21990f, -.45f, -.45f),
            new Keyframe(1f, (1600f - 10f) / 21990f));
        bool IsZhiguli => TryGetComponent<VehicleInteractions>(out var controls) && controls.useZhiguliDrivingPose;
        public AudioSource tireSlip;
        public AudioSource brakeFriction;
        [Range(0,1)] public float engineVolume=0.38f;
        [Range(0,1)] public float tireVolume=0f;
        [Range(0,1)] public float brakeVolume=0f;
        [Min(0)] public float slipThreshold=0.18f;
        public float PlayEngineStart()
        {
            if (!Application.isPlaying || !isActiveAndEnabled || !IsZhiguli) return 0f;
            if (!engineStartClip) engineStartClip = Resources.Load<AudioClip>("VAZ2107EngineStart");
            if (!engineStartClip) return 0f;
            if (!engineStart)
            {
                var sound = new GameObject("Engine start audio");
                var engineSource = mixer != null ? loadedEngine : idleEngine;
                if (!engineSource) engineSource = loadedEngine;
                sound.transform.SetParent(engineSource ? engineSource.transform : transform, false);
                engineStart = sound.AddComponent<AudioSource>();
                engineStart.playOnAwake = false;
                if (engineSource) engineStart.outputAudioMixerGroup = engineSource.outputAudioMixerGroup;
                ApplyEngineDistance(engineStart);
                engineStart.clip = engineStartClip;
            }
            if (loadedEngine) loadedEngine.volume = 0f;
            if (idleEngine) idleEngine.volume = 0f;
            engineStart.volume = engineVolume * IgnitionGain;
            engineStart.Play();
            return engineStartClip.length * IgnitionCatch;
        }
        public void StopEngineStart()
        {
            if (engineStart) engineStart.Stop();
        }
        internal static int ClassifyCollision(float speed, Vector3 normal)
        {
            if (Mathf.Abs(normal.y) > GroundNormalLimit || !(speed >= MinimumCollisionSpeed))
                return 0;
            return speed >= HeavyCollisionSpeed ? 2 : 1;
        }
        internal void PlayCollision(float speed, Vector3 point, Vector3 normal, Rigidbody otherBody)
        {
            if (!Application.isPlaying || !isActiveAndEnabled || SceneModeSwitch.IsPaused || !IsZhiguli)
                return;
            int band = ClassifyCollision(speed, normal);
            if (band == 0 || (Time.time < nextCollisionAt && band <= lastCollisionBand))
                return;
            // Both bodies get a callback when two Zhigulis collide. Play the shared hit once.
            if (otherBody && otherBody.TryGetComponent<VehicleAudio>(out var otherAudio) &&
                otherAudio.isActiveAndEnabled && otherAudio.IsZhiguli &&
                otherBody.TryGetComponent<VehicleDamage>(out var otherDamage) && otherDamage.isActiveAndEnabled &&
                otherAudio.GetInstanceID() < GetInstanceID())
                return;

            bool heavy = band == 2;
            var clips = heavy
                ? heavyCollisions ??= Resources.LoadAll<AudioClip>("VAZ2107Impacts/Heavy")
                : lightCollisions ??= Resources.LoadAll<AudioClip>("VAZ2107Impacts/Light");
            if (clips.Length == 0) return;
            ref int last = ref (heavy ? ref lastHeavyCollision : ref lastLightCollision);
            int index = Random.Range(0, last >= 0 ? Mathf.Max(1, clips.Length - 1) : clips.Length);
            if (last >= 0 && clips.Length > 1 && index >= last) index++;
            last = index;
            lastCollisionBand = band;
            nextCollisionAt = Time.time + .12f;

            if (!collisionSource) collisionSource = CreateImpactSource("Collision audio");
            collisionSource.transform.position = point;
            float gain = heavy
                ? Mathf.Lerp(.67f, .94f, Mathf.InverseLerp(HeavyCollisionSpeed, 18f, speed))
                : Mathf.Lerp(.28f, .68f, Mathf.InverseLerp(MinimumCollisionSpeed, HeavyCollisionSpeed, speed));
            collisionSource.clip = clips[index];
            collisionSource.volume = gain;
            collisionSource.Play();

            if (otherBody && otherBody.TryGetComponent<VehicleController>(out _))
                PlayCarBodyImpact(point, heavy, index, gain);
        }
        void PlayCarBodyImpact(Vector3 point, bool heavy, int take, float gain)
        {
            var clips = heavy
                ? heavyCarBodyImpacts ??= Resources.LoadAll<AudioClip>("VAZ2107Impacts/CarBody/Heavy")
                : lightCarBodyImpacts ??= Resources.LoadAll<AudioClip>("VAZ2107Impacts/CarBody/Light");
            if (clips.Length == 0) return;
            if (!carBodyImpactSource) carBodyImpactSource = CreateImpactSource("Car body impact audio");
            carBodyImpactSource.transform.position = point;
            carBodyImpactSource.clip = clips[take % clips.Length];
            carBodyImpactSource.volume = gain * (heavy ? .49f : .40f);
            carBodyImpactSource.Play();
        }
        internal void PlayHeadlightBreak(Vector3 point, int newBrokenHeadlights)
        {
            if (!Application.isPlaying || !isActiveAndEnabled || SceneModeSwitch.IsPaused || !IsZhiguli)
                return;
            headlightBreaks ??= Resources.LoadAll<AudioClip>("VAZ2107Impacts/Headlight");
            if (headlightBreaks.Length == 0) return;
            int index = Random.Range(0, lastHeadlightBreak >= 0 && headlightBreaks.Length > 1
                ? headlightBreaks.Length - 1 : headlightBreaks.Length);
            if (lastHeadlightBreak >= 0 && headlightBreaks.Length > 1 && index >= lastHeadlightBreak) index++;
            lastHeadlightBreak = index;
            if (!headlightBreakSource) headlightBreakSource = CreateImpactSource("Headlight break audio");
            headlightBreakSource.transform.position = point;
            headlightBreakSource.volume = newBrokenHeadlights > 1 ? .58f : .48f;
            headlightBreakSource.clip = headlightBreaks[index];
            headlightBreakSource.Play();
        }
        AudioSource CreateImpactSource(string sourceName)
        {
            var emitter = new GameObject(sourceName);
            emitter.transform.SetParent(transform, false);
            var source = emitter.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.minDistance = 8f;
            source.maxDistance = 75f;
            source.rolloffMode = AudioRolloffMode.Linear;
            return source;
        }
        void OnEnable()
        {
            if (engineBank && loadedEngine)
            {
                if (idleEngine) idleEngine.Stop();
                originalClip = loadedEngine.clip;
                mixer = engineBank.CreateMixer();
                loadedEngine.Stop();
                SetOutputRate(false);
                AudioSettings.OnAudioConfigurationChanged += SetOutputRate;
                engineOutput = loadedEngine.GetComponent<EngineAudioOutput>();
                if (!engineOutput) engineOutput = loadedEngine.gameObject.AddComponent<EngineAudioOutput>();
                engineOutput.mixer = mixer;
                var carrier = new float[1024];
                System.Array.Fill(carrier, 1f);
                engineStream = AudioClip.Create("Engine RPM and load", carrier.Length, 1, mixer.outputRate, false);
                engineStream.SetData(carrier, 0);
                loadedEngine.clip = engineStream;
                loadedEngine.loop = true;
                loadedEngine.pitch = 1f;
                loadedEngine.volume = 0f;
            }
            else
            {
                StartLoop(idleEngine);
                StartLoop(loadedEngine);
            }
            StartLoop(tireSlip); StartLoop(brakeFriction);
            if (IsZhiguli)
            {
                // Attach after EngineAudioOutput so the filter receives the rendered engine signal.
                if (loadedEngine) ApplyEngineDistance(loadedEngine);
                if (mixer == null && idleEngine) ApplyEngineDistance(idleEngine);
            }
        }
        static void SetEngineRolloff(AudioSource source)
        {
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.minDistance = 3f;
            source.maxDistance = EngineRange;
            source.rolloffMode = AudioRolloffMode.Custom;
            source.SetCustomCurve(AudioSourceCurveType.CustomRolloff, EngineGain);
        }
        static void ApplyEngineDistance(AudioSource source)
        {
            SetEngineRolloff(source);
            if (!source.TryGetComponent<AudioLowPassFilter>(out var filter))
                filter = source.gameObject.AddComponent<AudioLowPassFilter>();
            filter.customCutoffCurve = EngineCutoff;
        }
        internal static void SetPerspective(AudioSource source, VehicleAudio audio, bool occupied)
        {
            if (audio && (source == audio.collisionSource || source == audio.carBodyImpactSource ||
                source == audio.headlightBreakSource)) return;
            if (audio && (source == audio.loadedEngine || source == audio.idleEngine || source == audio.engineStart)
                && audio.IsZhiguli)
            {
                SetEngineRolloff(source);
                return;
            }
            var interactions = source.GetComponentInParent<VehicleInteractions>();
            if (interactions && interactions.OwnsDoorAudio(source)) return;
            source.spatialBlend = occupied ? 0f : 1f;
            source.minDistance = 12f;
            source.maxDistance = 75f;
            source.rolloffMode = AudioRolloffMode.Linear;
        }
        void SetOutputRate(bool deviceChanged) => mixer.outputRate = AudioSettings.outputSampleRate;
        static void StartLoop(AudioSource source)
        {
            if(!source||!source.clip) return;
            source.loop=true; source.volume=0;
            if(!source.isPlaying) source.Play();
        }
        void Update()
        {
            if(SceneModeSwitch.IsPaused) return;
            if(!vehicle) return;
            float speed=vehicle.SpeedKph;
            float load=vehicle.EngineLoad*(1f-vehicle.BrakeAmount);
            float rpm = vehicle.EngineRpm;
            float runningVolume = engineVolume;
            if (engineStart && engineStart.isPlaying && !vehicle.EngineRunning && !vehicle.EngineStarting) StopEngineStart();
            bool starting = engineStart && engineStart.isPlaying;
            if (starting)
            {
                // The starter has caught halfway through the take. Finish the blend before its recorded fade.
                float progress = (float)engineStart.timeSamples / engineStart.clip.samples;
                float blend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(IgnitionCatch, .87f, progress));
                float angle = blend * (Mathf.PI * .5f);
                engineStart.volume = engineVolume * IgnitionGain * Mathf.Cos(angle);
                runningVolume *= Mathf.Sin(angle);
            }
            if (mixer != null)
            {
                mixer.SetControls(rpm, load * vehicle.ClutchEngagement);
                if (vehicle.EngineRunning && !loadedEngine.isPlaying) loadedEngine.Play();
                if (starting) loadedEngine.volume = vehicle.EngineRunning ? runningVolume : 0f;
                else SetSound(loadedEngine, vehicle.EngineRunning ? runningVolume : 0f, 1f);
                if (!vehicle.EngineRunning && loadedEngine.volume < .001f && loadedEngine.isPlaying)
                    loadedEngine.Stop();
            }
            else
            {
                float pullMix=Mathf.InverseLerp(1100,2700,rpm);
                SetSound(idleEngine,vehicle.EngineRunning?runningVolume*(1f-pullMix)*0.5f:0,Mathf.Clamp(rpm/900f,0.75f,2.5f));
                SetSound(loadedEngine,vehicle.EngineRunning?runningVolume*pullMix*Mathf.Lerp(.45f,1f,vehicle.ClutchEngagement)*Mathf.Lerp(0.45f,1f,load):0,Mathf.Clamp(rpm/2200f,0.65f,2.4f));
            }
            float slip=0;
            if(vehicle.wheels!=null)
                foreach(var wheel in vehicle.wheels)
                    if(wheel && wheel.enabled && wheel.GetGroundHit(out WheelHit hit))
                        slip=Mathf.Max(slip,Mathf.Max(Mathf.Abs(hit.sidewaysSlip),Mathf.Abs(hit.forwardSlip)));
            float moving=Mathf.InverseLerp(2,12,Mathf.Max(speed,vehicle.DrivenWheelSpeedKph));
            float sliding=Mathf.InverseLerp(slipThreshold,0.8f,slip)*moving;
            SetSound(tireSlip,tireVolume*sliding,Mathf.Lerp(0.85f,1.15f,Mathf.Clamp01(speed/90f)));
            float braking=vehicle.BrakeAmount*Mathf.InverseLerp(2,30,speed);
            SetSound(brakeFriction,brakeVolume*braking*(1f-0.6f*sliding),Mathf.Lerp(0.8f,1.2f,speed/120f));
        }
        static void SetSound(AudioSource source,float volume,float pitch)
        {
            if(!source) return;
            source.volume=Mathf.Lerp(source.volume,volume,1f-Mathf.Exp(-12f*Time.deltaTime));
            source.pitch=pitch;
        }
        void OnDisable()
        {
            StopEngineStart();
            if (collisionSource) collisionSource.Stop();
            if (carBodyImpactSource) carBodyImpactSource.Stop();
            if (headlightBreakSource) headlightBreakSource.Stop();
            nextCollisionAt = 0f;
            if(idleEngine) idleEngine.Stop(); if(loadedEngine) loadedEngine.Stop();
            if (engineStream)
            {
                AudioSettings.OnAudioConfigurationChanged -= SetOutputRate;
                if (engineOutput) engineOutput.mixer = null;
                if (loadedEngine) loadedEngine.clip = originalClip;
                if (Application.isPlaying) Destroy(engineStream);
                else DestroyImmediate(engineStream);
                mixer = null;
            }
            if(tireSlip) tireSlip.Stop(); if(brakeFriction) brakeFriction.Stop();
        }
    }
}
