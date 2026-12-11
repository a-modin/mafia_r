using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Driving
{
    // Keep the fluid grid aligned with gravity even when the emitter turns or rolls.
    internal sealed class FireVolume : MonoBehaviour
    {
        internal float Cell => preview ? .125f : movingVent ? .08f : .0625f;
        internal const float StepTime = 1f / 30f;
        internal static readonly Vector3Int Grid = new Vector3Int(48, 72, 48);
        internal Vector3 GridMin => transform.position - Size*.5f - Source;
        Vector3 Size => (Vector3)Grid * Cell;
        const int MaxObstacles = 32;
        readonly Collider[] overlaps = new Collider[MaxObstacles * 2];
        readonly Vector4[] centres = new Vector4[MaxObstacles], axesA = new Vector4[MaxObstacles],
            axesB = new Vector4[MaxObstacles], axesC = new Vector4[MaxObstacles];
        ComputeShader solver;
        Material volumeMaterial;
        static Texture3D sharedNoise;
        static int noiseUsers;
        bool usesSharedNoise;
        RenderTexture velocity, advectedVelocity, gas, nextGas, pressure, nextPressure, solid, divergence;
        int clear, voxelize, transport, diverge, relax, project;
        MeshRenderer volumeRenderer;
        Light glow;
        float clock, accumulator, ignitedAt;
        int steps;
        Transform movingVent;
        Rigidbody burningWheel;
        Vector3 lastGridCentre;
        float roofHalfWidth;
        Vector4 windshield, rearGlass; // z at base, z at top, base height, roof height in car space.
        VehicleDamage burningCar;
        CarFirePreview preview;
        internal Vector3 Source => burningWheel ? burningWheel.worldCenterOfMass + Vector3.up*.14f : movingVent ? movingVent.position : transform.position - Vector3.up*(Size.y*.5f-.25f);
        internal RenderTexture Gas => gas;

        internal static bool Supported => SystemInfo.supportsComputeShaders && SystemInfo.supports3DTextures
            && SystemInfo.supports3DRenderTextures && SystemInfo.IsFormatSupported(GraphicsFormat.R32G32B32A32_SFloat, GraphicsFormatUsage.LoadStore)
            && SystemInfo.IsFormatSupported(GraphicsFormat.R32G32B32A32_SFloat, GraphicsFormatUsage.Linear)
            && SystemInfo.IsFormatSupported(GraphicsFormat.R32_SFloat, GraphicsFormatUsage.LoadStore);

        internal static bool TryCreate(BoxCollider burner)
        {
            if (!burner) return false;
            // Collider.bounds can still describe the old parking spot immediately after layout restore.
            var top = burner.center + Vector3.up * (burner.size.y * .5f);
            return TryCreate(burner.transform, burner.transform.TransformPoint(top), false);
        }

        internal float BurningPercent { get; private set; }

        internal static bool TryIgniteEngine(Transform vent, CarFirePreview preview = null) =>
            TryCreate(vent, vent.position, true, preview: preview);

        internal const float WheelBurnSeconds = 7f;
        internal static void IgniteWheel(Rigidbody wheel)
        {
            Vector3 centre = wheel.transform.InverseTransformPoint(wheel.worldCenterOfMass);
            if (!TryCreate(wheel.transform, wheel.worldCenterOfMass + Vector3.up*.14f, false, wheel))
            {
                var flames = EngineFire.Create(wheel.transform, centre, "Огонь колеса");
                var flameMain = flames.main;
                flameMain.simulationSpace = ParticleSystemSimulationSpace.World;
                flameMain.startSize = new ParticleSystem.MinMaxCurve(.24f, .42f);
                Destroy(flames.gameObject, WheelBurnSeconds);
            }
            var smoke = HoodSmoke.Create(wheel.transform, centre, out var material);
            smoke.name = "Дым колеса";
            smoke.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            HoodSmoke.SetSeverity(smoke, true, false);
            var main = smoke.main;
            main.loop = false;
            main.duration = WheelBurnSeconds + 2f;
            main.stopAction = ParticleSystemStopAction.Destroy;
            var shape = smoke.shape;
            shape.scale = Vector3.one * .15f;
            var emission = smoke.emission;
            emission.rateOverTime = new ParticleSystem.MinMaxCurve(15f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));
            smoke.Play();
            Destroy(material, main.duration + main.startLifetime.constantMax + 1f);
        }

        static bool TryCreate(Transform parent, Vector3 source, bool onVehicle, Rigidbody wheel = null, CarFirePreview preview = null)
        {
            if (!Supported) return false;
            var compute = Resources.Load<ComputeShader>("ParkingPlume");
            var shader = Resources.Load<Shader>("ParkingPlumeVolume");
            if (!compute || !shader || !shader.isSupported) return false;
            var go = new GameObject(wheel ? "Огонь колеса" : onVehicle ? "Engine bay flames" : "Parking fire volume");
            go.transform.SetParent(parent, true);
            var volume = go.AddComponent<FireVolume>();
            volume.burningWheel = wheel;
            if (wheel)
            {
                volume.ignitedAt = Time.time;
                Destroy(go, WheelBurnSeconds);
            }
            volume.movingVent = onVehicle ? parent : null;
            volume.preview = preview;
            go.transform.position = source + Vector3.up*(volume.Size.y*.5f-.25f);
            if (onVehicle)
            {
                volume.burningCar = parent.GetComponentInParent<VehicleDamage>();
                volume.ignitedAt = Time.time;
                volume.ReadCabinProfile(parent.parent);
                volume.FollowEngine();
            }
            volume.lastGridCentre = go.transform.position;
            if (volume.Initialize(compute, shader)) return true;
            go.SetActive(false);
            Destroy(go);
            return false;
        }

        const int MaxWindows = 12;
        readonly Renderer[] windows = new Renderer[MaxWindows];
        readonly Vector4[] windowCentres = new Vector4[MaxWindows], windowNormals = new Vector4[MaxWindows];
        int windowCount, previousOpenWindows = -1;

        int OpenWindows()
        {
            int mask = 0;
            for (int i = 0; i < windowCount; i++)
                if (!windows[i] || !windows[i].enabled || !windows[i].gameObject.activeInHierarchy)
                    mask |= 1 << i;
            return mask;
        }

        void ReadCabinProfile(Transform car)
        {
            // Read the authored glass even after its renderer was disabled by damage.
            Bounds front = default, rear = default;
            foreach (var mesh in car.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mesh.name.StartsWith("Glass_")) continue;
                if (!mesh.sharedMesh) continue;
                var local = mesh.sharedMesh.bounds;
                var toCar = car.worldToLocalMatrix * mesh.transform.localToWorldMatrix;
                var bounds = new Bounds(toCar.MultiplyPoint3x4(local.center), Vector3.zero);
                for (int i=0; i<8; i++)
                {
                    var sign = new Vector3((i&1)==0 ? -1:1, (i&2)==0 ? -1:1, (i&4)==0 ? -1:1);
                    bounds.Encapsulate(toCar.MultiplyPoint3x4(local.center + Vector3.Scale(local.extents,sign)));
                }
                if (mesh.name == "Glass_Windshield") front = bounds;
                else if (mesh.name == "Glass_Rear") rear = bounds;
                if (windowCount >= MaxWindows || !mesh.TryGetComponent<Renderer>(out var pane)) continue;
                bool end = mesh.name == "Glass_Windshield" || mesh.name == "Glass_Rear";
                Vector3 normal = end
                    ? new Vector3(0, bounds.size.z, Mathf.Sign(bounds.center.z) * bounds.size.y).normalized
                    : new Vector3(Mathf.Sign(bounds.center.x), .18f, 0).normalized;
                windows[windowCount] = pane;
                windowCentres[windowCount] = WithW(bounds.center, end ? bounds.extents.x : bounds.extents.z);
                windowNormals[windowCount++] = WithW(normal, bounds.extents.y / Mathf.Max(.3f, new Vector2(normal.x, normal.z).magnitude));
            }
            if (front.size.z <= .02f || rear.size.z <= .02f) return;
            float roof = Mathf.Max(front.max.y,rear.max.y) + .09f;
            windshield = new Vector4(front.max.z+.12f,front.min.z+.05f,front.min.y,roof);
            rearGlass = new Vector4(rear.min.z-.06f,rear.max.z,rear.min.y,roof);
            roofHalfWidth = Mathf.Max(front.extents.x,rear.extents.x)+.065f;
        }

        void FollowEngine()
        {
            var horizontalForward = Vector3.ProjectOnPlane(movingVent.forward, Vector3.up);
            var offset = Vector3.up*(Size.y*.5f-.25f) - horizontalForward*(preview ? 0f : .85f);
            if (!preview && BurningPercent > 10f)
            {
                var centre = movingVent.parent.TransformPoint(0f, .7f, 0f);
                offset += Vector3.ProjectOnPlane(centre - Source - offset, Vector3.up)
                    * Mathf.InverseLerp(10f, 60f, BurningPercent);
            }
            transform.SetPositionAndRotation(Source + offset, Quaternion.identity);
            if (glow) glow.transform.position = preview
                ? movingVent.TransformPoint(0,.48f,Mathf.Lerp(1.55f,0f,preview.Spread))
                : Source + movingVent.up*.12f;
        }

        bool Initialize(ComputeShader compute, Shader shader)
        {
            solver = Instantiate(compute);
            clear = solver.FindKernel("Clear");
            voxelize = solver.FindKernel("Voxelize");
            transport = solver.FindKernel("Transport");
            diverge = solver.FindKernel("Divergence");
            relax = solver.FindKernel("Pressure");
            project = solver.FindKernel("Project");
            foreach (int kernel in new[] {clear, voxelize, transport, diverge, relax, project})
                if (!solver.IsSupported(kernel)) return false;

            var vector = StorageFormat(GraphicsFormat.R16G16B16A16_SFloat, GraphicsFormat.R32G32B32A32_SFloat);
            var scalar = StorageFormat(GraphicsFormat.R16_SFloat, GraphicsFormat.R32_SFloat);
            velocity = Allocate("Velocity", vector);
            advectedVelocity = Allocate("Advected velocity", vector);
            gas = Allocate("Heat, soot and fuel", vector);
            nextGas = Allocate("Transported gas", vector);
            pressure = Allocate("Pressure", scalar);
            nextPressure = Allocate("New pressure", scalar);
            divergence = Allocate("Divergence", scalar);
            solid = Allocate("Obstacles", scalar);
            foreach (var texture in new[] {velocity, advectedVelocity, gas, nextGas, pressure, nextPressure, divergence, solid})
                if (!texture.IsCreated()) return false;

            solver.SetInts("Grid", Grid.x, Grid.y, Grid.z);
            solver.SetFloat("Cell", Cell);
            solver.SetFloat("DamageFire", movingVent && !preview ? 1f : 0f);
            solver.SetFloat("WheelFire", burningWheel ? 1f : 0f);
            solver.SetVector("GridMin", GridMin);
            solver.SetFloat("Dt", StepTime);
            solver.SetVector("Windshield", windshield);
            solver.SetVector("RearGlass", rearGlass);
            solver.SetFloat("RoofHalfWidth", roofHalfWidth);
            solver.SetInt("WindowCount", windowCount);
            solver.SetVectorArray("WindowCentres", windowCentres);
            solver.SetVectorArray("WindowNormals", windowNormals);
            Bind(clear, "NextGas", gas);
            Bind(clear, "NextVelocity", velocity);
            Bind(clear, "NextPressure", pressure);
            Dispatch(clear);
            Bind(voxelize, "NextSolid", solid);
            Bind(transport, "Solid", solid);
            Bind(transport, "Velocity", velocity);
            Bind(transport, "NextVelocity", advectedVelocity);
            Bind(diverge, "Solid", solid);
            Bind(diverge, "Velocity", advectedVelocity);
            Bind(diverge, "NextDivergence", divergence);
            Bind(relax, "Solid", solid);
            Bind(relax, "Divergences", divergence);
            Bind(project, "Solid", solid);
            Bind(project, "Velocity", advectedVelocity);
            Bind(project, "NextVelocity", velocity);

            var proxy = new GameObject("Volume renderer", typeof(MeshFilter), typeof(MeshRenderer));
            proxy.transform.SetParent(transform, false);
            proxy.transform.localScale = Size;
            proxy.GetComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            volumeRenderer = proxy.GetComponent<MeshRenderer>();
            volumeRenderer.shadowCastingMode = ShadowCastingMode.Off;
            volumeRenderer.receiveShadows = false;
            volumeMaterial = new Material(shader);
            volumeMaterial.SetFloat("_VehicleFire", movingVent || burningWheel ? 1f : 0f);
            volumeMaterial.SetFloat("_Visibility", 1f);
            if (!sharedNoise) sharedNoise = MakeNoise();
            noiseUsers++;
            usesSharedNoise = true;
            volumeMaterial.SetTexture("_Noise", sharedNoise);
            volumeMaterial.SetVector("_Extent", Size);
            volumeRenderer.sharedMaterial = volumeMaterial;

            var lamp = new GameObject("Firelight");
            lamp.transform.SetParent(transform, false);
            lamp.transform.position = Source + (movingVent ? movingVent.up*.12f : new Vector3(-.16f,.40f,-.53f));
            glow = lamp.AddComponent<Light>();
            glow.enabled = !preview;
            glow.type = LightType.Point;
            glow.color = new Color(1f,.48f,.16f);
            glow.range = movingVent ? 8f : 5.4f;
            glow.renderMode = LightRenderMode.ForcePixel;
            glow.shadows = movingVent || burningWheel ? LightShadows.None : LightShadows.Soft;
            // Moving fires build up during play. Avoid dispatching ten simulation steps
            // per wheel and car all on the explosion frame.
            int warmup = movingVent || burningWheel ? 3 : 10;
            for (int i = 0; i < warmup; ++i) Step();
            return true;
        }

        static GraphicsFormat StorageFormat(GraphicsFormat compact, GraphicsFormat fallback)
        {
            return SystemInfo.IsFormatSupported(compact, GraphicsFormatUsage.LoadStore)
                && SystemInfo.IsFormatSupported(compact, GraphicsFormatUsage.Linear)
                && SystemInfo.IsFormatSupported(compact, GraphicsFormatUsage.Render) ? compact : fallback;
        }

        static RenderTexture Allocate(string label, GraphicsFormat format)
        {
            var descriptor = new RenderTextureDescriptor(Grid.x, Grid.y, format, 0) {
                dimension = TextureDimension.Tex3D, volumeDepth = Grid.z, enableRandomWrite = true, msaaSamples = 1
            };
            var texture = new RenderTexture(descriptor) {name = label, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear};
            texture.Create();
            return texture;
        }

        static Texture3D MakeNoise()
        {
            const int n = 32;
            var rng = new System.Random(731);
            var bytes = new byte[n*n*n*4];
            rng.NextBytes(bytes);
            var tex = new Texture3D(n, n, n, GraphicsFormat.R8G8B8A8_UNorm, TextureCreationFlags.None) {
                wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear
            };
            tex.SetPixelData(bytes, 0);
            tex.Apply(false, true);
            return tex;
        }

        void Bind(int kernel, string name, RenderTexture texture) => solver.SetTexture(kernel, name, texture);
        void Dispatch(int kernel) => solver.Dispatch(kernel, Grid.x/4, Grid.y/4, Grid.z/4);

        void LateUpdate()
        {
            if (burningWheel) transform.SetPositionAndRotation(Source + Vector3.up*(Size.y*.5f-.25f),Quaternion.identity);
            else if (movingVent) FollowEngine();
            var camera = Camera.main;
            if (camera && !volumeRenderer.isVisible && (camera.transform.position - transform.position).sqrMagnitude > 70f*70f) return;
            accumulator = Mathf.Min(accumulator + Time.deltaTime, 2*StepTime);
            int count = Mathf.FloorToInt(accumulator / StepTime);
            if (count == 0) return;
            var shift = (transform.position - lastGridCentre) / count;
            lastGridCentre = transform.position;
            accumulator -= count * StepTime;
            for (int i = 0; i < count; ++i) AdvanceFluid(shift);
        }

        internal void Step()
        {
            if (burningWheel) transform.SetPositionAndRotation(Source + Vector3.up*(Size.y*.5f-.25f),Quaternion.identity);
            else if (movingVent) FollowEngine();
            var shift = transform.position - lastGridCentre;
            lastGridCentre = transform.position;
            AdvanceFluid(shift);
        }

        float handoffStarted = float.PositiveInfinity;
        internal void FadeIntoBlast() => handoffStarted = Time.time;

        const int PulseSteps = 18;
        int pulseRemaining;
        internal void PulseCabin() => pulseRemaining = PulseSteps;

        void AdvanceFluid(Vector3 shift)
        {
            var transportShift = movingVent || burningWheel ? shift : Vector3.zero;
            if (movingVent)
            {
                var car = movingVent.parent;
                solver.SetMatrix("SourceToCar", car.worldToLocalMatrix * Matrix4x4.Translate(Source));
                solver.SetFloat("EngineHalfLength", burningCar ? burningCar.EngineHalfLength : .35f);
                solver.SetVector("CarUp",car.up);
                solver.SetVector("CarForward",car.forward);
                float forward = Mathf.Max(0f,Vector3.Dot(shift,car.forward));
                // Near the body some air travels with the vehicle. Keep teleports out of this approximation.
                if (forward > 0 && shift.magnitude < Size.x*.5f)
                    transportShift -= car.forward * (forward - forward/(1f+forward/(5f*StepTime)));
                solver.SetVector("GridMin", GridMin);
            }
            volumeMaterial.SetFloat("_BlastSampling", pulseRemaining > 0 ? 1f : 0f);
            solver.SetFloat("SmokeProduction", preview ? preview.BlastSmokeProduction : 1f);
            solver.SetFloat("SmokeBoundaryDissipation", preview ? 12f : 0f);
            if (pulseRemaining > 0) volumeMaterial.SetFloat("_BlastReduction", FireGraphicsQuality.ExplosionReduction);
            solver.SetFloat("CabinPulse", pulseRemaining / (float)PulseSteps);
            if (pulseRemaining > 0) pulseRemaining--;
            clock += StepTime;
            float strength = preview ? Mathf.Clamp01(preview.Level / 10f) : movingVent ? EngineFire.Strength(clock) : 1f;
            // A fully burning engine accounts for only the first ten percent of the car.
            float level = preview ? preview.Level : movingVent
                ? Mathf.Min(100f, 10f * strength + 5f * Mathf.Max(0f, clock - 8f)) : -1f;
            solver.SetFloat("PreviewLevel", level);
            solver.SetVector("GridShift", transportShift / Cell);
            int openWindows = OpenWindows();
            solver.SetInt("OpenWindows", openWindows);
            if (steps++ % 3 == 0 || shift.sqrMagnitude > Cell*Cell || openWindows != previousOpenWindows)
                RefreshObstacles();
            previousOpenWindows = openWindows;
            if (burningWheel)
                strength = .75f * (1f-Mathf.InverseLerp(WheelBurnSeconds-2.5f,WheelBurnSeconds-.7f,Time.time-ignitedAt));
            solver.SetFloat("SourceStrength", strength);
            solver.SetFloat("Clock", clock);
            Bind(transport, "Gas", gas);
            Bind(transport, "NextGas", nextGas);
            Dispatch(transport);
            (gas, nextGas) = (nextGas, gas);
            Dispatch(diverge);
            for (int i = 0; i < 8; ++i)
            {
                Bind(relax, "Pressures", pressure);
                Bind(relax, "NextPressure", nextPressure);
                Dispatch(relax);
                (pressure, nextPressure) = (nextPressure, pressure);
            }
            Bind(project, "Pressures", pressure);
            Dispatch(project);
            BurningPercent = Mathf.Max(0f, level);
            volumeMaterial.SetTexture("_Gas", gas);
            volumeMaterial.SetFloat("_Clock", clock);
            volumeMaterial.SetVector("_SkyLight", RenderSettings.ambientSkyColor.linear);
            float visibility = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.25f, 1.2f, Time.time - handoffStarted));
            volumeMaterial.SetFloat("_Visibility", visibility);
            glow.intensity = visibility * (movingVent ? .75f : burningWheel ? .5f : 1f) * strength * (2.9f + 1.25f*Mathf.PerlinNoise(clock*6.1f, 2.7f) + .22f*Mathf.Sin(clock*13f));
        }

        static Vector4 WithW(Vector3 xyz, float w) => new Vector4(xyz.x, xyz.y, xyz.z, w);

        void RefreshObstacles()
        {
            int hits = Physics.OverlapBoxNonAlloc(transform.position, Size*.5f, overlaps,
                Quaternion.identity, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            int count = 0;
            for (int i = 0; i < hits && count < MaxObstacles; ++i)
            {
                var col = overlaps[i];
                var tr = col.transform;
                var scale = tr.lossyScale;
                scale = new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
                if (col is BoxCollider box)
                {
                    var half = Vector3.Scale(box.size, scale)*.5f;
                    centres[count] = WithW(tr.TransformPoint(box.center)-Source, burningCar && burningCar.IsEngineHull(col) ? 2 : 0);
                    axesA[count] = WithW(tr.right, half.x);
                    axesB[count] = WithW(tr.up, half.y);
                    axesC[count] = WithW(tr.forward, half.z);
                }
                else if (col is SphereCollider sphere)
                    SetCapsule(count, sphere.bounds.center, tr.up, 0f, sphere.radius*Mathf.Max(scale.x,scale.y,scale.z));
                else if (col is CapsuleCollider capsule)
                {
                    int axis = capsule.direction;
                    float radius = capsule.radius*Mathf.Max(scale[(axis+1)%3],scale[(axis+2)%3]);
                    SetCapsule(count, tr.TransformPoint(capsule.center), axis==0 ? tr.right : axis==1 ? tr.up : tr.forward,
                        capsule.height*.5f*scale[axis]-radius, radius);
                }
                else if (col is CharacterController walker)
                {
                    float radius = walker.radius*Mathf.Max(scale.x,scale.z);
                    SetCapsule(count, tr.TransformPoint(walker.center), tr.up, walker.height*.5f*scale.y-radius, radius);
                }
                else continue;
                ++count;
            }
            solver.SetInt("ObstacleCount", count);
            solver.SetVectorArray("Centres", centres);
            solver.SetVectorArray("AxesA", axesA);
            solver.SetVectorArray("AxesB", axesB);
            solver.SetVectorArray("AxesC", axesC);
            Dispatch(voxelize);
        }

        void SetCapsule(int index, Vector3 centre, Vector3 direction, float halfSegment, float radius)
        {
            centres[index] = WithW(centre-Source,1);
            axesA[index] = WithW(direction, Mathf.Max(0,halfSegment));
            axesB[index] = WithW(Vector3.zero,radius);
        }

        static void RequestDepth(Camera camera) => camera.depthTextureMode |= DepthTextureMode.Depth;
        void OnEnable() => Camera.onPreCull += RequestDepth;
        void OnDisable() => Camera.onPreCull -= RequestDepth;

        void OnDestroy()
        {
            foreach (var tex in new[] { velocity, advectedVelocity, gas, nextGas, pressure, nextPressure, solid, divergence })
                if (tex) { tex.Release(); Destroy(tex); }
            if (solver) Destroy(solver);
            if (usesSharedNoise && --noiseUsers == 0)
            {
                Destroy(sharedNoise);
                sharedNoise = null;
            }
            if (volumeMaterial) Destroy(volumeMaterial);
        }
    }
}
