using UnityEngine;
using UnityEngine.Rendering;
namespace Driving
{
    public sealed partial class WorldAtmosphere : MonoBehaviour
    {
        [Range(0,24)] public float hour=15.5f;
        public bool runClock;
        public static readonly Color HalogenColour=new Color(1f,0.72f,0.35f);
        public bool snowEnabled=true;
        public bool ClearWeather { get; private set; }
        internal bool SnowfallActive => !snowfallOff && !ClearWeather && snowEnabled && currentSnowfallRate > 0f;
        public const float MaxSnowfallRate=10000f;
        public const float DefaultSnowfallRate=1000f;
        const float GlassSnowReferenceRate=2000f;
        // The slider belongs to the running session. Older scenes can contain a different saved rate.
        float currentSnowfallRate=DefaultSnowfallRate;
        int settingsTab;
        bool showHandling;
        [System.NonSerialized] bool mirrorWindows;
        MaterialPropertyBlock windowFinish;
        static readonly int GlassSnowClock = Shader.PropertyToID("_GlassSnowClock");
        float glassSnowClock;
        static readonly string[] SettingsTabs={"Снег","Мир","Камера","Авто","Аудио","Графика","Бой","Оптимизация"};
        GUIStyle tabStyle;
        CameraFinish cameraFinish;
        StreetLightShadows streetShadows;
        StreetLampOptics lampOptics;
        StreetLampSnow lampSnow;
        void ConfigureLampOptics(bool streaming = false)
        {
            lampOptics=GetComponent<StreetLampOptics>();
            if(!lampOptics) lampOptics=gameObject.AddComponent<StreetLampOptics>();
            lampOptics.Configure(this, streaming);
            lampSnow=GetComponent<StreetLampSnow>();
            if(!lampSnow) lampSnow=gameObject.AddComponent<StreetLampSnow>();
            lampSnow.Configure(this, streaming);
            lampSnow.SetAmount(houseSnowAmount);
            // The city refreshes halos once with its active subset in RefreshLocalLights.
            if (streaming && gameObject.scene.path == SceneModeSwitch.CourtyardPath) return;
            var glow=transform.Find("Street lamp glow");
            if(glow && glow.TryGetComponent<StreetLampHalos>(out var halos)) halos.Initialize(streetLights);
        }
        bool copiedLampsPending;
        internal void RegisterCopiedLamp(GameObject root)
        {
            var lamp = root.GetComponentInChildren<Light>(true);
            if (!lamp || !lamp.transform.parent) return;
            PracticeLotLighting.EnsureSolidShaft(lamp.transform.parent);
            if (streetLights != null && System.Array.IndexOf(streetLights, lamp) >= 0) return;
            System.Array.Resize(ref streetLights, (streetLights?.Length ?? 0) + 1);
            streetLights[^1] = lamp;
            copiedLampsPending = true;
        }

        internal void UnregisterStreetLamp(Light lamp)
        {
            if (streetLights == null) return;
            streetLights = System.Array.FindAll(streetLights, light => light && light != lamp);
            copiedLampsPending = true;
        }

        DrivingHUD hud;
        internal bool ChristmasEnabled => hud && hud.driver && hud.driver.Holiday && hud.driver.Holiday.enabled;
        DeformableSnow groundSnow;
        public float SnowfallRate => currentSnowfallRate;
        public TrafficPopulation traffic;
        public float NightAmount { get; private set; }
        internal float RinkLightLevel => lampsOff ? 0f : NightAmount;
        bool clearDayLights;
        public bool VehicleLightsOn => Mathf.Sin((hour-6)*Mathf.PI/12f)<0.15f;
        public VehicleEffects[] vehicleEffects;
        public Light sun,moon;
        public Light[] streetLights,headlights;
        public Renderer[] streetBulbs,headlightLenses;
        public Renderer[] nightWindows;
        public ParticleSystem snow;
        ParticleSystem nearSnow;
        StreetLampHalos streetHalos, headlightHalos;
        public ReflectionProbe reflections;
        public TopDownCamera follow;
        public Material sky;
        float appliedHour=-100,nextReflection,nextEnvironmentUpdate;
        int reflectionId=-1;
        float lastReflectionTime, lastReflectionHour;
        Vector3 lastReflectionPosition;
        const float ReflectionTravelMetres = 12f;
        const float ReflectionRefreshSeconds = 15f;
        const float DrivingReflectionRange = 22f;
        ReflectionProbe limitedProbe;
        float originalReflectionRange, originalReflectionShadows;
        const float NearbyHeadlightRange = 40f;
        KhrushchevkaWorkshop[] houses=new KhrushchevkaWorkshop[CourtyardHouseLayout.Houses.Length];
        int houseCount=CourtyardHouseLayout.DefaultHouseCount;
        float houseSnowAmount=1f;
        internal float HouseSnowAmount => houseSnowAmount;
        internal event System.Action<float> HouseSnowChanged;
        internal event System.Action HouseObjectsChanged;
        internal void NotifyHouseObjectsChanged()
        {
            nextReflection = 0f;
            HouseObjectsChanged?.Invoke();
        }
        internal int ConfiguredHouseCount => houseCount;
        MaterialPropertyBlock emission;
        AudioSource winterBreeze;

        void PlayWinterBreeze()
        {
            if (gameObject.scene.path != SceneModeSwitch.GamePath) return;
            if (!winterBreeze)
            {
                var clip = Resources.Load<AudioClip>("QuietWinterBreeze");
                if (!clip) return;
                winterBreeze = gameObject.AddComponent<AudioSource>();
                GameAudio.Route(winterBreeze, SoundGroup.Wind);
                winterBreeze.playOnAwake = false;
                winterBreeze.clip = clip;
                winterBreeze.loop = true;
                winterBreeze.spatialBlend = 0f;
                winterBreeze.volume = .035f;
            }
            winterBreeze.Play();
        }

