using System.Collections;
using Driving.Streets;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public sealed class KerbDrivingTests
    {
        [UnityTest]
        public IEnumerator BothAxlesCrossFromRestWithLightThrottle()
        {
            EditorSceneManager.OpenScene(SceneModeSwitch.SparringPath);
            yield return new EnterPlayMode();
            Object.FindFirstObjectByType<SceneModeSwitch>().SwitchTo(SceneModeSwitch.StreetWorkshopPath);
            float timeout = Time.realtimeSinceStartup + 20;
            while (SceneManager.GetActiveScene().path != SceneModeSwitch.StreetWorkshopPath && Time.realtimeSinceStartup < timeout)
                yield return null;
            yield return null;
            yield return CheckCrossings();
            yield return new ExitPlayMode();
        }

        static IEnumerator CheckCrossings()
        {
            var workshop = Object.FindFirstObjectByType<StreetWorkshop>();
            workshop.enabled = false;
            var vaz = workshop.carPrefab;
            var mercedes = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/MercedesW140/MercedesW140 FiveSpoke.prefab");
            var tick = new WaitForFixedUpdate();
            float originalTimeScale = Time.timeScale;
            try
            {
                Time.timeScale = 3;
                yield return Cross(vaz, Cover.Dry, 90, .15f, false);
                yield return Cross(mercedes, Cover.Packed, 90, .15f, false);
                yield return Cross(mercedes, Cover.Packed, 50, .22f, false);
                yield return Cross(mercedes, Cover.Fresh, 90, .22f, true);
            }
            finally
            {
                Time.timeScale = originalTimeScale;
                workshop.carPrefab = vaz;
            }

            IEnumerator Cross(GameObject prefab, Cover cover, float angle, float height, bool reverse)
            {
                var road = new Street(Feature.Road, new(0,-16), new(0,16));
                road.left.height = height;
                road.left.walk = 4.5f;
                workshop.carPrefab = prefab;
                workshop.Replace(new StreetPlan { cover = cover, items = { road } });
                workshop.StartDrive(road);
                var car = workshop.GetComponentInChildren<VehicleController>();
                var body = car.body;
                var rotation = Quaternion.Euler(0, angle + (reverse ? 180 : 0), 0);
                float lead = 0;
                foreach (var wheel in car.wheels)
                {
                    var local = car.transform.InverseTransformPoint(wheel.transform.position);
                    lead = Mathf.Max(lead, (rotation * local).x);
                }
                // Settle with the leading tyre already on the approach, without a run-up.
                body.position = new Vector3(road.width * .5f - lead - .64f, .26f, 2.6f);
                body.rotation = rotation;
                car.SetInput(0, 0, true);
                float settle = Time.fixedTime + .9f;
                while (Time.fixedTime < settle) yield return tick;
                float x = body.position.x;
                float start = Time.fixedTime;
                car.SetInput(reverse ? -.12f : .12f, 0, false);
                string scenario = $"{prefab.name} {cover}, {angle}°, reverse={reverse}";
                while (Time.fixedTime - start < 1.5f) yield return tick;
                Assert.That(body.position.x - x, Is.GreaterThan(.12f), scenario);
                while (body.position.x < 5.6f && Time.fixedTime - start < 7f) yield return tick;
                Assert.That(body.position.x, Is.GreaterThanOrEqualTo(5.6f), scenario);
                Assert.That(body.position.y, Is.InRange(height - .05f, height + .18f), scenario);
                workshop.StopDrive();
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator CarClimbsKerbAtLowThrottleAndDisplacesShoulderSnow()
        {
            EditorSceneManager.OpenScene(SceneModeSwitch.SparringPath);
            yield return new EnterPlayMode();
            var modes = Object.FindFirstObjectByType<SceneModeSwitch>();
            modes.SwitchTo(SceneModeSwitch.StreetWorkshopPath);
            float timeout = Time.realtimeSinceStartup + 20;
            while (SceneManager.GetActiveScene().path != SceneModeSwitch.StreetWorkshopPath && Time.realtimeSinceStartup < timeout)
                yield return null;
            yield return null;

            var workshop = Object.FindFirstObjectByType<StreetWorkshop>();
            var road = new Street(Feature.Road, new(0,-12), new(0,12));
            road.left.walk = 5;
            workshop.Replace(new StreetPlan { items = { road } });
            workshop.StartDrive(road);
            workshop.enabled = false;
            var car = workshop.GetComponentInChildren<VehicleController>();
            car.body.position = new Vector3(1.85f, .1f, 2.6f);
            car.body.rotation = Quaternion.Euler(0, 90, 0);
            car.SetInput(0, 0, true);
            float start = Time.time;
            while (Time.time - start < .6f) yield return null;
            car.SetInput(.19f, 0, false);
            start = Time.time;
            while (car.body.position.x < 5.3f && Time.time - start < 5f)
                yield return null;
            Assert.That(car.body.position.x, Is.GreaterThanOrEqualTo(5.3f));
            Assert.That(car.body.position.y, Is.InRange(.12f, .4f));
            workshop.StopDrive();
            yield return null;

            road.Preset(Profile.Shoulder);
            workshop.Replace(new StreetPlan { cover = Cover.Packed, items = { road } });
            workshop.StartDrive(road);
            car = workshop.GetComponentInChildren<VehicleController>();
            var snow = workshop.Banks;
            Assert.That(car.GetComponent<SnowWheelTracks>().streetBanks, Is.EqualTo(snow));
            var crest = new Vector2(2.8125f, 2.5f);
            Assert.That(snow.SnowSurfaceY(crest), Is.GreaterThan(.3f));
            // Sample the channel and the heap separately. Their positions depend
            // on how far the bumper travels before it stops.
            var before = new float[12];
            Vector2 CrossSection(int i) => new((6 + i) * .3125f, crest.y);
            for (int i = 0; i < before.Length; i++) before[i] = snow.SnowSurfaceY(CrossSection(i));
            car.body.position = new Vector3(-.9f, .1f, crest.y);
            car.body.rotation = Quaternion.Euler(0, 90, 0);
            car.SetInput(0, 0, true);
            start = Time.time;
            while (Time.time - start < .6f) yield return null;
            car.SetInput(0, 0, false);
            car.body.linearVelocity = Vector3.right * 7;
            start = Time.time;
            while (car.body.position.x < 1.7f && Time.time - start < 2) yield return null;
            Assert.That(car.body.linearVelocity.x, Is.LessThan(6.5f), "Bank should resist the bumper");
            float cut = 0, heap = 0;
            for (int i = 0; i < before.Length; i++)
            {
                float delta = snow.SnowSurfaceY(CrossSection(i)) - before[i];
                cut = Mathf.Max(cut, -delta);
                heap = Mathf.Max(heap, delta);
            }
            Assert.That(cut, Is.GreaterThan(.12f));
            Assert.That(heap, Is.GreaterThan(.05f));
            Assert.That(snow.transform.Find("Bumper snow clods"), Is.Not.Null);
            workshop.StopDrive();
            yield return null;

            // Drive off the street into an open field without a roadside bank.
            road.left.banks = false;
            workshop.Replace(new StreetPlan { cover = Cover.Packed, items = { road }, groundSnowCm = 45, snowReliefCm = 0 });
            workshop.StartDrive(road);
            car = workshop.GetComponentInChildren<VehicleController>();
            car.body.position = new Vector3(1, .1f, -5);
            car.body.rotation = Quaternion.Euler(0, 90, 0);
            car.SetInput(0, 0, true);
            start = Time.time;
            while (Time.time - start < .6f) yield return null;
            car.SetInput(.65f, 0, false);
            car.body.linearVelocity = Vector3.right * 6;
            start = Time.time;
            while (car.body.position.x < 6.5f && Time.time - start < 4) yield return null;
            Assert.That(car.body.position.x, Is.GreaterThan(6));
            Assert.That(snow.SnowSurfaceY(new Vector2(4.5f, -5)), Is.LessThan(.2f));
            Assert.That(snow.SnowSurfaceY(new Vector2(4.5f, -2)), Is.GreaterThan(.4f));
            workshop.StopDrive();
            workshop.Replace(new StreetPlan());
            Assert.That(snow.PloughDepthAt(crest, 0, out _), Is.Zero);
            yield return new ExitPlayMode();
        }
    }
}
