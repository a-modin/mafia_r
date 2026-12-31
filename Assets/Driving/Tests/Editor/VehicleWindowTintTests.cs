using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Driving.Tests
{
    public sealed class VehicleWindowTintTests
    {
        const string Truck = "Assets/Driving/Models/LC80/LC80 Parked.prefab";

        [Test]
        public void EveryVehicleRoutesEachGlassSlotAndKeepsStockMaterials()
        {
            int vehicles = 0, slots = 0;
            var block = new MaterialPropertyBlock();
            foreach (var id in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Driving/Models" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(id);
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (!prefab.GetComponent<VehicleController>()) continue;
                vehicles++;
                var car = Object.Instantiate(prefab);
                try
                {
                    var grime = car.GetComponent<VehicleGrime>();
                    Assert.IsNotNull(grime, path);
                    Assert.AreEqual(default(VehicleWindowTint), grime.Tinting, path);
                    bool bus = car.GetComponent<ArticulatedBus>();
                    if (bus) grime.BusSnowPercent = 62;
                    grime.Tinting = new VehicleWindowTint { rear = 88, front = 43, windshield = 17 };
                    grime.Percent = 35;
                    int front = 0, rear = 0, screens = 0;
                    foreach (var pane in car.GetComponentsInChildren<MeshRenderer>(true))
                    {
                        var materials = pane.sharedMaterials;
                        for (int i = 0; i < materials.Length; i++)
                        {
                            var m = materials[i];
                            if (!m || m.shader.name != "Driving/Vehicle Glass") continue;
                            slots++;
                            string label = path + " / " + pane.name;
                            Assert.AreEqual(0, m.GetFloat("_WindowTint"), label);
                            // Verify the panel the glass belongs to, independently of the name map.
                            var parent = pane.transform.parent;
                            float expected;
                            if (pane.name == "Glass_Sunroof" || (bus && pane.name == "Glass" && parent == car.transform))
                                expected = 0;
                            else if (pane.name.Contains("Windshield")) { expected = .17f; screens++; }
                            else if (bus ? car.transform.InverseTransformPoint(pane.bounds.center).z > 8f
                                : parent.name is "Door_Front_L" or "Door_Front_R" or "Door_FL" or "Door_FR")
                            { expected = .43f; front++; }
                            else { expected = .88f; rear++; }
                            pane.GetPropertyBlock(block, i);
                            Assert.AreEqual(expected, block.GetFloat("_WindowTint"), .0001f, label);
                            Assert.AreEqual(.35f, block.GetFloat("_WindowGrime"), .0001f, label);
                            if (bus) Assert.AreEqual(.62f, block.GetFloat("_CoachSnow"), .0001f, label);
                        }
                    }
                    Assert.GreaterOrEqual(front, 2, path);
                    Assert.GreaterOrEqual(rear, 1, path);
                    Assert.GreaterOrEqual(screens, 1, path);
                }
                finally { Object.DestroyImmediate(car); }
            }
            Assert.GreaterOrEqual(vehicles, 15);
            Debug.Log($"Verified tinting on {vehicles} vehicles, {slots} glass slots.");
        }

        [Test]
        public void TintStaysOnPhysicalHatchAndSurvivesWindshieldDamageAndRepair()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Truck);
            var car = Object.Instantiate(prefab);
            var neighbour = Object.Instantiate(prefab);
            var hatch = car.transform.Find("LC80/Trunk");
            var copy = Object.Instantiate(hatch);
            var grime = car.GetComponent<VehicleGrime>();
            var block = new MaterialPropertyBlock();
            void Check(Transform pane, float value)
            {
                pane.GetComponent<MeshRenderer>().GetPropertyBlock(block, 0);
                Assert.AreEqual(value, block.GetFloat("_WindowTint"), .0001f, pane.name);
            }
            try
            {
                grime.Tinting = new VehicleWindowTint { rear = 152, front = -5, windshield = 75 };
                Assert.AreEqual(0, grime.Tinting.front);
                Assert.AreEqual(100, grime.Tinting.rear);
                Check(neighbour.transform.Find("LC80/Trunk/Glass_Rear"), 0);
                grime.BindPhysicalPanel(hatch, copy);
                try
                {
                    Check(copy.Find("Glass_Rear"), 1);
                    grime.Tinting = new VehicleWindowTint { rear = 65, windshield = 75 };
                    Check(copy.Find("Glass_Rear"), .65f);
                }
                finally { grime.UnbindPhysicalPanel(copy); }

                var glass = car.transform.Find("LC80/Glass_Windshield").GetComponent<MeshRenderer>();
                var damage = car.GetComponent<VehicleDamage>();
                Vector3 point = glass.bounds.center;
                var cover = car.GetComponent<VehicleSnowCover>();
                cover.SetInitialPercent(73);
                cover.WipeWindshield(0, .6f);
                Check(glass.transform, .75f);
                cover.SetInitialPercent(0);
                damage.HitGlassWithBullet(glass, point, -car.transform.forward);
                Check(glass.transform, .75f);
                grime.Tinting = new VehicleWindowTint { windshield = 42 };
                Check(glass.transform, .42f);
                Assert.IsTrue(PaneFracture.Open(glass, point));
                damage.Restore();
                Check(glass.transform, .42f);
                Assert.IsFalse(PaneFracture.Open(glass, point));
                grime.Tinting = default;
                Check(glass.transform, 0);
            }
            finally
            {
                Object.DestroyImmediate(copy.gameObject);
                Object.DestroyImmediate(neighbour);
                Object.DestroyImmediate(car);
            }
        }
    }
}
