using System.Collections;
using System.Linq;
using UnityEngine.TestTools;
using NUnit.Framework;
using UnityEngine;
using UnityEditor;

namespace Driving.Tests
{
    public sealed class VehicleAttachmentTests
    {
        static void ForEachCar(System.Action<GameObject, VehicleDamage> check)
        {
            int count = 0;
            foreach (var id in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Driving/Models" }))
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(id));
                if (!prefab.GetComponent<VehicleController>() || !prefab.GetComponent<VehicleDamage>()) continue;
                var car = Object.Instantiate(prefab, new Vector3(4, 3, 5), Quaternion.Euler(0, 37, 0));
                try
                {
                    car.GetComponent<VehicleController>().InstallPlates();
                    var damage = car.GetComponent<VehicleDamage>();
                    damage.wheelBreakChance = 0;
                    damage.Prepare();
                    check(car, damage);
                    count++;
                }
                finally { Object.DestroyImmediate(car); }
            }
            Assert.GreaterOrEqual(count, 14);
        }

        [Test]
        public void PlatesFollowTheSurfaceAtBothBolts()
        {
            ForEachCar((car, damage) =>
            {
                var filters = car.GetComponentsInChildren<MeshFilter>();
                var sheets = filters.Where(f => f.name.EndsWith(" registration")).ToArray();
                Assert.AreEqual(2, sheets.Length, car.name);
                foreach (var sheet in sheets)
                {
                    bool front = sheet.name == "Front registration";
                    var t = sheet.transform;
                    var origin = t.position;
                    bool framed = t.parent.name.StartsWith("Plate_Frame");
                    if (!framed)
                    {
                        Assert.Greater(sheet.sharedMesh.bounds.max.z, .005f, car.name);
                        Assert.IsTrue(sheet.sharedMesh.vertices.Skip(4).All(v => v.z > .0001f),
                            "The support must stay behind the printed face.");
                    }
                    var rotation = t.rotation;
                    var panel = filters.FirstOrDefault(f => (f.transform == t.parent || f.transform == t.parent.parent) &&
                        f.name is "Trunk" or "Tailgate");
                    if (!panel)
                        panel = filters.FirstOrDefault(f => f.name == (front ? "Bumper_Front" : "Light_Panel_Rear"))
                            ?? filters.Single(f => f.name == "Body");
                    var mesh = panel.sharedMesh;
                    var vertices = mesh.vertices;
                    var triangles = mesh.triangles;
                    var label = car.name + " " + sheet.name;
                    // Independent ray/triangle intersection in panel space, on the rest mesh.
                    // Measure the change in stand-off along the plate normal, not its factory gap.
                    Vector3 Surface(Vector3 point, Vector3[] now)
                    {
                        var local = panel.transform.InverseTransformPoint(point);
                        var dir = panel.transform.InverseTransformVector(rotation * Vector3.forward);
                        float best = float.MaxValue;
                        var shift = Vector3.zero;
                        for (int i = 0; i < triangles.Length; i += 3)
                        {
                            int a = triangles[i], b = triangles[i+1], c = triangles[i+2];
                            Vector3 ab = vertices[b]-vertices[a], ac = vertices[c]-vertices[a];
                            var n = Vector3.Cross(dir, ac);
                            float det = Vector3.Dot(ab, n);
                            if (Mathf.Abs(det) < 1e-10f) continue;
                            var delta = local - vertices[a];
                            var cross = Vector3.Cross(delta, ab);
                            float u = Vector3.Dot(delta, n)/det, v = Vector3.Dot(dir, cross)/det;
                            float dist = Mathf.Abs(Vector3.Dot(ac, cross)/det);
                            if (u < 0 || v < 0 || u+v > 1 || dist >= best) continue;
                            best = dist;
                            shift = (now[a]-vertices[a])*(1-u-v) + (now[b]-vertices[b])*u + (now[c]-vertices[c])*v;
                        }
                        if (best > .15f)
                        {
                            int k = Enumerable.Range(0, vertices.Length).OrderBy(j => (vertices[j]-local).sqrMagnitude).First();
                            shift = now[k]-vertices[k];
                        }
                        return panel.transform.TransformVector(shift);
                    }

                    float worst = 0;
                    var bolts = new[] { t.TransformPoint(-.375f,0,0), t.TransformPoint(.375f,0,0) };
                    foreach (float x in new[] { 0f, .32f, -.32f })
                    {
                        damage.ApplyImpact(origin + car.transform.right*x, rotation*Vector3.forward, 6.5f);
                        var now = panel.sharedMesh.vertices;
                        for (int j = 0; j < 2; j++)
                        {
                            var shift = Surface(bolts[j], now);
                            var bent = sheet.sharedMesh.vertices;
                            var p = bent.Length >= 36 ? (bent[2+12*j]+bent[3+12*j])*.5f : Vector3.right*(j==0 ? -.375f : .375f);
                            var travel = t.TransformPoint(p)-bolts[j];
                            worst = Mathf.Max(worst, Mathf.Abs(Vector3.Dot(travel-shift, rotation*Vector3.forward)));
                        }
                    }
                    Debug.Log($"GAP {label} {panel.name} {worst*1000:F2} mm");
                    Assert.Less(worst, .001f, label);
                    damage.Restore();
                    Assert.Less(Vector3.Distance(t.position,origin), .0001f, label);
                    Assert.Less(Quaternion.Angle(rotation,t.rotation), .1f, label);
                }
            });
        }

