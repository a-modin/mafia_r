using System;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Driving
{
    // Opt-in release player check. Run from a directory containing a copy of
    // the layout (CityPerfMap.json). Never use the player's live city slot.
    [DefaultExecutionOrder(31000)]
    internal sealed class CityDriveBenchmark : MonoBehaviour
    {
        internal const string LayoutKey = "Driving.IsolatedCityBenchmark.v1";
        internal static bool Active { get; private set; }
        static readonly Vector3[] Route = { new(-12,0,21), new(-12,0,-33), new(22,0,-35),
            new(38,0,-5), new(95,0,-89), new(420,0,132) };
        static readonly Vector3[] Loop = { new(-12,0,21), new(-12,0,-33), new(22,0,-35),
            new(38,0,-5), new(38,0,21), new(-12,0,21), new(-12,0,-33), new(22,0,-35) };

        // Two approaches from the night driving profile. Repeat the busy part
        // of the street with the same traffic and cache still resident.
        static readonly Vector3[] West = { new(-28,0,37.5f), new(-76,0,37.5f), new(-28,0,37.5f),
            new(-76,0,37.5f), new(-28,0,37.5f) };
        static readonly Vector3[] East = { new(186,0,-27), new(225.44f,0,-.3f), new(265,0,26.6f),
            new(186,0,-27), new(265,0,26.6f) };

        internal enum Part { VehicleCollision, BodyImpact, DentNormals, StreamObjects, Districts, StreetTraffic, LampCache, StreamRoads }
        static readonly double[] elapsed = new double[8];

        internal readonly struct Scope : IDisposable
        {
            readonly int index;
            readonly double start;
            internal Scope(Part part)
            {
                index = (int)part;
                start = Time.realtimeSinceStartupAsDouble;
            }
            public void Dispose()
            {
                if (start > 0) elapsed[index] += (Time.realtimeSinceStartupAsDouble - start) * 1000;
            }
        }

        internal static Scope Measure(Part part) => Active ? new Scope(part) : default;

        Camera view;
        int renders;
        RenderTexture offscreen;
        Unity.Profiling.ProfilerRecorder triangles;
        void Rendered(Camera camera) { if (camera == view) renders++; }

        struct Sample
        {
            public double ms, collision, body, normals, props, districts, traffic, cache, roads;
            public long triangles;
            public int renders, cached, width, height;
            public Vector3 point;
            public int frame, cars, walkers, pending, lights, collections, steps, segment;
        }

        readonly Sample[] samples = new Sample[40000];
        Vector3[] path;
        Rigidbody body;
        SceneModeSwitch mode;
        CourtyardObjectEditor city;
        StreetLightShadows lights;
        double start, previous;
        int next = 1, count, steps;
        float distance;

#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            var args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, "-cityDriveBenchmark") < 0) return;
            Active = true;
            Application.runInBackground = true;
            var instance = new GameObject(nameof(CityDriveBenchmark));
            DontDestroyOnLoad(instance);
            instance.AddComponent<CityDriveBenchmark>().path =
                Array.IndexOf(args, "-westYardDrive") >= 0 ? West :
                Array.IndexOf(args, "-eastYardDrive") >= 0 ? East :
                Array.IndexOf(args, "-yardDrive") >= 0 ? Loop : Route;
        }
#endif
        bool Prepare()
        {
            if (SceneManager.GetActiveScene().path != SceneModeSwitch.CourtyardPath) return false;
            if (!mode) mode = FindFirstObjectByType<SceneModeSwitch>();
            if (!mode || mode.IsLoading || SceneModeSwitch.IsPaused) return false;
            var driver = FindFirstObjectByType<VehicleInput>();
            if (!driver || driver.vehicles == null || driver.vehicles.Length < 2 || !driver.walker) return false;
            var car = Array.Find(driver.vehicles, c => c && c.gameObject.activeInHierarchy && c.name == "Машина");
            if (!car) car = Array.Find(driver.vehicles, c => c && c.gameObject.activeInHierarchy && !c.GetComponent<TrafficDriver>());
            if (!car) return false;
            if (driver.vehicle != car) driver.Enter(car);
            car.SpawnWithRunningEngine();
            if (car.TryGetComponent<VehicleInteractions>(out var controls)) controls.StartEngineWithHeadlights();
            body = car.body;
            city = FindFirstObjectByType<CourtyardObjectEditor>();
            lights = FindFirstObjectByType<StreetLightShadows>();
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            var cam = view = Camera.main;
            Camera.onPostRender += Rendered;
            triangles = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "Triangles Count");
            var world = FindFirstObjectByType<WorldAtmosphere>();
            Debug.Log($"CITY_DRIVE {car.name} {SystemInfo.graphicsDeviceName} {SystemInfo.graphicsDeviceType} " +
                $"{cam.actualRenderingPath} {cam.scaledPixelWidth}x{cam.scaledPixelHeight} " +
                $"{QualitySettings.names[QualitySettings.GetQualityLevel()]} shadows={QualitySettings.shadows} " +
                $"hour={world.hour} snow={world.SnowfallActive} filter={WorldAtmosphere.EdgeFilter}");
            start = previous = Time.realtimeSinceStartupAsDouble;
            return true;
        }

        void FixedUpdate() => steps++;

        void LateUpdate()
        {
            try
            {
                if (!body && !Prepare())
                {
                    if (Time.realtimeSinceStartupAsDouble > 150) Finish(2);
                    return;
                }
                // Windows can skip the backbuffer for an occluded window.
                // Force the full camera pass in that case and count actual renders.
                if (renders == 0 && Time.realtimeSinceStartupAsDouble - start > 1)
                {
                    if (!offscreen)
                    {
                        offscreen = new RenderTexture(view.scaledPixelWidth, view.scaledPixelHeight, 24);
                        view.targetTexture = offscreen;
                        Debug.Log("CITY_DRIVE using offscreen render target");
                    }
                    view.Render();
                }
                double now = Time.realtimeSinceStartupAsDouble;
                bool moving = now - start > 4;
                if (moving) distance += Mathf.Min(.06f, Time.unscaledDeltaTime) * 18;
                var forward = path[next] - path[next - 1];
                if (distance >= forward.magnitude)
                {
                    distance -= forward.magnitude;
                    if (++next >= path.Length) { Finish(0); return; }
                    forward = path[next] - path[next - 1];
                }
                var point = path[next - 1] + forward.normalized * distance;
                body.position = new Vector3(point.x, Mathf.Clamp(body.position.y, .05f, .65f), point.z);
                body.rotation = Quaternion.LookRotation(forward);
                body.angularVelocity = Vector3.zero;
                body.linearVelocity = forward.normalized * (moving ? 18 : 0);
                if (moving)
                {
                    if (count == samples.Length) { Finish(3); return; }
                    samples[count++] = new Sample {
                        frame = Time.frameCount, ms = (now - previous) * 1000, point = point,
                        cached = lights ? lights.CachedLights : 0,
                        width = view.scaledPixelWidth, height = view.scaledPixelHeight,
                        segment = next, cars = city.ActiveStreetCars, walkers = city.WalkerCount,
                        pending = city.SpawnCount, lights = lights ? lights.ActiveLights : 0,
                        collections = GC.CollectionCount(0), steps = steps,
                        triangles = triangles.Valid ? triangles.LastValue : 0, renders = renders,
                        collision = elapsed[0], body = elapsed[1], normals = elapsed[2], props = elapsed[3],
                        districts = elapsed[4], traffic = elapsed[5], cache = elapsed[6], roads = elapsed[7]
                    };
                }
                Array.Clear(elapsed, 0, elapsed.Length);
                renders = steps = 0;
                previous = now;
            }
            catch (Exception e) { Debug.LogException(e); Finish(1); }
        }

        void Finish(int code)
        {
            enabled = false;
            Camera.onPostRender -= Rendered;
            if (triangles.Valid) triangles.Dispose();
            if (offscreen)
            {
                if (view) view.targetTexture = null;
                offscreen.Release();
                Destroy(offscreen);
            }
            if (code == 0)
            {
                // Buffer samples to avoid allocations and disk I/O during the timed route.
                string file = Path.GetFullPath($"CityDrive-{DateTime.Now:yyyyMMdd-HHmmss-fff}.csv");
                using var output = new StreamWriter(File.Open(file, FileMode.CreateNew));
                output.WriteLine("frame,frame_ms,x,z,segment,cars,walkers,pending,lights,gc,steps,renders,triangles,collision,body,normals,props,districts,traffic,cache,roads,cached,width,height");
                for (int i = 0; i < count; i++)
                {
                    var s = samples[i];
                    output.WriteLine(FormattableString.Invariant(
                        $"{s.frame},{s.ms:F3},{s.point.x:F2},{s.point.z:F2},{s.segment},{s.cars},{s.walkers},{s.pending},{s.lights},{s.collections},{s.steps},{s.renders},{s.triangles},{s.collision:F3},{s.body:F3},{s.normals:F3},{s.props:F3},{s.districts:F3},{s.traffic:F3},{s.cache:F3},{s.roads:F3},{s.cached},{s.width},{s.height}"));
                }
                Debug.Log($"CITY_DRIVE_COMPLETE {count} {file}");
            }
            Application.Quit(code);
        }
    }
}
