using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace Driving
{
    // Keep the fluid grid aligned with gravity even when the emitter turns or rolls.
    internal sealed class FireVolume : MonoBehaviour
    {
        internal float Cell => emitter.Cell;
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
        float clock, accumulator;
        int steps, previousOpenWindows = -1;
        FireSource emitter;
        Vector3 lastGridCentre;
        internal Vector3 Source => emitter.Source;
        internal RenderTexture Gas => gas;

        internal static bool Supported => SystemInfo.supportsComputeShaders && SystemInfo.supports3DTextures
            && SystemInfo.supports3DRenderTextures && SystemInfo.IsFormatSupported(GraphicsFormat.R32G32B32A32_SFloat, GraphicsFormatUsage.LoadStore)
            && SystemInfo.IsFormatSupported(GraphicsFormat.R32G32B32A32_SFloat, GraphicsFormatUsage.Linear)
            && SystemInfo.IsFormatSupported(GraphicsFormat.R32_SFloat, GraphicsFormatUsage.LoadStore);

        internal static bool TryCreate(BoxCollider burner)
        {
            if (!burner) return false;
            return TryCreate(burner.transform, new ParkingFireSource(burner), "Parking fire volume");
        }

        internal float BurningPercent { get; private set; }

        internal static bool TryCreate(Transform parent, FireSource source, string name, float lifetime = 0f)
        {
            if (!Supported) return false;
            var compute = Resources.Load<ComputeShader>("ParkingPlume");
            var shader = Resources.Load<Shader>("ParkingPlumeVolume");
            if (!compute || !shader || !shader.isSupported) return false;
            var go = new GameObject(name);
            go.transform.SetParent(parent, true);
            var volume = go.AddComponent<FireVolume>();
            volume.emitter = source;
            if (lifetime > 0f) Destroy(go, lifetime);
            source.Follow(go.transform, null, volume.Size, 0f);
            volume.lastGridCentre = go.transform.position;
            if (volume.Initialize(compute, shader)) return true;
            go.SetActive(false);
            Destroy(go);
            return false;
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
            solver.SetVector("GridMin", GridMin);
            solver.SetFloat("Dt", StepTime);
            emitter.Configure(solver);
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
            volumeMaterial.SetFloat("_VehicleFire", emitter.Stationary ? 0f : 1f);
            volumeMaterial.SetFloat("_Visibility", 1f);
            if (!sharedNoise) sharedNoise = MakeNoise();
            noiseUsers++;
            usesSharedNoise = true;
            volumeMaterial.SetTexture("_Noise", sharedNoise);
            volumeMaterial.SetVector("_Extent", Size);
            volumeRenderer.sharedMaterial = volumeMaterial;

            var lamp = new GameObject("Firelight");
            lamp.transform.SetParent(transform, false);
            lamp.transform.position = Source + (emitter.Stationary ? new Vector3(-.16f,.40f,-.53f) : Vector3.up*.12f);
            glow = lamp.AddComponent<Light>();
            glow.enabled = emitter.LocalLight;
            glow.type = LightType.Point;
            glow.color = new Color(1f,.48f,.16f);
            glow.range = emitter.LightRange;
            glow.renderMode = LightRenderMode.ForcePixel;
            glow.shadows = emitter.Stationary ? LightShadows.Soft : LightShadows.None;
            // Moving fires build up during play. Avoid dispatching ten simulation steps
            // per wheel and car all on the explosion frame.
            int warmup = emitter.Stationary ? 10 : 3;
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
            emitter.Follow(transform, glow, Size, BurningPercent);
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
            emitter.Follow(transform, glow, Size, BurningPercent);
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
            var transportShift = emitter.Transport(solver, shift, Size);
            solver.SetVector("GridMin", GridMin);
            volumeMaterial.SetFloat("_BlastSampling", pulseRemaining > 0 ? 1f : 0f);
            solver.SetFloat("SmokeProduction", emitter.Smoke);
            solver.SetFloat("EmberSmoke", emitter.EmberSmoke);
            solver.SetFloat("SmokeBoundaryDissipation", emitter.Dissipation);
            if (pulseRemaining > 0) volumeMaterial.SetFloat("_BlastReduction", FireGraphicsQuality.ExplosionReduction);
            solver.SetFloat("CabinPulse", pulseRemaining / (float)PulseSteps);
            if (pulseRemaining > 0) pulseRemaining--;
            clock += StepTime;
            float strength = emitter.Strength(clock);
            float level = emitter.Level(clock);
            solver.SetFloat("PreviewLevel", level);
            solver.SetVector("GridShift", transportShift / Cell);
            int openWindows = emitter.OpenWindows();
            solver.SetInt("OpenWindows", openWindows);
            if (steps++ % 3 == 0 || shift.sqrMagnitude > Cell*Cell || openWindows != previousOpenWindows)
                RefreshObstacles();
            previousOpenWindows = openWindows;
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
            visibility *= emitter.Visibility;
            volumeMaterial.SetFloat("_Visibility", visibility);
            glow.intensity = visibility * emitter.LightScale * strength * (2.9f + 1.25f*Mathf.PerlinNoise(clock*6.1f, 2.7f) + .22f*Mathf.Sin(clock*13f));
        }

        static Vector4 WithW(Vector3 xyz, float w) => new Vector4(xyz.x, xyz.y, xyz.z, w);

        // Garage shells are concave meshes. Voxelize only their roof panels, leaving
        // the interior hollow and the openings free. Reserve these slots before debris.
        int GarageRoofs(int hits)
        {
            int count = 0;
            for (int i = 0; i < hits && count < MaxObstacles; i++)
            {
                if (overlaps[i] is not MeshCollider mesh) continue;
                var root = mesh.transform.parent;
                if (!root) continue;
                if (root.TryGetComponent<MetalGarage>(out _))
                {
                    var ridge = new Vector3(0, 2.716f, -.023f);
                    for (int sign = -1; sign <= 1; sign += 2)
                        Panel(root, ridge, ridge + new Vector3(sign * 1.713f, -1.713f * MetalGarageSnow.Pitch, 0), Vector3.forward * 2.59f);
                }
                else if (root.TryGetComponent<ShellGarage>(out _))
                {
                    Vector3 Point(float z) => new Vector3(0, ShellGarage.RoofHeight(z), z);
                    Panel(root, Point(-2.36f), Point(-.59f), Vector3.right * 1.254f);
                    Panel(root, Point(-.59f), Point(.4f), Vector3.right * 1.254f);
                    Panel(root, Point(.4f), Point(1.3f), Vector3.right * 1.254f);
                    Panel(root, Point(1.3f), Point(1.94f), Vector3.right * 1.254f);
                }
            }
            return count;

            void Panel(Transform root, Vector3 start, Vector3 end, Vector3 halfWidth)
            {
                if (count == MaxObstacles) return;
                var along = root.TransformVector(end - start);
                var across = root.TransformVector(halfWidth);
                var normal = Vector3.Cross(along, across).normalized;
                // Keep at least two solid cells even on the coarser vehicle grid.
                centres[count] = WithW(root.TransformPoint((start + end) * .5f) - Source, 0);
                axesA[count] = WithW(along.normalized, along.magnitude * .5f + Cell);
                axesB[count] = WithW(normal, Cell * 1.25f);
                axesC[count] = WithW(across.normalized, across.magnitude);
                count++;
            }
        }

        void RefreshObstacles()
        {
            int hits = Physics.OverlapBoxNonAlloc(transform.position, Size*.5f, overlaps,
                Quaternion.identity, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            int count = GarageRoofs(hits);
            for (int i = 0; i < hits && count < MaxObstacles; ++i)
            {
                var col = overlaps[i];
                if (emitter.Ignore(col)) continue;
                var tr = col.transform;
                var scale = tr.lossyScale;
                scale = new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
                if (col is BoxCollider box)
                {
                    var half = Vector3.Scale(box.size, scale)*.5f;
                    centres[count] = WithW(tr.TransformPoint(box.center)-Source, emitter.IsHull(col) ? 2 : 0);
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
