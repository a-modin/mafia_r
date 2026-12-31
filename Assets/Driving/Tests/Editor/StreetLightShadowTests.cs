using NUnit.Framework;
using UnityEngine;

namespace Driving.Tests
{
    public class StreetLightShadowTests
    {
        UnityEngine.SceneManagement.Scene testScene;
        GameObject fixture;
        GameObject lampRoot;
        WorldAtmosphere atmosphere;
        StreetLightShadows shadows;
        Light[] lights;

        [SetUp] public void SetUp()
        {
            fixture=new GameObject("Shadow quality tests");
            // The city intentionally limits casters. Test unrestricted lighting
            // independently of the scene left active by previous editor tests.
            // A previous Play Mode test can leave an unsaved untitled scene.
            // A preview scene is isolated even in that case.
            testScene = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(fixture, testScene);
            fixture.SetActive(false);
            atmosphere=fixture.AddComponent<WorldAtmosphere>();
            atmosphere.follow=fixture.AddComponent<TopDownCamera>();
            var camera = fixture.GetComponent<Camera>();
            camera.orthographic = true;
            camera.orthographicSize = 12f;
            camera.aspect = 1f;
            fixture.transform.SetPositionAndRotation(new Vector3(15, 30, 0), Quaternion.Euler(90, 0, 0));
            shadows=fixture.AddComponent<StreetLightShadows>();
            lampRoot=new GameObject("Shadow test lamps");
            lights=new Light[4];
            for(int i=0;i<lights.Length;i++)
            {
                lights[i]=new GameObject("Lamp "+i).AddComponent<Light>();
                lights[i].transform.SetParent(lampRoot.transform);
                lights[i].transform.position=new Vector3(5+i*10,6,0);
                lights[i].intensity=3;
                lights[i].range=2f;
            }
            atmosphere.streetLights=lights;
        }
        [TearDown] public void TearDown()
        {
            Object.DestroyImmediate(fixture);
            Object.DestroyImmediate(lampRoot);
            UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(testScene);
        }

        [Test]
        public void RecentShadowDepthsTransferOnlyExactMatchesAndEvictTheOldest()
        {
            var recent = new LampShadowCache.RecentDepths();
            var maps = new Texture2D[StreetLightShadows.CityBudget + 1];
            var tiles = new Mesh();
            var keys = new Hash128[maps.Length];
            try
            {
                var lamp = lights[0];
                for (int i = 0; i < maps.Length; i++)
                {
                    lamp.transform.position += Vector3.right;
                    keys[i] = LampShadowCache.LightKey(lamp, 1);
                    maps[i] = new Texture2D(4, 4);
                    recent.Store(keys[i], maps[i], i == 1 ? tiles : null);
                }
                Assert.IsFalse(maps[0]);
                Assert.IsFalse(recent.Take(keys[0], out _, out _));
                Assert.IsFalse(recent.Take(LampShadowCache.LightKey(lamp, 0), out _, out _));
                Assert.IsTrue(recent.Take(keys[1], out var hit, out var coverage));
                Assert.AreSame(maps[1], hit);
                Assert.AreSame(tiles, coverage);
                Assert.IsFalse(recent.Take(keys[1], out _, out _));
                recent.Clear();
                Assert.IsTrue(hit && coverage);
                Assert.IsFalse(maps[^1]);
            }
            finally
            {
                recent.Clear();
                foreach (var map in maps) if (map) Object.DestroyImmediate(map);
                if (tiles) Object.DestroyImmediate(tiles);
            }
        }

        [Test]
        public void ShadowBuffersWaitForCompressionAndKeepResolutionsSeparate()
        {
            var busy = LampShadowStorage.RentDepth(512);
            var compression = new System.Threading.Tasks.TaskCompletionSource<bool>();
            LampShadowStorage.RecycleDepth(busy, compression.Task);
            var next = LampShadowStorage.RentDepth(512);
            try
            {
                Assert.AreNotSame(busy, next);
                Assert.AreEqual(512 * 512 * sizeof(float), next.Length);
                LampShadowStorage.ReturnDepth(next);
                Assert.AreSame(next, LampShadowStorage.RentDepth(512));
                var high = LampShadowStorage.RentDepth(1024);
                Assert.AreEqual(1024 * 1024 * sizeof(float), high.Length);
                LampShadowStorage.ReturnDepth(high);
            }
            finally
            {
                LampShadowStorage.ReturnDepth(next);
                compression.SetResult(true);
            }
        }

