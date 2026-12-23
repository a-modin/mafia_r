using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public class BurnableTests
    {
        [UnityTest]
        public IEnumerator BurningStackLeavesBoardsOnFloorAndClearsThemOnReset()
        {
            yield return new EnterPlayMode();
            var origin = new Vector3(150, 40, 100);
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = origin - Vector3.up * .5f;
            var stack = new CrateImpact[2];
            for (int i = 0; i < stack.Length; ++i)
            {
                var root = Object.Instantiate(Resources.Load<GameObject>("MarketCrate/Crate"),
                    origin + Vector3.up * (.34f * i), Quaternion.identity);
                var wood = root.AddComponent<MarketCrate>();
                wood.Initialize();
                stack[i] = root.AddComponent<CrateImpact>();
                wood.FitCollider(stack[i].Shape);
            }
            CrateImpact.InitializeStack(stack);
            Physics.SyncTransforms();
            foreach (var box in stack) box.Ignite();
            stack[0].Burn(24);
            Assert.IsTrue(stack[1].Loose);
            // The upper box burns through before gravity has time to move it.
            stack[1].Burn(24);
            foreach (var box in stack)
            {
                var boards = box.Remains;
                Assert.That(boards.transform.position.y, Is.EqualTo(origin.y).Within(.01f));
                Assert.IsFalse(boards.GetComponent<Collider>());
                box.ResetPose(box.transform.position, Quaternion.identity, true);
                Assert.IsFalse(boards.activeSelf);
                Object.Destroy(box.gameObject);
            }
            Object.Destroy(floor);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator VehicleAndWalkerHeatCratesAndOnlyVisibleStacksShareFlames()
        {
            yield return new EnterPlayMode();
            var origin = new Vector3(150, 40, 100);
            CrateImpact Box(float x)
            {
                var root = Object.Instantiate(Resources.Load<GameObject>("MarketCrate/Crate"),
                    origin + Vector3.right * x, Quaternion.identity);
                var wood = root.AddComponent<MarketCrate>();
                wood.Initialize();
                var box = root.AddComponent<CrateImpact>();
                wood.FitCollider(box.Shape);
                box.Initialize(null, false);
                return box;
            }
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = origin + new Vector3(4, -.5f, 0);
            floor.transform.localScale = new Vector3(15, 1, 5);
            var first = Box(1);
            var second = Box(1.7f);
            var distant = Box(8);
            var car = new GameObject("Fire source");
            car.transform.position = origin;
            car.AddComponent<BoxCollider>();
            car.AddComponent<Rigidbody>().isKinematic = true;
            var damage = car.AddComponent<VehicleDamage>();
            damage.SetPreviewFireLevel(80);
            yield return null;
            yield return null;
            Physics.SyncTransforms();
            var fire = Object.FindFirstObjectByType<CrateFire>();
            Assert.IsTrue(fire);
            void Steps(int count) { for (int i=0;i<count;i++) fire.Tick(); }
            Steps(2);
            Assert.IsFalse(first.Burning);
            damage.SetPreviewFireLevel(0);
            Steps(8);
            Assert.Zero(first.Heat);
            damage.SetPreviewFireLevel(80);
            Steps(8);
            Assert.IsTrue(first.Burning);
            Assert.IsFalse(second.Burning);
            damage.SetPreviewFireLevel(0);
            Assert.Less(first.Flame, .2f);
            Steps(6);
            Assert.That(first.Flame, Is.InRange(.4f, .8f));
            Assert.IsFalse(second.Burning);
            Steps(16);
            Assert.AreEqual(1f, first.Flame);
            Assert.IsTrue(second.Burning);
            Assert.IsFalse(distant.Burning);
            int PatchesNear(Vector3 point) => System.Array.FindAll(Object.FindObjectsByType<GroundAshPatch>(FindObjectsSortMode.None),
                patch => Vector3.Distance(patch.centre, point) < 2).Length;
            Assert.AreEqual(1, PatchesNear(first.transform.position), "Off-camera neighbours share ash");
            var camera = new GameObject("Crate view").AddComponent<Camera>();
            camera.enabled = false;
            camera.transform.SetPositionAndRotation(origin + Vector3.up*10, Quaternion.Euler(90,0,0));
            fire.ShowFires(camera);
            Assert.IsTrue(fire.GetComponentInChildren<Burnable>().IsBurning);
            camera.transform.position = origin + Vector3.right * 30 + Vector3.up * 10;
            camera.transform.LookAt(first.transform);
            fire.ShowFires(camera);
            if (FireVolume.Supported) Assert.IsNotNull(GameObject.Find("Fire · Огонь на ящиках").GetComponentInChildren<FireVolume>());
            Assert.IsEmpty(fire.GetComponentsInChildren<ParticleSystem>(true));
            fire.ShowFires(null);
            Assert.IsFalse(fire.GetComponentInChildren<Burnable>().IsBurning);
            Steps(62);
            Assert.That(first.Flame, Is.InRange(.2f, .7f));
            Assert.IsFalse(first.gameObject.activeSelf);
            Assert.IsTrue(first.Remains.activeSelf);
            Assert.That(first.FireBounds.max.y, Is.LessThan(origin.y + .1f));
            Steps(14);
            Assert.IsTrue(first.Smouldering);
            var remains = first.Remains;
            Assert.IsNotNull(remains.GetComponent<BurntCrate>());
            Assert.That(remains.transform.position.y, Is.EqualTo(origin.y).Within(.02f));
            Assert.Zero(first.Flame);
            Assert.Positive(first.Embers);
            Steps(18);
            fire.ShowFires(camera);
            var plume = fire.GetComponentInChildren<Burnable>();
            Assert.IsTrue(plume.IsBurning);
            Assert.Zero(plume.intensity);
            Assert.Positive(plume.emberSmoke);
            if (FireVolume.Supported && SystemInfo.supportsAsyncGPUReadback)
            {
                var volume = GameObject.Find("Fire · Огонь на ящиках").GetComponentInChildren<FireVolume>();
                for (int i = 0; i < 40; i++) volume.Step();
                var gas = FireVolumeTests.MeanGas(volume, new Vector3(-.2f,.04f,-.1f), new Vector3(.2f,.3f,.1f));
                Assert.Zero(gas.r);
                Assert.Greater(gas.g, .01f);
            }
            Steps(32);
            fire.ShowFires(camera);
            Assert.IsFalse(plume.IsBurning);
            Assert.IsTrue(remains.activeSelf);
            Assert.AreSame(remains.GetComponent<MeshFilter>().sharedMesh, second.Remains.GetComponent<MeshFilter>().sharedMesh);
            first.ResetPose(origin + Vector3.right, Quaternion.identity, false);
            Assert.IsFalse(first.Burning);
            Assert.IsFalse(remains.activeSelf);
            Assert.IsTrue(first.gameObject.activeSelf);
            var walker = new GameObject("Burning walker").AddComponent<WalkingPlayer>();
            walker.controller = walker.GetComponent<CharacterController>();
            walker.controller.radius = .29f;
            walker.controller.center = Vector3.up * .9f;
            walker.SetWalking(true, origin + Vector3.right * 7.2f);
            walker.ToggleFire();
            Physics.SyncTransforms();
            var playerAsh = GameObject.Find("Fire · Burning walker").GetComponent<GroundAsh>();
            playerAsh.SendMessage("Update");
            Assert.AreEqual(1, PatchesNear(distant.transform.position));

            Steps(14);
            Assert.IsTrue(distant.Burning);
            walker.ToggleFire();
            Assert.IsFalse(playerAsh.isActiveAndEnabled);
            Assert.AreEqual(1, PatchesNear(distant.transform.position));
            Object.Destroy(floor);
            foreach (var item in new[] { first.gameObject, second.gameObject, distant.gameObject,
                camera.gameObject, walker.gameObject, car }) Object.Destroy(item);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator HeatIgnitesOnceAndFireExpiresOnScaledObject()
        {
            yield return new EnterPlayMode();
            var item = new GameObject("Test prop");
            item.transform.localScale = new Vector3(2, 3, 1);
            var fire = item.AddComponent<Burnable>();
            fire.duration = .1f;
            var changes = new System.Collections.Generic.List<bool>();
            fire.BurningChanged += changes.Add;
            fire.AddHeat(.5f);
            Assert.IsFalse(fire.IsBurning);
            fire.AddHeat(.5f);
            fire.Ignite();
            CollectionAssert.AreEqual(new[] { true }, changes);
            // The EditMode runner resumes before LateUpdate on slow startup frames.
            float deadline = Time.time + 1f;
            while (fire.IsBurning && Time.time < deadline) yield return null;
            Assert.IsFalse(fire.IsBurning);
            CollectionAssert.AreEqual(new[] { true, false }, changes);
            Object.Destroy(item);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator WalkerCarriesVisibleFlameAndCanExtinguishIt()
        {
            yield return new EnterPlayMode();
            var walker = new GameObject("Test walker").AddComponent<WalkingPlayer>();
            walker.controller = walker.GetComponent<CharacterController>();
            walker.controller.radius = .29f;
            walker.controller.center = Vector3.up * .9f;
            walker.SetWalking(true, new Vector3(100, 20, 100));
            walker.SetControlsLocked(true);
            Physics.SyncTransforms();
            walker.ToggleFire();
            Assert.IsTrue(walker.IsBurning);
            var root = GameObject.Find("Fire · Test walker");
            bool front = false, back = false;
            foreach (var lamp in root.GetComponentsInChildren<Light>())
            {
                if (!lamp.enabled || lamp.intensity <= 0f) continue;
                front |= lamp.transform.localPosition.z > walker.controller.radius;
                back |= lamp.transform.localPosition.z < -walker.controller.radius;
            }
            Assert.IsTrue(front && back);
            var volume = root.GetComponentInChildren<FireVolume>();
            if (FireVolume.Supported && SystemInfo.supportsAsyncGPUReadback)
            {
                Assert.IsNotNull(volume);
                for (int i = 0; i < 20; i++) volume.Step();
                var gas = FireVolumeTests.MeanGas(volume, new Vector3(.3f, -.1f, -.1f), new Vector3(.41f, .2f, .1f));
                Assert.Greater(gas.r, .05f);
            }
            walker.transform.position += Vector3.right;
            yield return null;
            yield return null;
            Assert.Less(Vector3.Distance(root.transform.position, walker.transform.position + Vector3.up * .9f), .01f);
            walker.ToggleFire();
            Assert.IsFalse(walker.IsBurning);
            yield return null;
            Assert.IsTrue(root == null);
            Object.Destroy(walker.gameObject);
            yield return new ExitPlayMode();
        }
    }
}
