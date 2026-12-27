using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using System.Linq;
namespace Driving.Tests
{
    public class CitySnowChecks
    {
        [TestCase("WinterLilac", "lilacPrefab", 20)]
        [TestCase("WinterSpruce", "sprucePrefab", 21)]
        public void NewPlantsVaryAndReloadExactly(string resource, string field, int model)
        {
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var host = new GameObject();
            host.SetActive(false);
            try
            {
                var editor = host.AddComponent<CourtyardObjectEditor>();
                var type = editor.GetType();
                type.GetField("courtyard", flags).SetValue(editor, host.transform);
                type.GetField(field, flags).SetValue(editor, Resources.Load<GameObject>(resource));
                var itemType = type.GetNestedType("Item", flags);
                var item = System.Activator.CreateInstance(itemType);
                itemType.GetField("model").SetValue(item, model);
                void Spawn(bool variant) => type.GetMethod("Spawn", flags).Invoke(editor, new[] { item, (object)variant });
                Spawn(true);
                item = JsonUtility.FromJson(JsonUtility.ToJson(item), itemType);
                Spawn(true);
                item = JsonUtility.FromJson(JsonUtility.ToJson(item), itemType);
                Spawn(false);
                var first = host.transform.GetChild(0);
                var second = host.transform.GetChild(1);
                var restored = host.transform.GetChild(2);
                Assert.Greater(Quaternion.Angle(first.rotation, second.rotation), 34f);
                Assert.Less(Quaternion.Angle(second.rotation, restored.rotation), .1f);
                Assert.AreEqual(second.localScale, restored.localScale);
            }
            finally { Object.DestroyImmediate(host); }
        }

        [Test]
        public void VolgaSliderRestoresDriftAndCoversBothPillars()
        {
            var car = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/GAZ3102/GAZ3102 Parked.prefab"));
            try
            {
                car.SetActive(true);
                var snow = car.GetComponent<VehicleSnowCover>();
                var caps = car.GetComponentsInChildren<MeshRenderer>(true);
                var roof = caps.Single(c => c.name == "Снег · Body");
                var drift = caps.Single(c => c.name == "Снег · Glass_Rear");
                var film = caps.Single(c => c.name == "Contact snow Glass_Rear");
                snow.SetInitialPercent(35);
                Assert.IsTrue(roof.enabled && film.enabled && !drift.enabled);
                var points = roof.GetComponent<MeshFilter>().sharedMesh.vertices.Select(p => car.transform.InverseTransformPoint(roof.transform.TransformPoint(p)));
                foreach (int side in new[] { -1, 1 })
                    Assert.IsTrue(points.Any(p => p.x * side > .70f && p.z < -1.08f && p.z > -1.34f && p.y > 1.1f));
                snow.SetInitialPercent(0);
                Assert.IsFalse(roof.enabled || film.enabled || drift.enabled);
                snow.SetInitialPercent(100);
                Assert.IsTrue(roof.enabled && drift.enabled);
            }
            finally { Object.DestroyImmediate(car); }
        }
    }
}
