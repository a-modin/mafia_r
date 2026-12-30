using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public sealed class MercedesW140Tests
    {
        const string Path = "Assets/Driving/Models/MercedesW140/MercedesW140 FiveSpoke.prefab";

        static GameObject Spawn(Quaternion rotation)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Path);
            var car = Object.Instantiate(prefab, new Vector3(200f, 100f, 200f), rotation);
            car.GetComponent<ParkedVehicle>().enabled = false;
            car.GetComponent<VehicleDamage>().wheelBreakChance = 0f;
            return car;
        }

        [TestCase(true)]
        [TestCase(false)]
        public void EndImpactBendsMatchingPanelsAndRepairRestoresThem(bool front)
        {
            var car = Spawn(Quaternion.Euler(0f, 62f, 0f));
            try
            {
                var damage = car.GetComponent<VehicleDamage>();
                damage.detachSpeed = 100f;
                var names = front ? new[] { "Hood", "Grille", "FenderFront_L", "Bumper_Front" }
                    : new[] { "Trunk", "TailLamp_L", "Body", "Bumper_Rear" };
                var meshes = car.GetComponentsInChildren<MeshFilter>();
                var panels = names.Select(name => meshes.Single(m => m.name == name)).ToArray();
                var rest = panels.Select(m => m.sharedMesh.vertices).ToArray();
                var far = meshes.Single(m => m.name == (front ? "Bumper_Rear" : "Bumper_Front"));
                var farRest = far.sharedMesh.vertices;
                var lenses = car.GetComponentsInChildren<Renderer>()
                    .Where(r => front ? r.name == "Headlight" : r.name.StartsWith("TailLamp_"))
                    .OrderBy(r => car.transform.InverseTransformPoint(r.transform.position).x).ToArray();
                Assert.That(lenses.Length, Is.EqualTo(2));
                float sign = front ? 1f : -1f;
                damage.ApplyImpact(car.transform.TransformPoint(-.55f, .7f, sign * 2.5f),
                    -sign * car.transform.forward, 14f);
                for (int i = 0; i < panels.Length; i++)
                {
                    var panel = panels[i];
                    var moved = panel.sharedMesh.vertices.Zip(rest[i], (a, b) =>
                        Vector3.Dot(panel.transform.TransformVector(a - b), -sign * car.transform.forward));
                    Assert.That(moved.Max(), Is.GreaterThan(.02f), panel.name);
                }
                Assert.That(far.sharedMesh.vertices, Is.EqualTo(farRest));
                Assert.That(damage.IsLampBroken(lenses[0]), Is.True);
                Assert.That(damage.IsLampBroken(lenses[1]), Is.False);
                damage.Restore();
                Assert.That(damage.IsLampBroken(lenses[0]), Is.False);
                Assert.That(lenses[0].enabled, Is.True);
                for (int i = 0; i < panels.Length; i++)
                    Assert.That(panels[i].sharedMesh.vertices, Is.EqualTo(rest[i]), panels[i].name);
            }
            finally { Object.DestroyImmediate(car); }
        }

        [UnityTest]
        public IEnumerator DamagedTrunkKeepsOneRearPlateUntilItBreaksFree()
        {
            yield return new EnterPlayMode();
            var car = Spawn(Quaternion.Euler(0, 62, 0));
            try
            {
                var damage = car.GetComponent<VehicleDamage>();
                var trunk = car.GetComponent<VehicleInteractions>().panels[5];
                var plate = trunk.Find("Rear registration");
                var rest = plate.localPosition;
                void Hit(float x) => damage.ApplyImpact(car.transform.TransformPoint(x, .7f, -2.5f),
                    car.transform.forward, 10f);

                Hit(.85f);
                var lid = plate.parent;
                Assert.That(lid.GetComponent<PhysicalLid>(), Is.Not.Null);
                Assert.That(plate.gameObject.activeInHierarchy, Is.True);
                damage.Restore();
                Assert.That(plate.parent, Is.EqualTo(trunk));
                Assert.That(plate.localPosition, Is.EqualTo(rest));

                Hit(.85f);
                lid = plate.parent;
                Hit(0f);
                Assert.That(plate.GetComponent<Rigidbody>(), Is.Not.Null);
                Assert.That(lid.Find("Rear registration"), Is.Null);
                damage.Restore();
                Assert.That(plate.parent, Is.EqualTo(trunk));
                Assert.That(plate.localPosition, Is.EqualTo(rest));
                Assert.That(plate.gameObject.activeInHierarchy, Is.True);
            }
            finally { Object.Destroy(car); }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator DoorsIgnitionAndWallImpactUseSpatialSounds()
        {
            yield return new EnterPlayMode();
            var car = Spawn(Quaternion.identity);
            var wall = new GameObject("W140 test wall");
            try
            {
                var controls = car.GetComponent<VehicleInteractions>();
                var audio = car.GetComponent<VehicleAudio>();
                var engine = car.GetComponent<VehicleController>();
                var damage = car.GetComponent<VehicleDamage>();
                var body = car.GetComponent<Rigidbody>();
                body.useGravity = false;
                body.isKinematic = false;
                engine.SetEngineRunning(false);
                Assert.That(controls.useZhiguliDrivingPose, Is.False);
                Assert.That(controls.doorOpenClip, Is.Not.Null);
                Assert.That(controls.doorCloseClip, Is.Not.Null);
                Assert.That(controls.doorCloseClip, Is.Not.SameAs(controls.doorOpenClip));
                for (int i = 0; i < 4; i++)
                {
                    controls.SetPanelProgress(i, .5f);
                    var source = controls.panels[i].Find("Door audio").GetComponent<AudioSource>();
                    Assert.That(source.spatialBlend, Is.EqualTo(1f));
                    controls.SetPanelProgress(i, 0f);
                    controls.ReleasePanel(i);
                }
                controls.ToggleEngine();
                Assert.That(engine.EngineStarting, Is.True);
                Assert.That(engine.EngineRunning, Is.False);
                var start = car.GetComponentsInChildren<AudioSource>().Single(s => s.name == "Engine start audio");
                Assert.That(start.clip, Is.SameAs(audio.ignitionClip));
                Assert.That(start.spatialBlend, Is.EqualTo(1f));
                engine.AdvanceIgnition(start.clip.length);
                Assert.That(engine.EngineRunning, Is.True);
                engine.SetEngineRunning(false);

                wall.transform.position = body.position + new Vector3(0f, .65f, 3.05f);
                wall.AddComponent<BoxCollider>().size = new Vector3(5f, 3f, .2f);
                Physics.SyncTransforms();
                body.linearVelocity = Vector3.forward * 15f;
                float deadline = Time.fixedTime + .5f;
                while (!car.transform.Find("Collision audio") && Time.fixedTime < deadline)
                    yield return new WaitForFixedUpdate();
                Assert.That(damage.LastCollisionSpeed, Is.GreaterThan(8f));
                var hit = car.transform.Find("Collision audio").GetComponent<AudioSource>();
                Assert.That(hit.clip.name, Does.StartWith("WallHeavy"));
                Assert.That(car.transform.Find("Headlight break audio"), Is.Not.Null);
                Assert.That(car.transform.Find("Hood audio"), Is.Not.Null);
                if (!damage.WindshieldBroken)
                {
                    var pane = car.GetComponentsInChildren<Renderer>().Single(r => r.name == "Glass_Windshield");
                    damage.ApplyImpact(pane.bounds.center, Vector3.down, 9f);
                }
                Assert.That(damage.WindshieldBroken, Is.True);
                Assert.That(car.transform.Find("Windshield audio"), Is.Not.Null);
                damage.Restore();
                Assert.That(damage.BrokenGlassCount, Is.Zero);
            }
            finally
            {
                Object.Destroy(wall);
                Object.Destroy(car);
            }
            yield return new ExitPlayMode();
        }
    }
}
