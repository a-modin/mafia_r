#if UNITY_EDITOR
using System;
using System.IO;
using UnityEngine;
using UnityEngine.Profiling;

namespace Driving
{
    public sealed partial class WorldAtmosphere
    {
        [NonSerialized] FrameLog frameLog;

        void SampleFrame()
        {
            if (frameLog == null)
            {
                var scene = gameObject.scene;
                if (scene.path != SceneModeSwitch.CourtyardPath && scene.path != SceneModeSwitch.GamePath) return;
                frameLog = new FrameLog(scene.name);
            }
            frameLog.Sample(this);
        }

        // The Game view also spends time outside PlayerLoop. Keep wall time
        // alongside the previous frame's markers. Nested markers are not additive.
        sealed class FrameLog : IDisposable
        {
            const string Path = "Library/CourtyardFrames.log";
            readonly string scene;
            readonly DriveFrameTrace trace;
            readonly DriveMainTrace mainTrace;
            readonly double[] elapsedMs;
            readonly string[] names = DriveMarkers.Names(new[] {
                "PlayerLoop", "EditorLoop", "Physics.Simulate", "FixedUpdate.ScriptRunBehaviourFixedUpdate",
                "Update.ScriptRunBehaviourUpdate", "PreLateUpdate.ScriptRunBehaviourLateUpdate",
                "Render.OpaqueGeometry", "Render.TransparentGeometry", "Gfx.WaitForPresentOnGfxThread",
                "Gfx.WaitForRenderThread", "GC.Collect", "GC.Incremental.Collect", "Camera.Render",
                "Physics.SyncTransforms", "Render.ShadowMap", "Gfx.PresentFrame", "WaitForTargetFPS",
                "Shader.CreateGPUProgram", "Mesh.UploadMeshData", "Animation.Update"
            });
            readonly Recorder[] markers;
            readonly bool[] owned;
            readonly double[] peak;
            readonly float[] frames = new float[1024];
            readonly FrameTiming[] timing = new FrameTiming[1];
            readonly float[] gpu = new float[1024];
            readonly double[] totals;
            double start, previous;
            int gpuCount;
            Vector3 peakPosition, peakAngles;
            float peakFov;
            int peakDraws, peakTris;
            float longest;
            int count, ticks, collections, previousCollections;
            bool failed;

            internal FrameLog(string scene)
            {
                this.scene = scene;
                trace = new DriveFrameTrace(scene, names);
                mainTrace = new DriveMainTrace(trace);
                elapsedMs = new double[names.Length];
                markers = new Recorder[names.Length];
                owned = new bool[names.Length];
                peak = new double[names.Length];
                totals = new double[names.Length];
                for (int i = 0; i < names.Length; i++)
                {
                    var r = markers[i] = Recorder.Get(names[i]);
                    if (!r.isValid || r.enabled) continue;
                    owned[i] = r.enabled = true;
                }
                start = Time.realtimeSinceStartupAsDouble + 2;
            }

            void ResetWindow()
            {
                count = gpuCount = 0;
                longest = 0;
                Array.Clear(totals, 0, totals.Length);
            }

            static readonly Unity.Profiling.ProfilerMarker writeFrame = new("Driving.FrameCounters");
            static readonly Unity.Profiling.ProfilerMarker summary = new("Driving.FrameSummary");

