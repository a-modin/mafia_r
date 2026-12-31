using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using Driving.Editor;
namespace Driving.Tests
{
    public class SnowAndLightsTests
    {
        [TearDown] public void Cleanup()=>EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        [Test]
        public void SingleBlueBeaconRotatesAndSwitchesOffWithoutACar()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/BlueBeacon/Blue Beacon.prefab");
            var bar = Object.Instantiate(prefab).GetComponent<VehicleLightbar>();
            Assert.IsNull(bar.redLight);
            Assert.IsFalse(bar.blueLight.enabled);
            Assert.IsFalse(new UnityEditor.SerializedObject(bar).FindProperty("playSiren").boolValue);
            Assert.That(Vector3.Distance(bar.blueLens.bounds.center, bar.blueLight.transform.position),
                Is.LessThan(.002f));
            bar.SetFlashing(true);
            var glare = bar.blueLight.GetComponentInChildren<MeshRenderer>();
            Assert.IsTrue(glare.enabled && bar.blueLight.enabled);
            var beam = bar.blueLight.cookie;
            bar.Advance(.3125f);
            Assert.AreNotSame(beam, bar.blueLight.cookie);
            var block = new MaterialPropertyBlock();
            bar.blueLens.GetPropertyBlock(block);
            Assert.That(block.GetVector("_RotorAxis").z, Is.EqualTo(1f).Within(.001f));
            Assert.AreEqual(1f, block.GetFloat("_Pulse"));
            bar.SetFlashing(false);
            bar.blueLens.GetPropertyBlock(block);
            Assert.AreEqual(0f, block.GetFloat("_Pulse"));
            Assert.IsFalse(glare.enabled || bar.blueLight.enabled);
        }

