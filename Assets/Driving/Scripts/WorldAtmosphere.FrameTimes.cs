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
            readonly string[] names = {
                "PlayerLoop", "EditorLoop", "Physics.Simulate", "FixedUpdate.ScriptRunBehaviourFixedUpdate",
                "Update.ScriptRunBehaviourUpdate", "PreLateUpdate.ScriptRunBehaviourLateUpdate",
                "Render.OpaqueGeometry", "Render.TransparentGeometry", "Gfx.WaitForPresentOnGfxThread",
                "Gfx.WaitForRenderThread", "GC.Collect", "GC.Incremental.Collect"
            };
            readonly Recorder[] markers;
            readonly bool[] owned;
            readonly double[] peak;
            readonly float[] frames = new float[1024];
            double start, previous, playerMs;
            float longest;
            int count, ticks, collections;
            bool first = true, failed;

            internal FrameLog(string scene)
            {
                this.scene = scene;
                markers = new Recorder[names.Length];
                owned = new bool[names.Length];
                peak = new double[names.Length];
                for (int i = 0; i < names.Length; i++)
                {
                    var r = markers[i] = Recorder.Get(names[i]);
                    if (!r.isValid || r.enabled) continue;
                    owned[i] = r.enabled = true;
                }
                start = Time.realtimeSinceStartupAsDouble + 2;
            }

            internal void Sample(WorldAtmosphere weather)
            {
                if (failed) return;
                double now = Time.realtimeSinceStartupAsDouble;
                if (SceneModeSwitch.IsPaused || (!Application.isFocused && !Application.isBatchMode) ||
                    UnityEditor.EditorApplication.isCompiling)
                {
                    start = now + 1;
                    previous = playerMs = count = 0;
                    longest = 0;
                    return;
                }
                if (now < start) return;
                if (previous == 0) { previous = now; collections = GC.CollectionCount(0); return; }
                float ms = (float)((now - previous) * 1000);
                previous = now;
                frames[count++] = ms;
                if (markers[0].isValid) playerMs += markers[0].elapsedNanoseconds * 1e-6;
                if (ms > longest)
                {
                    longest = ms;
                    ticks = markers[2].isValid ? markers[2].sampleBlockCount : -1;
                    for (int i = 0; i < markers.Length; i++)
                        peak[i] = markers[i].isValid ? markers[i].elapsedNanoseconds * 1e-6 : -1;
                }
                if (count < frames.Length && now - start < 5) return;
                if (first || longest >= 50 || now - start > count / 30.0)
                {
                    Array.Sort(frames, 0, count);
                    var cam = Camera.main;
                    var size = cam ? $"{cam.scaledPixelWidth}x{cam.scaledPixelHeight} {cam.actualRenderingPath}" : "no camera";
                    var line = new System.Text.StringBuilder(512);
                    line.Append($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {scene} {size} hour={weather.hour:F1} snow={weather.SnowfallActive} " +
                        $"shadows={QualitySettings.shadowResolution} draws={UnityEditor.UnityStats.drawCalls} " +
                        $"tris={UnityEditor.UnityStats.triangles} unityMB={Profiler.GetTotalAllocatedMemoryLong() >> 20} " +
                        $"fps={count / (now - start):F1} median={frames[count / 2]:F1} p95={frames[count * 95 / 100]:F1} " +
                        $"GCs={GC.CollectionCount(0) - collections} worst_ms={longest:F1} ticks={ticks}");
                    if (markers[0].isValid) line.Append($" avgPlayer_ms={playerMs / count:F2}");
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
                    first = false;
                }
                start = now;
                collections = GC.CollectionCount(0);
                playerMs = 0;
                count = 0;
                longest = 0;
            }

            public void Dispose()
            {
                for (int i = 0; i < markers.Length; i++)
                    if (owned[i]) markers[i].enabled = false;
            }
        }
    }
}
#endif