        [Test]
        public void BusExhaustFollowsSideImpactAndRepairs()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/Ikarus/Ikarus 280.prefab");
            var bus = Object.Instantiate(prefab);
            try
            {
                var damage = bus.GetComponent<IkarusDamage>();
                var tip = bus.transform.Find("Chassis/Exhaust_Tips");
                var exit = bus.GetComponent<VehicleEffects>().exhaust.transform;
                var origin = tip.position;
                var offset = exit.position-origin;
                damage.ApplyImpact(new Vector3(-1.21f,-.32f,2.46f), Vector3.right, 14);
                Assert.Greater(tip.position.x-origin.x,.005f);
                Assert.Less((exit.position-tip.position-offset).magnitude,.0001f);
                damage.Restore();
                Assert.Less(Vector3.Distance(origin,tip.position),.0001f);
            }
            finally { Object.DestroyImmediate(bus); }
        }

        [UnityTest]
        public IEnumerator StrongImpactReleasesOnePlateAndRepairReturnsIt()
        {
            yield return new EnterPlayMode();
            ForEachCar((car, damage) =>
            {
                foreach (string name in new[] { "Front registration", "Rear registration" })
                {
                    var sheet = car.GetComponentsInChildren<MeshFilter>().Single(f => f.name == name).transform;
                    var parent = sheet.parent;
                    var origin = sheet.position;
                    damage.ApplyImpact(origin, sheet.forward, 15);
                    var loose = sheet.GetComponentInParent<Rigidbody>();
                    Assert.IsTrue(loose && loose != car.GetComponent<Rigidbody>(), car.name + " " + name);
                    Assert.IsFalse(loose.isKinematic);
                    Assert.IsFalse(car.GetComponentsInChildren<MeshFilter>(true).Any(f => f.name == name));
                    damage.Restore();
                    Assert.AreSame(parent, sheet.parent);
                    Assert.Less(Vector3.Distance(origin, sheet.position), .0001f);
                    Assert.AreEqual(1, car.GetComponentsInChildren<MeshFilter>().Count(f => f.name == name));
                }
            });
            yield return new ExitPlayMode();
        }

        [Test]
        public void DoorHardwareFollowsSmallDentsAndRepairs()
        {
            ForEachCar((car, damage) =>
            {
                var hardware = car.GetComponentsInChildren<MeshFilter>().Where(f =>
                    f.transform.parent.name.StartsWith("Door_") &&
                    (f.name.StartsWith("Handle_") || f.name.StartsWith("Mirror_") || f.name.StartsWith("Trim_")
                    || f.name.StartsWith("Moulding_") || f.name == "Fittings")).ToArray();
                foreach (var piece in hardware)
                {
                    var r = piece.GetComponent<Renderer>();
                    Vector3 centre = r.bounds.center;
                    var door = piece.transform.parent.GetComponent<MeshFilter>();
                    var mesh = door.sharedMesh;
                    var rest = mesh.vertices;
                    var dir = car.transform.right * -Mathf.Sign(car.transform.InverseTransformPoint(centre).x);
                    damage.ApplyImpact(centre, dir, 6);
                    var moved = Vector3.Dot(r.bounds.center-centre,dir);
                    var now = mesh.vertices;
                    float max = 0;
                    for (int i=0;i<rest.Length;i++)
                        max = Mathf.Max(max,Vector3.Dot(door.transform.TransformVector(now[i]-rest[i]),dir));
                    Assert.Greater(max, .002f, door.name);
                    Assert.Greater(moved, .001f, car.name + " " + piece.name);
                    var local = piece.transform.parent.InverseTransformPoint(r.bounds.center);
                    var controls = car.GetComponent<VehicleInteractions>();
                    controls.RestoreParkedPanels(15);
                    Assert.Less(Vector3.Distance(piece.transform.parent.TransformPoint(local),r.bounds.center),.001f,piece.name);
                    controls.RestoreParkedPanels(0);
                    damage.Restore();
                    Assert.Less(Vector3.Distance(centre,r.bounds.center),.0001f,piece.name);
                }
            });
        }
    }
}
