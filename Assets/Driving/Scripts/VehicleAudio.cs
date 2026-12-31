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
        public AudioClip ignitionClip;
        public bool useSharedImpactSounds;
        EngineLoopMixer mixer;
        EngineAudioOutput engineOutput;
        AudioClip engineStream, originalClip;
        AudioSource engineStart;
        AudioSource collisionSource, carBodyImpactSource, headlightBreakSource;
        AudioSource hoodSource, windshieldSource, windowStrikeSource;
        static readonly System.Collections.Generic.Dictionary<string, AudioClip[]> impactBanks = new();
        const string PoleBank = ""; // Original Light/Heavy clips are at the bank root.
        int lastLightCollision = -1, lastHeavyCollision = -1, lastCollisionBand;
        int lastHeadlightBreak = -1;
        float nextCollisionAt;
        // Leave room for simultaneous body, hood, windshield and lamp transients.
        const float ImpactGain = .63f;
        const float ImpactRange = 75f;
        static readonly AnimationCurve ImpactRolloff = new AnimationCurve(
            new Keyframe(0f, 1f), new Keyframe(3f / ImpactRange, 1f),
            new Keyframe(12f / ImpactRange, .76f, -2f, -2f),
            new Keyframe(30f / ImpactRange, .37f, -1.2f, -1.2f),
            new Keyframe(60f / ImpactRange, .05f, -.4f, -.4f), new Keyframe(1f, 0f));
        const float MinimumCollisionSpeed = 1.25f, HeavyCollisionSpeed = 8f;
        internal const float GroundNormalLimit = .75f;
        static AudioClip zhiguliStart;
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
        bool HasImpactSounds => useSharedImpactSounds || IsZhiguli;
        internal bool SpatialEngine => ignitionClip || IsZhiguli;
        public AudioSource tireSlip;
        public AudioSource brakeFriction;
        [Range(0,1)] public float engineVolume=0.38f;
        [Range(0,1)] public float tireVolume=0f;
        [Range(0,1)] public float brakeVolume=0f;
        [Min(0)] public float slipThreshold=0.18f;
        public float PlayEngineStart()
        {
            if (!Application.isPlaying || !isActiveAndEnabled) return 0f;
            var clip = ignitionClip;
            if (!clip && IsZhiguli)
            {
                if (!zhiguliStart) zhiguliStart = Resources.Load<AudioClip>("VAZ2107EngineStart");
                clip = zhiguliStart;
            }
            if (!clip) return 0f;
            if (!engineStart)
            {
                var sound = new GameObject("Engine start audio");
                var engineSource = mixer != null ? loadedEngine : idleEngine;
                if (!engineSource) engineSource = loadedEngine;
                sound.transform.SetParent(engineSource ? engineSource.transform : transform, false);
                engineStart = sound.AddComponent<AudioSource>();
                engineStart.playOnAwake = false;
                GameAudio.Route(engineStart, SoundGroup.Engine);
                ApplyEngineDistance(engineStart);
            }
            engineStart.clip = clip;
            if (loadedEngine) loadedEngine.volume = 0f;
            if (idleEngine) idleEngine.volume = 0f;
            engineStart.volume = engineVolume * IgnitionGain;
            engineStart.PlayOutside();
            return clip.length * IgnitionCatch;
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
        static AudioClip[] ImpactBank(string folder)
        {
            if (!impactBanks.TryGetValue(folder, out var clips))
                impactBanks[folder] = clips = Resources.LoadAll<AudioClip>("VAZ2107Impacts/" + folder);
            return clips;
        }
        // These short PCM clips preload on import. Resolve their resource paths
        // during scene setup so the first impact never does synchronous file IO.
        internal static void PrepareImpactSounds()
        {
            foreach (var surface in new[] { PoleBank, "Car", "Tree", "Wall", "CarBody/" })
            {
                ImpactBank(surface + "Light");
                ImpactBank(surface + "Heavy");
            }
            ImpactBank("Headlight");
            ImpactBank("Hood");
            ImpactBank("Windshield");
        }
        internal static string ImpactMaterial(Collider surface)
        {
            if (!surface) return "Wall";
            if (surface.attachedRigidbody && surface.attachedRigidbody.TryGetComponent<VehicleController>(out _))
                return "Car";
            if (surface.GetComponentInParent<StreetLampImpact>() || surface.GetComponentInParent<KioskStreetLamp>())
                return PoleBank;
            for (var part = surface.transform; part; part = part.parent)
            {
                string name = part.name;
                if (name.Equals("Pole", System.StringComparison.OrdinalIgnoreCase) ||
                    name.EndsWith("street light", System.StringComparison.OrdinalIgnoreCase) ||
                    name == "Фонарь" || name == "Столб") return PoleBank;
                if (name.Contains("birch", System.StringComparison.OrdinalIgnoreCase) ||
                    name.StartsWith("Tree", System.StringComparison.OrdinalIgnoreCase) || name == "Courtyard trees" || name == "Дерево") return "Tree";
            }
            return "Wall";
        }
        internal void PlayCollision(float speed, Vector3 point, Vector3 normal, Collider surface)
        {
            if (!Application.isPlaying || !isActiveAndEnabled || SceneModeSwitch.IsPaused || !HasImpactSounds)
                return;
            int band = ClassifyCollision(speed, normal);
            if (band == 0 || (Time.time < nextCollisionAt && band <= lastCollisionBand))
                return;
            var otherBody = surface ? surface.attachedRigidbody : null;
            // Both vehicles get a callback. Play the shared hit once.
            if (otherBody && otherBody.TryGetComponent<VehicleAudio>(out var otherAudio) &&
                otherAudio.isActiveAndEnabled && otherAudio.HasImpactSounds &&
                otherBody.TryGetComponent<VehicleDamage>(out var otherDamage) && otherDamage.isActiveAndEnabled &&
                otherAudio.GetInstanceID() < GetInstanceID())
                return;

            bool heavy = band == 2;
            string material = ImpactMaterial(surface);
            var clips = ImpactBank(material + (heavy ? "Heavy" : "Light"));
            if (clips.Length == 0) return;
            ref int last = ref (heavy ? ref lastHeavyCollision : ref lastLightCollision);
            int index = Random.Range(0, last >= 0 ? Mathf.Max(1, clips.Length - 1) : clips.Length);
            if (last >= 0 && clips.Length > 1 && index >= last) index++;
            last = index;
            lastCollisionBand = band;
            nextCollisionAt = Time.time + .12f;

            if (!collisionSource)
            {
                collisionSource = CreateImpactSource("Collision audio");
                // Only the main hit gets a tail, even when several damage layers play.
                var reverb = collisionSource.gameObject.AddComponent<AudioReverbFilter>();
                reverb.reverbPreset = AudioReverbPreset.User;
                reverb.dryLevel = 0f;
                reverb.room = -1600f;
                reverb.roomHF = -900f;
                reverb.reflectionsLevel = -1100f;
                reverb.reverbLevel = -700f;
                reverb.decayTime = .38f;
                reverb.decayHFRatio = .6f;
                reverb.reflectionsDelay = .025f;
                reverb.reverbDelay = .015f;
            }
            collisionSource.transform.position = point;
            float gain = heavy
                ? Mathf.Lerp(.67f, .94f, Mathf.InverseLerp(HeavyCollisionSpeed, 18f, speed))
                : Mathf.Lerp(.28f, .68f, Mathf.InverseLerp(MinimumCollisionSpeed, HeavyCollisionSpeed, speed));
            collisionSource.clip = clips[index];
            collisionSource.volume = material == PoleBank ? gain : ImpactGain * gain;
            collisionSource.PlayOutside();

            if (material != PoleBank)
                PlayCarBodyImpact(point, heavy, index, gain);
        }
        void PlayCarBodyImpact(Vector3 point, bool heavy, int take, float gain)
        {
            var clips = ImpactBank(heavy ? "CarBody/Heavy" : "CarBody/Light");
            if (clips.Length == 0) return;
            if (!carBodyImpactSource) carBodyImpactSource = CreateImpactSource("Car body impact audio");
            carBodyImpactSource.transform.position = point;
            carBodyImpactSource.clip = clips[take < 0 ? Random.Range(0, clips.Length) : take % clips.Length];
            carBodyImpactSource.volume = ImpactGain * gain * (heavy ? .78f : .44f);
            carBodyImpactSource.PlayOutside();
        }
        internal void PlayBodyStrike(Vector3 point, bool kick)
        {
            if (!Application.isPlaying || !isActiveAndEnabled || SceneModeSwitch.IsPaused) return;
            PlayCarBodyImpact(point, false, -1, kick ? 1.25f : .86f);
        }
        internal void PlayHeadlightBreak(Vector3 point, int newBrokenHeadlights, bool strike = false)
        {
            if (!Application.isPlaying || !isActiveAndEnabled || SceneModeSwitch.IsPaused || (!strike && !HasImpactSounds))
                return;
            var headlightBreaks = ImpactBank("Headlight");
            if (headlightBreaks.Length == 0) return;
            int index = Random.Range(0, lastHeadlightBreak >= 0 && headlightBreaks.Length > 1
                ? headlightBreaks.Length - 1 : headlightBreaks.Length);
            if (lastHeadlightBreak >= 0 && headlightBreaks.Length > 1 && index >= lastHeadlightBreak) index++;
            lastHeadlightBreak = index;
            if (!headlightBreakSource) headlightBreakSource = CreateImpactSource("Headlight break audio");
            headlightBreakSource.transform.position = point;
            headlightBreakSource.volume = ImpactGain * (newBrokenHeadlights > 1 ? .42f : .34f);
            headlightBreakSource.clip = headlightBreaks[index];
            headlightBreakSource.PlayOutside();
        }
        internal void PlayHoodFold(Vector3 point, float dent)
        {
            PlayDamage(ref hoodSource, "Hood", point, Mathf.Lerp(.25f, .54f, Mathf.InverseLerp(.05f, .35f, dent)));
        }
        internal void PlayWindowBreak(Vector3 point, bool front, bool strike = false)
        {
            if (!strike)
            {
                PlayDamage(ref windshieldSource, "Windshield", point, front ? .49f : .32f);
                return;
            }
            if (!Application.isPlaying || !isActiveAndEnabled || SceneModeSwitch.IsPaused) return;
            if (!windowStrikeSource)
            {
                windowStrikeSource = CreateImpactSource("Window strike audio");
                windowStrikeSource.clip = Resources.Load<AudioClip>("WindowStrike");
            }
            windowStrikeSource.transform.position = point;
            // Keep the full decay when another pane breaks in quick succession.
            windowStrikeSource.PlayOneShotOutside(windowStrikeSource.clip, front ? .85f : .6f);
        }
        void PlayDamage(ref AudioSource source, string bank, Vector3 point, float volume)
        {
            if (!Application.isPlaying || !isActiveAndEnabled || SceneModeSwitch.IsPaused || !HasImpactSounds) return;
            var clips = ImpactBank(bank);
            if (clips.Length == 0) return;
            if (!source) source = CreateImpactSource(bank + " audio");
            source.transform.position = point;
            source.volume = ImpactGain * volume;
            source.clip = clips[Random.Range(0, clips.Length)];
            source.PlayOutside();
        }
        internal static AudioSource PlayTyreLeak(WheelCollider wheel)
        {
            if (!Application.IsPlaying(wheel.gameObject)) return null;
            // Like window damage, the puncture is a one-off impact. The rolling
            // and skidding loops in the Tires group are muted by default.
            var source = CreateSpatialSource("Tyre leak", wheel.transform, SoundGroup.Impacts);
            source.clip = Resources.Load<AudioClip>("TyreLeak");
            source.volume = .65f;
            source.pitch = Time.timeScale;
            source.PlayOutside();
            return source;
        }

        internal static AudioSource PlayRimScrape(WheelCollider wheel, AudioSource source, float speed)
        {
            if (!source)
            {
                source = CreateSpatialSource("Rim scrape", wheel.transform, SoundGroup.Impacts);
                source.clip = Resources.Load<AudioClip>("RimScrape");
                source.loop = true;
            }
            source.volume = Mathf.Lerp(.12f, .75f, Mathf.InverseLerp(.4f, 13f, speed));
            source.pitch = Mathf.Lerp(.72f, 1.28f, Mathf.InverseLerp(0f, 23f, speed)) * Time.timeScale;
            if (!source.isPlaying)
            {
                source.time = Random.value * source.clip.length * .95f;
                source.PlayOutside();
            }
            return source;
        }

        static AudioClip[] tyreFlaps;

        internal static void PlayTyreFlap(WheelCollider wheel, ref AudioSource source, int hit, float gain)
        {
            tyreFlaps ??= new[]
            {
                Resources.Load<AudioClip>("TyreFlap1"), Resources.Load<AudioClip>("TyreFlap2"),
                Resources.Load<AudioClip>("TyreFlap3")
            };
            if (!source)
            {
                source = CreateSpatialSource("Tyre flap", wheel.transform, SoundGroup.Impacts);
                source.volume = .65f;
            }
            source.pitch = Time.timeScale;
            source.PlayOneShotOutside(tyreFlaps[hit % tyreFlaps.Length], gain);
        }

        AudioSource CreateImpactSource(string sourceName) => CreateSpatialSource(sourceName, transform, SoundGroup.Impacts);
        static AudioSource CreateSpatialSource(string sourceName, Transform parent, SoundGroup group)
        {
            var emitter = new GameObject(sourceName);
            emitter.transform.SetParent(parent, false);
            var source = emitter.AddComponent<AudioSource>();
            GameAudio.Route(source, group);
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.dopplerLevel = 0f;
            source.minDistance = 3f;
            source.maxDistance = ImpactRange;
            source.rolloffMode = AudioRolloffMode.Custom;
            source.SetCustomCurve(AudioSourceCurveType.CustomRolloff, ImpactRolloff);
            return source;
        }
        void OnEnable()
        {
            previousDistance = -1f;
            trafficDoppler = false;
            GameAudio.Route(idleEngine, SoundGroup.Engine);
            GameAudio.Route(loadedEngine, SoundGroup.Engine);
            GameAudio.Route(tireSlip, SoundGroup.Tires);
            GameAudio.Route(brakeFriction, SoundGroup.Tires);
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
                engineStream = EngineAudioOutput.CreateCarrier(mixer.outputRate);
                loadedEngine.clip = engineStream;
                loadedEngine.loop = true;
                loadedEngine.pitch = 1f;
                loadedEngine.volume = 0f;
            }
            else
            {
                PrepareLoop(idleEngine);
                PrepareLoop(loadedEngine);
            }
            PrepareLoop(tireSlip); PrepareLoop(brakeFriction);
            if (SpatialEngine)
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
            if (source.TryGetComponent<VehicleLightbar>(out _)) return;
            // Keep the side of a puncture audible even after entering the car.
            if (source.transform.parent && source.transform.parent.TryGetComponent<WheelCollider>(out _)) return;
            if (audio && (source == audio.collisionSource || source == audio.carBodyImpactSource ||
                source == audio.headlightBreakSource || source == audio.hoodSource ||
                source == audio.windowStrikeSource || source == audio.windshieldSource)) return;
            if (audio && (source == audio.loadedEngine || source == audio.idleEngine || source == audio.engineStart)
                && audio.SpatialEngine)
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
        static void PrepareLoop(AudioSource source)
        {
            if(!source||!source.clip) return;
            // Older prefabs auto-play even on parked cars. Start the filtered
            // loop only once it has a signal, after the engine output is set up.
            source.playOnAwake = false;
            source.Stop();
            source.loop = true;
            source.volume = 0f;
        }
        float spawnTime = float.NegativeInfinity;
        float previousDistance = -1f;

        internal void FadeInTraffic()
        {
            StopEngineStart();
            spawnTime = Time.time;
            previousDistance = -1f;
            if (idleEngine) idleEngine.volume = 0f;
            if (loadedEngine) loadedEngine.volume = 0f;
            if (tireSlip) tireSlip.volume = 0f;
            if (brakeFriction) brakeFriction.volume = 0f;
        }

        bool trafficDoppler;
        void UpdateTrafficDoppler(bool traffic)
        {
            if (traffic != trafficDoppler)
            {
                trafficDoppler = traffic;
                SetClipDoppler(traffic ? 1f : 0f);
                previousDistance = -1f;
                mixer?.SetRadialSpeed(0f);
            }
            if (!traffic || mixer == null) return;

            var camera = Camera.main;
            float distance = camera ? Vector3.Distance(camera.transform.position, loadedEngine.transform.position) : -1f;
            float dt = Time.unscaledDeltaTime;
            mixer.SetRadialSpeed(distance >= 0f && previousDistance >= 0f && dt > 0f
                ? (previousDistance - distance) / dt : 0f);
            previousDistance = distance;
        }

        void SetClipDoppler(float level)
        {
            // EngineAudioOutput synthesizes the engine AFTER Unity plays a constant carrier.
            // Use the mixer for that signal and Unity's Doppler for ordinary clips.
            if (loadedEngine) loadedEngine.dopplerLevel = mixer == null ? level : 0f;
            if (idleEngine) idleEngine.dopplerLevel = level;
            if (tireSlip) tireSlip.dopplerLevel = level;
            if (brakeFriction) brakeFriction.dopplerLevel = level;
        }
        void Update()
        {
            if(SceneModeSwitch.IsPaused) return;
            if(!vehicle) return;
            float speed=vehicle.SpeedKph;
            float load=vehicle.EngineLoad*(1f-vehicle.BrakeAmount);
            float rpm = vehicle.EngineRpm;
            bool traffic = vehicle.TryGetComponent<TrafficDriver>(out var driver) && driver.isActiveAndEnabled;
            UpdateTrafficDoppler(traffic);
            float fade = traffic ? TrafficDriver.TrafficGain(Time.time - spawnTime, driver.RemainingMetres) : 1f;
            float trafficGain = traffic ? Mathf.Lerp(1f, .18f, Mathf.InverseLerp(3f, 35f, speed)) : 1f;
            float runningVolume = engineVolume * fade * trafficGain * Mathf.Lerp(.22f, 1f, vehicle.Combustion);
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
                if (starting)
                {
                    if (vehicle.EngineRunning && !loadedEngine.isPlaying) loadedEngine.PlayOutside();
                    loadedEngine.volume = vehicle.EngineRunning ? runningVolume : 0f;
                }
                else SetSound(loadedEngine, vehicle.EngineRunning ? runningVolume : 0f, 1f);
            }
            else
            {
                float pullMix=Mathf.InverseLerp(1100,2700,rpm);
                SetSound(idleEngine,vehicle.EngineRunning?runningVolume*(1f-pullMix)*0.5f:0,Mathf.Clamp(rpm/900f,0.75f,2.5f));
                SetSound(loadedEngine,vehicle.EngineRunning?runningVolume*pullMix*Mathf.Lerp(.45f,1f,vehicle.ClutchEngagement)*Mathf.Lerp(0.45f,1f,load):0,Mathf.Clamp(rpm/2200f,0.65f,2.4f));
            }
            float slip=0;
            float moving=Mathf.InverseLerp(2,12,Mathf.Max(speed,vehicle.DrivenWheelSpeedKph));
            if(moving > 0 && GameAudio.TiresEnabled && vehicle.wheels!=null)
                foreach(var wheel in vehicle.wheels)
                    if(wheel && wheel.enabled && wheel.GetGroundHit(out WheelHit hit))
                        slip=Mathf.Max(slip,Mathf.Max(Mathf.Abs(hit.sidewaysSlip),Mathf.Abs(hit.forwardSlip)));
            float sliding=Mathf.InverseLerp(slipThreshold,0.8f,slip)*moving;
            // Older prefabs muted these recordings at the source. Only opt in via the audio menu.
            float tires = GameAudio.TiresEnabled ? (tireVolume > 0 ? tireVolume : .3f) : 0f;
            float brakes = GameAudio.TiresEnabled ? (brakeVolume > 0 ? brakeVolume : .18f) : 0f;
            SetSound(tireSlip,fade*tires*sliding,Mathf.Lerp(0.85f,1.15f,Mathf.Clamp01(speed/90f)));
            float braking=vehicle.BrakeAmount*Mathf.InverseLerp(2,30,speed);
            SetSound(brakeFriction,fade*brakes*braking*(1f-0.6f*sliding),Mathf.Lerp(0.8f,1.2f,speed/120f));
        }
        static void SetSound(AudioSource source,float volume,float pitch)
        {
            if(!source) return;
            source.volume=Mathf.Lerp(source.volume,volume,1f-Mathf.Exp(-12f*Time.deltaTime));
            source.pitch=pitch;
            if (volume > 0f && source.clip && !source.isPlaying) source.PlayOutside();
            else if (volume <= 0f && source.volume < .001f && source.isPlaying) source.Stop();
        }
        void OnDisable()
        {
            StopEngineStart();
            if (collisionSource) collisionSource.Stop();
            if (carBodyImpactSource) carBodyImpactSource.Stop();
            if (headlightBreakSource) headlightBreakSource.Stop();
            if (hoodSource) hoodSource.Stop();
            if (windshieldSource) windshieldSource.Stop();
            if (windowStrikeSource) windowStrikeSource.Stop();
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
