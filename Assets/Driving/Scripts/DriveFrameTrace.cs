using System;
using System.Globalization;
using System.IO;
using Unity.Profiling;
using UnityEngine;

namespace Driving
{
#if UNITY_EDITOR
    internal enum DrivePart
    {
        Districts, StreamObjects, StreamRoads, StreetTraffic, TrafficAI, Pedestrians,
        NearbyScan, NearbyCleanup, WheelSnow, SnowSurface, StreetLights, LampCache, LampCapture
    }

    internal static class DriveMarkers
    {
        // Register all markers before looking up recorders, even for rarely used paths.
        static readonly string[] parts = Enum.GetNames(typeof(DrivePart));
        static readonly ProfilerMarker[] markers = Array.ConvertAll(parts, p => new ProfilerMarker("Driving." + p));
        internal static ProfilerMarker.AutoScope Measure(DrivePart part) => markers[(int)part].Auto();

        internal static string[] Names(string[] builtins)
        {
            var names = new string[builtins.Length + markers.Length];
            builtins.CopyTo(names, 0);
            for (int i = 0; i < parts.Length; i++) names[builtins.Length + i] = "Driving." + parts[i];
            return names;
        }
    }

    // Keep these out of DrivePart so old DrivingFrames.csv files stay appendable.
    internal enum MainPart
    {
        WalkerFixed, WalkerTick, WalkerMovement, ControllerMove, WalkerLate, Footprints,
        StreetTracks, StreetRelief, StreetSnowLod, VehicleLod, VehicleVisuals, VehicleSnow,
        CameraFollow, WeatherLate, VehicleCollision, BodyImpact, DentNormals
    }

    internal sealed class DriveMainTrace : IDisposable
    {
        static readonly string[] custom = Array.ConvertAll(Enum.GetNames(typeof(MainPart)), p => "Driving." + p);
        static readonly ProfilerMarker[] markers = Array.ConvertAll(custom, name => new ProfilerMarker(name));
        internal static ProfilerMarker.AutoScope Measure(MainPart part) => markers[(int)part].Auto();
        static readonly string[] native = {
            "PlayerLoop", "Camera.Render", "Camera.ImageEffects", "CullSceneObjects",
            "Render.OpaqueGeometry", "Render.TransparentGeometry", "Render.Prepare",
            "RenderLoop.Prepare", "RenderLoop.Sort", "RenderLoop.Draw", "Shadows.Draw",
            "Shadows.CullDirectionalShadowCasters", "Shadows.CullLocalLightShadowCasters",
            "UpdateAllRenderers", "UpdateAllSkinnedMeshes",
            "Gfx.WaitForRenderThread", "Gfx.WaitForPresentOnGfxThread", "GfxDeviceMetal.WaitForLastPresent",
            "WaitForTargetFPS", "Semaphore.WaitForSignal", "JobHandle.Complete", "GC.Collect",
            "FixedUpdate.ScriptRunBehaviourFixedUpdate", "Physics.Simulate", "Update.ScriptRunBehaviourUpdate",
            "PreLateUpdate.ScriptRunBehaviourLateUpdate", "PreLateUpdate.DirectorUpdateAnimationBegin",
            "PreLateUpdate.DirectorUpdateAnimationEnd", "Driving.SnowSurface", "Driving.WheelSnow",
            "Driving.TrafficAI", "Driving.Pedestrians", "Driving.Districts", "Driving.LampCache"
        };
        readonly ProfilerRecorder[] recorders = new ProfilerRecorder[native.Length + custom.Length];
        readonly DriveFrameTrace log;

        internal DriveMainTrace(DriveFrameTrace frames, string path = "Library/DrivingMainThread.csv")
        {
            const ProfilerRecorderOptions options = ProfilerRecorderOptions.Default |
                ProfilerRecorderOptions.StartImmediately | ProfilerRecorderOptions.CollectOnlyOnCurrentThread;
            var names = new string[recorders.Length];
            native.CopyTo(names, 0);
            custom.CopyTo(names, native.Length);
            log = new DriveFrameTrace(frames, names, path);
            // Independent recorders avoid changing the shared Recorder thread filter.
            for (int i = 0; i < native.Length; i++)
                if (UnityEngine.Profiling.Sampler.Get(native[i]).isValid)
                    recorders[i] = new ProfilerRecorder(native[i], 1, options);
            for (int i = 0; i < markers.Length; i++)
                recorders[native.Length+i] = new ProfilerRecorder(markers[i], 1, options);
        }

