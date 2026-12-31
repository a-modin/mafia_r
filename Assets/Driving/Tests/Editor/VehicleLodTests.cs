using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public class VehicleLodTests
    {
        [Test]
        public void DistanceUsesZoomAndHasHysteresis()
        {
            var root = new GameObject("LOD test camera");
            try
            {
                var camera = root.AddComponent<Camera>();
                camera.fieldOfView = 90;
                var point = Vector3.forward * (9 * QualitySettings.lodBias);
                Assert.IsFalse(VehicleLod.IsFar(camera, point, false));
                Assert.IsTrue(VehicleLod.IsFar(camera, point, true));
                Assert.IsTrue(VehicleLod.IsFar(camera, point * 2, false));
                camera.fieldOfView = 30;
                Assert.IsFalse(VehicleLod.IsFar(camera, point * 2, true));
                camera.orthographic = true;
                camera.orthographicSize = 12 * QualitySettings.lodBias;
                Assert.IsTrue(VehicleLod.IsFar(camera, Vector3.zero, false));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void CatalogMatchesImportedMeshes()
        {
            var catalog = Resources.Load<VehicleLodCatalog>("VehicleLodCatalog");
            Assert.IsNotEmpty(catalog.entries);
            foreach (var entry in catalog.entries)
            {
                Assert.IsTrue(entry.source);
                Assert.AreEqual(entry.source.vertexCount * 2, entry.targets.Length, entry.source.name);
                var map = new ushort[entry.source.vertexCount];
                System.Buffer.BlockCopy(entry.targets, 0, map, 0, entry.targets.Length);
                Assert.IsTrue(map.All(i => i < map.Length && map[i] == i), entry.source.name);
            }
        }

        [UnityTest]
        public IEnumerator SwitchingPreservesOriginalMeshAndDamage()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            foreach (string model in new[] { "VAZ2107", "VAZ2109", "GAZ3102", "MercedesW140" })
                yield return CheckCloseSnow(model);
            yield return CheckCar();
            yield return CheckMercedes();
            yield return CheckRearFilm();
            yield return CheckBusSnow();
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator TrafficKeepsOriginalHitSurfacesAndRestoresThemBeforeDamage()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            VehicleLod.Mode = VehicleLod.Detail.Low;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab");
            var ai = new CourtyardObjectEditor.TrafficModel(prefab).Create(Vector3.zero, Quaternion.identity, null);
            ai.PrepareForStreet();
            ai.gameObject.SetActive(false);
            ai.gameObject.SetActive(true);
            ai.FollowStreet(new[] { Vector3.zero, Vector3.forward * 100 }, 15);
            var views = ai.GetComponentsInChildren<MeshRenderer>();
            var body = views.First(r => r.name == "Body");
            var filter = body.GetComponent<MeshFilter>();
            var original = filter.sharedMesh;
            var before = original.vertices;
            var lamp = views.First(r => r.name == "Headlight");
            var controls = ai.GetComponent<VehicleInteractions>();
            var damage = ai.GetComponent<VehicleDamage>();
            yield return null;
            yield return null;
            Assert.IsTrue(body.forceRenderingOff);
            Assert.IsFalse(TrafficBodyBatch.Hidden(body));
            Assert.IsFalse(lamp.forceRenderingOff);
            Assert.IsFalse(views.First(r => r.name == "Glass_Windshield").forceRenderingOff);
            var low = filter.sharedMesh;
            Assert.AreNotSame(original, low);
            var ray = new Ray(body.bounds.center + Vector3.up * 3, Vector3.down);
            float distance = 6;
            Assert.IsTrue(MeshPick.Closer(body, ray, ref distance));

            controls.SetPanelProgress(0, .6f);
            yield return null;
            Assert.IsFalse(body.forceRenderingOff);
            controls.SetPanelProgress(0, 0);
            yield return null;
            Assert.IsTrue(body.forceRenderingOff);
            damage.ApplyImpact(lamp.transform.position - ai.transform.up * .49f + ai.transform.forward * .12f,
                -ai.transform.forward, 4.8f);
            Assert.IsFalse(body.forceRenderingOff);
            Assert.AreSame(original, filter.sharedMesh);
            CollectionAssert.AreNotEqual(before, original.vertices);
            yield return null;
            Assert.IsFalse(body.forceRenderingOff);
            damage.Restore();
            yield return null;
            Assert.IsTrue(body.forceRenderingOff);
            Assert.AreSame(low, filter.sharedMesh);
            CollectionAssert.AreEqual(before, original.vertices);
            ai.enabled = false;
            yield return null;
            Assert.IsFalse(body.forceRenderingOff);
            ai.enabled = true;
            yield return null;
            Assert.IsTrue(body.forceRenderingOff);
            ai.gameObject.SetActive(false);
            Assert.IsFalse(body.forceRenderingOff);
            Object.Destroy(ai.gameObject);
            VehicleLod.Mode = VehicleLod.Detail.Auto;
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator OutsideViewKeepsOneBodyShadowAndOriginalColourForReflections()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            VehicleLod.Mode = VehicleLod.Detail.Low;
            foreach (var view in Camera.allCameras)
                if (view.CompareTag("MainCamera")) view.tag = "Untagged";
            var camera = new GameObject("Car view") { tag = "MainCamera" }.AddComponent<Camera>();
            camera.gameObject.AddComponent<TopDownCamera>().enabled = false;
            camera.transform.position = Vector3.forward * 40;
            var car = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab"));
            car.GetComponent<Rigidbody>().isKinematic = true;
            car.GetComponent<VehicleDamage>().Prepare();
            if (!car.TryGetComponent<VehicleLod>(out var lod)) lod = car.AddComponent<VehicleLod>();
            lod.Prepare(batchParkedCar: true);
            var views = car.GetComponentsInChildren<MeshRenderer>();
            var body = views.First(r => r.name == "Body");
            var trunk = views.First(r => r.name == "Trunk");
            var glass = views.First(r => r.name == "Glass_Windshield");
            var lens = views.First(r => r.name == "Tail light");
            var finish = lens.sharedMaterial;
            yield return null;
            yield return null;
            Assert.IsFalse(body.forceRenderingOff);
            Assert.AreEqual(ShadowCastingMode.Off, body.shadowCastingMode);
            Assert.AreEqual(ShadowCastingMode.Off, trunk.shadowCastingMode);
            Assert.AreEqual(ShadowCastingMode.On, glass.shadowCastingMode);
            Assert.AreEqual(ShadowCastingMode.Off, lens.shadowCastingMode);
            camera.transform.rotation = Quaternion.Euler(0, 180, 0);
            yield return null;
            Assert.IsTrue(body.forceRenderingOff);
            Assert.IsFalse(trunk.forceRenderingOff);
            Assert.AreEqual(ShadowCastingMode.Off, trunk.shadowCastingMode);
            Assert.IsFalse(lens.forceRenderingOff, "The original renderer still controls the brake light");
            Assert.AreSame(finish, lens.sharedMaterial);
            Assert.AreEqual(ShadowCastingMode.Off, lens.shadowCastingMode);
            camera.transform.rotation = Quaternion.identity;
            yield return null;
            Assert.IsFalse(body.forceRenderingOff);
            Assert.AreEqual(ShadowCastingMode.Off, body.shadowCastingMode);
            var damage = car.GetComponent<VehicleDamage>();
            new VehicleDamage.StrikeHit(damage, lens, lens.bounds.center).Apply(car.transform.forward, false);
            Assert.IsTrue(damage.IsLampBroken(lens));
            Assert.AreEqual(ShadowCastingMode.On, lens.shadowCastingMode);
            Assert.AreEqual(ShadowCastingMode.On, body.shadowCastingMode);
            Assert.AreEqual(ShadowCastingMode.On, trunk.shadowCastingMode);
            yield return null;
            Assert.AreEqual(ShadowCastingMode.On, lens.shadowCastingMode);
            damage.Restore();
            yield return null;
            Assert.AreSame(finish, lens.sharedMaterial);
            Assert.AreEqual(ShadowCastingMode.Off, lens.shadowCastingMode);
            Assert.AreEqual(ShadowCastingMode.Off, body.shadowCastingMode);
            car.SetActive(false);
            Assert.AreEqual(ShadowCastingMode.On, lens.shadowCastingMode);
            Assert.AreEqual(ShadowCastingMode.On, body.shadowCastingMode);
            Assert.AreEqual(ShadowCastingMode.On, trunk.shadowCastingMode);
            Object.Destroy(car);
            Object.Destroy(camera.gameObject);
            VehicleLod.Mode = VehicleLod.Detail.Auto;
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator MovingWheelRestoresIndependentShadowOnPunctureAndDetachment()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            VehicleLod.Mode = VehicleLod.Detail.Low;
            var bmw = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/BMW_E34/BMW E34 Parked.prefab"));
            bmw.GetComponent<Rigidbody>().isKinematic = true;
            bmw.GetComponent<VehicleDamage>().Prepare();
            if (!bmw.TryGetComponent<VehicleLod>(out var wheelLod)) wheelLod = bmw.AddComponent<VehicleLod>();
            wheelLod.Prepare(batchParkedCar: true);
            yield return null;
            yield return null;
            var wheels = bmw.GetComponent<VehicleVisuals>();
            var wheel = wheels.visuals[0].GetComponent<MeshRenderer>();
            var filter = wheel.GetComponent<MeshFilter>();
            var low = filter.sharedMesh;
            var full = wheelLod.FullMesh(filter);
            Assert.AreNotSame(full, low);
            Assert.AreEqual(ShadowCastingMode.Off, wheel.shadowCastingMode);
            Assert.IsFalse(wheel.forceRenderingOff);
            var hit = wheel.transform.position + wheel.transform.up * (wheels.wheels[0].radius * .87f);
            Assert.IsTrue(wheels.TryPuncture(wheel, 0, hit));
            yield return null;
            Assert.AreEqual(ShadowCastingMode.On, wheel.shadowCastingMode);
            Assert.AreEqual(full.vertexCount, filter.sharedMesh.vertexCount);
            Assert.AreEqual(full.triangles.Length, filter.sharedMesh.triangles.Length);
            wheels.RestoreTyres();
            yield return null;
            Assert.AreSame(low, filter.sharedMesh);
            Assert.AreEqual(ShadowCastingMode.Off, wheel.shadowCastingMode);
            wheelLod.RestoreWheelShadow(wheel.transform);
            Assert.AreEqual(ShadowCastingMode.On, wheel.shadowCastingMode);
            Object.Destroy(bmw);
            VehicleLod.Mode = VehicleLod.Detail.Auto;
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator ParkedCarsShareOnlyGeometryAndKeepOpenDoorsIndependent()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            VehicleLod.Mode = VehicleLod.Detail.Full;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab");
            GameObject Place(Vector3 position)
            {
                var car = Object.Instantiate(prefab, position, Quaternion.identity);
                car.GetComponent<Rigidbody>().isKinematic = true;
                car.GetComponent<VehicleInteractions>().RestoreParkedPanels(3);
                car.GetComponent<VehicleSnowCover>().SetInitialPercent(100);
                car.GetComponent<VehicleDamage>().Prepare();
                if (!car.TryGetComponent<VehicleLod>(out var lod)) lod = car.AddComponent<VehicleLod>();
                lod.Prepare(batchParkedCar: true);
                return car;
            }

            int MeshCount() => Resources.FindObjectsOfTypeAll<Mesh>().Count(m => m.name == "Traffic trim");
            int before = MeshCount();
            var first = Place(Vector3.zero);
            var second = Place(Vector3.right * 8);
            yield return null;
            yield return null;
            Assert.AreEqual(before + 2, MeshCount(), "One shared mesh per level of detail");
            var views = first.GetComponentsInChildren<MeshRenderer>(true);
            var body = views.First(r => r.name == "Body");
            var other = second.GetComponentsInChildren<MeshRenderer>().First(r => r.name == "Body");
            var controls = first.GetComponent<VehicleInteractions>();
            Assert.IsTrue(body.forceRenderingOff);
            Assert.IsFalse(TrafficBodyBatch.Hidden(body));
            Assert.IsFalse(views.First(r => r.name == "Снег · Body").forceRenderingOff);
            Assert.IsFalse(views.First(r => r.name == "Door_FL").forceRenderingOff);
            controls.SetPanelProgress(0, .4f);
            yield return null;
            Assert.IsTrue(body.forceRenderingOff);
            controls.SetPanelProgress(2, .4f);
            yield return null;
            Assert.IsFalse(body.forceRenderingOff);
            controls.RestoreParkedPanels(3);
            yield return null;
            Assert.IsTrue(body.forceRenderingOff);

            var lamp = views.First(r => r.name == "Headlight");
            first.GetComponent<VehicleDamage>().ApplyImpact(lamp.transform.position - first.transform.up * .49f +
                first.transform.forward * .12f, -first.transform.forward, 4.8f);
            Assert.IsFalse(body.forceRenderingOff);
            yield return null;
            Assert.IsFalse(body.forceRenderingOff);
            Assert.IsTrue(other.forceRenderingOff);
            Object.Destroy(first);
            yield return null;
            yield return null;
            Assert.AreEqual(before + 2, MeshCount());
            Object.Destroy(second);
            yield return null;
            yield return null;
            Assert.AreEqual(before, MeshCount());
            VehicleLod.Mode = VehicleLod.Detail.Auto;
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator SparringMirrorSeesTheCurrentBodyWhenPanelsMove()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            yield return CheckSparringMirror();
            yield return new ExitPlayMode();
        }

        static IEnumerator CheckSparringMirror()
        {
            var arena = Object.FindFirstObjectByType<SparringArena>();
            arena.SetSnow(0);
            var car = arena.GetComponent<VehicleInput>().vehicles.Single(c => c.transform.Find("ZJ"));
            var camera = arena.GetComponentInChildren<TopDownCamera>();
            camera.enabled = false;
            camera.transform.SetPositionAndRotation(car.transform.position + new Vector3(0, 10, -6), Quaternion.Euler(60, 0, 0));
            VehicleLod.Mode = VehicleLod.Detail.Full;
            yield return new WaitForSecondsRealtime(.55f);

            var parts = car.GetComponentsInChildren<MeshRenderer>();
            var trim = parts.FirstOrDefault(r => r.forceRenderingOff && !TrafficBodyBatch.Hidden(r));
            Assert.IsNotNull(trim, "The parked Jeep should submit a combined body");
            var guard = car.transform.Find("ZJ/BrushGuard").GetComponent<MeshRenderer>();
            Assert.IsFalse(guard.forceRenderingOff, "The removable guard must stay independent");
            var controls = car.GetComponent<VehicleInteractions>();
            var mirror = camera.GetComponentsInChildren<Camera>().Single(c => c.transform != camera.transform);
            bool? combinedInMirror = null;
            void CheckMirror(Camera view)
            {
                if (view == mirror) combinedInMirror = trim.forceRenderingOff;
            }

            Camera.onPreCull += CheckMirror;
            try
            {
                foreach (float progress in new[] { .6f, 0f })
                {
                    combinedInMirror = null;
                    controls.SetPanelProgress(0, progress);
                    yield return null;
                    Assert.AreEqual(progress == 0, trim.forceRenderingOff);
                    if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
                        Assert.AreEqual(trim.forceRenderingOff, combinedInMirror, "Reflection must update in the same frame");
                }
            }
            finally { Camera.onPreCull -= CheckMirror; }
            arena.SetCars(false);
            Assert.IsFalse(trim.forceRenderingOff);
            arena.SetCars(true);
            yield return null;
            Assert.IsTrue(trim.forceRenderingOff);
            VehicleLod.Mode = VehicleLod.Detail.Auto;
        }

        static IEnumerator CheckCloseSnow(string model)
        {
            VehicleLod.Mode = VehicleLod.Detail.Full;
            var camera = new GameObject("Low camera").AddComponent<Camera>();
            camera.enabled = false;
            camera.transform.position = Vector3.up * 5;
            camera.transform.rotation = Quaternion.Euler(90, 0, 0);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Driving/Models/{model}/{model} Parked.prefab");
            var car = Object.Instantiate(prefab);
            car.GetComponent<Rigidbody>().isKinematic = true;
            car.GetComponent<VehicleSnowCover>().SetInitialPercent(100);
            yield return null;
            yield return null;
            var lod = car.GetComponent<VehicleLod>();
            Assert.IsFalse(VehicleLod.IsFar(camera, car.transform.position, false));
            Assert.IsFalse(lod.DistantSnow);
            var caps = car.GetComponentsInChildren<MeshFilter>(true)
                .Where(f => f.name is "Снег · Body" or "Снег · Hood" or "Снег · Trunk").ToArray();
            Assert.GreaterOrEqual(caps.Length, 2);
            int Faces() => caps.Sum(f => (int)f.sharedMesh.GetIndexCount(0) / 3);
            int original = prefab.GetComponentsInChildren<MeshFilter>(true)
                .Where(f => caps.Any(c => c.name == f.name)).Sum(f => (int)f.sharedMesh.GetIndexCount(0) / 3);
            int close = Faces();
            camera.transform.position = Vector3.up * 80 * QualitySettings.lodBias;
            Assert.IsTrue(VehicleLod.IsFar(camera, car.transform.position, false));
            // Play mode may already have the bootstrap camera tagged MainCamera.
            VehicleLod.Mode = VehicleLod.Detail.Low;
            yield return null;
            Assert.IsTrue(lod.DistantSnow, model);
            int far = Faces();
            Debug.Log($"Snow caps {model} source={original} near={close} far={far}");
            Assert.That(close, Is.InRange(1, original / 2), model);
            Assert.That(far, Is.InRange(1, close), model);
            Object.Destroy(car);
            Object.Destroy(camera.gameObject);
            yield return null;
        }

        [UnityTest]
        public IEnumerator BothBusSectionsSimplifyWithDistanceAndRepairAtCurrentDetail()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            // Play mode may load the city camera even for an empty test scene.
            foreach (var view in Camera.allCameras)
                if (view.CompareTag("MainCamera")) view.tag = "Untagged";
            var camera = new GameObject("Bus view") { tag = "MainCamera" }.AddComponent<Camera>();
            camera.fieldOfView = 60f;
            camera.transform.position = Vector3.left * 3f;
            camera.transform.rotation = Quaternion.LookRotation(Vector3.right);
            var bus = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/Ikarus/Ikarus 280.prefab")).GetComponent<ArticulatedBus>();
            bus.SetEditing(true);
            bus.trailer.transform.localRotation = Quaternion.Euler(0, 27, 0);
            yield return null;
            yield return null;
            Assert.AreSame(camera, Camera.main);
            var lod = bus.GetComponent<VehicleLod>();
            Assert.IsFalse(lod.DistantSnow);
            var parts = bus.GetComponentsInChildren<MeshFilter>(true)
                .Where(f => f.name is "Body" or "Interior").ToArray();
            Assert.AreEqual(4, parts.Length);
            var original = parts.ToDictionary(f => f, f => f.sharedMesh);
            var wheels = bus.GetComponent<VehicleVisuals>().visuals.Select(t => t.GetComponent<MeshFilter>()).ToArray();
            Assert.AreEqual(6, wheels.Length);
            var wheelMeshes = wheels.ToDictionary(f => f, f => f.sharedMesh);
            var doors = bus.GetComponent<IkarusEquipment>();
            var leaves = doors.jambLeaves.Concat(doors.foldingLeaves).Select(t => t.GetComponent<MeshRenderer>()).ToArray();
            Assert.AreEqual(16, leaves.Length);
            camera.transform.position = Vector3.left * 80f;
            yield return new WaitForSecondsRealtime(.6f);
            Assert.IsTrue(lod.DistantSnow);
            foreach (var wheel in wheels)
            {
                var full = wheelMeshes[wheel];
                var low = wheel.sharedMesh;
                Assert.Less(low.triangles.Length, full.triangles.Length, full.name);
                Assert.AreEqual(full.subMeshCount, low.subMeshCount);
                Assert.AreEqual(full.bounds, low.bounds);
                Assert.AreEqual(ShadowCastingMode.Off, wheel.GetComponent<MeshRenderer>().shadowCastingMode);
            }
            var closed = leaves[0].transform.localRotation;
            doors.Restore(15);
            yield return null;
            Assert.AreNotEqual(closed, leaves[0].transform.localRotation);
            foreach (var leaf in leaves)
            {
                Assert.IsFalse(leaf.forceRenderingOff);
                Assert.AreEqual(ShadowCastingMode.Off, leaf.shadowCastingMode);
            }
            doors.Restore(0);
            var distant = parts.ToDictionary(f => f, f => f.sharedMesh);
            foreach (var part in parts)
            {
                var full = original[part];
                var low = distant[part];
                Assert.Less(low.triangles.Length, full.triangles.Length / 2, full.name);
                Assert.AreEqual(full.bounds, low.bounds);
                Assert.AreEqual(full.subMeshCount, low.subMeshCount);
                for (int i = 0; i < low.subMeshCount; i++)
                    Assert.Greater(low.GetIndexCount(i), 0, full.name);
            }
            foreach (var section in bus.GetComponentsInChildren<IkarusDamage>())
            {
                float z = section.rear ? -2.91f : 4.44f;
                section.ApplyImpact(new Vector3(-1.25f, .57f, z), Vector3.right, 21);
                var panels = parts.Where(f => f.transform.parent == section.transform).ToArray();
                Assert.AreEqual(2, panels.Length);
                foreach (var part in panels)
                {
                    Assert.AreNotSame(original[part], part.sharedMesh);
                    Assert.AreEqual(original[part].triangles.Length, part.sharedMesh.triangles.Length);
                }
                section.Restore();
                foreach (var part in panels) Assert.AreSame(distant[part], part.sharedMesh);
            }
            camera.transform.position = Vector3.left * 3f;
            yield return new WaitForSecondsRealtime(.6f);
            foreach (var part in parts) Assert.AreSame(original[part], part.sharedMesh);
            foreach (var wheel in wheels)
            {
                Assert.AreSame(wheelMeshes[wheel], wheel.sharedMesh);
                Assert.AreEqual(ShadowCastingMode.On, wheel.GetComponent<MeshRenderer>().shadowCastingMode);
            }
            foreach (var leaf in leaves) Assert.AreEqual(ShadowCastingMode.On, leaf.shadowCastingMode);
            Object.Destroy(bus.gameObject);
            Object.Destroy(camera.gameObject);
            yield return new ExitPlayMode();
        }

        static IEnumerator CheckBusSnow()
        {
            VehicleLod.Mode = VehicleLod.Detail.Full;
            var bus = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/Ikarus/Ikarus 280.prefab"));
            var cover = bus.GetComponent<VehicleSnowCover>();
            cover.SetInitialPercent(100);
            yield return null;
            yield return null;
            var roofs = bus.GetComponentsInChildren<MeshFilter>(true).Where(f => f.name == "Снег · Body").ToArray();
            Assert.AreEqual(2, roofs.Length);
            var bridge = bus.GetComponentInChildren<BusBellows>().transform.Find("Снег · Bellows").GetComponent<MeshFilter>();
            int RoofFaces() => roofs.Sum(f => (int)f.sharedMesh.GetIndexCount(0) / 3);
            int near = RoofFaces();
            Assert.That(near, Is.InRange(900, 1200));
            Assert.Less(bridge.sharedMesh.GetIndexCount(0) / 3, 600);
            VehicleLod.Mode = VehicleLod.Detail.Low;
            yield return null;
            Assert.Less(RoofFaces(), near / 2);
            Assert.Less(bridge.sharedMesh.GetIndexCount(0) / 3, 2000);
            cover.SetInitialPercent(35);
            yield return null;
            Assert.Less(RoofFaces(), near / 2);
            VehicleLod.Mode = VehicleLod.Detail.Full;
            yield return null;
            Assert.AreEqual(near, RoofFaces());
            Object.Destroy(bus);
            VehicleLod.Mode = VehicleLod.Detail.Auto;
        }

        static IEnumerator CheckRearFilm()
        {
            VehicleLod.Mode = VehicleLod.Detail.Full;
            var car = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/MercedesW140/MercedesW140 Parked.prefab"));
            car.GetComponent<Rigidbody>().isKinematic = true;
            yield return null;
            var filters = car.GetComponentsInChildren<MeshFilter>(true);
            var film = filters.Single(f => f.name == "Contact snow Glass_Rear");
            var drift = filters.Single(f => f.name == "Снег · Glass_Rear");
            var contact = film.sharedMesh;
            var original = drift.sharedMesh;
            VehicleLod.Mode = VehicleLod.Detail.Low;
            yield return new WaitForSecondsRealtime(.6f);
            Assert.AreNotSame(original, drift.sharedMesh);
            Assert.AreSame(contact, film.sharedMesh);
            Object.Destroy(car);
            VehicleLod.Mode = VehicleLod.Detail.Auto;
        }

        static IEnumerator CheckMercedes()
        {
            VehicleLod.Mode = VehicleLod.Detail.Full;
            var car = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/MercedesW140/MercedesW140 FiveSpoke.prefab"));
            car.GetComponent<Rigidbody>().isKinematic = true;
            yield return null;
            yield return null;
            var filters = car.GetComponentsInChildren<MeshFilter>(true);
            var roof = filters.First(f => f.name == "Снег · Body");
            var body = filters.First(f => f.name == "Body");
            var motor = filters.First(f => f.name == "Cylinder Block").GetComponent<MeshRenderer>();
            var original = roof.sharedMesh;
            int bodyIndices = body.sharedMesh.triangles.Length;
            Assert.IsFalse(motor.forceRenderingOff);
            VehicleLod.Mode = VehicleLod.Detail.Low;
            yield return new WaitForSecondsRealtime(.6f);
            Assert.IsTrue(motor.forceRenderingOff);
            Assert.Less(body.sharedMesh.triangles.Length, bodyIndices);
            int lowIndices = roof.sharedMesh.triangles.Length;
            Assert.Less(lowIndices, original.triangles.Length / 2);
            var lowBefore = roof.sharedMesh.vertices;
            car.GetComponent<VehicleSnowCover>().ShedSnow(Vector3.forward * 20, .8f);
            Assert.AreEqual(lowIndices, roof.sharedMesh.triangles.Length);
            CollectionAssert.AreNotEqual(lowBefore, roof.sharedMesh.vertices);
            var settled = car.GetComponent<VehicleLod>().FullMesh(roof);
            CollectionAssert.AreNotEqual(original.vertices, settled.vertices);
            car.GetComponent<VehicleInteractions>().SetPanelOpen(4, true);
            yield return null;
            yield return null;
            Assert.IsFalse(motor.forceRenderingOff);
            VehicleLod.Mode = VehicleLod.Detail.Full;
            yield return new WaitForSecondsRealtime(.6f);
            Assert.AreSame(settled, roof.sharedMesh);
            Assert.AreEqual(original.triangles.Length, roof.sharedMesh.triangles.Length);
            Object.Destroy(car);
            VehicleLod.Mode = VehicleLod.Detail.Auto;
        }

        static IEnumerator CheckCar()
        {
            VehicleLod.Mode = VehicleLod.Detail.Full;
            var car = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab"));
            car.GetComponent<Rigidbody>().isKinematic = true;
            yield return null;
            yield return null;
            var lod = car.GetComponent<VehicleLod>();
            var body = car.GetComponentsInChildren<MeshFilter>().First(f => f.name == "Body");
            var original = body.sharedMesh;
            var before = original.vertices;
            VehicleLod.Mode = VehicleLod.Detail.Low;
            yield return new WaitForSecondsRealtime(.55f);
            var low = body.sharedMesh;
            Assert.Less(low.triangles.Length, original.triangles.Length);
            Assert.AreEqual(original.subMeshCount, low.subMeshCount);
            CollectionAssert.AreEqual(original.uv, low.uv);
            Assert.AreSame(original, lod.FullMesh(body));
            var damage = car.GetComponent<VehicleDamage>();
            var lens = car.GetComponentsInChildren<Renderer>().First(r => r.name == "Headlight");
            damage.ApplyImpact(lens.transform.position + Vector3.down * .49f + Vector3.forward * .12f,
                Vector3.back, 4.8f);
            Assert.AreSame(original, body.sharedMesh);
            CollectionAssert.AreNotEqual(before, original.vertices);
            damage.Restore();
            Assert.AreSame(low, body.sharedMesh);
            VehicleLod.Mode = VehicleLod.Detail.Full;
            yield return new WaitForSecondsRealtime(.55f);
            Assert.AreSame(original, body.sharedMesh);
            CollectionAssert.AreEqual(before, original.vertices);
            Object.Destroy(car);
            VehicleLod.Mode = VehicleLod.Detail.Auto;
        }
    }
}