        void OnEnable()
        {
            if(!Application.isPlaying) return;
            if (gameObject.scene.path == SceneModeSwitch.CourtyardPath)
            {
                Camera.onPreCull += BeginProbeFace;
                Camera.onPostRender += EndProbeFace;
            }
            PlayWinterBreeze();
            streetShadows=GetComponent<StreetLightShadows>();
            if(!streetShadows) streetShadows=gameObject.AddComponent<StreetLightShadows>();
            ConfigureLampOptics();
            SetMirrorWindows(mirrorWindows);
            ApplySnowfall();
        }

        public void SetMirrorWindows(bool enabled)
        {
            mirrorWindows=enabled;
            foreach(var car in Object.FindObjectsByType<VehicleController>(FindObjectsInactive.Include,FindObjectsSortMode.None))
                if(car.gameObject.scene==gameObject.scene) ApplyWindowFinish(car);
            nextReflection=0;
        }

        void ApplyWindowFinish(VehicleController car)
        {
            windowFinish ??= new MaterialPropertyBlock();
            var grime = car.GetComponent<VehicleGrime>();
            foreach(var pane in car.GetComponentsInChildren<MeshRenderer>(true))
            {
                var slots=pane.sharedMaterials;
                for(int i=0;i<slots.Length;i++)
                {
                    var glass=slots[i];
                    if (!glass) continue;
                    bool sharedTint = glass.name is "Tinted Glass" or "Smoked Glass";
                    if (!sharedTint && !glass.HasProperty(VehicleGrime.WindowAmount)) continue;
                    string part=pane.name;
                    bool rear=part=="Glass_Rear" || part.StartsWith("Glass_RL_") || part.StartsWith("Glass_RR_")
                        || part.StartsWith("Glass_SideRear_") || part.StartsWith("Glass_SideQuarter_")
                        || part=="Sloped hatch glass";
                    pane.GetPropertyBlock(windowFinish,i);
                    var tint = !sharedTint ? glass.color :
                        rear ? new Color(.035f,.045f,.05f,.8f) : new Color(.92f,.96f,1f,0f);
                    windowFinish.SetColor("_Color", mirrorWindows ? Color.white : tint);
                    windowFinish.SetFloat("_Metallic",mirrorWindows ? 1f : glass.GetFloat("_Metallic"));
                    windowFinish.SetFloat("_Glossiness",mirrorWindows ? 1f : glass.GetFloat("_Glossiness"));
                    windowFinish.SetFloat(VehicleGrime.WindowAmount, grime && grime.isActiveAndEnabled ? grime.Percent * .01f : 0f);
                    pane.SetPropertyBlock(windowFinish,i);
                }
            }
        }