        [Test]
        public void LampVolumesKeepBoundaryCastersAndFollowMovingLights()
        {
            var cache = new LampShadowCache();
            try
            {
                var lamp = lights[0];
                lamp.type = LightType.Spot;
                lamp.shadows = LightShadows.Soft;
                lamp.shadowCustomResolution = 512;
                var edge = new Bounds(lamp.transform.position + 3f * Vector3.right, 2f * Vector3.one);
                cache.SampleVolumes(lights);
                Assert.IsTrue(cache.Near(edge));
                lamp.transform.position -= Vector3.right;
                cache.SampleVolumes(lights);
                Assert.IsFalse(cache.Near(edge));
                lamp.transform.position += Vector3.right;
                lamp.enabled = false;
                cache.SampleVolumes(lights);
                Assert.IsFalse(cache.Near(edge));
            }
            finally { cache.Dispose(); }
        }

        [TestCase(true)]
        [TestCase(false)]
        public void ShadowTilesKeepSinglePixelsAtOppositeCorners(bool reversed)
        {
            const int size = 32;
            var depths = new float[size * size];
            System.Array.Fill(depths, reversed ? 0f : 1f);
            var bytes = new byte[depths.Length * sizeof(float)];
            LampShadowStorage.Coverage Tiles()
            {
                System.Buffer.BlockCopy(depths, 0, bytes, 0, bytes.Length);
                return new LampShadowStorage.Coverage(bytes, size, reversed);
            }
            Assert.IsEmpty(Tiles().vertices);
            depths[0] = .00001f;
            depths[^1] = .99999f;
            var result = Tiles();
            Assert.AreEqual(12, result.triangles.Length);
            Assert.AreEqual(new Vector3(-1, -1), result.vertices[0]);
            Assert.AreEqual(Vector3.zero, result.vertices[2]);
            Assert.AreEqual(Vector3.zero, result.vertices[4]);
            Assert.AreEqual(new Vector3(1, 1), result.vertices[6]);
        }

        [Test]
        public void LampCacheDependsOnProjectionAndSnowButNotColourOrBrightness()
        {
            var lamp = lights[0];
            lamp.type = LightType.Spot;
            lamp.shadowCustomResolution = 1024;
            var key = LampShadowCache.LightKey(lamp, 1);
            lamp.intensity = 0.6f;
            lamp.color = Color.blue;
            Assert.AreEqual(key, LampShadowCache.LightKey(lamp, 1));
            Assert.AreNotEqual(key, LampShadowCache.LightKey(lamp, .8f));
            lamp.shadowCustomResolution = 512;
            Assert.AreNotEqual(key, LampShadowCache.LightKey(lamp, 1));
            lamp.shadowCustomResolution = 1024;
            lamp.transform.position += Vector3.right;
            Assert.AreNotEqual(key, LampShadowCache.LightKey(lamp, 1));
            lamp.transform.position -= Vector3.right;
            lamp.spotAngle += 1;
            Assert.AreNotEqual(key, LampShadowCache.LightKey(lamp, 1));
        }

        [Test]
        public void LampCacheDistinguishesDentsWithUnchangedTopologyAndBounds()
        {
            var mesh = new Mesh();
            try
            {
                mesh.vertices = new[] { Vector3.zero, Vector3.up, Vector3.right, Vector3.one * .25f, Vector3.one };
                mesh.triangles = new[] { 0, 1, 3, 0, 3, 2 };
                var key = LampShadowCaster.Geometry(mesh);
                var vertices = mesh.vertices;
                vertices[3] += Vector3.forward * .1f;
                mesh.vertices = vertices;
                Assert.AreNotEqual(key, LampShadowCaster.Geometry(mesh));
            }
            finally { Object.DestroyImmediate(mesh); }
        }

        [Test]
        public void DepthCacheRoundTripsWithoutQuantizationAndIgnoresTruncatedFiles()
        {
            string path = System.IO.Path.Combine(Application.temporaryCachePath, System.Guid.NewGuid() + ".bin");
            try
            {
                var bytes = new byte[32 * 32 * sizeof(float)];
                new System.Random(712).NextBytes(bytes);
                Assert.IsTrue(LampShadowStorage.Save(path, 32, bytes).Result);
                CollectionAssert.AreEqual(bytes, LampShadowStorage.Load(path, 32).Result);
                using (var stream = System.IO.File.OpenWrite(path)) stream.SetLength(40);
                Assert.IsNull(LampShadowStorage.Load(path, 32).Result);
            }
            finally { System.IO.File.Delete(path); }
        }

