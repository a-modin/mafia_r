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
        [UnityTest]
        public IEnumerator ContinuedDrivingClearsTheBumperWithoutAffectingTheCar()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            yield return CompareDrives();
            yield return new ExitPlayMode();
        }

        static IEnumerator CompareDrives()
        {
            var crate = Object.FindObjectsByType<CrateImpact>(FindObjectsSortMode.None)
                .Single(c => Mathf.Abs(c.transform.position.x - 3f) < .1f);
            var source = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab");
            var origin = new Vector3(18, .1f, 0);
            var spacing = Vector3.right * 15;
            var car = Object.Instantiate(source, origin, Quaternion.identity).GetComponent<VehicleController>();
            var control = Object.Instantiate(source, origin + spacing, Quaternion.identity).GetComponent<VehicleController>();
            var cars = new[] { car, control };
            var chassis = car.body.GetComponents<BoxCollider>().OrderByDescending(b => b.size.z).First();
            var tick = new WaitForFixedUpdate();
            yield return tick;
            Rigidbody board = null;
            foreach (float speed in new[] { 2f, -7f, 24f, 5f })
            {
                var axis = Mathf.Sign(speed) * Vector3.forward;
                var previous = board ? board.worldCenterOfMass : Vector3.zero;
                if (board)
                {
                    // Line the left wheels up with the furthest fallen piece
                    // from the fast pass, leaving the debris where it settled.
                    float wheelX = car.transform.InverseTransformPoint(car.wheels[0].transform.position).x;
                    origin = board.worldCenterOfMass - Vector3.right * wheelX - axis * 4f;
                    origin.y = .1f;
                }
                else
                {
                    var start = origin + axis * (chassis.size.z * .5f + .5f);
                    start.y = 0;
                    crate.ResetPose(start, Quaternion.identity, false);
                }
                foreach (var vehicle in cars)
                {
                    vehicle.body.position = vehicle == car ? origin : origin + spacing;
                    vehicle.body.rotation = Quaternion.identity;
                    vehicle.body.angularVelocity = vehicle.body.linearVelocity = Vector3.zero;
                    vehicle.SetInput(0, 0, false);
                }
                Physics.SyncTransforms();
                float until = Time.fixedTime + (speed == 2 ? 3.5f : 2f);
                float deviation = 0, velocityError = 0, tilt = 0;
                while (Time.fixedTime < until)
                {
                    // Maintain the approach speed even on a slow pass. Compare
                    // both vehicles after each physics step, before applying drive.
                    foreach (var vehicle in cars)
                    {
                        var v = vehicle.body.linearVelocity;
                        v.z = speed;
                        vehicle.body.linearVelocity = v;
                    }
                    yield return tick;
                    deviation = Mathf.Max(deviation, (control.body.position - car.body.position - spacing).magnitude);
                    velocityError = Mathf.Max(velocityError, (car.body.linearVelocity - control.body.linearVelocity).magnitude);
                    tilt = Mathf.Max(tilt, Quaternion.Angle(car.body.rotation, control.body.rotation));
                }
                Assert.IsTrue(crate.Loose);
                if (board)
                {
                    var shift = board.worldCenterOfMass - previous;
                    Debug.Log($"Second pass moved the board by {shift}");
                    Assert.Greater(Vector3.Dot(shift, axis), .4f);
                }
                var pieces = Object.FindObjectsByType<CrateImpact>(FindObjectsSortMode.None)
                    .Where(c => c.Loose).Select(c => c.GetComponent<Rigidbody>()).ToArray();
                var furthest = pieces.OrderByDescending(rb => Vector3.Dot(rb.worldCenterOfMass, axis)).First();
                float ahead = Vector3.Dot(furthest.worldCenterOfMass - car.body.position, axis);
                Debug.Log($"Continued drive {speed} m/s: furthest piece {ahead:F2} m, deviations {deviation:F4} m, {velocityError:F4} m/s, {tilt:F3} degrees");
                Assert.Less(ahead, 0, "The car should pass the crate and all its pieces");
                if (speed == 2) Assert.Greater(Mathf.Abs(crate.transform.position.x - origin.x), chassis.size.x * .5f);
                if (speed == 24)
                {
                    Assert.AreEqual(4, pieces.Length);
                    board = furthest;
                }
                Assert.Less(deviation, .02f);
                Assert.Less(velocityError, .05f);
                Assert.Less(tilt, .1f);
            }
        }

        [UnityTest]
        public IEnumerator BumperLaunchesCratesForwardWithLimitedOutwardSpread()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            yield return null;
            var crate = Object.FindObjectsByType<CrateImpact>(FindObjectsSortMode.None)
                .Single(c => Mathf.Abs(c.transform.position.x - 3f) < .1f);
            var rb = crate.GetComponent<Rigidbody>();
            var car = Object.FindFirstObjectByType<VehicleController>().body;
            car.angularVelocity = Vector3.zero;
            var start = rb.position;
            var rotation = rb.rotation;
            var half = new Vector3(1, .5f, 2);
            var yaw = Quaternion.Euler(0, 35, 0);
            var forward = yaw * Vector3.forward;
            var right = yaw * Vector3.right;
            car.linearVelocity = forward * 10;
            crate.KeepOutside(car, rb.worldCenterOfMass - forward * 2.26f, half, yaw);
            Assert.IsTrue(crate.Loose);
            Assert.That(Vector3.Distance(start, rb.position), Is.LessThan(.001f));
            Assert.That(Vector3.Dot(rb.linearVelocity, forward), Is.InRange(14.5f, 17f));
            Assert.That(Mathf.Abs(Vector3.Dot(rb.linearVelocity, right)), Is.InRange(.6f, 2f));

            foreach (float side in new[] { -1f, 1f })
            {
                crate.ResetPose(start, rotation, false);
                var center = rb.worldCenterOfMass - forward * 2.26f - right * (side * .7f);
                crate.KeepOutside(car, center, half, yaw);
                Assert.That(Vector3.Dot(rb.linearVelocity, right) * side, Is.InRange(1.2f, 2.6f));
                Assert.Greater(Vector3.Dot(rb.linearVelocity, forward), 14.5f);
                Assert.Less(Vector3.Distance(start, rb.position), .001f);
            }

            // A fast pass with only a small closing speed against the side panel.
            crate.ResetPose(start, rotation, false);
            car.linearVelocity = forward * 22 + right * 2;
            crate.KeepOutside(car, rb.worldCenterOfMass - right * 1.33f, half, yaw);
            Assert.IsTrue(crate.Loose);
            Assert.AreEqual(1, crate.PieceCount);
            Assert.That(rb.linearVelocity.magnitude, Is.InRange(2f, 4f));
            Assert.Greater(Vector3.Dot(rb.linearVelocity, right), 1.9f);
            Assert.That(Vector3.Distance(start, rb.position), Is.LessThan(.001f));
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator LowCratesStayOutsideTheCarAndBreakAccordingToClosingSpeed()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            const string key = CourtyardObjectEditor.YardKey;
            bool hadYard = PlayerPrefs.HasKey(key);
            string original = PlayerPrefs.GetString(key);
            float maxStep = Time.maximumDeltaTime;
            PlayerPrefs.DeleteKey(key);
            try
            {
                var modes = Object.FindFirstObjectByType<SceneModeSwitch>();
                modes.SwitchTo(SceneModeSwitch.CourtyardPath);
                float until = Time.realtimeSinceStartup + 25;
                while (SceneManager.GetActiveScene().path != SceneModeSwitch.CourtyardPath && Time.realtimeSinceStartup < until)
                    yield return null;
                yield return null;
                var editor = Camera.main.GetComponent<CourtyardObjectEditor>();
                var workshop = Object.FindFirstObjectByType<Streets.StreetWorkshop>();
                workshop.Replace(new Streets.StreetPlan { cover = Streets.Cover.Dry });
                editor.SetPlacement(true);
                editor.Place(Model.Crate, new Vector3(8, 0, 4));
                var settings = CourtyardObjectEditor.CrateSettings.Default;
                settings.rows = 3;
                editor.SetSelectedCrate(settings, false);
                var crate = Object.FindFirstObjectByType<CrateImpact>();
                var wood = crate.GetComponent<MarketCrate>();
                Vector3 start = crate.transform.position;
                editor.Place(Model.Car, new Vector3(8, .02f, -2), "catalog:vaz2107");
                var body = Object.FindFirstObjectByType<VehicleInput>().vehicles.Single().body;
                var chassis = body.GetComponents<BoxCollider>().OrderByDescending(b => b.size.z).First();
                yield return null;
                foreach (var (speed, x, count) in new[] { (3f, 0f, 1), (-9f, .52f, 1), (16f, 0f, 2), (27f, -.3f, 4) })
                {
                    body.rotation = Quaternion.identity;
                    body.position = new Vector3(8 + x, .1f, 4 - Mathf.Sign(speed) * (chassis.size.z * .5f + .38f));
                    body.angularVelocity = Vector3.zero;
                    body.linearVelocity = Vector3.forward * speed;
                    Time.maximumDeltaTime = Time.fixedDeltaTime * 2;
                    editor.SetPlacement(false);
                    Physics.SyncTransforms();
                    until = Time.realtimeSinceStartup + 5;
                    while (!crate.Loose && Time.realtimeSinceStartup < until) yield return null;
                    Assert.IsTrue(crate.Loose, $"No hit at {speed} m/s");
                    Assert.AreEqual(count, crate.PieceCount, $"Speed {speed}");
                    if (speed == 3) Assert.AreEqual((0,0), (wood.Broken, wood.Missing));
                    if (speed == -9) Assert.AreEqual((4,4), (wood.Broken, wood.Missing));
                    var pieces = Object.FindObjectsByType<CrateImpact>(FindObjectsSortMode.None);
                    Assert.AreEqual(count, pieces.Length);
                    var velocities = pieces.Select(c => c.GetComponent<Rigidbody>().linearVelocity).ToArray();
                    float launch = velocities.Average(v => Mathf.Sign(speed) * v.z);
                    float lateral = velocities.Average(v => Mathf.Abs(v.x));
                    Debug.Log($"Crate launch at {speed} m/s: forward {launch:F2} m/s, lateral {lateral:F2} m/s");
                    Assert.Greater(launch, Mathf.Abs(speed) * (count > 1 ? 1.4f : .95f));
                    Assert.Less(lateral, launch * .3f);
                    if (Mathf.Abs(speed) >= 9f) Assert.Greater(lateral, launch * .08f);
                    if (count > 1) Assert.Greater(velocities.Average(v => v.y), 1f);
                    Time.maximumDeltaTime = maxStep;
                    float peak = 0, speedY = 0;
                    float end = Time.time + .75f;
                    while (Time.time < end && Time.realtimeSinceStartup < until)
                    {
                        foreach (var piece in pieces)
                        {
                            var rb = piece.GetComponent<Rigidbody>();
                            var p = chassis.transform.InverseTransformPoint(rb.worldCenterOfMass) - chassis.center;
                            Assert.IsTrue(Mathf.Abs(p.z) >= chassis.size.z * .5f || Mathf.Abs(p.x) >= chassis.size.x * .5f,
                                $"Crate beneath chassis at {p}, speed {speed}");
                            peak = Mathf.Max(peak, rb.worldCenterOfMass.y);
                            speedY = Mathf.Max(speedY, rb.linearVelocity.y);
                            if (count > 1)
                            {
                                var renderer = piece.GetComponentsInChildren<MeshRenderer>().Single(r => r.enabled);
                                Assert.That(renderer.GetComponent<MeshFilter>().sharedMesh.vertexCount, Is.GreaterThan(30));
                            }
                        }
                        yield return null;
                    }
                    Debug.Log($"Crate collision {speed} m/s: {count} pieces, peak centre {peak:F2} m, vertical speed {speedY:F2} m/s");
                    Assert.Less(peak, 1.5f);
                    Assert.Less(speedY, 4.6f);
                    if (Mathf.Abs(speed) >= 9f)
                    {
                        var distances = pieces.Select(c => c.GetComponent<Rigidbody>().worldCenterOfMass - start).ToArray();
                        float forward = distances.Average(p => Mathf.Sign(speed) * p.z);
                        float across = distances.Average(p => Mathf.Abs(p.x));
                        Debug.Log($"Crate travel at {speed} m/s: forward {forward:F2} m, lateral {across:F2} m");
                        Assert.Greater(forward, across * 3, "Debris should move mainly in the direction of travel");
                        if (count > 1) Assert.Greater(across, .6f, "Broken pieces should separate gradually");
                    }
                    editor.SetPlacement(true);
                    Assert.AreEqual((0,0), (wood.Broken, wood.Missing));
                    Assert.AreEqual(1, Object.FindObjectsByType<CrateImpact>(FindObjectsSortMode.None).Length);
                    Assert.That(Vector3.Distance(crate.transform.position, start), Is.LessThan(.001f));
                    Assert.That(wood.GetComponentsInChildren<MeshRenderer>().Count(r => r.enabled), Is.GreaterThan(15));
                    yield return null;
                }

                // More simultaneous breaks than the extra-body budget. The
                // untouched crate and the editor layout must survive eviction.
                body.linearVelocity = Vector3.zero;
                body.position = new Vector3(28, .1f, 20);
                for (int i = 0; i < 18; i++)
                    editor.Place(Model.Crate, new Vector3(-15 + i % 6 * 2, 0, i / 6 * 2));
                editor.SetPlacement(false);
                var placed = Object.FindObjectsByType<CrateImpact>(FindObjectsSortMode.None);
                Assert.AreEqual(19, placed.Length);
                var watch = System.Diagnostics.Stopwatch.StartNew();
                foreach (var target in placed)
                    if (target != crate) target.Hit(Vector3.forward * 24, Vector3.forward, Vector3.zero);
                watch.Stop();
                Assert.IsFalse(crate.Loose);
                Assert.AreEqual(19 + 48, Object.FindObjectsByType<CrateImpact>(FindObjectsSortMode.None).Length);
                Debug.Log($"18 crate fractures took {watch.Elapsed.TotalMilliseconds:F1} ms in the editor");
                yield return null;
                editor.SetPlacement(true);
                Assert.AreEqual(19, Object.FindObjectsByType<CrateImpact>(FindObjectsSortMode.None).Length);
                Assert.IsTrue(placed.All(c => !c.Loose && c.PieceCount == 1));

                // Recreate a dense patch of crates on a snowy street. Track the
                // centres of mass, since a splinter's pivot is the old crate origin.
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
                // Keep oncoming traffic from hitting the pieces a second time.
                editor.enabled = false;
                Physics.SyncTransforms();
                until = Time.realtimeSinceStartup + 10;
                while (!crate.Loose && Time.realtimeSinceStartup < until) yield return null;
                Assert.IsTrue(crate.Loose);
                float impact = Time.time;
                while (Time.time < impact + .22f && Time.realtimeSinceStartup < until) yield return null;
                Time.maximumDeltaTime = maxStep;
                var debris = Object.FindObjectsByType<CrateImpact>(FindObjectsSortMode.None)
                    .Where(c => c.Loose).Select(c => c.GetComponent<Rigidbody>()).ToArray();
                Assert.Greater(debris.Length, 6);
                var bumper = body.position.z + chassis.size.z * .5f;
                float lead = debris.Average(rb => rb.worldCenterOfMass.z) - bumper;
                Debug.Log($"After pile impact: {debris.Length} pieces, debris lead {lead:F2} m after {Time.time - impact:F2} s");
                Assert.Greater(lead, 0, "Debris should fly ahead of the bumper");
                Assert.IsTrue(debris.All(rb => Mathf.Abs(rb.worldCenterOfMass.x - body.position.x) > .78f
                    || rb.worldCenterOfMass.z >= bumper - .1f), "Debris caught under car");
                Assert.Less(debris.Max(rb => rb.worldCenterOfMass.y), 1.6f);
                // Measure settling without continuous pushing from the bumper.
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                while (Time.time < impact + 2.5f && Time.realtimeSinceStartup < until) yield return null;
                float meanForward = debris.Average(rb => rb.worldCenterOfMass.z - start.z - .26f);
                float meanLateral = debris.Average(rb => Mathf.Abs(rb.worldCenterOfMass.x - start.x));
                Debug.Log($"Resting pile: forward {meanForward:F2} m, lateral {meanLateral:F2} m, fastest {debris.Max(rb => rb.linearVelocity.magnitude):F2} m/s");
                Assert.Greater(meanForward, meanLateral);
                Assert.Less(debris.Max(rb => rb.linearVelocity.magnitude), .3f);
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