        [Test]
        public void LilacBranchesFollowSharedSnowAtEveryLOD()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var weather = new GameObject("Weather").AddComponent<WorldAtmosphere>();
            weather.SetHouseSnowAmount(.5f);
            var lilac = Object.Instantiate(Resources.Load<GameObject>("WinterLilac"));
            var start = typeof(CourtyardPropSnow).GetMethod("Start", BindingFlags.Instance | BindingFlags.NonPublic);
            foreach (var snow in lilac.GetComponentsInChildren<CourtyardPropSnow>())
                start.Invoke(snow, null);
            var levels = lilac.GetComponent<LODGroup>().GetLODs();
            Assert.AreEqual(3, levels.Length);
            foreach (var level in levels)
            {
                Assert.AreEqual(2, level.renderers.Length);
                var branch = level.renderers[0];
                var cover = level.renderers[1];
                Assert.AreEqual(branch.transform, cover.transform.parent);
                Assert.AreSame(Resources.Load<Material>("Bench Snow"), cover.sharedMaterial);
                Assert.IsTrue(cover.enabled);
                Assert.Greater(cover.GetComponent<MeshFilter>().sharedMesh.vertexCount, 0);
                Assert.That(branch.GetComponent<CourtyardPropSnow>().VisibleDepth, Is.EqualTo(.0075f).Within(.00001f));
            }
            weather.SetHouseSnowAmount(0);
            Assert.IsTrue(levels.All(level => !level.renderers[1].enabled));
            weather.SetHouseSnowAmount(1);
            foreach (var snow in lilac.GetComponentsInChildren<CourtyardPropSnow>())
                Assert.That(snow.VisibleDepth, Is.EqualTo(.015f).Within(.00001f));
        }

        [TestCase("VAZ2106")]
        [TestCase("VAZ2109")]
        public void LightbarFollowsMilitiaPaintAndFlashesPerCar(string model)
        {
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                $"Assets/Driving/Models/{model}/{model} Parked.prefab");
            var paint = Object.Instantiate(prefab).GetComponent<VehiclePaint>();
            var other = Object.Instantiate(prefab).GetComponent<VehiclePaint>();
            Assert.IsNull(paint.Lightbar);
            int militia = System.Array.FindIndex(paint.palette, m => m.name == "Милиция");
            Assert.That(militia, Is.GreaterThanOrEqualTo(0));
            paint.Apply(militia);
            other.Apply(militia);
            var bar = paint.Lightbar;
            Assert.IsNotNull(bar);
            Assert.IsFalse(UnityEditor.ShaderUtil.ShaderHasError(bar.blueLens.sharedMaterial.shader));
            var block = new MaterialPropertyBlock();
            float Pulse(Renderer lens)
            {
                lens.GetPropertyBlock(block);
                return block.GetFloat("_Pulse");
            }
            Assert.IsFalse(bar.Flashing || bar.blueLight.enabled || bar.redLight.enabled);
            bar.SetFlashing(true);
            Assert.IsTrue(bar.blueLight.enabled && bar.redLight.enabled);
            Assert.AreEqual(1f, Pulse(bar.blueLens));
            Assert.AreEqual(0f, Pulse(other.Lightbar.blueLens));
            Assert.IsFalse(other.Lightbar.blueLight.enabled);
            var firstBeam = bar.blueLight.cookie;
            bar.Advance(.3125f);
            Assert.IsTrue(bar.redLight.enabled && bar.blueLight.enabled);
            Assert.AreNotSame(firstBeam, bar.blueLight.cookie);
            Assert.AreEqual(1f, Pulse(bar.redLens));
            Assert.AreEqual(1f, Pulse(bar.blueLens));
            bar.Advance(.3125f);
            Assert.AreSame(firstBeam, bar.blueLight.cookie);
            bar.SetFlashing(false);
            Assert.IsTrue(bar.gameObject.activeSelf);
            Assert.IsFalse(bar.blueLight.enabled || bar.redLight.enabled);
            Assert.AreEqual(0f, Pulse(bar.redLens));
            bar.SetFlashing(true);
            paint.Apply(0);
            Assert.IsNull(paint.Lightbar);
            Assert.IsFalse(bar.gameObject.activeSelf || bar.Flashing || bar.blueLight.enabled);
            paint.Apply(militia);
            Assert.IsFalse(paint.Lightbar.Flashing);
            paint.GetComponent<VehicleController>().EquipmentDisabled = true;
            bar.SetFlashing(true);
            Assert.IsFalse(bar.Flashing);
        }

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator PatrolSirensPlayIndependently()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new UnityEngine.TestTools.EnterPlayMode();
            if (!Object.FindFirstObjectByType<AudioListener>())
                new GameObject("Listener").AddComponent<AudioListener>();
            VehicleLightbar Spawn(string model, float x)
            {
                var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                    $"Assets/Driving/Models/{model}/{model} Parked.prefab");
                var paint = Object.Instantiate(prefab, Vector3.right * x, Quaternion.identity).GetComponent<VehiclePaint>();
                paint.ApplyLightbarPaint();
                return paint.Lightbar;
            }
            var left = Spawn("VAZ2106", -8);
            var right = Spawn("VAZ2109", 8);
            left.SetFlashing(true);
            right.SetFlashing(true);
            yield return null;
            var a = left.GetComponent<AudioSource>();
            var b = right.GetComponent<AudioSource>();
            Assert.IsTrue(a.isPlaying && b.isPlaying && a.loop && b.loop);
            Assert.AreSame(Resources.Load<AudioClip>("MilitiaSiren"), a.clip);
            Assert.AreSame(a.clip, b.clip);
            Assert.AreNotEqual(a.timeSamples, b.timeSamples);
            VehicleAudio.SetPerspective(a, left.GetComponentInParent<VehicleAudio>(), true);
            Assert.AreEqual(1f, a.spatialBlend);
            foreach (var source in new[] { a, b })
            {
                Assert.That(source.volume, Is.EqualTo(.09f).Within(.001f));
                Assert.That(source.dopplerLevel, Is.EqualTo(1f));
                Assert.That(source.rolloffMode, Is.EqualTo(AudioRolloffMode.Custom));
                var gain = source.GetCustomCurve(AudioSourceCurveType.CustomRolloff);
                var cutoff = source.GetComponent<AudioLowPassFilter>().customCutoffCurve;
                Assert.That(gain.Evaluate(0), Is.EqualTo(1f).Within(.001f));
                Assert.That(gain.Evaluate(30f / source.maxDistance), Is.EqualTo(.45f).Within(.001f));
                Assert.That(gain.Evaluate(1), Is.Zero.Within(.001f));
                Assert.That(cutoff.Evaluate(60f / source.maxDistance) * 21990f + 10f, Is.EqualTo(1800f).Within(2f));
                for (int i = 1; i <= 100; i++)
                {
                    float d = i / 100f;
                    Assert.That(gain.Evaluate(d), Is.LessThanOrEqualTo(gain.Evaluate(d - .01f) + .00001f));
                    Assert.That(cutoff.Evaluate(d), Is.LessThan(cutoff.Evaluate(d - .01f)));
                }
            }
            left.SetFlashing(false);
            Assert.IsFalse(a.isPlaying);
            Assert.IsTrue(b.isPlaying);
            left.SetFlashing(true);
            Assert.IsTrue(a.isPlaying);
            Assert.AreEqual(1, left.GetComponents<AudioSource>().Length);
            Assert.AreEqual(1, left.GetComponents<AudioLowPassFilter>().Length);
            right.gameObject.SetActive(false);
            Assert.IsFalse(b.isPlaying);
            Assert.IsTrue(a.isPlaying);
            yield return new UnityEngine.TestTools.ExitPlayMode();
        }

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator LightbarBreaksOnExplosionAndReturnsAfterRepair()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new UnityEngine.TestTools.EnterPlayMode();
            foreach (var model in new[] { "VAZ2106", "VAZ2109" })
            {
                var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                    $"Assets/Driving/Models/{model}/{model} Parked.prefab");
                var car = Object.Instantiate(prefab);
                var paint = car.GetComponent<VehiclePaint>();
                paint.ApplyLightbarPaint();
                var bar = paint.Lightbar;
                var housing = bar.transform.Find("Centre housing").GetComponent<Renderer>();
                var original = housing.sharedMaterial;
                var damage = car.GetComponent<VehicleDamage>();
                bar.SetFlashing(true);
                damage.Explode(0);
                Assert.IsFalse(bar.GetComponent<AudioSource>().isPlaying);
                Assert.IsFalse(bar.Flashing || bar.blueLight.enabled || bar.redLight.enabled);
                Assert.IsFalse(bar.blueLens.gameObject.activeInHierarchy || bar.redLens.gameObject.activeInHierarchy);
                Assert.That(housing.sharedMaterial.color.maxColorComponent, Is.LessThan(.1f));
                Assert.That(bar.GetComponentsInChildren<Renderer>().Any(r => r.enabled && r.name == "Beacon glare"), Is.False);

                damage.Restore();
                Assert.AreSame(original, housing.sharedMaterial);
                Assert.IsTrue(bar.blueLens.gameObject.activeInHierarchy && bar.redLens.gameObject.activeInHierarchy);
                bar.SetFlashing(true);
                Assert.IsTrue(bar.GetComponent<AudioSource>().isPlaying);
                Assert.IsTrue(bar.blueLight.enabled && bar.redLight.enabled);
                Object.Destroy(car);
                yield return null;
            }
            yield return new UnityEngine.TestTools.ExitPlayMode();
        }

        [Test]
        public void SamaraBeaconLightsTheStreetButNotTheDriver()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("Requires a graphics device.");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = Color.black;
            var car = Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/VAZ2109/VAZ2109 Parked.prefab"));
            var paint = car.GetComponent<VehiclePaint>();
            paint.Apply(System.Array.FindIndex(paint.palette, m => m.name == "Милиция"));
            var bar = paint.Lightbar;
            car.transform.rotation = Quaternion.Euler(4, 64, 0);
            foreach (var lamp in car.GetComponentsInChildren<Light>()) lamp.enabled = false;
            // Probe the light itself, without relying on roof shadows or vehicle layers.
            foreach (var surface in car.GetComponentsInChildren<Renderer>()) surface.enabled = false;
            var target = GameObject.CreatePrimitive(PrimitiveType.Quad);
            var camera = new GameObject("Beacon probe").AddComponent<Camera>();
            camera.nearClipPlane = .01f;
            camera.orthographic = true;
            camera.orthographicSize = .1f;
            camera.renderingPath = RenderingPath.Forward;
            var rt = RenderTexture.GetTemporary(32, 32, 16);
            var pixel = new Texture2D(1, 1, TextureFormat.RGB24, false);
            var previous = RenderTexture.active;
            float Spill(Light lamp, Vector3 local)
            {
                var p = car.transform.TransformPoint(local);
                var forward = (p - lamp.transform.position).normalized;
                target.transform.SetPositionAndRotation(p, Quaternion.LookRotation(forward));
                camera.transform.SetPositionAndRotation(p - forward * .15f, target.transform.rotation);
                camera.targetTexture = rt;
                Color Read()
                {
                    camera.Render();
                    RenderTexture.active = rt;
                    pixel.ReadPixels(new Rect(16,16,1,1), 0, 0);
                    return pixel.GetPixel(0,0);
                }
                lamp.enabled = false;
                Color baseline = Read();
                lamp.enabled = true;
                return (Read() - baseline).maxColorComponent;
            }
            try
            {
                bar.SetFlashing(true);
                foreach (var lamp in new[] { bar.blueLight, bar.redLight })
                {
                    Assert.IsTrue(lamp.enabled);
                    Assert.That(Spill(lamp, new Vector3(-.34f,1.19f,-.08f)), Is.LessThan(.04f));
                    Assert.That(Spill(lamp, new Vector3(0,.86f,.63f)), Is.LessThan(.04f));
                    float side = Mathf.Sign(lamp.transform.localPosition.x);
                    Assert.That(Spill(lamp, new Vector3(side * 1.7f,1.22f,0)), Is.GreaterThan(.1f));
                    Assert.That(Spill(lamp, new Vector3(side * 3f,0,0)), Is.GreaterThan(.2f));
                    Assert.That(Spill(lamp, new Vector3(side * 5f,1f,0)), Is.GreaterThan(.1f));
                    bar.Advance(.3125f);
                    Assert.That(Spill(lamp, new Vector3(side * 5f,1f,0)), Is.LessThan(.1f));
                }
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
                Object.DestroyImmediate(pixel);
            }
        }

        [Test]
        public void SamaraSideRepeatersFlashWithTheOtherIndicators()
        {
            var car = Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/VAZ2109/VAZ2109 Parked.prefab"));
            var panels = car.GetComponent<VehicleInteractions>();
            var block = new MaterialPropertyBlock();
            Assert.AreEqual(6, panels.indicatorLenses.Length);
            panels.SetHazards(true);
            foreach (float elapsed in new[] { .1f, .5f })
            {
                panels.Advance(elapsed);
                foreach (var lens in panels.indicatorLenses)
                {
                    lens.GetPropertyBlock(block);
                    Assert.AreEqual(elapsed < .5f, block.GetColor("_EmissionColor").r > 0f, lens.name);
                }
            }
        }

        [Test]
        public void WipersLosePowerMidStrokeAndWaitForRestart()
        {
            var car = Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/VAZ2109/VAZ2109 Parked.prefab"));
            var engine = car.GetComponent<VehicleController>();
            var panels = car.GetComponent<VehicleInteractions>();
            var blade = car.GetComponentsInChildren<Transform>(true).First(t => t.name == "Left wiper");
            engine.SetEngineRunning(true);
            panels.SetWipersEnabled(true);
            var parked = blade.localRotation;
            panels.Advance(1.35f);
            var stopped = blade.localRotation;
            Assert.Greater(Quaternion.Angle(parked, stopped), 1f);
            engine.SetEngineRunning(false);
            Assert.IsFalse(panels.WipersEnabled);
            panels.Advance(4f);
            Assert.AreEqual(stopped, blade.localRotation);
            engine.SetEngineRunning(true);
            panels.Advance(.5f);
            Assert.AreEqual(stopped, blade.localRotation);
            panels.Advance(.7f);
            Assert.Greater(Quaternion.Angle(stopped, blade.localRotation), 1f);
        }

        [Test]
        public void SamaraSnowCoversTheScuttleAndWipersClearTheWindshield()
        {
            var car = Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/VAZ2109/VAZ2109 Parked.prefab"));
            var cover = car.GetComponent<VehicleSnowCover>();
            cover.covered = true;
            typeof(VehicleSnowCover).GetMethod("LateUpdate", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(cover, null);
            var panels = car.GetComponent<VehicleInteractions>();
            var meshes = car.GetComponentsInChildren<MeshFilter>(true);
            var fixedSnow = meshes.Single(m => m.name.EndsWith("· Body")).sharedMesh;
            var hoodSnow = meshes.Single(m => m.name.EndsWith("· Hood")).sharedMesh;
            foreach (var mesh in new[] { fixedSnow, hoodSnow })
            {
                Assert.That(mesh.uv3.Length, Is.EqualTo(mesh.vertexCount), "settled surface positions");
                Assert.That(mesh.uv4.Length, Is.EqualTo(mesh.vertexCount), "settled surface normals");
            }
            Assert.That(fixedSnow.vertices.Any(v => Mathf.Abs(v.x) < .01f && v.z > .88f && v.z < .96f && v.y > .94f),
                "snow between windshield and hood stays on the body");
            var front = meshes.Single(m => m.name.EndsWith("· Glass_Windshield")).GetComponent<MeshRenderer>();
            Assert.IsTrue(front.enabled);
            // The glass clears independently, but its top and bottom edges must meet the body cap.
            var body = meshes.Single(m => m.name.EndsWith("· Body")).transform;
            var glass = front.GetComponent<MeshFilter>().sharedMesh;
            var points = fixedSnow.vertices;
            var normals = fixedSnow.normals;
            var glassNormals = glass.normals;
            var joins = glass.vertices.Select((p, i) => new {
                point = body.InverseTransformPoint(front.transform.TransformPoint(p)),
                normal = body.InverseTransformDirection(front.transform.TransformDirection(glassNormals[i]))
            }).Where(v => Enumerable.Range(0, points.Length).Any(i =>
                (v.point - points[i]).sqrMagnitude < 1e-9f && Vector3.Dot(v.normal, normals[i]) > .999f)).ToArray();
            foreach (int side in new[] { -1, 0, 1 })
            {
                var strip = joins.Where(v => Mathf.Abs(v.point.x - side * .55f) < .13f);
                Assert.IsTrue(strip.Any(v => v.point.y > 1.35f), "windshield to roof");
                Assert.IsTrue(strip.Any(v => v.point.y < 1.15f), "windshield to scuttle");
            }
            car.GetComponent<VehicleController>().SetEngineRunning(true);
            panels.SetWipersEnabled(true);
            for (int i = 0; i < 90; i++) panels.Advance(.1f);
            var block = new MaterialPropertyBlock();
            front.GetPropertyBlock(block);
            Assert.That(block.GetVector("_WipeProgress").z, Is.GreaterThan(.98f));
        }

        [TestCase("MercedesW140/MercedesW140 FiveSpoke", "Glass_Windshield")]
        [TestCase("MercedesW140/MercedesW140 FiveSpoke", "Glass_Rear")]
        [TestCase("GAZ3102/GAZ3102 Parked", "Glass_Windshield")]
        [TestCase("GAZ3102/GAZ3102 Parked", "Glass_Rear")]
        [TestCase("LC80/LC80 Parked", "Glass_Windshield")]
        [TestCase("ZJ/ZJ Parked", "Glass_Windshield")]
        [TestCase("Audi80/Audi80 Parked", "Glass_Windshield")]
        [TestCase("LC80/LC80 Parked", "Glass_Rear")]
        [TestCase("ZJ/ZJ Parked", "Glass_Rear")]
        [TestCase("Audi80/Audi80 Parked", "Glass_Rear")]
        public void ContactFilmFollowsItsOwnGlass(string model, string pane)
        {
            var car = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/" + model + ".prefab");
            var meshes = car.GetComponentsInChildren<MeshFilter>(true);
            var glass = meshes.Single(m => m.name == pane);
            var film = meshes.Single(m => m.name == "Contact snow " + pane);
            var points = glass.sharedMesh.vertices;
            var normals = film.sharedMesh.normals;
            var vertices = film.sharedMesh.vertices;
            Assert.That(vertices.Length, Is.GreaterThan(30));
            for (int i = 0; i < vertices.Length; i++)
            {
                var contact = glass.transform.InverseTransformPoint(film.transform.TransformPoint(vertices[i]));
                var nearest = points.OrderBy(p => (p - contact).sqrMagnitude).First();
                var delta = contact - nearest;
                Assert.That(delta.magnitude, Is.InRange(.001f, .0025f));
                Assert.That(Vector3.Dot(delta.normalized, normals[i]), Is.GreaterThan(.99f));
            }
        }

        [TestCase("VAZ2106/VAZ2106 Parked")]
        [TestCase("VAZ2107/VAZ2107 Parked")]
        [TestCase("VAZ2109/VAZ2109 Parked")]
        [TestCase("MercedesW140/MercedesW140 Parked")]
        [TestCase("MercedesW140/MercedesW140 FiveSpoke")]
        [TestCase("GAZ3102/GAZ3102 Parked")]
        [TestCase("ZAZ968M/ZAZ968M Parked")]
        public void DrivingClearsGlassAfterBody(string model)
        {
            var car = Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/" + model + ".prefab"));
            var cover = car.GetComponent<VehicleSnowCover>();
            cover.covered = true;
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(VehicleSnowCover).GetField("powderMaterial", flags).SetValue(cover, null);
            var late = typeof(VehicleSnowCover).GetMethod("LateUpdate", flags);
            void Drive(float seconds, float speed = 12f)
            {
                cover.ShedSnow(Vector3.forward * speed, seconds);
                late.Invoke(cover, null);
            }
            var caps = car.GetComponentsInChildren<MeshRenderer>(true);
            var roof = caps.First(r => r.name.EndsWith("· Body"));
            var glass = caps.Where(r => r.name.StartsWith("Contact snow ") ||
                r.name.StartsWith("Glass edge snow ") || r.name.EndsWith("· Glass_Windshield") ||
                r.name.EndsWith("· Glass_Rear")).ToArray();
            var drift = glass.Single(r => r.name.EndsWith("· Glass_Windshield"));
            var front = glass.Single(r => r.name == "Contact snow Glass_Windshield");
            var rear = glass.Single(r => r.name == "Contact snow Glass_Rear");
            var side = glass.First(r => r.name.StartsWith("Glass edge snow "));
            var block = new MaterialPropertyBlock();
            float Loss(MeshRenderer cap)
            {
                cap.GetPropertyBlock(block);
                return block.GetFloat("_SnowLost");
            }
            var backDrift = glass.Single(r => r.name.EndsWith("· Glass_Rear"));
            late.Invoke(cover, null);
            Assert.IsTrue(drift.enabled && backDrift.enabled && !front.enabled);
            bool rearFollowsRoof = model.StartsWith("GAZ3102/") || model.StartsWith("ZAZ968M/");
            bool continuousRear = model.StartsWith("MercedesW140/") || rearFollowsRoof;
            Assert.AreEqual(continuousRear, rear.enabled);
            if (continuousRear)
                foreach (var layer in new[] { backDrift, rear })
                {
                    layer.GetPropertyBlock(block);
                    Assert.AreEqual(0f, block.GetFloat("_RearSnowSeed"));
                    Assert.AreEqual(0f, Loss(layer));
                }
            var start = new[] { drift, backDrift }.ToDictionary(cap => cap,
                cap => cap.GetComponent<MeshFilter>().sharedMesh.vertices);
            cover.WipeWindshield(0, .6f);
            Drive(1.6f);
            Assert.AreEqual(continuousRear, rear.enabled);
            foreach (var cap in new[] { drift, backDrift })
            {
                Assert.IsTrue(cap.enabled);
                var mesh = cap.GetComponent<MeshFilter>().sharedMesh;
                var surface = new System.Collections.Generic.List<Vector3>();
                mesh.GetUVs(2, surface);
                var half = mesh.vertices;
                Assert.That(surface.Count, Is.EqualTo(half.Length));
                for (int i = 0; i < half.Length; i++)
                    Assert.That(Vector3.Distance(half[i], Vector3.Lerp(start[cap][i], surface[i], .5f)), Is.LessThan(.0001f));
            }
            Drive(1.7f);
            Assert.AreEqual(rearFollowsRoof ? Loss(roof) : 0f, Loss(rear));
            Assert.IsFalse(drift.enabled || backDrift.enabled, "No floating caps once the roof has settled");
            Assert.IsTrue(front.enabled && rear.enabled);
            front.GetPropertyBlock(block);
            Assert.That(block.GetVector("_WipeProgress").w, Is.Zero, "Show film outside the swept area");
            Drive(8.7f);
            if (rearFollowsRoof)
            {
                Assert.That(Loss(rear), Is.InRange(.4f, .5f));
                Assert.AreEqual(Loss(roof), Loss(rear));
                roof.GetPropertyBlock(block);
                var offset = block.GetVector("_BodySnowOffset");
                rear.GetPropertyBlock(block);
                Assert.Greater(offset.x, 0f);
                Assert.AreEqual(offset, block.GetVector("_BodySnowOffset"));
                float parked = Loss(rear);
                Drive(30f, 0f);
                Assert.AreEqual(parked, Loss(rear));
            }
            Drive(8f);
            Assert.That(Loss(roof), Is.InRange(.5f,.99f));
            Assert.That(front.enabled && rear.enabled && side.enabled);
            Assert.That(Loss(side), Is.Zero);
            Drive(3f);
            Assert.IsFalse(roof.enabled);
            Assert.IsTrue(front.enabled);
            Assert.AreEqual(!rearFollowsRoof, rear.enabled);
            if (rearFollowsRoof) Assert.AreEqual(1f, Loss(rear));
            Assert.That(Loss(front), Is.Zero);
            float before = Loss(side);
            Drive(60f, 0f);
            Assert.That(Loss(side), Is.EqualTo(before));
            Drive(6f);
            Assert.IsFalse(drift.enabled);
            foreach (var cap in new[] { front, rear, side })
            {
                if (cap == rear && rearFollowsRoof)
                {
                    Assert.IsFalse(cap.enabled);
                    continue;
                }
                Assert.IsTrue(cap.enabled);
                Assert.That(Loss(cap), Is.InRange(.01f, .99f));
            }
            Drive(6f);
            Assert.IsFalse(glass.Any(r => r.enabled));
            cover.OnDoorLatched(side.transform.parent.parent);
            Assert.IsFalse(side.enabled);
            front.transform.parent.GetComponent<MeshRenderer>().GetPropertyBlock(block, 0);
            Assert.That(block.GetFloat("_GlassMelt"), Is.Zero, "Driving must preserve fresh, wipeable powder.");
        }

        [Test]
        public void GlassPowderFollowsSnowfall()
        {
            var world = new GameObject("Weather").AddComponent<WorldAtmosphere>();
            typeof(WorldAtmosphere).GetField("glassSnowClock", BindingFlags.Instance | BindingFlags.NonPublic)
                .SetValue(world, 7f);
            try
            {
                world.SetSnowEnabled(true);
                Assert.That(Shader.GetGlobalFloat("_GlassSnowClock"), Is.EqualTo(7f));
                world.SetSnowEnabled(false);
                Assert.That(Shader.GetGlobalFloat("_GlassSnowClock"), Is.Zero);
                world.SetSnowEnabled(true);
                world.SetSnowfallRate(0);
                Assert.That(Shader.GetGlobalFloat("_GlassSnowClock"), Is.Zero);
            }
            finally { Shader.SetGlobalFloat("_GlassSnowClock", 0f); }
        }

        [TestCase(false)] [TestCase(true)] public void StreetLampAgeingDistribution(bool preview)
        {
            var root=new GameObject("Street lamp ageing");
            try
            {
                var world=root.AddComponent<WorldAtmosphere>();
                world.previewAgedStreetLights=preview;
                world.streetLights=new Light[100]; world.streetBulbs=new Renderer[100];
                var lot=new GameObject("Practice lot perimeter lights").transform;
                lot.SetParent(root.transform);
                for(int i=0;i<100;i++)
                {
                    var post=new GameObject("Post "+i); post.transform.SetParent(i%2==0 ? lot : root.transform);
                    post.transform.localPosition=new Vector3(i%2==0 ? 11.8f : 79f,0,-28f);
                    var beam=new GameObject("Beam"); beam.transform.SetParent(post.transform);
                    world.streetLights[i]=beam.AddComponent<Light>();
                    var bulb=GameObject.CreatePrimitive(PrimitiveType.Cube); bulb.transform.SetParent(post.transform);
                    world.streetBulbs[i]=bulb.GetComponent<Renderer>();
                }
                world.hour=0; world.ApplyLighting();
                var mercury = world.streetLights[0].color;
                Assert.That(mercury.g,Is.GreaterThan(Mathf.Max(mercury.r,mercury.b)),"Greenish mercury light");
                Assert.That(world.streetLights[1].color.r,Is.GreaterThan(world.streetLights[1].color.b*2),"Amber roadside light");
                var update=typeof(WorldAtmosphere).GetMethod("UpdateStreetLights",BindingFlags.NonPublic|BindingFlags.Instance);
                var min=Enumerable.Repeat(float.MaxValue,100).ToArray(); var max=new float[100];
                var previous=new float[100]; var lastOutage=Enumerable.Repeat(-1000f,100).ToArray();
                var properties=new MaterialPropertyBlock();
                for(int sample=0;sample<=2880;sample++)
                {
                    float time=sample*.25f;
                    update.Invoke(world,new object[]{time});
                    for(int i=0;i<100;i++)
                    {
                        float intensity=world.streetLights[i].intensity;
                        min[i]=Mathf.Min(min[i],intensity); max[i]=Mathf.Max(max[i],intensity);
                        world.streetBulbs[i].GetPropertyBlock(properties);
                        Assert.That(properties.GetColor("_EmissionColor").r,Is.EqualTo(world.streetLights[i].color.r*intensity/3.1f*4.1f).Within(.001f),"Glass emission follows the beam.");
                        if(sample>0)
                        {
                            Assert.That((intensity-previous[i])/3.1f,Is.LessThan(.04f),"Restart warms up gradually instead of flashing on.");
                            if(intensity==0 && previous[i]>0)
                            {
                                Assert.That(time-lastOutage[i],Is.GreaterThanOrEqualTo(preview ? 22f : 150f),"Outages must be minutes apart, not rapid flickering.");
                                lastOutage[i]=time;
                            }
                        }
                        previous[i]=intensity;
                    }
                }
                Assert.That(max.Count(v=>v==0),Is.EqualTo(preview ? 0 : 40),"40% stay permanently broken.");
                Assert.That(Enumerable.Range(0,100).Count(i=>max[i]>0 && max[i]<3.1f*.6f && max[i]-min[i]<.001f),Is.EqualTo(preview ? 50 : 3),"Half of the 6 aged lamps stay dim.");
                Assert.That(Enumerable.Range(0,100).Count(i=>max[i]>(i%2==0 ? 2.6f : 3f) && min[i]==0),Is.EqualTo(preview ? 50 : 3),"The other half occasionally go dark and restart.");
                Assert.That(Enumerable.Range(0,100).Count(i=>min[i]>(i%2==0 ? 2.6f : 3f)),Is.EqualTo(preview ? 0 : 54),"90% of the 60 survivors remain steady.");
                world.hour=12;world.ApplyLighting();
                Assert.That(world.streetLights.All(l=>l.intensity==0),Is.True);
                world.hour=0;world.ApplyLighting();
                Assert.That(Enumerable.Range(0,100).Where(i=>max[i]==0).All(i=>world.streetLights[i].intensity==0),Is.True,"Day/night changes preserve permanent outages.");
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test] public void TwoCourtyardLampsDipTwiceThenThreeTimes()
        {
            var root=new GameObject("Courtyard preview");
            try
            {
                var world=root.AddComponent<WorldAtmosphere>();
                Assert.That(world.previewAgedStreetLights,Is.False);
                world.streetLights=new Light[10];
                for(int i=0;i<10;i++)
                {
                    var post=new GameObject("Street post").transform;
                    post.position=i<2 ? Vector3.zero : Vector3.right*79;
                    post.SetParent(root.transform);
                    var beam=new GameObject("Beam").AddComponent<Light>();
                    beam.transform.SetParent(post);
                    world.streetLights[i]=beam;
                }
                world.hour=0; world.ApplyLighting();
                var update=typeof(WorldAtmosphere).GetMethod("UpdateStreetLights",BindingFlags.NonPublic|BindingFlags.Instance);
                foreach(var light in world.streetLights.Take(2))
                {
                    int dips=0, bursts=0; float last=-10; bool dim=false;
                    for(int frame=0;frame<33*60;frame++)
                    {
                        float t=frame/60f;
                        update.Invoke(world,new object[]{t});
                        bool now=light.intensity<2;
                        Assert.That(light.intensity,Is.Positive);
                        if(now && !dim)
                        {
                            if(t-last>1) { bursts++; if(bursts==2) Assert.That(dips,Is.EqualTo(2)); }
                            dips++; last=t;
                        }
                        dim=now;
                    }
                    Assert.That(bursts,Is.EqualTo(2));
                    Assert.That(dips,Is.EqualTo(5));
                }
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test] public void OverheadFlurriesReuseWeatherSamplesAndRefreshAtGroundLevel()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var camera = new GameObject("View").AddComponent<Camera>();
            camera.aspect = 1;
            camera.transform.SetPositionAndRotation(Vector3.up * 25, Quaternion.Euler(90,0,0));
            var lamp = new GameObject("Lamp").AddComponent<Light>();
            lamp.transform.position = Vector3.up * 6;
            var weather = new GameObject("Snow").AddComponent<ParticleSystem>();
            weather.transform.position = Vector3.up * 22;
            var main = weather.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            weather.Play(false);
            var detail = new LightSnowFlurries(weather, 1);
            var copies = weather.transform.GetChild(0).GetComponent<ParticleSystem>();
            var sample = new ParticleSystem.Particle[8];
            float Draw(float height)
            {
                sample[0] = new ParticleSystem.Particle { position = Vector3.up * height, randomSeed = 1,
                    startLifetime = 6, remainingLifetime = 3, velocity = Vector3.down };
                weather.SetParticles(sample, 1);
                Assert.That(weather.GetParticles(sample), Is.EqualTo(1));
                Assert.That(sample[0].position.y,Is.EqualTo(height).Within(.01f));
                detail.Draw(new[] {lamp},1,0,Vector3.zero,1000,new MaterialPropertyBlock(),camera);
                Assert.That(copies.GetParticles(sample), Is.Positive);
                return sample[0].position.y;
            }
            Assert.That(Draw(3), Is.EqualTo(3).Within(.01f));
            Assert.That(Draw(5), Is.EqualTo(3).Within(.01f), "Do not read the full weather buffer twice in one frame.");
            camera.transform.position = Vector3.up * 8;
            Assert.That(Draw(5), Is.EqualTo(5).Within(.01f));
        }

        [Test] public void SnowLightingIncludesEdgeOfFrameAndSkipsDistantLamps()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var world = new GameObject("Weather").AddComponent<WorldAtmosphere>();
            var camera = new GameObject("View").AddComponent<Camera>();
            world.follow = camera.gameObject.AddComponent<TopDownCamera>();
            camera.orthographic = true;
            camera.orthographicSize = 4;
            camera.aspect = 1;
            camera.transform.SetPositionAndRotation(Vector3.up * 20, Quaternion.Euler(90,0,0));
            Light Lamp(float x)
            {
                var lamp = new GameObject("Lamp").AddComponent<Light>();
                lamp.range = 20;
                lamp.transform.position = new Vector3(x,6,0);
                return lamp;
            }
            world.streetLights = new[] { Lamp(5), Lamp(30) };
            var snow = new GameObject("Flakes").AddComponent<ParticleSystem>();
            var lighting = snow.gameObject.AddComponent<SnowfallLighting>();
            var update = typeof(SnowfallLighting).GetMethod("LateUpdate", BindingFlags.NonPublic | BindingFlags.Instance);
            var block = new MaterialPropertyBlock();
            void Check(float cameraX, int expected)
            {
                camera.transform.position = new Vector3(cameraX, 20, 0);
                update.Invoke(lighting, null);
                snow.GetComponent<ParticleSystemRenderer>().GetPropertyBlock(block);
                Assert.That(block.GetInteger("_SnowLightCount"), Is.EqualTo(expected));
            }
            Check(0, 1);
            Check(17, 0);
            Check(30, 1);
        }

        [Test] public void SnowflakesRemainVisibleAtNightAndOnlyScatterHeadlightsWithinTwoMetres()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("Requires a graphics device.");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.fog = false;
            var world = new GameObject("Night").AddComponent<WorldAtmosphere>();
            var particles = new GameObject("Snow").AddComponent<ParticleSystem>();
            var lighting = particles.gameObject.AddComponent<SnowfallLighting>();
            var update = typeof(SnowfallLighting).GetMethod("LateUpdate", BindingFlags.NonPublic | BindingFlags.Instance);
            var light = new GameObject("Lamp").AddComponent<Light>();
            light.type = LightType.Spot;
            light.spotAngle = 70;
            light.innerSpotAngle = 50;
            light.range = 20;
            light.intensity = 4;
            world.headlights = new[] { light };

            var flake = GameObject.CreatePrimitive(PrimitiveType.Quad);
            flake.transform.localScale = Vector3.one * .10f;
            var material = new Material(Shader.Find("Driving/Soft Snowflake"));
            var renderer = flake.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            var camera = new GameObject("Camera").AddComponent<Camera>();
            camera.transform.position = Vector3.back * 5;
            camera.orthographic = true;
            camera.orthographicSize = .08f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            var rt = RenderTexture.GetTemporary(32, 32, 16);
            var image = new Texture2D(1, 1, TextureFormat.RGB24, false, true);
            var previous = RenderTexture.active;
            float Sample(float distance)
            {
                light.transform.position = (world.streetLights == null ? Vector3.back : Vector3.up) * distance;
                update.Invoke(lighting, null);
                var block = new MaterialPropertyBlock();
                particles.GetComponent<ParticleSystemRenderer>().GetPropertyBlock(block);
                renderer.SetPropertyBlock(block);
                camera.targetTexture = rt;
                camera.Render();
                RenderTexture.active = rt;
                image.ReadPixels(new Rect(16, 16, 1, 1), 0, 0);
                image.Apply();
                return image.GetPixel(0, 0).grayscale;
            }
            try
            {
                light.enabled = false;
                float ambient = Sample(1);
                Assert.That(ambient, Is.GreaterThan(.045f), "Night snow must be visible without lamps.");
                light.enabled = true;
                Assert.That(Sample(1), Is.GreaterThan(ambient + .05f));
                Assert.That(Sample(-1), Is.EqualTo(ambient).Within(.01f), "Behind the headlight");
                Assert.That(Sample(2), Is.EqualTo(ambient).Within(.01f));
                Assert.That(Sample(5), Is.EqualTo(ambient).Within(.01f));
                world.headlights = null;
                world.streetLights = new[] { light };
                Assert.That(Sample(-2), Is.EqualTo(ambient).Within(.01f), "Above the fixture");
                float underLamp = Sample(5);
                Assert.That(underLamp, Is.GreaterThan(ambient + .05f), "Street lights retain their own range.");

                // All these parked headlights face away from the flake, but are closer than the lamp.
                world.headlights = new Light[16];
                for (int i = 0; i < world.headlights.Length; i++)
                {
                    var beam = new GameObject("Parked headlight").AddComponent<Light>();
                    beam.type = LightType.Spot;
                    beam.transform.position = Vector3.right * (.2f + i * .05f);
                    beam.transform.forward = Vector3.right;
                    world.headlights[i] = beam;
                }
                Assert.That(Sample(5), Is.EqualTo(underLamp).Within(.01f), "Parked cars must not displace the street lamp.");
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
                Object.DestroyImmediate(image);
                Object.DestroyImmediate(material);
            }
        }
        [Test] public void SnowCanBeClearedAndRestartedAndUsesLitVolume()
        {
            DrivingSceneBuilder.Build();
            var world=Object.FindFirstObjectByType<WorldAtmosphere>();
            var toggle=typeof(WorldAtmosphere).GetMethod("SetSnowEnabled"); Assert.That(toggle,Is.Not.Null);
            world.snow.Emit(20); Assert.That(world.snow.particleCount,Is.GreaterThan(0));
            toggle.Invoke(world,new object[]{false}); Assert.That(world.snow.isStopped,Is.True); Assert.That(world.snow.particleCount,Is.Zero);
            toggle.Invoke(world,new object[]{true}); Assert.That(world.snow.isPlaying,Is.True);
            var renderer=world.snow.GetComponent<ParticleSystemRenderer>();
            Assert.That(renderer.renderMode,Is.EqualTo(ParticleSystemRenderMode.Stretch));
            Assert.That(renderer.sharedMaterial.shader.name,Is.EqualTo("Driving/Soft Snowflake"));
            Assert.That(world.snow.collision.type,Is.EqualTo(ParticleSystemCollisionType.World));
        }
        [Test] public void RearLightsFollowNightBrakingAndActualReverseMotion()
        {
            DrivingSceneBuilder.Build(); var world=Object.FindFirstObjectByType<WorldAtmosphere>();
            var car=Object.FindFirstObjectByType<VehicleInput>().vehicle; var effects=car.GetComponent<VehicleEffects>();
            var step=typeof(VehicleEffects).GetMethod("UpdateEffects"); Assert.That(step,Is.Not.Null);
            var tick=typeof(VehicleController).GetMethod("FixedUpdate",BindingFlags.Instance|BindingFlags.NonPublic);
            var reverse=(Light[])typeof(VehicleEffects).GetField("reverseLights").GetValue(effects);
            world.hour=12; world.ApplyLighting(); step.Invoke(effects,new object[]{1f}); Assert.That(effects.brakeLights[0].intensity,Is.Zero);
            world.hour=0; world.ApplyLighting(); step.Invoke(effects,new object[]{1f}); float running=effects.brakeLights[0].intensity; Assert.That(running,Is.GreaterThan(0));
            car.body.linearVelocity=Vector3.forward*8; car.SetInput(-1,0,false); tick.Invoke(car,null); step.Invoke(effects,new object[]{1f});
            Assert.That(effects.brakeLights[0].intensity,Is.GreaterThan(running*3)); Assert.That(reverse[0].intensity,Is.Zero);
            car.body.linearVelocity=Vector3.back*3; tick.Invoke(car,null); step.Invoke(effects,new object[]{1f});
            Assert.That(reverse[0].intensity,Is.GreaterThan(0)); Assert.That(reverse[0].color,Is.EqualTo(Color.white));
            Assert.That(effects.brakeLights[0].intensity,Is.EqualTo(running).Within(0.01f));
        }
        [Test] public void BrokenReverseLampStaysDarkAndRepairRestoresIt()
        {
            var car=DrivingSceneBuilder.CreateVehicle(Vector3.zero); var effects=car.GetComponent<VehicleEffects>();
            var lens=effects.reverseLenses[0]; var damage=car.GetComponent<VehicleDamage>();
            car.body.linearVelocity=Vector3.back*2; effects.UpdateEffects(1); Assert.That(effects.reverseLights[0].intensity,Is.GreaterThan(0));
            damage.ApplyImpact(lens.transform.position,Vector3.forward,12); effects.UpdateEffects(1);
            Assert.That(damage.IsLampBroken(lens),Is.True); Assert.That(effects.reverseLights[0].intensity,Is.Zero);
            damage.Restore(); effects.UpdateEffects(1); Assert.That(effects.reverseLights[0].intensity,Is.GreaterThan(0));
        }
        [TestCase(false)] [TestCase(true)] public void RearLensesActuallyGlowInTopDownGpuRender(bool luxury)
        {
            if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("Requires GPU.");
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight=Color.black; RenderSettings.reflectionIntensity=0; RenderSettings.fog=false;
            var car=DrivingSceneBuilder.CreateVehicle(Vector3.zero,luxury); var effects=car.GetComponent<VehicleEffects>();
            // Reproduce the live editor state: Unity had disabled this keyword on material load.
            foreach(var lens in effects.brakeLenses) lens.sharedMaterial.DisableKeyword("_EMISSION");
            var camera=new GameObject("Lamp render camera").AddComponent<Camera>(); camera.orthographic=true; camera.orthographicSize=4;
            camera.transform.rotation=Quaternion.Euler(60,0,0); camera.transform.position=-camera.transform.forward*15;
            camera.clearFlags=CameraClearFlags.SolidColor; camera.backgroundColor=Color.black; camera.allowHDR=true;
            var rt=new RenderTexture(512,512,24,RenderTextureFormat.ARGBHalf); var image=new Texture2D(512,512,TextureFormat.RGBAFloat,false); var previous=RenderTexture.active; camera.targetTexture=rt;
            try
            {
                effects.nightAmount=1; effects.UpdateEffects(1);
                camera.Render(); RenderTexture.active=rt; image.ReadPixels(new Rect(0,0,512,512),0,0); image.Apply();
                float running=0; int redPixels=0; foreach(var pixel in image.GetPixels()) if(pixel.r>pixel.g*3) { running=Mathf.Max(running,pixel.r); if(pixel.r>0.5f) redPixels++; }
                System.IO.File.WriteAllBytes("/tmp/unity-rear-"+luxury+".png",image.EncodeToPNG());
                Assert.That(redPixels,Is.GreaterThan(8),"Red running lenses must visibly glow in the actual top-down view.");
                Assert.That(running,Is.GreaterThan(1));
                car.body.linearVelocity=Vector3.forward*8; car.SetInput(-1,0,false);
                typeof(VehicleController).GetMethod("FixedUpdate",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(car,null); effects.UpdateEffects(1);
                camera.Render(); RenderTexture.active=rt; image.ReadPixels(new Rect(0,0,512,512),0,0); image.Apply();
                float braking=0; foreach(var pixel in image.GetPixels()) if(pixel.r>pixel.g*3) braking=Mathf.Max(braking,pixel.r);
                Assert.That(braking,Is.GreaterThan(running*1.5f));
            }
            finally { camera.targetTexture=null; RenderTexture.active=previous; Object.DestroyImmediate(image); Object.DestroyImmediate(rt); }
        }
        [Test] public void SnowCollidesWithRaisedRoof()
        {
            DrivingSceneBuilder.Build(); var snow=Object.FindFirstObjectByType<WorldAtmosphere>().snow;
            snow.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var emission=snow.emission; emission.enabled=false; var noise=snow.noise; noise.enabled=false;
            var velocity=snow.velocityOverLifetime; velocity.enabled=false;
            var roof=GameObject.CreatePrimitive(PrimitiveType.Cube); roof.transform.position=new Vector3(0,10,0); roof.transform.localScale=new Vector3(10,1,10);
            Physics.SyncTransforms();
            snow.SetParticles(new[]{new ParticleSystem.Particle{position=new Vector3(0,12,0),velocity=Vector3.down*4,startLifetime=10,remainingLifetime=10,startSize=0.1f,startColor=Color.white}},1);
            snow.Simulate(1,false,false,true); Assert.That(snow.particleCount,Is.Zero,"A flake must hit the roof rather than fall through it.");
        }
        [Test] public void HeadlightsIlluminateAnotherCarInGpuRender()
        {
            if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("Requires a real graphics device; run separately without -nographics.");
            DrivingSceneBuilder.Build(); var world=Object.FindFirstObjectByType<WorldAtmosphere>();
            foreach(var light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None)) light.enabled=false;
            RenderSettings.fog=false; RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight=Color.black; RenderSettings.reflectionIntensity=0;
            var driver=Object.FindFirstObjectByType<VehicleInput>();
            var source=driver.vehicle;
            // Both parked W140s have fixed paint. Either can receive the headlight beam.
            var target = driver.vehicles.First(c => c != source && !c.GetComponent<VehiclePaint>()).gameObject;
            foreach(var renderer in target.GetComponentsInChildren<MeshRenderer>()) renderer.gameObject.layer=8;
            foreach(var car in Object.FindObjectsByType<VehicleController>(FindObjectsSortMode.None)) if(car!=source&&car.gameObject!=target) car.gameObject.SetActive(false);
            source.transform.SetPositionAndRotation(new Vector3(0,0.8f,0),Quaternion.identity); target.transform.SetPositionAndRotation(new Vector3(0,0.8f,7),Quaternion.identity);
            foreach(var renderer in source.GetComponentsInChildren<Renderer>()) renderer.enabled=false;
            var camera=Object.FindFirstObjectByType<TopDownCamera>().GetComponent<Camera>();
            camera.GetComponent<CameraFinish>().enabled=false; camera.cullingMask=1<<8; camera.clearFlags=CameraClearFlags.SolidColor; camera.backgroundColor=Color.black;
            camera.orthographicSize=3.5f; camera.transform.position=new Vector3(5,4,3); camera.transform.LookAt(target.transform.position);
            var rt=new RenderTexture(256,256,24); var image=new Texture2D(256,256,TextureFormat.RGB24,false); var previous=RenderTexture.active; camera.targetTexture=rt;
            try
            {
                camera.Render(); RenderTexture.active=rt; image.ReadPixels(new Rect(0,0,256,256),0,0); image.Apply(); var dark=image.GetPixels();
                world.hour=0; world.ApplyLighting();
                RenderSettings.fog=false; RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Flat; RenderSettings.ambientLight=Color.black; RenderSettings.reflectionIntensity=0;
                foreach(var lamp in source.GetComponentsInChildren<Light>()) if(lamp.name=="Headlight beam") lamp.enabled=true;
                camera.Render(); RenderTexture.active=rt; image.ReadPixels(new Rect(0,0,256,256),0,0); image.Apply(); var lit=image.GetPixels();
                float total=0,max=0; for(int i=0;i<lit.Length;i++) { float delta=lit[i].grayscale-dark[i].grayscale; total+=delta; max=Mathf.Max(max,delta); }
                System.IO.File.WriteAllBytes("/tmp/unity-headlight-car.png",image.EncodeToPNG());
                Assert.That(max,Is.GreaterThan(0.03f)); Assert.That(total/lit.Length,Is.GreaterThan(0.0005f));
            }
            finally { camera.targetTexture=null; RenderTexture.active=previous; Object.DestroyImmediate(image); Object.DestroyImmediate(rt); }
        }
        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator HeadlightBudgetKeepsBothBeamsAndFollowsTheDriver()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new UnityEngine.TestTools.EnterPlayMode();
            var world = new GameObject("World").AddComponent<WorldAtmosphere>();
            world.follow = new GameObject("Camera").AddComponent<TopDownCamera>();
            world.follow.target = new GameObject("Player").transform;
            world.follow.transform.SetPositionAndRotation(Vector3.up * 20, Quaternion.Euler(90, 0, 0));
            var lamps = world.headlights = new Light[4];
            for (int i = 0; i < 2; i++)
            {
                var car = new GameObject("Car").AddComponent<Rigidbody>();
                car.isKinematic = true;
                car.position = Vector3.forward * (3 + 2*i);
                for (int j = 0; j < 2; j++)
                {
                    var beam = lamps[2*i+j] = new GameObject("Beam").AddComponent<Light>();
                    beam.transform.SetParent(car.transform, false);
                    beam.type = LightType.Spot;
                }
            }
            world.hour = 0;
            WorldAtmosphere.SetHeadlightLimit(false);
            Assert.That(lamps.All(l => l.shadows == LightShadows.Soft && l.intensity > 0), Is.True);
            var brightness = lamps.Select(l => l.intensity).ToArray();
            WorldAtmosphere.SetHeadlightLimit(true);
            Assert.That(lamps.Select(l => l.shadows != LightShadows.None), Is.EqualTo(new[]{true,true,false,false}));
            Assert.That(lamps.Select(l => l.intensity), Is.EqualTo(brightness));
            world.follow.targetBody = lamps[2].GetComponentInParent<Rigidbody>();
            world.ApplyLighting();
            Assert.That(lamps.Select(l => l.shadows != LightShadows.None), Is.EqualTo(new[]{false,false,true,true}));
            WorldAtmosphere.SetHeadlightLimit(false);
            Assert.That(lamps.All(l => l.shadows == LightShadows.Soft), Is.True);
            WorldAtmosphere.SetHeadlightLimit(true);
            yield return new UnityEngine.TestTools.ExitPlayMode();
        }

        [UnityEngine.TestTools.UnityTest]
        public System.Collections.IEnumerator ApproachingTrafficHasBeamsBeforeItIsTheNearestCar()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new UnityEngine.TestTools.EnterPlayMode();
            var world = new GameObject("World").AddComponent<WorldAtmosphere>();
            world.follow = new GameObject("Camera").AddComponent<TopDownCamera>();
            world.follow.target = new GameObject("Player").transform;
            world.follow.transform.SetPositionAndRotation(Vector3.up * 26f, Quaternion.Euler(90f, 0f, 0f));
            Light TrafficBeam(float distance)
            {
                var car = new GameObject("Traffic");
                car.transform.position = Vector3.forward * distance;
                car.AddComponent<Rigidbody>().isKinematic = true;
                var lamp = new GameObject("Headlight beam").AddComponent<Light>();
                lamp.transform.SetParent(car.transform, false);
                lamp.type = LightType.Spot;
                return lamp;
            }
            var near = TrafficBeam(20f);
            var approaching = TrafficBeam(100f);
            world.headlights = new[] { near, approaching };
            world.hour = 0f;
            world.ApplyLighting();
            Assert.That(approaching.intensity, Is.GreaterThan(0f).And.LessThan(near.intensity));
            approaching.transform.parent.position = Vector3.forward * 60f;
            world.ApplyLighting();
            Assert.That(approaching.intensity, Is.EqualTo(near.intensity));
            Assert.That(approaching.shadows, Is.EqualTo(LightShadows.None));
            world.hour = 12f;
            world.ApplyLighting();
            Assert.That(approaching.intensity, Is.Zero);
            yield return new UnityEngine.TestTools.ExitPlayMode();
        }
        [Test] public void VehicleHeadlightsHaveOnlyTwoBrightnessStates()
        {
            DrivingSceneBuilder.Build(); var world=Object.FindFirstObjectByType<WorldAtmosphere>();
            world.hour=0; world.ApplyLighting(); float night=world.headlights[0].intensity;
            world.hour=18; world.ApplyLighting(); Assert.That(world.headlights[0].intensity,Is.EqualTo(night));
            world.hour=12; world.ApplyLighting(); Assert.That(world.headlights[0].intensity,Is.Zero);
            world.hour=14; world.ApplyLighting(); Assert.That(world.headlights[0].intensity,Is.Zero);
            foreach(var lamp in world.streetLights) Assert.That(lamp.renderMode,Is.EqualTo(LightRenderMode.ForcePixel));
        }
        [Test] public void PopulationSliderChangesTrafficAndPreservesPlayersCar()
        {
            DrivingSceneBuilder.Build(); var type=typeof(VehicleController).Assembly.GetType("Driving.TrafficPopulation"); Assert.That(type,Is.Not.Null);
            var population=Object.FindFirstObjectByType(type); var set=type.GetMethod("SetCount"); var count=type.GetProperty("ActiveCount");
            var driver=Object.FindFirstObjectByType<VehicleInput>();
            foreach(var seed in Object.FindObjectsByType<TrafficDriver>(FindObjectsSortMode.None)) seed.vehicle.CaptureSpawnPose();
            set.Invoke(population,new object[]{0}); Assert.That((int)count.GetValue(population),Is.Zero); Assert.That(driver.vehicle.gameObject.activeSelf,Is.True);
            set.Invoke(population,new object[]{8}); Assert.That((int)count.GetValue(population),Is.EqualTo(8));
            driver.vehicle=Object.FindFirstObjectByType<TrafficDriver>().vehicle; var chosen=driver.vehicle;
            set.Invoke(population,new object[]{0}); Assert.That(chosen.gameObject.activeSelf,Is.True); Assert.That((int)count.GetValue(population),Is.Zero);
            set.Invoke(population,new object[]{12}); Assert.That((int)count.GetValue(population),Is.EqualTo(12));
            Assert.That(driver.vehicles.Length,Is.GreaterThanOrEqualTo(14));
        }
        [Test] public void EnablingTrafficAvoidsAnOccupiedSpawnPoint()
        {
            DrivingSceneBuilder.Build(); var population=Object.FindFirstObjectByType<TrafficPopulation>();
            foreach(var ai in population.seeds) ai.vehicle.CaptureSpawnPose();
            var seed=population.seeds[0]; var position=seed.transform.position; population.SetCount(0);
            var blocker=GameObject.CreatePrimitive(PrimitiveType.Cube); blocker.transform.position=position; blocker.transform.localScale=new Vector3(4,2,6);
            Physics.SyncTransforms(); population.SetCount(4);
            Assert.That(population.ActiveCount,Is.EqualTo(4));
            Assert.That(Vector3.Distance(seed.transform.position,position),Is.GreaterThan(6),"Spawn must move away from occupied space.");
        }
        [Test] public void HeadlightsStartAtLensesAndCoverNearbyCarsAndRoad()
        {
            DrivingSceneBuilder.Build(); var world=Object.FindFirstObjectByType<WorldAtmosphere>();
            for(int i=0;i<world.headlights.Length;i++)
            {
                var light=world.headlights[i]; var lens=world.headlightLenses[i];
                var lensFace=lens.bounds.ClosestPoint(light.transform.position);
                Assert.That(Vector3.Distance(light.transform.position,lensFace),Is.LessThan(.1f),"The source belongs immediately in front of the lens face.");
                Assert.That(light.cullingMask&(1<<8),Is.Not.Zero);
                // Both a nearby road point and a car at headlight height must be inside the beam.
                foreach(var delta in new[]{new Vector3(0,-0.85f,2),new Vector3(0,0,4)})
                    Assert.That(Vector3.Angle(light.transform.forward,light.transform.parent.TransformDirection(delta)),Is.LessThan(light.spotAngle*0.5f));
            }
        }
    }
}
