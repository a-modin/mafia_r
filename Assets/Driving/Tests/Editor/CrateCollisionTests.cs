using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Model = Driving.CourtyardObjectEditor.Model;

namespace Driving.Tests
{
    public sealed class CrateCollisionTests
    {
        // EditMode does not dispatch lifecycle messages to ordinary MonoBehaviours.
        static void InvokeLifecycle(CrateImpact crate, string method) =>
            typeof(CrateImpact).GetMethod(method, System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic).Invoke(crate, null);

        [Test]
        public void HitOnOneBoxReleasesWholeStack()
        {
            var boxes = new[] { new GameObject("Base"), new GameObject("Top") };
            try
            {
                boxes[1].transform.position = Vector3.up;
                var group = boxes.Select(go => go.AddComponent<CrateImpact>()).ToArray();
                if (!Application.isPlaying) foreach (var crate in group) InvokeLifecycle(crate, "Awake");
                CrateImpact.InitializeStack(group);
                var body = boxes[0].GetComponent<Rigidbody>();
                body.linearVelocity = Vector3.right;
                body.WakeUp();
                InvokeLifecycle(group[0], "FixedUpdate");
                Assert.IsTrue(group.All(crate => crate.Loose));
            }
            finally { foreach (var box in boxes) Object.DestroyImmediate(box); }
        }

        [Test]
        public void MovingCrateWithoutReleaseDelegateFalls()
        {
            var go = new GameObject("Detached crate");
            try
            {
                var crate = go.AddComponent<CrateImpact>();
                if (!Application.isPlaying) InvokeLifecycle(crate, "Awake");
                crate.Initialize(null, false);
                var body = go.GetComponent<Rigidbody>();
                body.linearVelocity = Vector3.right;
                body.WakeUp();
                InvokeLifecycle(crate, "FixedUpdate");
                Assert.IsTrue(body.useGravity);
            }
            finally { Object.DestroyImmediate(go); }
        }

        [UnityTest]
        public IEnumerator ContactTransfersMomentumWithoutScriptedLiftOrSpread()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var crate = Object.FindObjectsByType<CrateImpact>(FindObjectsSortMode.None)
                .Single(c => Mathf.Abs(c.transform.position.x - 3f) < .1f);
            var box = crate.GetComponent<Rigidbody>();
            crate.ResetPose(Vector3.up * 50, Quaternion.identity, false);
            var striker = GameObject.CreatePrimitive(PrimitiveType.Cube).AddComponent<Rigidbody>();
            striker.useGravity = false;
            striker.mass = box.mass;
            striker.position = box.worldCenterOfMass - Vector3.forward;
            striker.linearVelocity = Vector3.forward * 4;
            Physics.SyncTransforms();
            for (int i = 0; i < 50 && !crate.Loose; i++) yield return new WaitForFixedUpdate();
            Assert.IsTrue(crate.Loose);
            Assert.Greater(box.linearVelocity.z, 0);
            Assert.Less(striker.linearVelocity.z, 4);
            Assert.That(box.linearVelocity.z + striker.linearVelocity.z, Is.EqualTo(4).Within(.02f));
            Assert.That(Mathf.Abs(box.linearVelocity.x), Is.LessThan(.05f));
            Assert.Less(box.linearVelocity.y, .05f);

            var wood = crate.GetComponent<MarketCrate>();
            wood.SetDamage(1, 1);
            var velocity = box.linearVelocity;
            crate.ApplyDamage(16);
            Assert.AreEqual(5, wood.Broken + wood.Missing);
            Assert.AreEqual(velocity, box.linearVelocity);
            Assert.AreEqual(1, Object.FindObjectsByType<CrateImpact>(FindObjectsSortMode.None).Count(c => c.Loose));
            crate.ApplyDamage(24);
            Assert.AreEqual(wood.DamageLimit, wood.Broken + wood.Missing);
            crate.ApplyDamage(10);
            Assert.AreEqual(wood.DamageLimit, wood.Broken + wood.Missing);