        internal void Write(int frame, double now) => log.WriteMain(frame, now, recorders);

        public void Dispose()
        {
            for (int i = 0; i < recorders.Length; i++)
                if (recorders[i].Valid) recorders[i].Dispose();
            log.Dispose();
        }
    }

    // One writer per city visit. Preserve the lead-in and recovery as well as slow frames.
    // Format directly into a reusable buffer so tracing does not create per-frame strings.
    internal sealed class DriveFrameTrace : IDisposable
    {
        internal const string LogPath = "Library/DrivingFrames.csv";
        const long PartBytes = 32 * 1024 * 1024;
        const string Columns = "session,scene,frame,realtime_s,frame_ms,below50,car,x,y,z,kmh," +
            "camera_x,camera_y,camera_z,width,height,draws,triangles,physics_steps,gc_count," +
            "traffic_on,cars,pedestrians_on,walkers,active_props,spawn_queue,retire_queue," +
            "tracks_on,shadows_on,headlights_eco,lamp_shadows_on,cache_on,shadow_lamps,cached_lamps,hour," +
            "reflections_on,snowfall_on,physics_on,acoustics_on,vsync,gpu_delayed_ms";

        readonly string path, header, prefix;
        readonly char[] row = new char[4096];
        StreamWriter writer;
        int offset;
        double nextFlush;
        bool failed;

        internal DriveFrameTrace(string scene, string[] markers, string path = LogPath)
        {
            this.path = path;
            prefix = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + "," + scene + ",";
            header = Columns + "," + string.Join(",", Array.ConvertAll(markers, name => name + "_ms"));
        }

        internal DriveFrameTrace(DriveFrameTrace frames, string[] names, string path)
        {
            this.path = path;
            prefix = frames.prefix;
            header = "session,scene,frame,realtime_s," +
                string.Join(",", Array.ConvertAll(names, n => n + "_ms," + n + "_calls"));
        }

        void Open()
        {
            long length = File.Exists(path) ? new FileInfo(path).Length : 0;
            if (length > 0)
            {
                // Preserve older captures when new profiler columns are added.
                string existing;
                using (var reader = File.OpenText(path)) existing = reader.ReadLine();
                if (existing != header)
                    File.Move(path, Path.ChangeExtension(path, $"legacy-{Guid.NewGuid():N}.csv"));
                else if (length >= PartBytes)
                {
                    string backup = Path.ChangeExtension(path, "previous.csv");
                    File.Delete(backup);
                    File.Move(path, backup);
                }
            }
            writer = new StreamWriter(path, true, new System.Text.UTF8Encoding(false), 32768);
            if (writer.BaseStream.Length == 0) writer.WriteLine(header);
        }

        void Number(double value, string format = "F2")
        {
            if (!value.TryFormat(row.AsSpan(offset), out int n, format, CultureInfo.InvariantCulture))
                throw new InvalidOperationException("Drive frame row exceeds buffer");
            offset += n;
            row[offset++] = ',';
        }

        void Flag(bool value) => Number(value ? 1 : 0, "F0");

