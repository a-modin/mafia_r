using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public sealed class UazParkingTests
    {
        const string Yard = "Driving.UazParkingTests.Yard";
        const string StartScene = "Driving.UazParkingTests.StartScene";

        [UnityTearDown]
        public IEnumerator RestoreEditor()
        {
            if (EditorApplication.isPlaying) yield return new ExitPlayMode();
            var previousKey = SessionState.GetString(Yard, "");
            if (previousKey.Length == 0) yield break;
            PlayerPrefs.DeleteKey(previousKey + ".Uaz");
            PlayerPrefs.DeleteKey(previousKey + ".Uaz.Cities");
            SessionState.SetString(CourtyardObjectEditor.TestYardSession, previousKey);
            var path = SessionState.GetString(StartScene, "");
            EditorSceneManager.playModeStartScene = path.Length == 0 ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
            SessionState.EraseString(StartScene);
            SessionState.EraseString(Yard);
        }

        [UnityTest]
        public IEnumerator PatrolInSavedCity() => AtStart("MacCity");

        [UnityTest]
        public IEnumerator PatrolInDefaultCity() => AtStart("DefaultCity");

        static IEnumerator AtStart(string city)
        {
            // Use a private subkey of the test runner's temporary yard, even after domain reload.
            if (SessionState.GetString(Yard, "").Length == 0)
            {
                string key = TestYard.Key;
                SessionState.SetString(Yard, key);
                SessionState.SetString(StartScene, AssetDatabase.GetAssetPath(EditorSceneManager.playModeStartScene));
                SessionState.SetString(CourtyardObjectEditor.TestYardSession, key + ".Uaz");
                PlayerPrefs.SetString(TestYard.Key, Resources.Load<TextAsset>(city).text);
                EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(SceneModeSwitch.CourtyardPath);
            }
            yield return new EnterPlayMode();
            Assert.AreEqual(SceneModeSwitch.CourtyardPath, SceneManager.GetActiveScene().path);
            // Restore is a coroutine. Resolve live components only after the city and suspension settle.
            for (int i = 0; i < 180 && Time.timeSinceLevelLoad < 1.5f; i++) yield return null;
            VerifyLoadedCity(city);
        }

        // Closures created before EnterPlayMode would lose captured references during domain reload.
        static void VerifyLoadedCity(string city)
        {
            var input = Object.FindFirstObjectByType<VehicleInput>();
            var weather = Object.FindFirstObjectByType<WorldAtmosphere>();
            var patrols = Object.FindObjectsByType<VehicleController>(FindObjectsSortMode.None)
                .Where(c => c.transform.Find("UAZ31512")).ToArray();
            Assert.IsNotNull(input);
            Assert.IsNotNull(weather);
            Assert.AreEqual(1, patrols.Length, city);
            var car = patrols[0];
            Assert.AreEqual(1, input.vehicles.Count(c => c == car));
            var fx = car.GetComponent<VehicleEffects>();
            Assert.IsNotNull(fx);
            Assert.AreEqual(1, weather.vehicleEffects.Count(v => v == fx));

            var start = input.walker.transform.position;
            Debug.Log($"UAZ in {city} at {car.transform.position}, walker {start}, grounded {car.wheels.Count(w => w.isGrounded)}");
            Assert.That(Vector3.Distance(start, car.transform.position), Is.InRange(1.7f, 3.15f));
            Assert.IsTrue(car.HandbrakeApplied);
            Assert.IsFalse(car.EngineRunning);
            Assert.AreEqual(4, car.wheels.Count(w => w.isGrounded));
            Assert.AreEqual(0, car.GetComponent<VehicleInteractions>().AccessDoor(start));
            if (city == "MacCity")
            {
                Assert.AreSame(car, input.NearestVehicle());
                Assert.IsTrue(input.BeginEnterNearestVehicle(), input.Hint);
                var motion = input.walker.animator.GetComponent<MixamoCarEntry>();
                Assert.IsNotNull(motion);
                for (int tick = 0; tick < 600 && input.IsTransitioning; tick++)
                {
                    input.AdvanceDoorTransition(1f / 60f);
                    if (input.IsTransitioning) motion.ApplyEntryPose();
                }
                Assert.IsFalse(input.IsTransitioning);
                Assert.AreSame(car, input.vehicle);
                var panel = car.GetComponent<VehicleInteractions>();
                CheckDriverFit(car.transform, input.walker, panel);
                if (!car.EngineRunning && !car.EngineStarting) panel.StartEngineWithHeadlights();
                Assert.IsTrue(car.EngineStarting || car.EngineRunning);
                var sound = car.GetComponent<VehicleAudio>();
                Assert.IsTrue(car.GetComponentsInChildren<AudioSource>().Any(a => a.clip == sound.ignitionClip));
                car.AdvanceIgnition(sound.ignitionClip.length + .1f);
                Assert.IsTrue(car.EngineRunning);
                Assert.IsNotNull(sound.loadedEngine.clip);
                Assert.IsNotNull(car.transform.Find("UAZ31512/Plate_Frame_Rear/Rear registration"));
                Assert.IsTrue(input.ExitVehicle());
            }
        }

        static void CheckDriverFit(Transform car, WalkingPlayer driver, VehicleInteractions panel)
        {
            Assert.IsTrue(panel.useUazDrivingPose);
            Assert.IsFalse(panel.useW140DrivingPose);
            Vector3 Bone(HumanBodyBones id) =>
                car.InverseTransformPoint(driver.animator.GetBoneTransform(id).position);
            var hip = Bone(HumanBodyBones.Hips);
            var hub = car.InverseTransformPoint(panel.driverWheel.position);
            Assert.That(hip.x, Is.EqualTo(hub.x).Within(.012f));
            Assert.That(hip.y, Is.InRange(.95f, 1.01f));
            Assert.That(hub.z - hip.z, Is.InRange(.30f, .38f));
            foreach (bool left in new[] { true, false })
            {
                var ankle = Bone(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
                var knee = Bone(left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
                var toe = Bone(left ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes);
                Assert.That(knee.y - ankle.y, Is.GreaterThan(.30f));
                Assert.That(toe.x, Is.EqualTo(left ? -.596f : -.302f).Within(.035f));
                Assert.That(toe.z, Is.InRange(.43f, .49f));
                var finger = Bone(left ? HumanBodyBones.LeftMiddleProximal : HumanBodyBones.RightMiddleProximal) - hub;
                var axis = new Vector3(0, .749f, -.663f).normalized;
                var radius = Vector3.ProjectOnPlane(finger, axis).magnitude;
                Assert.That(radius, Is.EqualTo(.194f).Within(.045f));
                Assert.That(Mathf.Abs(Vector3.Dot(finger, axis)), Is.LessThan(.045f));
            }

            // BakeMesh already accounts for the hero's import scale. Measure the
            // actual jacket and boots, including the parts hidden by the dash.
            var baked = new Mesh();
            try
            {
                var bounds = new Bounds(hip, Vector3.zero);
                float abdomen = float.NegativeInfinity;
                foreach (var skin in driver.visual.GetComponentsInChildren<SkinnedMeshRenderer>())
                {
                    if (!skin.enabled) continue;
                    skin.BakeMesh(baked);
                    var matrix = car.worldToLocalMatrix * Matrix4x4.TRS(skin.transform.position,
                        skin.transform.rotation, Vector3.one);
                    foreach (var vertex in baked.vertices)
                    {
                        var p = matrix.MultiplyPoint3x4(vertex);
                        bounds.Encapsulate(p);
                        if (Mathf.Abs(p.x - hub.x) < .055f && Mathf.Abs(p.y - (hub.y - .128f)) < .035f)
                            abdomen = Mathf.Max(abdomen, p.z);
                    }
                }
                Assert.That(bounds.min.y, Is.InRange(.536f, .556f), "boots on rubber mat");
                Assert.That(bounds.max.y, Is.InRange(1.74f, 1.90f), "roof clearance");
                Assert.Less(bounds.max.z, .587f, "firewall");
                Assert.Greater(bounds.min.z, -.36f, "partition");
                Assert.That(hub.z - .158f - abdomen, Is.InRange(.075f, .18f), "lower rim to jacket");
            }
            finally { Object.DestroyImmediate(baked); }
        }
    }
}