        void Start()
        {
            if ((gameObject.scene.path == SceneModeSwitch.GamePath || gameObject.scene.path == SceneModeSwitch.CourtyardPath)
                && !TryGetComponent<NearbyActors>(out _))
                gameObject.AddComponent<NearbyActors>();

            PracticeLotLighting.Install(this);
            ConfigureLampOptics();
            streetShadows=GetComponent<StreetLightShadows>();
            if(!streetShadows) streetShadows=gameObject.AddComponent<StreetLightShadows>();
            if(reflections) reflections.enabled=UseRealtimeReflections;
            if(snow&&!snow.GetComponent<SnowfallVolume>()) snow.gameObject.AddComponent<SnowfallVolume>();
            if(snow) CreateNearSnow();
            if (streetLights != null && streetLights.Length > 0 && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
            {
                var halos = new GameObject("Street lamp glow");
                halos.transform.SetParent(transform, false);
                streetHalos = halos.AddComponent<StreetLampHalos>();
                streetHalos.Initialize(streetLights);
            }
            if (headlights != null && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
            {
                var halos = new GameObject("Headlight glow");
                halos.transform.SetParent(transform, false);
                headlightHalos = halos.AddComponent<StreetLampHalos>();
                headlightHalos.Initialize(headlights, true);
            }
            ApplyLighting(); FollowWeather(); SetSnowEnabled(snowEnabled);
            if (follow) cameraFinish = follow.GetComponent<CameraFinish>();
            BindSettings();
        }
        void BindSettings()
        {
            groundSnow=gameObject.scene.path == SceneModeSwitch.CourtyardPath ? null : Object.FindFirstObjectByType<DeformableSnow>();
            hud=Object.FindFirstObjectByType<DrivingHUD>();
            var district=GameObject.Find("Khrushchevka courtyard");
            if(!district) return;
            int index=0;
            foreach(var house in district.GetComponentsInChildren<KhrushchevkaWorkshop>(true))
                if(index<houses.Length) houses[index++]=house;
            if(index>=2) { SetHouseSnowAmount(houses[0].snowAmount); SetHouseCount(houseCount); }
        }
        public void SetHouseCount(int count)
        {
            if(!houses[0] || !houses[1]) return;
            houseCount=Mathf.Clamp(count,0,houses.Length);
            for(int i=0;i<houses.Length;i++)
            {
                if(i>=2 && i<houseCount && !houses[i])
                {
                    int houseNumber = 18 + (i - 2) * 2;
                    var houseObject=new GameObject("Courtyard House "+houseNumber);
                    houseObject.SetActive(false);
                    houseObject.transform.SetParent(houses[0].transform.parent,false);
                    var layout=CourtyardHouseLayout.Houses[i];
                    houseObject.transform.SetPositionAndRotation(layout.position,Quaternion.Euler(0,layout.yaw,0));
                    var house=houseObject.AddComponent<KhrushchevkaWorkshop>();
                    JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(houses[0]),house);
                    house.palette=houses[0].palette;
                    house.courtyardBenchPrefab=houses[0].courtyardBenchPrefab;
                    house.placedInWorld=true;
                    house.snowAmount=houseSnowAmount;
                    house.houseNumber=houseNumber;
                    house.seed=450+i;
                    houses[i]=house;
                }
                if(houses[i]) houses[i].gameObject.SetActive(i<houseCount && !houses[i].RemovedFromLayout);
            }
            NotifyHouseObjectsChanged();
        }
        public void SetHouseSnowAmount(float amount)
        {
            if(float.IsNaN(amount)||float.IsInfinity(amount)) return;
            houseSnowAmount=Mathf.Clamp01(amount);
            HouseSnowChanged?.Invoke(houseSnowAmount);
            if(lampSnow) lampSnow.SetAmount(houseSnowAmount);
            foreach(var house in houses)
            {
                if(!house || house.RemovedFromLayout) continue;
                house.snowAmount=houseSnowAmount;
                house.RefreshRuntime();
            }
        }
        void Update()
        {
#if UNITY_EDITOR
            SampleFrame();
#endif
            if (!DesktopInput.LeftHeld) GameAudio.SaveChanges();
            if (copiedLampsPending)
            {
                copiedLampsPending = false;
                ConfigureLampOptics(true);
            }
            if (SnowfallActive)
            {
                glassSnowClock += Time.deltaTime * currentSnowfallRate / GlassSnowReferenceRate;
                Shader.SetGlobalFloat(GlassSnowClock, glassSnowClock);
            }
            if(runClock) hour=Mathf.Repeat(hour+Time.deltaTime*24f/600f,24f);
            if(Mathf.Abs(hour-appliedHour)>0.01f) ApplyLighting();
            else UpdateStreetLights(Time.time);
        }
        void OnDisable()
        {
            Camera.onPreCull -= BeginProbeFace;
            Camera.onPostRender -= EndProbeFace;
            if (faceCamera) EndProbeFace(faceCamera);
            RestoreTemporaryOverrides();
#if UNITY_EDITOR
            frameLog?.Dispose();
            frameLog = null;
#endif
            GameAudio.SaveChanges();
            FightSettings.Save();
            if (winterBreeze) winterBreeze.Stop();
            SetDrivingReflectionProbe(null);
            Shader.SetGlobalFloat(GlassSnowClock, 0f);
            Shader.SetGlobalFloat("_GarlandNight", 0f);
            Shader.SetGlobalFloat("_ClearSunlight", 0f);
        }

        // Unity's forward cubemap pass redraws each mesh for every overlapping
        // headlight and street lamp. Use the same deferred lighting as the city
        // camera for this probe only. Unity reuses its hidden camera across scenes.
        Camera faceCamera;
        RenderingPath savedPath;

        void BeginProbeFace(Camera face)
        {
            if (face.cameraType != CameraType.Reflection || faceCamera || !limitedProbe ||
                !limitedProbe.enabled || face.orthographic || face.actualRenderingPath != RenderingPath.Forward ||
                SystemInfo.supportedRenderTargetCount < 4 ||
                (face.transform.position - limitedProbe.transform.position).sqrMagnitude > .001f ||
                !follow || !follow.TryGetComponent<Camera>(out var main) ||
                main.actualRenderingPath != RenderingPath.DeferredShading) return;
            savedPath = face.renderingPath;
            faceCamera = face;
            face.renderingPath = RenderingPath.DeferredShading;
        }

        void EndProbeFace(Camera face)
        {
            if (face != faceCamera) return;
            face.renderingPath = savedPath;
            faceCamera = null;
        }

        void SetDrivingReflectionProbe(ReflectionProbe probe)
        {
            if (limitedProbe == probe) return;
            if (limitedProbe)
            {
                limitedProbe.farClipPlane = originalReflectionRange;
                limitedProbe.shadowDistance = originalReflectionShadows;
            }
            limitedProbe = probe;
            if (probe)
            {
                // Even one cubemap face can redraw the whole district during a drive.
                // Keep local reflections live without rendering a second set of shadows.
                originalReflectionRange = probe.farClipPlane;
                originalReflectionShadows = probe.shadowDistance;
                probe.farClipPlane = Mathf.Min(originalReflectionRange, DrivingReflectionRange);
                probe.shadowDistance = 0f;
            }
            nextReflection = 0f;
        }

        void LateUpdate()
        {
#if UNITY_EDITOR
            using var measureWeatherLate = DriveMainTrace.Measure(MainPart.WeatherLate);
#endif
            FollowWeather();
            SetDrivingReflectionProbe(follow && follow.targetBody ? reflections : null);
            if(!reflections) return;
            bool updateReflections = UseRealtimeReflections;
            if(reflections.enabled != updateReflections)
            {
                reflections.enabled = updateReflections;
                reflectionId = -1;
                nextReflection = 0;
            }
            if(!updateReflections) return;
            if(Time.time<nextReflection||(reflectionId>=0&&!reflections.IsFinishedRendering(reflectionId))) return;
            Vector3 position = follow && follow.target
                ? follow.target.position + Vector3.up * 3f : reflections.transform.position;
            bool refreshRequested = nextReflection == 0f || reflectionId < 0;
            if (!mirrorWindows && !refreshRequested &&
                Time.time - lastReflectionTime < ReflectionRefreshSeconds &&
                (position - lastReflectionPosition).sqrMagnitude < ReflectionTravelMetres * ReflectionTravelMetres &&
                Mathf.Abs(Mathf.DeltaAngle(lastReflectionHour * 15f, hour * 15f)) < 3f) return;
            nextReflection = Time.time + (mirrorWindows ? .25f : 2f);
            lastReflectionTime = Time.time;
            lastReflectionHour = hour;
            lastReflectionPosition = position;
            reflections.transform.position = position;
            reflectionId = reflections.RenderProbe();
        }

        bool UseRealtimeReflections => !reflectionsOff && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null &&
            (mirrorWindows || QualitySettings.realtimeReflectionProbes);
        public void RegisterVehicle(VehicleController car)
        {
            ApplyWindowFinish(car);
            if (car.TryGetComponent<VehicleInteractions>(out var controls))
            {
                controls.SetClearDay(ClearWeather && !VehicleLightsOn);
                if (controls.ikarus) controls.ikarus.lighting = this;
            }
            var effect = car.GetComponent<VehicleEffects>();
            System.Array.Resize(ref vehicleEffects, (vehicleEffects?.Length ?? 0) + 1);
            vehicleEffects[^1] = effect;
            if (effect) effect.nightAmount = VehicleLightsOn ? 1f : 0f;
            Renderer[] renderers = null;
            var lamps=new System.Collections.Generic.List<Light>(headlights); var lenses=new System.Collections.Generic.List<Renderer>(headlightLenses);
            foreach(var lamp in car.GetComponentsInChildren<Light>(true)) if(lamp.name=="Headlight beam")
            {
                Renderer nearest=null; float distance=float.MaxValue;
                renderers ??= car.GetComponentsInChildren<Renderer>(true);
                foreach(var lens in renderers) if(lens.name=="Headlight")
                { float d=Vector3.Distance(lamp.transform.position,lens.transform.position); if(d<distance) { nearest=lens; distance=d; } }
                lamps.Add(lamp); lenses.Add(nearest);
            }
            headlights=lamps.ToArray(); headlightLenses=lenses.ToArray();
            if (headlightHalos) headlightHalos.Initialize(headlights, true);
            // A streamed car has no effect on daylight, GI or probe scheduling.
            // ApplyLighting also resets the cooldown for the entire district.
            UpdateHeadlights();
        }
        internal void UnregisterVehicle(VehicleController car)
        {
            if (vehicleEffects != null)
                vehicleEffects = System.Array.FindAll(vehicleEffects, fx => fx && fx.gameObject != car.gameObject);
            if (headlights == null) return;
            int keep = 0;
            for (int i = 0; i < headlights.Length; i++)
            {
                var lamp = headlights[i];
                if (!lamp || lamp.transform.IsChildOf(car.transform)) continue;
                headlights[keep] = lamp;
                if (headlightLenses != null && keep < headlightLenses.Length)
                    headlightLenses[keep] = i < headlightLenses.Length ? headlightLenses[i] : null;
                keep++;
            }
            if (keep == headlights.Length) return;
            System.Array.Resize(ref headlights, keep);
            System.Array.Resize(ref headlightLenses, keep);
            if (headlightHalos) headlightHalos.Initialize(headlights, true);
            UpdateHeadlights();
        }

        public void SetClearWeather(bool clear)
        {
            if (ClearWeather == clear) return;
            ClearWeather = clear;
            // Keep the user's snowfall settings for the return to overcast weather.
            ApplySnowfall();
            nextReflection = nextEnvironmentUpdate = 0f;
            ApplyLighting();
        }

        public void SetSnowEnabled(bool enabled)
        {
            snowEnabled=enabled;
            ApplySnowfall();
        }
        public void SetSnowfallRate(float rate)
        {
            if(float.IsNaN(rate)||float.IsInfinity(rate)) return;
            currentSnowfallRate=Mathf.Clamp(rate,0,MaxSnowfallRate);
            ApplySnowfall();
        }
        void CreateNearSnow()
        {
            var obj = new GameObject("Ближние хлопья");
            obj.transform.SetParent(transform, false);
            obj.layer = snow.gameObject.layer;
            nearSnow = obj.AddComponent<ParticleSystem>();
            nearSnow.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = nearSnow.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.3f, 2.2f);
            main.startSpeed = 0;
            main.startSize = new ParticleSystem.MinMaxCurve(.10f, .20f);
            main.maxParticles = 112;
            var shape = nearSnow.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(5f, 2.4f, 3f);
            var velocity = nearSnow.velocityOverLifetime;
            velocity.enabled = true;
            velocity.space = ParticleSystemSimulationSpace.World;
            velocity.x = new ParticleSystem.MinMaxCurve(-.55f, .15f);
            velocity.y = new ParticleSystem.MinMaxCurve(-1.6f, -.8f);
            velocity.z = new ParticleSystem.MinMaxCurve(-.15f, .35f);
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(1, .15f),
                    new GradientAlphaKey(1, .75f), new GradientAlphaKey(0, 1) });
            var colour = nearSnow.colorOverLifetime;
            colour.enabled = true;
            colour.color = fade;
            var renderer = obj.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = snow.GetComponent<ParticleSystemRenderer>().sharedMaterial;
            renderer.maxParticleSize = .055f;
            obj.AddComponent<SnowfallLighting>();
        }
        void ApplySnowfall()
        {
            Shader.SetGlobalFloat(GlassSnowClock, SnowfallActive ? glassSnowClock : 0f);
            if(!snow) return;
            var emission=snow.emission; emission.rateOverTime=currentSnowfallRate;
            var main=snow.main;
            main.maxParticles=Mathf.Max(main.maxParticles,Mathf.CeilToInt(MaxSnowfallRate*main.startLifetime.constantMax));
            if(SnowfallActive) { if(!snow.isPlaying) snow.Play(true); }
            else snow.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            if (nearSnow)
            {
                var nearEmission = nearSnow.emission;
                nearEmission.rateOverTime = 48f * currentSnowfallRate / MaxSnowfallRate;
                if (SnowfallActive)
                {
                    if (!nearSnow.isPlaying) nearSnow.Play(false);
                }
                else nearSnow.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
        }
        public void FollowWeather()
        {
            if(!follow) follow=Object.FindFirstObjectByType<TopDownCamera>();
            if (nearSnow && follow)
            {
                var view = follow.transform;
                nearSnow.transform.SetPositionAndRotation(view.position + view.forward * 3.4f + Vector3.up * .8f, view.rotation);
            }
            if(!snow||!follow||!follow.target) return;
            var position=follow.target.position+Vector3.up*22;

            snow.transform.position=position;
        }
        public void ApplyLighting()
        {
            hour=Mathf.Repeat(hour,24f); appliedHour=hour;
            bool sunny = ClearWeather && !VehicleLightsOn;
            if (sunny != clearDayLights)
            {
                clearDayLights = sunny;
                foreach (var controls in Object.FindObjectsByType<VehicleInteractions>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                    controls.SetClearDay(sunny);
            }
            float altitude=Mathf.Sin((hour-6f)*Mathf.PI/12f);
            float day=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-0.15f,0.35f,altitude));
            NightAmount = 1f - day;
            Shader.SetGlobalFloat("_GarlandNight", NightAmount);
            float evening=1f-Mathf.SmoothStep(0,1,Mathf.InverseLerp(0,0.5f,altitude));
            float clearDay = ClearWeather ? day : 0f;
            Shader.SetGlobalFloat("_ClearSunlight", sun && altitude > 0f ? clearDay : 0f);
            if(sun)
            {
                // Keep the original clock for lamps and twilight. A low winter arc
                // lets the sun reach vertical walls even at midday.
                sun.transform.rotation = ClearWeather && altitude > 0f
                    ? Quaternion.Euler(25f * altitude, 132f + (hour - 12f) * 8f, 0f)
                    : Quaternion.Euler((hour-6)*15f,-35,0);
                Color noon = ClearWeather ? new Color(1f,.92f,.79f) : new Color(1f,.94f,.84f);
                sun.color=Color.Lerp(new Color(1f,0.53f,0.29f),noon,1-evening);
                sun.intensity = ClearWeather
                    ? .81f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0f, .75f, altitude))
                    : Mathf.Max(0,altitude)*0.5f;
                sun.enabled=altitude>0;
            }
            if(moon) { moon.intensity=(1-day)*0.20f; moon.transform.rotation=Quaternion.Euler(48,140,0); }
            RenderSettings.ambientMode=AmbientMode.Trilight;
            Color skyLight = ClearWeather ? new Color(.48f,.56f,.66f) : new Color(.61f,.69f,.8f)*.65f;
            Color horizonLight = ClearWeather ? new Color(.43f,.51f,.64f) : new Color(.35f,.4f,.48f)*.65f;
            Color bounce = ClearWeather ? new Color(.46f,.49f,.55f) : new Color(.2f,.23f,.27f)*.65f;
            RenderSettings.ambientSkyColor=Color.Lerp(new Color(.21f,.25f,.32f),skyLight,day);
            RenderSettings.ambientEquatorColor=Color.Lerp(new Color(.15f,.18f,.23f),horizonLight,day);
            RenderSettings.ambientGroundColor=Color.Lerp(new Color(.10f,.115f,.14f),bounce,day);
            RenderSettings.fog=false;
            RenderSettings.fogColor=Color.Lerp(new Color(0.055f,0.085f,0.14f),Color.Lerp(new Color(0.64f,0.7f,0.77f),new Color(0.67f,0.53f,0.46f),evening*0.35f),day);
            RenderSettings.reflectionIntensity=Mathf.Lerp(0.45f,1.15f,day);
            if(sky)
            {
                RenderSettings.skybox=sky;
                Color horizon = ClearWeather ? new Color(.68f,.84f,1f) : new Color(.78f,.81f,.84f);
                Color zenith = ClearWeather ? new Color(.19f,.48f,.86f) : new Color(.47f,.58f,.70f);
                sky.SetColor("_HorizonColor", Color.Lerp(new Color(.39f,.37f,.37f),
                    Color.Lerp(horizon, new Color(.88f,.70f,.60f), evening), day));
                sky.SetColor("_ZenithColor", Color.Lerp(new Color(.21f,.23f,.27f), zenith, day));
                sky.SetFloat("_SunGlow", clearDay * (1f - evening));
                if (sun) sky.SetVector("_SunDirection", -sun.transform.forward);
                sky.SetColor("_SunColor", sun && sun.enabled ? sun.color * day : Color.black);
            }
            if(emission==null) emission=new MaterialPropertyBlock();
            UpdateStreetLights(Time.time);
            if (streetHalos) streetHalos.SetBrightness(1f - day);
            if(nightWindows!=null) foreach(var window in nightWindows)
            {
                if(!window) continue;
                bool warm=window.sharedMaterial.name.EndsWith("warm");
                Color colour=warm?new Color(1f,0.45f,0.16f):new Color(1f,0.68f,0.36f);
                SetGlow(window,VehicleLightsOn?colour*(warm?1.35f:1.15f):Color.black);
            }
            UpdateHeadlights();
            if(vehicleEffects!=null) foreach(var effects in vehicleEffects) if(effects) effects.nightAmount=VehicleLightsOn?1:0;
            if(Application.isPlaying&&SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null&&Time.time>=nextEnvironmentUpdate)
            { DynamicGI.UpdateEnvironment(); nextEnvironmentUpdate=Time.time+2f; }
            nextReflection=Mathf.Min(nextReflection,Time.time+0.25f);
        }
        internal static bool LimitHeadlightShadows { get; private set; } = true;
        Rigidbody shadowCar;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetHeadlightMode() => LimitHeadlightShadows = true;

        internal static void SetHeadlightLimit(bool limited)
        {
            LimitHeadlightShadows = limited;
            // Update even when the game is paused and FixedUpdate isn't running.
            foreach (var world in FindObjectsByType<WorldAtmosphere>(FindObjectsSortMode.None))
            {
                world.shadowCar = null;
                world.UpdateHeadlights();
            }
        }

        Rigidbody FindNearbyHeadlightCar(Vector3 origin, Rigidbody playerBody)
        {
            Rigidbody nearest = null;
            float bestDistance = NearbyHeadlightRange * NearbyHeadlightRange;
            for (int i = 0; i < headlights.Length; i++)
            {
                var lamp = headlights[i];
                if (!lamp || !lamp.isActiveAndEnabled) continue;
                var body = lamp.GetComponentInParent<Rigidbody>();
                if (!body || body == playerBody) continue;
                float distance = (body.position - origin).sqrMagnitude;
                if (distance >= NearbyHeadlightRange * NearbyHeadlightRange) continue;
                // Keep the current car until a challenger is appreciably closer.
                if (LimitHeadlightShadows && body == shadowCar) distance *= .81f;
                if (distance >= bestDistance) continue;
                if (LimitHeadlightShadows)
                {
                    if (follow.OverheadView && !follow.LightReachesView(lamp)) continue;
                    var lens = headlightLenses != null && i < headlightLenses.Length ? headlightLenses[i] : null;
                    if (body.TryGetComponent<VehicleDamage>(out var damage) &&
                        (damage.BurningPercent > 0f || (lens && damage.IsLampBroken(lens)))) continue;
                }
                var controls = body.GetComponent<VehicleInteractions>();
                if (controls && !controls.ResolveHeadlights(VehicleLightsOn)) continue;
                nearest = body;
                bestDistance = distance;
            }
            return nearest;
        }

        void UpdateHeadlights()
        {
            if(headlights==null) return;
            bool useBudget = Application.isPlaying && follow && follow.target;
            bool automaticLights = VehicleLightsOn;
            var playerBody = useBudget ? follow.targetBody : null;
            var origin = useBudget ? follow.target.position : Vector3.zero;
            emission ??= new MaterialPropertyBlock();
            bool allVisible = useBudget && !LimitHeadlightShadows && follow.OverheadView;
            bool selectNearby = useBudget && !allVisible && (!LimitHeadlightShadows || !playerBody);
            shadowCar = selectNearby ? FindNearbyHeadlightCar(origin, playerBody) : null;
            for(int i=0;i<headlights.Length;i++)
            {
                var lamp=headlights[i]; if(!lamp || !lamp.gameObject.activeInHierarchy) continue;
                var lens=headlightLenses!=null&&i<headlightLenses.Length?headlightLenses[i]:null;
                var damage=lamp.GetComponentInParent<VehicleDamage>();
                var controls=lamp.GetComponentInParent<VehicleInteractions>();
                bool lightsOn=controls?controls.ResolveHeadlights(automaticLights):automaticLights;
                bool broken=lens && (!lens.enabled || (damage && damage.IsLampBroken(lens)));
                bool playerLamp = playerBody && lamp.transform.IsChildOf(playerBody.transform);
                bool lit = lightsOn && !broken;
                float beamWeight = 1f;
                if (useBudget && !playerLamp)
                {
                    float distance = Vector3.Distance(lamp.transform.position, follow.transform.position);
                    beamWeight = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(75f, 125f, distance));
                }
                if (headlightHalos) headlightHalos.SetHeadlightLit(i, lit);
                float intensity = lit ? 1.25f * beamWeight : 0f;
                if (lamp.intensity != intensity) lamp.intensity = intensity;
                bool shadowBudget = !useBudget || playerLamp || (allVisible
                    ? follow.LightReachesView(lamp)
                    : shadowCar && lamp.transform.IsChildOf(shadowCar.transform));
                var shadows = lit && shadowBudget && (!damage || damage.BurningPercent <= 0f)
                    ? LightShadows.Soft : LightShadows.None;
                if (lamp.shadows != shadows) lamp.shadows = shadows;
                if (lamp.color != HalogenColour) lamp.color = HalogenColour;
                if(lens&&!broken) SetLensGlow(lens,HalogenColour*(lightsOn?0.9f:0), emission);
            }
        }
        void SetGlow(Renderer lens,Color colour)
        {
            if(!lens) return;
            var materials=lens.sharedMaterials;
            for(int i=0;i<materials.Length;i++)
                if(materials[i] && materials[i].name=="Street lamp luminous glass")
                {
                    lens.GetPropertyBlock(emission,i); emission.SetColor("_EmissionColor",colour);
                    lens.SetPropertyBlock(emission,i); return;
                }
            SetLensGlow(lens, colour, emission);
        }

        static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

        // Headlights use a renderer-wide block. Only street posts need a search
        // through material slots for the luminous glass.
        internal static void SetLensGlow(Renderer lens, Color colour, MaterialPropertyBlock emission)
        {
            var material = lens.sharedMaterial;
            if (material && !material.IsKeywordEnabled("_EMISSION")) material.EnableKeyword("_EMISSION");
            lens.GetPropertyBlock(emission);
            // Damage and repairs can clear the block between physics ticks.
            if (emission.HasColor(EmissionColor) && emission.GetColor(EmissionColor).Equals(colour)) return;
            emission.SetColor(EmissionColor, colour);
            lens.SetPropertyBlock(emission);
        }
        internal static float SettingsScale => Mathf.Min(Mathf.Max(.6f,Screen.height/900f),Mathf.Min(Screen.width/356f,Screen.height/572f));

        internal static Rect SettingsRect(float scale)
        {
            float width=Screen.width/scale;
            // Move below scene navigation when there isn't room beside it.
            float top=width<1060 ? 180 : 24;
            if ((width - 356) * scale < SceneModeSwitch.ToolbarArea.xMax)
                top = Mathf.Max(top, (SceneModeSwitch.ControlsBottom + 6f) / scale);
            return new Rect(Mathf.Max(0,width-356),top,340,380);
        }

        void OnGUI()
        {
            if(!SceneModeSwitch.InterfaceVisible) return;
            var editor = follow ? follow.GetComponent<CourtyardObjectEditor>() : null;
            if (Streets.StreetWorkshop.ActiveYard || (editor && editor.MenuOpen)) return;
            using var flatButtons = FlatButtons.Use();
            if ((!groundSnow || !houses[0]) && Event.current.type == EventType.Layout && gameObject.scene.path != SceneModeSwitch.CourtyardPath) BindSettings();
            float scale=SettingsScale;
            var previous=GUI.matrix;
            GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1));
            GUI.BeginGroup(SettingsRect(scale),GUI.skin.box);
            var car = hud && hud.driver ? hud.driver.vehicle : null;
            if (!car) showHandling = false;
            tabStyle ??= new GUIStyle(GUI.skin.button) { fontSize = 12, padding = new RectOffset(1,1,0,0) };
            settingsTab=GUI.SelectionGrid(new Rect(10,8,320,54),settingsTab,SettingsTabs,4,tabStyle);
            GUI.BeginGroup(new Rect(0,28,340,352));
            switch(settingsTab)
            {
                case 0: DrawSnowSettings(); break;
                case 1: DrawWorldSettings(); break;
                case 2:
                    if(follow) follow.DrawCameraSettings();
                    break;
                case 3:
                    bool hasPatrol = editor && editor.HasPatrolCars && hud && hud.driver;
                    float buttonWidth = hasPatrol && !showHandling ? 150 : 310;
                    if (car && GUI.Button(new Rect(15,325,buttonWidth,23), showHandling ? "Назад к управлению авто" : "Ходовая"))
                        showHandling = !showHandling;
                    if (car && showHandling) { DrawHandlingSettings(car); break; }
                    if (hasPatrol) hud.DrawPursuitButton(editor, traffic && traffic.SoloDriving);
                    if (hud) hud.DrawVehicleControls(buttonWidth);
                    bool mirror=GUI.Toggle(new Rect(15,257,160,27),mirrorWindows,"Зеркальные стёкла");
                    if(mirror!=mirrorWindows) SetMirrorWindows(mirror);
                    if(hud) hud.DrawSpeedometerSetting(new Rect(180,257,145,27));
                    break;
                case 4:
                    var walker = hud && hud.driver ? hud.driver.walker : null;
                    GameAudio.DrawSettings(walker ? walker.GetComponent<FootstepAudio>() : null);
                    break;
                case 5:
                    DrawQualitySettings();
                    break;
                case 6:
                    var gun = hud && hud.driver && hud.driver.walker ? hud.driver.walker.Gun : null;
                    FightSettings.Draw(new Rect(10,42,320,FightSettings.PanelHeight), gun);
                    break;
                case 7: DrawOptimization(editor); break;
            }
            GUI.EndGroup();
            GUI.EndGroup();
            GUI.matrix=previous;
        }

        static readonly string[] EffectQualityNames = { "Минимум", "Низкое", "Среднее", "Высокое", "Ультра" };

        void DrawQualitySettings()
        {
            GUI.Label(new Rect(15,52,310,24),"Качество графики");
            int current=QualitySettings.GetQualityLevel();
            int selected=GUI.SelectionGrid(new Rect(15,74,310,60),current,QualitySettings.names,2);
            if(selected!=current)
            {
                bool disabled = savedShadows.HasValue;
                SetShadowsOff(false);
                QualitySettings.SetQualityLevel(selected,true);
                SetShadowsOff(disabled);
            }
            int fire = EffectDetail(136, "Огонь", FireGraphicsQuality.Fire);
            int smoke = EffectDetail(159, "Дым", FireGraphicsQuality.Smoke);
            int explosion = EffectDetail(182, "Взрыв", FireGraphicsQuality.Explosion);
            if (fire != FireGraphicsQuality.Fire || smoke != FireGraphicsQuality.Smoke || explosion != FireGraphicsQuality.Explosion)
                FireGraphicsQuality.Set(fire, smoke, explosion);
            if(streetShadows) streetShadows.DrawSettings();
            mercuryTint = LampTintSlider(297, "Зелень ртутных", mercuryTint);
            sodiumTint = LampTintSlider(322, "Оранжевый натриевых", sodiumTint);
        }

        static float LampTintSlider(float y, string label, float value)
        {
            GUI.Label(new Rect(15, y, 184, 22), $"{label} · {value:0.0}×");
            float selected = GUI.HorizontalSlider(new Rect(202, y + 6, 123, 17), value, 0, MaxLampTint);
            return Mathf.Round(selected * 10f) / 10f;
        }

        static int EffectDetail(float y, string effect, int level)
        {
            GUI.Label(new Rect(15,y,142,22), effect + " · " + EffectQualityNames[level]);
            return Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(162,y+6,163,17), level, 0, 4));
        }

        static void DrawHandlingSettings(VehicleController car)
        {
            car.rearWheelTorque = HandlingSlider(48, "Момент на колесо, Н·м", car.rearWheelTorque, 0, 4000, "0");
            car.maxSpeedKph = HandlingSlider(88, "Предел скорости, км/ч", car.maxSpeedKph, 10, 250, "0");
            car.brakeTorque = HandlingSlider(128, "Тормозной момент, Н·м", car.brakeTorque, 0, 8000, "0");
            car.steeringResponse = HandlingSlider(168, "Скорость поворота руля", car.steeringResponse, 0.1f, 8, "0.0");
            car.frontGrip = HandlingSlider(208, "Сцепление спереди", car.frontGrip, 0.3f, 3, "0.00");
            car.rearGrip = HandlingSlider(248, "Сцепление сзади", car.rearGrip, 0.3f, 3, "0.00");
        }

        static float HandlingSlider(float y, string label, float value, float min, float max, string format)
        {
            GUI.Label(new Rect(15, y, 310, 20), label + "   " + value.ToString(format));
            return GUI.HorizontalSlider(new Rect(15, y + 22, 310, 16), value, Mathf.Min(min, value), Mathf.Max(max, value));
        }

        const string DetailedSnowKey = "Graphics.DetailedSnow";
        internal static bool DetailedSnow { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void LoadSnowQuality() => DetailedSnow = PlayerPrefs.GetInt(DetailedSnowKey, 0) != 0;

        static readonly string[] GrooveDetailNames={"низкая","средняя","высокая"};
        void DrawSnowSettings()
        {
            bool detailed = GUI.Toggle(new Rect(15,296,310,24), DetailedSnow, "Детализированный снег");
            if (detailed != DetailedSnow)
            {
                DetailedSnow = detailed;
                PlayerPrefs.SetInt(DetailedSnowKey, detailed ? 1 : 0);
                PlayerPrefs.Save();
            }
            GUI.Label(new Rect(15,320,310,24), detailed
                ? "Объёмные следы на любой высоте" : $"Объёмные следы до высоты {TopDownCamera.VehicleHeightMetres:0} м");
            if(groundSnow)
            {
                int detail=groundSnow.GrooveDetail;
                GUI.Label(new Rect(15,83,310,24),"Детализация борозд · "+GrooveDetailNames[detail]);
                groundSnow.SetGrooveDetail(Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(15,105,310,18),detail,0,2)));
                float depth=groundSnow.SnowHeight;
                GUI.Label(new Rect(15,44,310,24),"Высота снега на земле · "+(depth*100).ToString("0.0")+" см");
                float log=GUI.HorizontalSlider(new Rect(15,66,310,20),Mathf.Log(depth/DeformableSnow.MinSnowHeight),0,
                    Mathf.Log(DeformableSnow.MaxSnowHeight/DeformableSnow.MinSnowHeight));
                groundSnow.SetSnowHeight(Mathf.Round(DeformableSnow.MinSnowHeight*Mathf.Exp(log)*1000)*.001f);
            }
            else if (gameObject.scene.path == SceneModeSwitch.CourtyardPath)
                GUI.Label(new Rect(15,52,310,58), "Высоту и неровность снега можно\nизменить в редакторе дорог\nв разделе «Покрытие».");
            GUI.Label(new Rect(15,122,310,24),"Снег на зданиях и объектах · "+Mathf.RoundToInt(houseSnowAmount*100)+"%");
            float amount=Mathf.Round(GUI.HorizontalSlider(new Rect(15,144,310,18),houseSnowAmount,0,1)*100)/100;
            if(!Mathf.Approximately(amount,houseSnowAmount)) SetHouseSnowAmount(amount);
            bool controlsEnabled = GUI.enabled;
            GUI.enabled = controlsEnabled && !ClearWeather && !snowfallOff;
            bool enabled=GUI.Toggle(new Rect(15,161,310,24),snowEnabled && !ClearWeather,
                ClearWeather ? "Снегопад выключен · ясная погода" : "Снегопад");
            if(!ClearWeather && enabled!=snowEnabled) SetSnowEnabled(enabled);
            GUI.Label(new Rect(15,186,310,24),"Снежинки · "+Mathf.RoundToInt(currentSnowfallRate)+" / с");
            float rate=Mathf.Round(GUI.HorizontalSlider(new Rect(15,208,310,18),currentSnowfallRate,0,MaxSnowfallRate)/10)*10;
            if(!ClearWeather && rate!=currentSnowfallRate) SetSnowfallRate(rate);
            GUI.enabled = controlsEnabled;
            if(!groundSnow) return;
            groundSnow.SetSettlingEnabled(GUI.Toggle(new Rect(15,227,153,24),
                groundSnow.SettlingEnabled,"Снег после удара"));
            groundSnow.SetWheelSprayEnabled(GUI.Toggle(new Rect(175,227,150,24),
                groundSnow.WheelSprayEnabled,"Брызги из-под колёс"));
            if(groundSnow.SettlingEnabled)
                groundSnow.SettlingDensity=DrawSettlingPercent(15,groundSnow.SettlingDensity);
            if(groundSnow.WheelSprayEnabled)
                groundSnow.WheelSettlingDensity=DrawSettlingPercent(175,groundSnow.WheelSettlingDensity);
        }

        static int DrawSettlingPercent(float x,int percent)
        {
            GUI.Label(new Rect(x,252,150,20),"Остаётся · "+percent+"%");
            return Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(x,275,148,18),percent,0,100));
        }

        void DrawWorldSettings()
        {
            GUI.Label(new Rect(15,46,310,24),"Время суток · "+Mathf.FloorToInt(hour).ToString("00")+":"+Mathf.FloorToInt((hour%1)*60).ToString("00"));
            float selected=GUI.HorizontalSlider(new Rect(15,69,310,20),hour,0,23.99f);
            if(Mathf.Abs(selected-hour)>.001f) { hour=selected; ApplyLighting(); }
            if(GUI.Button(new Rect(15,86,95,25),"День")) { hour=12; ApplyLighting(); }
            if(GUI.Button(new Rect(122,86,95,25),"Вечер")) { hour=17.5f; ApplyLighting(); }
            if(GUI.Button(new Rect(229,86,95,25),"Ночь")) { hour=0; ApplyLighting(); }
            var holiday = hud && hud.driver ? hud.driver.Holiday : null;
            runClock = GUI.Toggle(new Rect(15,112,holiday ? 180 : 310,24), runClock,
                holiday ? "Автосмена суток" : "Автоматическая смена суток");
            if (holiday)
                holiday.enabled = GUI.Toggle(new Rect(200,112,125,24), holiday.enabled, "Рождество");
            if (houses[0])
            {
                GUI.Label(new Rect(15,141,310,24),"Хрущёвки · "+houseCount);
                int count=Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(15,165,310,20),houseCount,0,houses.Length));
                if(count!=houseCount) SetHouseCount(count);
                int percent = Mathf.RoundToInt(houses[0].litWindows * 100);
                GUI.Label(new Rect(15,229,310,22), $"Свет в окнах · {percent}%");
                int selectedPercent = Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(15,252,310,18), percent, 0, 100));
                if (selectedPercent != percent)
                    foreach (var house in houses)
                        if (house) house.SetLitWindows(selectedPercent / 100f);
            }
            SetClearWeather(GUI.Toggle(new Rect(15,271,150,24), ClearWeather, "Ясная погода"));
            if (cameraFinish)
                cameraFinish.SetWinterTwilight(GUI.Toggle(new Rect(170,271,155,24),
                    cameraFinish.WinterTwilight, "Зимние сумерки"));
            if(!traffic) return;
            bool controlsEnabled = GUI.enabled;
            GUI.enabled = controlsEnabled && !trafficOff;
            traffic.SetTrafficPaused(GUI.Toggle(new Rect(15,296,310,24),
                traffic.TrafficPaused, "Отключить дорожный трафик"));
            GUI.enabled = controlsEnabled && (traffic.SoloDriving ||
                (traffic.driver && traffic.driver.vehicle && !traffic.driver.IsTransitioning));
            traffic.SetSoloDriving(GUI.Toggle(new Rect(15,320,310,24), traffic.SoloDriving, "Все машины, кроме моей — выкл."));
            GUI.enabled = controlsEnabled && !traffic.SoloDriving && !traffic.TrafficPaused;
            GUI.Label(new Rect(15,186,310,24),"Машины на дорогах · "+traffic.desiredCount);
            int cars=Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(15,211,310,20),traffic.desiredCount,0,20));
            if(cars!=traffic.desiredCount) traffic.SetCount(cars);
            GUI.enabled = controlsEnabled;
        }
        void FixedUpdate()
        {
            // Damage and repairs can change a headlight without changing the time slider.
            UpdateHeadlights();
        }
    }
}