        internal void Write(WorldAtmosphere world, int frame, double now, float ms, int steps,
            int collections, double gpuDelayed, double[] times)
        {
            if (failed) return;
            var follow = world.follow;
            var body = follow ? follow.targetBody : null;
            var target = follow ? follow.target : null;
            Vector3 position = body ? body.position : target ? target.position : Vector3.zero;
            Vector3 eye = follow ? follow.transform.position : Vector3.zero;
            Camera camera = null;
            CourtyardObjectEditor yard = null;
            if (follow)
            {
                follow.TryGetComponent(out camera);
                follow.TryGetComponent(out yard);
            }
            world.TryGetComponent<StreetLightShadows>(out var lights);

            offset = 0;
            Number(frame, "F0");
            Number(now, "F4");
            Number(ms, "F3");
            Flag(ms > 20f);
            Flag(body);
            Number(position.x); Number(position.y); Number(position.z);
            Number(body ? body.linearVelocity.magnitude * 3.6f : 0);
            Number(eye.x); Number(eye.y); Number(eye.z);
            Number(camera ? camera.scaledPixelWidth : 0, "F0");
            Number(camera ? camera.scaledPixelHeight : 0, "F0");
            Number(UnityEditor.UnityStats.drawCalls, "F0");
            Number(UnityEditor.UnityStats.triangles, "F0");
            Number(steps, "F0");
            Number(collections, "F0");
            Flag(!world.TrafficOff);
            Number(yard ? yard.ActiveStreetCars : world.traffic ? world.traffic.ActiveCount : 0, "F0");
            Flag(!world.PedestriansOff);
            Number(yard ? yard.WalkerCount : 0, "F0");
            Number(yard ? yard.AwakeCount : 0, "F0");
            Number(yard ? yard.SpawnCount : 0, "F0");
            Number(yard ? yard.RetireCount : 0, "F0");
            Flag(!WorldAtmosphere.SnowTracksOff);
            Flag(QualitySettings.shadows != ShadowQuality.Disable);
            Flag(WorldAtmosphere.LimitHeadlightShadows);
            Flag(lights && lights.shadowsEnabled);
            Flag(lights && lights.cacheStaticShadows);
            Number(lights ? lights.ActiveLights : 0, "F0");
            Number(lights ? lights.CachedLights : 0, "F0");
            Number(world.hour);
            Flag(world.reflections && world.reflections.enabled);
            Flag(world.SnowfallActive);
            Flag(!WorldAtmosphere.PhysicsOff);
            Flag(!CourtyardReflections.Bypassed);
            Number(QualitySettings.vSyncCount, "F0");
            Number(gpuDelayed, "F3");
            foreach (double value in times) Number(value, "F3");
            Commit(now);
        }

        internal void WriteMain(int frame, double now, ProfilerRecorder[] recorders)
        {
            if (failed) return;
            offset = 0;
            Number(frame, "F0");
            Number(now, "F4");
            foreach (var recorder in recorders)
            {
                if (!recorder.Valid || recorder.Count == 0)
                {
                    Number(-1, "F0");
                    Number(-1, "F0");
                    continue;
                }
                // Capacity one, summed samples for the last completed frame.
                var sample = recorder.GetSample(0);
                Number(sample.Value * 1e-6, "F3");
                Number(sample.Count, "F0");
            }
            Commit(now);
        }

        void Commit(double now)
        {
            row[offset - 1] = '\n';

            try
            {
                if (writer == null) Open();
                writer.Write(prefix);
                writer.Write(row, 0, offset);
                if (now < nextFlush) return;
                nextFlush = now + 2;
                writer.Flush();
                if (writer.BaseStream.Position >= PartBytes) Dispose();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Fail(ex);
            }
        }

        void Fail(Exception ex)
        {
            if (!failed) Debug.LogWarning($"Не удалось записать {path}: {ex.Message}");
            failed = true;
        }

        public void Dispose()
        {
            try { writer?.Dispose(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Fail(ex); }
            writer = null;
        }
    }

#endif
    public sealed partial class CourtyardObjectEditor
    {
        internal int ActiveStreetCars
        {
            get
            {
                int count = 0;
                foreach (var ai in streetCars) if (ai && ai.isActiveAndEnabled) count++;
                return count;
            }
        }
        internal int WalkerCount => pedestrians?.Count ?? 0;
        internal int AwakeCount => awakeProps.Count;
        internal int SpawnCount => requests.Count + (pendingHouse != null ? 1 : 0) + (pendingVehicle != null ? 1 : 0);
        internal int RetireCount => retiring.Count;
    }
}