        [Test]
        public void ShadowHandoverFadesWithoutAllocatingAFourthMap()
        {
            foreach (var light in lights) light.range = 30;
            shadows.SelectShadows(lights, atmosphere.follow, lights[0].transform.position);
            shadows.AdvanceShadows(0);
            shadows.AdvanceShadows(.075f);
            shadows.AdvanceShadows(.075f);
            Assert.AreEqual(1f, lights[0].shadowStrength);
            shadows.SelectShadows(lights, atmosphere.follow, lights[3].transform.position);
            shadows.AdvanceShadows(.075f);
            Assert.That(lights[0].shadowStrength, Is.InRange(.4f, .6f));
            Assert.AreEqual(LightShadows.None, lights[3].shadows);
            shadows.AdvanceShadows(.075f);
            Assert.AreEqual(LightShadows.None, lights[0].shadows);
            Assert.AreEqual(LightShadows.Soft, lights[3].shadows);
            Assert.Less(lights[3].shadowStrength, .01f);
            shadows.AdvanceShadows(.075f);
            Assert.That(lights[3].shadowStrength, Is.InRange(.4f, .6f));
            Assert.AreEqual(3, shadows.ActiveLights);
        }

        [Test]
        public void CityShadowsStayLocalWhenCameraMoves()
        {
            foreach (var light in lights) light.range = 30;
            shadows.SelectShadows(lights, atmosphere.follow, lights[0].transform.position);
            Assert.IsTrue(shadows.Selected(lights[0]));
            Assert.IsTrue(shadows.Selected(lights[1]));
            Assert.IsTrue(shadows.Selected(lights[2]));
            Assert.IsFalse(shadows.Selected(lights[3]));
            atmosphere.follow.transform.position = new Vector3(35, 30, 0);
            shadows.SelectShadows(lights, atmosphere.follow, lights[3].transform.position);
            Assert.IsFalse(shadows.Selected(lights[0]));
            Assert.IsTrue(shadows.Selected(lights[3]));
            lights[3].gameObject.SetActive(false);
            lights[2].intensity = 0;
            shadows.SelectShadows(lights, atmosphere.follow, lights[3].transform.position);
            Assert.IsFalse(shadows.Selected(lights[3]));
            Assert.IsFalse(shadows.Selected(lights[2]));
        }

        [Test]
        public void CityCellsStraddleOriginAndIgnoreHeight()
        {
            Assert.AreEqual(new Vector2Int(-1, 0), CourtyardObjectEditor.District(new Vector3(-.01f, 130, 0)));
            Assert.AreEqual(new Vector2Int(1, -2), CourtyardObjectEditor.District(new Vector3(32, 0, -32.1f)));
        }

        [Test] public void AllLampsLightingTheFrameGetFullQuality()
        {
            shadows.Refresh();
            Assert.That(lights[0].shadowCustomResolution,Is.EqualTo(1024));
            Assert.That(lights[1].shadowCustomResolution,Is.EqualTo(1024));
            Assert.That(lights[2].shadowCustomResolution,Is.EqualTo(1024));
            Assert.That(lights[3].shadowCustomResolution,Is.EqualTo(256));
            // An offscreen source can still illuminate a visible tree.
            lights[3].range = 12f;
            shadows.Refresh();
            Assert.That(lights[3].shadowCustomResolution,Is.EqualTo(1024));
            atmosphere.follow.transform.position=new Vector3(40,30,0);
            shadows.Refresh();
            Assert.That(lights[0].shadowCustomResolution,Is.EqualTo(256));
            Assert.That(lights[2].shadowCustomResolution,Is.EqualTo(1024));
            Assert.That(shadows.ActiveLights,Is.EqualTo(4));
            foreach(var light in lights) Assert.That(light.shadows,Is.EqualTo(LightShadows.Soft));
        }
        [Test] public void UnlitAndDisabledLampsDoNotConsumeTheQualityBudget()
        {
            lights[0].intensity=0;
            lights[1].enabled=false;
            shadows.Refresh();
            Assert.That(lights[0].shadows,Is.EqualTo(LightShadows.None));
            Assert.That(lights[1].shadows,Is.EqualTo(LightShadows.None));
            Assert.That(lights[2].shadowCustomResolution,Is.EqualTo(1024));
            Assert.That(lights[3].shadowCustomResolution,Is.EqualTo(256));
            shadows.SetEnabled(false);
            foreach(var light in lights) Assert.That(light.shadows,Is.EqualTo(LightShadows.None));
        }
        [Test] public void MissingCameraKeepsAllShadowsAtBaseQuality()
        {
            atmosphere.follow=null;
            shadows.Refresh();
            Assert.That(shadows.ActiveLights,Is.EqualTo(4));
            foreach(var light in lights) Assert.That(light.shadowCustomResolution,Is.EqualTo(256));
        }
    }
}
