using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public class BurnableTests
    {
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