            var follow = Camera.main.GetComponent<TopDownCamera>();
            follow.enabled = false;
            var observer = new GameObject("Distant observer").transform;
            observer.position = Vector3.right * 200;
            follow.target = observer;
            follow.transform.SetPositionAndRotation(observer.position + Vector3.up * 10, Quaternion.Euler(90, 0, 0));
            float cleanupAt = Time.time + 1.3f;
            while (Time.time < cleanupAt) yield return null;
            Assert.IsFalse(crate.gameObject.activeSelf);
            crate.ResetPose(Vector3.up, Quaternion.identity, true);
            Assert.IsTrue(crate.gameObject.activeSelf);
            Assert.AreEqual((1,1), (wood.Broken, wood.Missing));
            Assert.IsFalse(crate.Loose);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator VehicleContactsDamageCratesAndEditorRestoresLayout()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            string key = TestYard.Key;
            bool hadYard = PlayerPrefs.HasKey(key);
            string original = PlayerPrefs.GetString(key);
            float maxStep = Time.maximumDeltaTime;
            PlayerPrefs.DeleteKey(key);
            try
            {
                var modes = Object.FindFirstObjectByType<SceneModeSwitch>();
                modes.SwitchTo(SceneModeSwitch.CourtyardPath);
                float until = Time.realtimeSinceStartup + 25;
                while ((modes.IsLoading || SceneManager.GetActiveScene().path != SceneModeSwitch.CourtyardPath) && Time.realtimeSinceStartup < until)
                    yield return null;
                yield return null;
                var editor = Camera.main.GetComponent<CourtyardObjectEditor>();
                var workshop = Object.FindFirstObjectByType<Streets.StreetWorkshop>();
                workshop.Replace(new Streets.StreetPlan { cover = Streets.Cover.Dry });
                editor.SetPlacement(true);
                editor.Place(Model.Crate, new Vector3(8, 0, 4));
                var settings = CourtyardObjectEditor.CrateSettings.Default;
                settings.rows = 5;
                editor.SetSelectedCrate(settings, false);
                var crate = Object.FindFirstObjectByType<CrateImpact>();
                var wood = crate.GetComponent<MarketCrate>();
                Vector3 start = crate.transform.position;
                editor.Place(Model.Car, new Vector3(8, .02f, -2), "catalog:vaz2107");
                var body = Object.FindFirstObjectByType<VehicleInput>().vehicles.Single().body;
                var chassis = body.GetComponents<BoxCollider>().OrderByDescending(b => b.size.z).First();
                yield return null;
                // Start within contact offset so even a fast car hits the vertical
                // face before its underside can overlap the top of the crate.
                float distance = chassis.size.z * .5f + crate.GetComponent<BoxCollider>().bounds.extents.z + .005f;
                foreach (var (speed, x, count) in new[] { (2f, 0f, 0), (3f, 0f, 0), (-9f, .52f, 3), (16f, 0f, 6), (27f, -.7f, 10) })
                {
                    body.rotation = Quaternion.identity;
                    body.position = new Vector3(8 + x, .02f, 4 - Mathf.Sign(speed) * distance);
                    body.angularVelocity = Vector3.zero;
                    body.linearVelocity = Vector3.forward * speed;
                    Time.maximumDeltaTime = Time.fixedDeltaTime * 2;
                    editor.SetPlacement(false);
                    Physics.SyncTransforms();
                    until = Time.realtimeSinceStartup + 5;
                    while (!crate.Loose && Time.realtimeSinceStartup < until) yield return null;
                    Assert.IsTrue(crate.Loose, $"No hit at {speed} m/s");
                    Assert.AreEqual(count, wood.Broken + wood.Missing, $"Speed {speed}");
                    Assert.AreSame(crate, Object.FindObjectsByType<CrateImpact>(FindObjectsSortMode.None).Single());
                    var crateBody = crate.GetComponent<Rigidbody>();
                    Assert.That(crateBody.mass, Is.EqualTo(3.2f).Within(.001f));
                    Assert.Greater(crateBody.linearVelocity.sqrMagnitude, .01f);
                    Assert.IsFalse(GameObject.Find("Щепки ящика"));
                    editor.SetPlacement(true);
                    Assert.IsFalse(GameObject.Find("Щепки ящика"));
                    Assert.AreEqual((0,0), (wood.Broken, wood.Missing));
                    Assert.AreEqual(1, Object.FindObjectsByType<CrateImpact>(FindObjectsSortMode.None).Length);
                    Assert.That(Vector3.Distance(crate.transform.position, start), Is.LessThan(.001f));
                    Assert.That(wood.GetComponentsInChildren<MeshRenderer>().Count(r => r.enabled), Is.GreaterThan(15));
                    yield return null;
                }

                // Simultaneous hits change the boards without spawning bodies.
                body.linearVelocity = Vector3.zero;
                body.position = new Vector3(28, .1f, 20);
                for (int i = 0; i < 18; i++)
                    editor.Place(Model.Crate, new Vector3(-15 + i % 6 * 2, 0, i / 6 * 2));
                editor.SetPlacement(false);
                var placed = Object.FindObjectsByType<CrateImpact>(FindObjectsSortMode.None);
                Assert.AreEqual(19, placed.Length);
                var watch = System.Diagnostics.Stopwatch.StartNew();
                foreach (var target in placed)
                    if (target != crate)
                    {
                        target.Release(null);
                        target.ApplyDamage(24);
                    }
                watch.Stop();
                Assert.IsFalse(crate.Loose);
                Assert.AreEqual(19, Object.FindObjectsByType<CrateImpact>(FindObjectsSortMode.None).Length);
                Debug.Log($"18 crate hits took {watch.Elapsed.TotalMilliseconds:F1} ms in the editor");
                yield return null;
                editor.SetPlacement(true);
                Assert.AreEqual(19, Object.FindObjectsByType<CrateImpact>(FindObjectsSortMode.None).Length);
                Assert.IsTrue(placed.All(c => !c.Loose && c.GetComponent<MarketCrate>().Broken == 0));

                // Recreate a dense patch of crates on a snowy street.
                var road = new Streets.Street(Streets.Feature.Road, new Vector2(8, -20), new Vector2(8, 60));
                workshop.Replace(new Streets.StreetPlan { cover = Streets.Cover.Packed, items = { road } });
                for (int column = -1; column <= 1; column++)
                    for (int row = 0; row < 2; row++)
                        if (row != 0 || column != 0)
                            editor.Place(Model.Crate, start + new Vector3(.66f * column, 0, .52f * row));
                body.rotation = Quaternion.identity;
                body.position = new Vector3(8, .1f, 1);
                body.angularVelocity = Vector3.zero;
                body.linearVelocity = Vector3.forward * 24;
                // Limit physics catch-up on slow editor frames so a full second
                // cannot pass between the first contact and the bumper check.
                Time.maximumDeltaTime = Time.fixedDeltaTime * 2;
                editor.SetPlacement(false);
                // Keep oncoming traffic from hitting the crates a second time.
                editor.enabled = false;
                Physics.SyncTransforms();
                until = Time.realtimeSinceStartup + 10;
                while (!crate.Loose && Time.realtimeSinceStartup < until) yield return null;
                Assert.IsTrue(crate.Loose);
                float impact = Time.time;
                float peak = 0, lastNear = 0;
                bool left = false, right = false;
                while (Time.time < impact + 1f && Time.realtimeSinceStartup < until)
                {
                    var bumper = chassis.transform.TransformPoint(chassis.center + Vector3.forward * (chassis.size.z * .5f));
                    // The rear row may move several simulation steps later.
                    foreach (var part in Object.FindObjectsByType<CrateImpact>(FindObjectsSortMode.None))
                    {
                        if (!part.Loose) continue;
                        var rb = part.GetComponent<Rigidbody>();
                        Assert.IsTrue(float.IsFinite(rb.linearVelocity.sqrMagnitude));
                        var offset = Quaternion.Inverse(body.rotation) * (rb.worldCenterOfMass - bumper);
                        peak = Mathf.Max(peak, rb.worldCenterOfMass.y - start.y);
                        left |= rb.worldCenterOfMass.x < start.x - 1f;
                        right |= rb.worldCenterOfMass.x > start.x + 1f;
                        if (Mathf.Abs(offset.x) < chassis.size.x * .5f && Mathf.Abs(offset.y) < .65f &&
                            Mathf.Abs(offset.z) < .8f) lastNear = Time.time - impact;
                    }
                    yield return null;
                }
                Debug.Log($"Crate pile: last near bumper {lastNear:F2}s, peak height {peak:F2}m");
                Assert.GreaterOrEqual(Time.time - impact, 1f);
                Assert.IsTrue(left && right, "Crates should clear both sides of the car");
                Assert.Less(lastNear, .8f, "Crates stayed on the bumper");
                Assert.Less(peak, 3f, "Excessive vertical launch");
                Assert.IsFalse(GameObject.Find("Щепки ящика"));
                Assert.IsTrue(crate.gameObject.activeSelf);
                editor.enabled = true;
                editor.SetPlacement(true);
            }
            finally
            {
                Time.maximumDeltaTime = maxStep;
                if (hadYard) PlayerPrefs.SetString(key, original);
                else PlayerPrefs.DeleteKey(key);
                PlayerPrefs.Save();
            }
            yield return new ExitPlayMode();
        }
    }
}
