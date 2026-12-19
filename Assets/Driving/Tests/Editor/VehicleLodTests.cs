using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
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
            yield return CheckCar();
            yield return CheckMercedes();
            yield return CheckRearFilm();
            yield return new ExitPlayMode();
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
