using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public class VehicleStrikeTests
    {
        const string Vaz = "VAZ2107/VAZ2107 Parked";
        const string Mercedes = "MercedesW140/MercedesW140 FiveSpoke";
        const string Parked = "MercedesW140/MercedesW140 Parked";
        GameObject car;
        WalkingPlayer hero;
        VehicleDamage damage;

        void Setup(string path)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/" + path + ".prefab");
            car = Object.Instantiate(prefab, new Vector3(500, 100, 500), Quaternion.Euler(0, 38, 0));
            damage = car.GetComponent<VehicleDamage>();
            hero = new GameObject("Test player").AddComponent<WalkingPlayer>();
            hero.controller = hero.GetComponent<CharacterController>();
            hero.controller.center = Vector3.up * .9f;
            hero.controller.radius = .29f;
            const string folder = "Assets/Driving/Models/TripoHero/";
            hero.visual = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(folder + "Hero.fbx"), hero.transform).transform;
            hero.visual.localScale = Vector3.one * 1.8f;
            hero.animator = hero.visual.GetComponent<Animator>();
            hero.animator.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(folder + "Hero.controller");
            hero.animator.applyRootMotion = false;
            hero.animator.Rebind();
            hero.animator.Update(0f);
        }

        [TearDown] public void Cleanup()
        {
            if (hero) Object.DestroyImmediate(hero.gameObject);
            if (car) Object.DestroyImmediate(car);
        }

        void Strike(Renderer surface, bool kick, bool front = false, float gap = .68f)
        {
            var direction = front ? -car.transform.forward : car.transform.right;
            var position = surface.bounds.center - direction * gap;
            position.y = car.transform.position.y;
            hero.SetWalking(true, position);
            hero.transform.rotation = Quaternion.LookRotation(direction);
            Physics.SyncTransforms();
            hero.Strike(kick ? StrikeKind.Kick : StrikeKind.Punch);
            for (int i = 0; i < 35; i++)
            {
                hero.animator.Update(.02f);
                hero.AdvancePose(.02f);
                if (hero.ContactBone) return;
                Assert.Zero(damage.BrokenGlassCount);
            }
            Assert.Fail("Missing contact frame");
        }

        Renderer Part(string name) => car.GetComponentsInChildren<MeshRenderer>().First(r => r.name == name);

        [TestCase(Vaz)]
        [TestCase(Mercedes)]
        [TestCase(Parked)]
        public void PunchBreaksOnlyNearWindow(string path)
        {
            Setup(path);
            var pane = Part(path == Vaz ? "Glass_FL_Main" : "Glass_SideFront_L");
            Strike(pane, false);
            Assert.IsTrue(damage.IsGlassBroken(pane));
            Assert.IsFalse(pane.enabled);
            Assert.AreEqual(1, damage.BrokenGlassCount);
            damage.Restore();
            Assert.IsTrue(pane.enabled);
            Assert.Zero(damage.BrokenGlassCount);
        }

        [TestCase("VAZ2109/VAZ2109 Parked", false)]
        [TestCase("VAZ2109/VAZ2109 Parked", true)]
        [TestCase(Vaz, false)]
        [TestCase(Vaz, true)]
        [TestCase(Mercedes, false)]
        [TestCase(Mercedes, true)]
        [TestCase(Parked, false)]
        public void HitBreaksOnlyOneHeadlight(string path, bool kick)
        {
            Setup(path);
            var lamps = car.GetComponentsInChildren<MeshRenderer>().Where(r => r.name == "Headlight").ToArray();
            Strike(lamps[0], kick, true);
            Assert.IsTrue(damage.IsLampBroken(lamps[0]));
            Assert.IsFalse(damage.IsLampBroken(lamps[1]));
            Assert.Zero(damage.BrokenGlassCount);
            damage.Restore();
            Assert.IsFalse(damage.IsLampBroken(lamps[0]));
        }

        [TestCase(Vaz)]
        [TestCase(Mercedes)]
        [TestCase(Parked)]
        public void KickDentsOnlyDoorAndRepairRestoresIt(string path)
        {
            Setup(path);
            var door = Part(path == Vaz ? "Door_FL" : "Door_Front_L");
            var filter = door.GetComponent<MeshFilter>();
            var rest = filter.sharedMesh.vertices;
            Strike(door, true);
            var moved = filter.sharedMesh.vertices.Zip(rest, (a, b) => door.transform.TransformVector(a - b).magnitude).ToArray();
            Assert.That(moved.Max(), Is.InRange(.02f, .051f));
            Assert.Less(moved.Count(d => d > .0001f), rest.Length / 2);
            Assert.Zero(damage.BrokenGlassCount);
            damage.Restore();
            Assert.AreEqual(rest, filter.sharedMesh.vertices);
        }

        [TestCase(Vaz)]
        [TestCase(Mercedes)]
        public void FistDentsMetalBelowBrokenWindow(string path)
        {
            Setup(path);
            var pane = Part(path == Vaz ? "Glass_FL_Main" : "Glass_SideFront_L");
            var door = Part(path == Vaz ? "Door_FL" : "Door_Front_L").GetComponent<MeshFilter>();
            Strike(pane, false, gap: .55f);
            Assert.IsTrue(damage.IsGlassBroken(pane));
            var rest = door.sharedMesh.vertices;
            hero.SetWalking(true, hero.transform.position);
            hero.Strike();
            for (int i = 0; i < 25; i++) hero.AdvancePose(.02f);
            var depth = door.sharedMesh.vertices.Zip(rest, (a, b) => door.transform.TransformVector(a - b).magnitude).Max();
            Assert.That(depth, Is.InRange(.01f, .036f));
            Assert.AreEqual(1, damage.BrokenGlassCount);
        }

        [UnityTest]
        public System.Collections.IEnumerator PointBlankHitsOnSparringCars()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            for (int i = 0; i < 20; i++) yield return null;
            var arena = Object.FindFirstObjectByType<SparringArena>();
            arena.SelectPistol(false);
            var player = arena.GetComponent<VehicleInput>().walker;
            var cars = Object.FindObjectsByType<ParkedVehicle>(FindObjectsSortMode.None);
            Assert.AreEqual(8, cars.Length);
            Assert.That(cars.Any(car => car.name == "VAZ2109 Parked"), Is.True);
            Assert.That(cars.Any(car => car.name == "VAZ2106 Parked"), Is.True);
            foreach (var parked in cars)
            {
                var vehicle = parked.GetComponent<VehicleDamage>();
                var t = parked.transform;
                // One of the two sedans starts with its driver door open.
                parked.GetComponent<VehicleInteractions>().RestoreParkedPanels(0);
                // Approach the front door near the centre pillar until the controller stops.
                var start = t.position - t.right * 1.7f + t.forward * .27f;
                start.y = .015f;
                player.SetWalking(true, start);
                player.AdvancePose(5f);
                player.controller.Move(t.right * 1.3f);
                Physics.SyncTransforms();
                player.Strike(StrikeKind.Punch, facing: Quaternion.LookRotation(t.right));
                for (int frame = 0; frame < 300 && !player.ContactBone; frame++) yield return null;
                Assert.AreEqual(1, vehicle.BrokenGlassCount, parked.name);
                if (!parked.name.Contains("VAZ")) continue;

                // The ray at the outer edge of this lamp used to select the engine bay liner.
                start = t.position + t.forward * 3f + t.right * .63f;
                start.y = .015f;
                player.SetWalking(true, start);
                player.AdvancePose(5f);
                player.controller.Move(-t.forward * 1.3f);
                Physics.SyncTransforms();
                player.Strike(StrikeKind.Punch, facing: Quaternion.LookRotation(-t.forward));
                for (int frame = 0; frame < 300 && !player.ContactBone; frame++) yield return null;
                var lamps = parked.GetComponentsInChildren<MeshRenderer>().Where(r => r.name == "Headlight");
                Assert.AreEqual(1, lamps.Count(vehicle.IsLampBroken), parked.name);
                Assert.AreEqual(1, vehicle.BrokenGlassCount);
            }
            yield return new ExitPlayMode();
        }

        [Test] public void WallBlocksVehicleStrike()
        {
            Setup(Vaz);
            var pane = Part("Glass_FL_Main");
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                wall.transform.SetPositionAndRotation(pane.bounds.center - car.transform.right * .27f, car.transform.rotation);
                wall.transform.localScale = new Vector3(.05f, 3f, 3f);
                Strike(pane, false);
                Assert.Zero(damage.BrokenGlassCount);
            }
            finally { Object.DestroyImmediate(wall); }
        }

        [UnityTest]
        public System.Collections.IEnumerator MetalGlassAndLampPlaySeparateSpatialSounds()
        {
            yield return new EnterPlayMode();
            Setup(Vaz);
            Strike(Part("Door_FL"), true);
            Strike(Part("Headlight"), false, true);
            Strike(Part("Glass_FL_Main"), false);
            foreach (var name in new[] { "Car body impact audio", "Headlight break audio", "Window strike audio" })
            {
                var source = car.GetComponentsInChildren<AudioSource>().Single(s => s.name == name);
                Assert.IsNotNull(source.clip);
                Assert.AreEqual(1f, source.spatialBlend);
            }
            var strike = car.transform.Find("Window strike audio").GetComponent<AudioSource>();
            Assert.IsNull(car.transform.Find("Windshield audio"));
            Assert.AreSame(Resources.Load<AudioClip>("WindowStrike"), strike.clip);
            Assert.That(strike.clip.length, Is.EqualTo(1.5f).Within(.002f));
            Assert.IsTrue(strike.isPlaying);
            yield return new WaitForSecondsRealtime(1f);
            Assert.IsTrue(strike.isPlaying, "The tail should still be playing");
            yield return new WaitForSecondsRealtime(.8f);
            Assert.IsFalse(strike.isPlaying);
            Object.Destroy(hero.gameObject);
            Object.Destroy(car);
            yield return new ExitPlayMode();
        }

        [Test] public void OutOfReachDoesNotDamageCar()
        {
            Setup(Vaz);
            Strike(Part("Glass_FL_Main"), false, gap: 1.6f);
            Assert.Zero(damage.BrokenGlassCount);
        }
    }
}
