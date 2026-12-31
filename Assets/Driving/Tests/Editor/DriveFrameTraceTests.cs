using System;
using System.Globalization;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Profiling;

namespace Driving.Tests
{
    public sealed class DriveFrameTraceTests
    {
        [Test]
        public void NewImpactColumnsPreservePreviousCaptureInSeparateFile()
        {
            string path = Path.GetTempFileName();
            string pattern = Path.GetFileNameWithoutExtension(path) + ".legacy-*.csv";
            string[] backups = Array.Empty<string>();
            try
            {
                const string old = "frame,ms\n42,30\n";
                File.WriteAllText(path, old);
                using (var frames = new DriveFrameTrace("NewCourtyard", Array.Empty<string>()))
                using (var main = new DriveMainTrace(frames, path))
                    main.Write(43, 12.25);
                backups = Directory.GetFiles(Path.GetDirectoryName(path), pattern);
                Assert.That(backups, Has.Length.EqualTo(1));
                Assert.That(File.ReadAllText(backups[0]), Is.EqualTo(old));
                var rows = File.ReadAllLines(path);
                Assert.That(rows, Has.Length.EqualTo(2));
                Assert.That(rows[0], Does.Contain("Driving.VehicleCollision_ms"));
                Assert.That(rows[0], Does.Contain("Driving.BodyImpact_ms"));
                Assert.That(rows[0], Does.Contain("Driving.DentNormals_ms"));
            }
            finally
            {
                File.Delete(path);
                foreach (string backup in backups) File.Delete(backup);
            }
        }

        [Test]
        public void MainThreadLogSharesFrameKeysAndKeepsOriginalFormat()
        {
            string path = Path.GetTempFileName(), mainPath = Path.GetTempFileName();
            var root = new GameObject("Thread trace fixture");
            root.SetActive(false);
            try
            {
                var world = root.AddComponent<WorldAtmosphere>();
                using (var frames = new DriveFrameTrace("NewCourtyard", new[] { "Camera.Render" }, path))
                using (var main = new DriveMainTrace(frames, mainPath))
                {
                    frames.Write(world, 41, 12.25, 16, 1, 0, -1, new[] { 4.5 });
                    main.Write(41, 12.25);
                    main.Write(42, 12.27);
                }
                var source = File.ReadAllLines(path);
                var rows = File.ReadAllLines(mainPath);
                Assert.That(source[0], Does.EndWith(",Camera.Render_ms"));
                Assert.That(rows, Has.Length.EqualTo(3));
                var names = rows[0].Split(',');
                Assert.That(names, Is.Unique);
                Assert.That(rows[1].Split(','), Has.Length.EqualTo(names.Length));
                Assert.That(rows[2].Split(','), Has.Length.EqualTo(names.Length));
                CollectionAssert.AreEqual(source[1].Split(',')[..4], rows[1].Split(',')[..4]);
                Assert.That(rows[2].Split(',')[2], Is.EqualTo("42"));
                foreach (var part in Enum.GetNames(typeof(MainPart)))
                {
                    Assert.That(Recorder.Get("Driving." + part).isValid, Is.True, part);
                    Assert.That(names, Has.Member("Driving." + part + "_ms"));
                    Assert.That(names, Has.Member("Driving." + part + "_calls"));
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                File.Delete(path);
                File.Delete(mainPath);
            }
        }

        [Test]
        public void RecordersExistBeforeFirstUse()
        {
            foreach (var name in DriveMarkers.Names(Array.Empty<string>()))
                Assert.That(Recorder.Get(name).isValid, Is.True, name);
        }

        [Test]
        public void FrameRowsDoNotAllocatePerCounter()
        {
            string path = Path.GetTempFileName();
            var root = new GameObject("Frame trace allocations");
            root.SetActive(false);
            try
            {
                var world = root.AddComponent<WorldAtmosphere>();
                var names = DriveMarkers.Names(new[] { "Camera.Render" });
                var times = new double[names.Length];
                times[0] = 9.125;
                using var trace = new DriveFrameTrace("NewCourtyard", names, path);
                trace.Write(world, 10, 4, 20, 1, 0, -1, times);
                trace.Write(world, 11, 4.1, 20, 1, 0, -1, times);
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 12; i < 22; i++)
                    trace.Write(world, i, 4.1 + i * .01, 20, 1, 0, -1, times);
                long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
                Assert.Less(bytes, 4096, "No temporary format buffers per counter");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                File.Delete(path);
            }
        }

        [Test]
        public void RecordsSlowFramesAndRecoveryWithoutLocaleOrBufferLoss()
        {
            string path = Path.GetTempFileName();
            var root = new GameObject("Frame trace fixture");
            root.SetActive(false);
            var original = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ru-RU");
                var world = root.AddComponent<WorldAtmosphere>();
                world.follow = root.AddComponent<TopDownCamera>();
                world.follow.target = root.transform;
                var lights = root.AddComponent<StreetLightShadows>();
                root.transform.position = new Vector3(12.5f, 0, -10.25f);
                var names = DriveMarkers.Names(new[] { "Camera.Render" });
                var times = new double[names.Length];
                times[0] = 9.125;
                times[^1] = 3.125;
                using (var trace = new DriveFrameTrace("NewCourtyard", names, path))
                {
                    trace.Write(world, 10, 4, 20, 1, 0, -1, times);
                    lights.cacheStaticShadows = false;
                    trace.Write(world, 11, 4.04, 40, 2, 1, -1, times);
                }
                using (var trace = new DriveFrameTrace("NewCourtyard", names, path))
                    trace.Write(world, 12, 4.056, 16, 1, 0, 7.5, times);

                var rows = File.ReadAllLines(path);
                Assert.That(rows, Has.Length.EqualTo(4));
                var columns = rows[0].Split(',');
                for (int i = 1; i < rows.Length; i++)
                    Assert.That(rows[i].Split(','), Has.Length.EqualTo(columns.Length));
                string Value(int i, string field) => rows[i].Split(',')[Array.IndexOf(columns, field)];
                Assert.That(Value(1, "cache_on"), Is.EqualTo("1"));
                Assert.That(Value(2, "cache_on"), Is.EqualTo("0"));
                Assert.That(Value(1, "below50"), Is.EqualTo("0"));
                Assert.That(Value(2, "below50"), Is.EqualTo("1"));
                Assert.That(Value(3, "below50"), Is.EqualTo("0"));
                Assert.That(Value(2, "x"), Is.EqualTo("12.50"));
                Assert.That(Value(2, "z"), Is.EqualTo("-10.25"));
                Assert.That(Value(2, "physics_steps"), Is.EqualTo("2"));
                Assert.That(Value(2, "gc_count"), Is.EqualTo("1"));
                Assert.That(Value(2, "Camera.Render_ms"), Is.EqualTo("9.125"));
                Assert.That(Value(2, "Driving.LampCapture_ms"), Is.EqualTo("3.125"));
                Assert.That(Value(3, "gpu_delayed_ms"), Is.EqualTo("7.500"));
            }
            finally
            {
                CultureInfo.CurrentCulture = original;
                UnityEngine.Object.DestroyImmediate(root);
                File.Delete(path);
            }
        }
    }
}