            internal void Sample(WorldAtmosphere weather)
            {
                using var counterSample = writeFrame.Auto();
                double now = Time.realtimeSinceStartupAsDouble;
                if (SceneModeSwitch.IsPaused || (!Application.isFocused && !Application.isBatchMode) ||
                    UnityEditor.EditorApplication.isCompiling)
                {
                    start = now + 1;
                    previous = 0;
                    ResetWindow();
                    return;
                }
                if (now < start) return;
                // The editor can suspend the whole loop while in the background,
                // without ever sampling an unfocused frame.
                if (previous == 0 || now - previous > 5)
                {
                    start = previous = now;
                    ResetWindow();
                    previousCollections = collections = GC.CollectionCount(0);
                    return;
                }
                float ms = (float)((now - previous) * 1000);
                previous = now;
                frames[count++] = ms;
                // GPU samples arrive several frames late. Only compare distributions
                // over the window, never attribute the latest sample to a CPU spike.
                FrameTimingManager.CaptureFrameTimings();
                double gpuDelayed = FrameTimingManager.GetLatestTimings(1, timing) > 0 && timing[0].gpuFrameTime > 0
                    ? timing[0].gpuFrameTime : -1;
                if (gpuDelayed > 0) gpu[gpuCount++] = (float)gpuDelayed;
                bool slowest = ms > longest;
                for (int i = 0; i < markers.Length; i++)
                {
                    double elapsed = markers[i].isValid ? markers[i].elapsedNanoseconds * 1e-6 : -1;
                    elapsedMs[i] = elapsed;
                    totals[i] += elapsed;
                    if (slowest) peak[i] = elapsed;
                }
                int steps = markers[2].isValid ? markers[2].sampleBlockCount : -1;
                int gc = GC.CollectionCount(0);
                trace.Write(weather, Time.frameCount - 1, now, ms, steps, gc - previousCollections, gpuDelayed, elapsedMs);
                mainTrace.Write(Time.frameCount - 1, now);
                previousCollections = gc;
                if (slowest)
                {
                    longest = ms;
                    ticks = steps;
                    peakDraws = UnityEditor.UnityStats.drawCalls;
                    peakTris = UnityEditor.UnityStats.triangles;
                    var view = Camera.main;
                    if (view)
                    {
                        peakPosition = view.transform.position;
                        peakAngles = view.transform.eulerAngles;
                        peakFov = view.fieldOfView;
                    }
                }
                if (count < frames.Length && now - start < 5) return;
                if (failed)
                {
                    start = now;
                    ResetWindow();
                    return;
                }
                using var summarySample = summary.Auto();
                // Retain steady windows too, so a dip can be compared to recovery.
                Array.Sort(frames, 0, count);
                var cam = Camera.main;
                var size = cam ? $"{cam.scaledPixelWidth}x{cam.scaledPixelHeight} {cam.actualRenderingPath}" : "no camera";
                var line = new System.Text.StringBuilder(512);
                line.Append($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {scene} {size} hour={weather.hour:F1} snow={weather.SnowfallActive} " +
                    $"shadows={QualitySettings.shadowResolution} draws={UnityEditor.UnityStats.drawCalls} " +
                    $"tris={UnityEditor.UnityStats.triangles} unityMB={Profiler.GetTotalAllocatedMemoryLong() >> 20} " +
                    $"fps={count / (now - start):F1} median={frames[count / 2]:F1} p95={frames[count * 95 / 100]:F1} " +
                    $"GCs={GC.CollectionCount(0) - collections} worst_ms={longest:F1} ticks={ticks}");
                void Average(int index, string label)
                {
                    if (markers[index].isValid) line.Append($" {label}={totals[index] / count:F2}");
                }
                Average(0, "avgPlayer_ms");
                Average(2, "avgPhysics_ms");
                Average(3, "avgFixedScripts_ms");
                Average(4, "avgUpdateScripts_ms");
                Average(5, "avgLateScripts_ms");
                Average(12, "avgCamera_ms");
                if (gpuCount > 0)
                {
                    Array.Sort(gpu, 0, gpuCount);
                    line.Append($" gpuSamples={gpuCount} gpuMedian_ms={gpu[gpuCount / 2]:F2} gpuP95_ms={gpu[gpuCount * 95 / 100]:F2}");
                }
                line.Append($" peakDraws={peakDraws} peakTris={peakTris} peakCamera={peakPosition:F1} peakAngles={peakAngles:F1} peakFov={peakFov:F1}");
                if (weather.follow && weather.follow.TryGetComponent<CourtyardObjectEditor>(out var yard))
                    yard.AppendPopulation(line);
                line.Append($" target={Application.targetFrameRate} vsync={QualitySettings.vSyncCount} " +
                    $"interval={UnityEngine.Rendering.OnDemandRendering.renderFrameInterval} " +
                    $"window={UnityEditor.EditorWindow.focusedWindow?.GetType().Name}");
                for (int i = 0; i < names.Length; i++)
                    if (peak[i] >= 0) line.Append($" {names[i]}={peak[i]:F2}");
                try
                {
                    using var file = new StreamWriter(Path, !File.Exists(Path) || new FileInfo(Path).Length < 1024 * 1024);
                    file.WriteLine(line);
                }
                catch (IOException) { failed = true; }
                catch (UnauthorizedAccessException) { failed = true; }
                start = now;
                collections = GC.CollectionCount(0);
                ResetWindow();
            }

            public void Dispose()
            {
                trace.Dispose();
                mainTrace.Dispose();
                for (int i = 0; i < markers.Length; i++)
                    if (owned[i]) markers[i].enabled = false;
            }
        }
    }

    public sealed partial class CourtyardObjectEditor
    {
        internal void AppendPopulation(System.Text.StringBuilder line)
        {
            int driving = 0, ready = 0;
            foreach (var ai in streetCars)
            {
                if (!ai) continue;
                if (ai.isActiveAndEnabled) driving++;
                if (ai.awaitingFirstTrip) ready++;
            }
            line.Append($" traffic={driving} staged={ready} pedestrians={pedestrians?.Count ?? 0}" +
                $" tracks={!WorldAtmosphere.SnowTracksOff}");
        }
    }
}
#endif
