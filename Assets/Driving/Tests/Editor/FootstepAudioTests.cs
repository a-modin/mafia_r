using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using System.Collections;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public sealed class FootstepAudioTests
    {
        [Test]
        public void FootstepBanksProvideShortVariedStepsWithoutImmediateRepeats()
        {
            foreach (string band in new[] { "SnowFootsteps/Loose", "SnowFootsteps/Packed", "SnowTakes", "AsphaltSteps" })
            {
                var clips = Resources.LoadAll<AudioClip>(band);
                Assert.That(clips.Length, Is.GreaterThanOrEqualTo(6));
                foreach (var clip in clips)
                {
                    Assert.That(clip.channels, Is.EqualTo(1));
                    Assert.That(clip.length, Is.InRange(.2f, .6f));
                }
                int previous = -1;
                for (int i = 0; i < 100; i++)
                {
                    int next = FootstepAudio.NextTake(clips.Length, previous);
                    Assert.That(next, Is.InRange(0, clips.Length - 1));
                    Assert.That(next, Is.Not.EqualTo(previous));
                    previous = next;
                }
            }
        }

        [UnityTest]
        public IEnumerator StartingOnFootKeepsStepsInRangeOfTheOverheadListener()
        {
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(SceneModeSwitch.GamePath);
            yield return new EnterPlayMode();
            // The play-mode startup scene is the sparring arena, even when
            // the courtyard is open in the editor.
            var modes = UnityEngine.Object.FindFirstObjectByType<SceneModeSwitch>();
            modes.SwitchTo(SceneModeSwitch.GamePath);
            float timeout = Time.realtimeSinceStartup + 30;
            while (UnityEngine.SceneManagement.SceneManager.GetActiveScene().path != SceneModeSwitch.GamePath
                && Time.realtimeSinceStartup < timeout) yield return null;
            Assert.That(UnityEngine.SceneManagement.SceneManager.GetActiveScene().path, Is.EqualTo(SceneModeSwitch.GamePath));
            yield return null;
            var input = UnityEngine.Object.FindFirstObjectByType<VehicleInput>();
            var hero = input.walker;
            var listener = UnityEngine.Object.FindFirstObjectByType<AudioListener>();
            Assert.That(hero.IsWalking, Is.True);
            Assert.That(input.vehicle, Is.Null);
            hero.enabled = false;
            int voices = 0;
            for (int frame = 0; frame < 90 && voices < 2; frame++)
            {
                hero.Move(Vector2.up, .02f);
                yield return null;
                voices = 0;
                foreach (var source in hero.GetComponentsInChildren<AudioSource>())
                {
                    if (!source.clip || source.name != "Footstep audio") continue;
                    voices++;
                    float distance = Vector3.Distance(listener.transform.position, source.transform.position);
                    Assert.That(source.spatialBlend, Is.EqualTo(1f));
                    Assert.That(source.volume, Is.GreaterThan(0f));
                    Assert.That(source.maxDistance, Is.GreaterThan(distance), $"Listener at {distance} m");
                }
            }
            Assert.That(voices, Is.GreaterThanOrEqualTo(2), "First and subsequent steps before boarding.");
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator HeroCreatesAudioAndFootPlantsPlayOnlyWhileWalking()
        {
            yield return new EnterPlayMode();
            var root = new GameObject("Audio test snow");
            root.SetActive(false);
            var snow = root.AddComponent<DeformableSnow>();
            snow.extendRoads = false;
            root.SetActive(true);
            snow.SetSnowHeight(.12f);
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = new Vector3(80, -.5f, 80);
            floor.transform.localScale = new Vector3(20, 1, 20);
            var hero = new GameObject("Audio test hero");
            hero.transform.position = new Vector3(80, .02f, 80);
            var walker = hero.AddComponent<WalkingPlayer>();
            walker.controller = hero.GetComponent<CharacterController>();
            walker.controller.height = 1.8f;
            walker.controller.center = Vector3.up * .9f;
            walker.controller.radius = .25f;
            for (int i = 0; i < 20 && !hero.GetComponent<FootstepAudio>(); i++)
                yield return null;
            try
            {
                Assert.That(hero.GetComponent<FootstepAudio>(), Is.Not.Null, "Existing heroes need automatic installation.");
                walker.enabled = false; // Drive the real controller deterministically, without keyboard input.
                walker.SetWalking(true, new Vector3(80, .02f, 80));
                Physics.SyncTransforms();
                var emitter = hero.GetComponentInChildren<AudioSource>();
                Assert.That(emitter, Is.Not.Null, "Prepare the source before movement.");
                Assert.That(emitter.isPlaying, Is.False);
                for (int i = 0; i < 20; i++)
                {
                    walker.Move(Vector2.up, .02f);
                    bool grounded = walker.controller.isGrounded;
                    yield return null;
                    if (grounded) break;
                }
                Assert.That(emitter.clip, Is.Not.Null, "Queue the first step on grounded movement.");
                Assert.That(hero.GetComponent<FootstepAudio>().delayMs, Is.EqualTo(370f));
                Assert.That(emitter.spatialBlend, Is.EqualTo(1f));
                Assert.That(emitter.volume, Is.InRange(.001f, .04f));
                Assert.That(emitter.GetComponent<AudioLowPassFilter>().cutoffFrequency, Is.EqualTo(850f).Within(1f));
                Assert.That(emitter.clip.name, Does.Match(@"^Snow\d+$"));
                var contact = emitter.transform.position;
                walker.Move(Vector2.up, .02f);
                yield return null;
                Assert.That(Vector3.Distance(emitter.transform.position, contact), Is.LessThan(.001f));
                // Model the residual layer of a cleared tile without baking the full road map.
                // ClearingSnowExposesAsphaltAtTheEditedPoint separately tests the terrain edit.
                using (var layer = new UnityEditor.SerializedObject(snow))
                {
                    layer.FindProperty("snowHeight").floatValue = DeformableSnow.Residual;
                    layer.ApplyModifiedPropertiesWithoutUndo();
                }
                Assert.That(FootstepAudio.SurfaceAt(snow, contact), Is.EqualTo(FootstepAudio.Surface.Asphalt));
                yield return new WaitForSecondsRealtime(.43f);
                Assert.That(emitter.isPlaying, Is.True, "Snow step should play after the delay.");
                AudioSource pavement = null;
                for (int i = 0; i < 20 && !pavement; i++)
                {
                    walker.Move(Vector2.up, .02f);
                    yield return null;
                    foreach (var voice in hero.GetComponentsInChildren<AudioSource>())
                        if (voice.clip && voice.clip.name.StartsWith("Asphalt"))
                            pavement = voice;
                }
                Assert.That(pavement, Is.Not.Null, "Cleared ground must play a sole step.");
                Assert.That(pavement.spatialBlend, Is.EqualTo(1f));
                walker.SetWalking(false, hero.transform.position);
                yield return null;
                Assert.That(pavement.clip, Is.Null, "Cancel the queued asphalt step on entering the car.");
                yield return new WaitForSecondsRealtime(.2f);
                Assert.That(pavement.isPlaying, Is.False);
                Assert.That(emitter.isPlaying, Is.False, "Sitting in a car must silence footsteps.");
            }
            finally
            {
                UnityEngine.Object.Destroy(hero);
                UnityEngine.Object.Destroy(floor);
                UnityEngine.Object.Destroy(root);
            }
            yield return new ExitPlayMode();
        }
        [Test]
        public void SnowAudioFollowsRemainingDepthAndRejectsElevatedObjects()
        {
            var type = typeof(WalkingPlayer).Assembly.GetType("Driving.FootstepAudio");
            Assert.That(type, Is.Not.Null, "Snow steps need a surface-aware audio component.");
            var select = type.GetMethod("SurfaceAt", BindingFlags.Static | BindingFlags.NonPublic);
            Assert.That(select, Is.Not.Null);
            var root = new GameObject("Footstep snow test");
            root.SetActive(false);
            var snow = root.AddComponent<DeformableSnow>();
            snow.extendRoads = false;
            root.SetActive(true);
            try
            {
                string At(Vector3 point) => select.Invoke(null, new object[] { snow, point }).ToString();
                snow.SetSnowHeight(.12f);
                Assert.That(At(Vector3.zero), Is.EqualTo("Loose"));
                snow.SetSnowHeight(.02f);
                Assert.That(At(Vector3.zero), Is.EqualTo("Packed"));
                Assert.That(At(Vector3.up), Is.EqualTo("None"), "A box above snow is not snow.");
                Assert.That(select.Invoke(null, new object[] { null, Vector3.zero }).ToString(), Is.EqualTo("None"));
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        [Test]
        public void CurrentLegSweepDoesNotTurnEveryLooseSnowStepIntoPackedSnow()
        {
            var root = new GameObject("Leg sweep audio snow");
            root.SetActive(false);
            var snow = root.AddComponent<DeformableSnow>();
            snow.extendRoads = false;
            root.SetActive(true);
            try
            {
                snow.SetSnowHeight(.12f);
                snow.PressPlantedBoot(Vector3.zero, Vector3.forward, 1f);
                Assert.That(FootstepAudio.SurfaceAt(snow, Vector3.zero), Is.EqualTo(FootstepAudio.Surface.Loose),
                    "The boot currently entering fresh snow should still sound like fresh snow.");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        [Test]
        public void FullyCompactedTyreTracksStillSoundLikePackedSnow()
        {
            var root = new GameObject("Tyre track audio snow");
            var snow = root.AddComponent<DeformableSnow>();
            try
            {
                snow.SetSnowHeight(.12f);
                snow.Stamp(Vector3.zero, Vector3.zero, Vector3.right, Vector3.right, .5f, 1f, null, true);
                Assert.That(FootstepAudio.SurfaceAt(snow, Vector3.zero), Is.EqualTo(FootstepAudio.Surface.Packed));
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        [Test]
        public void ClearingSnowExposesAsphaltAtTheEditedPoint()
        {
            var root = new GameObject("Edited snow audio");
            root.SetActive(false);
            var snow = root.AddComponent<DeformableSnow>();
            snow.courtyardRoadSnow = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>(
                "Assets/Driving/Materials/Courtyard Road Snow.mat");
            root.SetActive(true);
            snow.Initialize();
            try
            {
                var point = new Vector2(28, -48);
                snow.ApplyTerrainEdits(new[] { new GroundEdit { tool = GroundTool.ClearSnow,
                    from = point, to = point, radius = 3f } });
                Assert.That(FootstepAudio.SurfaceAt(snow, new Vector3(point.x, 0, point.y)),
                    Is.EqualTo(FootstepAudio.Surface.Asphalt));
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        [Test]
        public void AudibleFootPlantsShareFootprintCadenceAndIgnoreIdleAirAndTeleport()
        {
            var planted = typeof(SnowFootprints).GetEvent("FootPlanted");
            Assert.That(planted, Is.Not.Null, "Audio must use the actual planted-foot event.");
            var root = new GameObject("Footstep cadence snow");
            var snow = root.AddComponent<DeformableSnow>();
            var player = new GameObject("Footstep cadence hero");
            var feet = player.AddComponent<SnowFootprints>();
            player.GetComponent<CharacterController>().enabled = false;
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.position = new Vector3(0, -.5f, 0);
            floor.transform.localScale = new Vector3(40, 1, 40);
            Physics.SyncTransforms();
            int sounds = 0;
            Action<Vector3> onPlant = point => sounds++;
            planted.AddEventHandler(feet, onPlant);
            try
            {
                feet.RecordPose(snow, Vector3.zero, Quaternion.identity, true);
                for (int i = 1; i <= 20; i++)
                    feet.RecordPose(snow, Vector3.forward * (2.2f * i / 20), Quaternion.identity, true);
                Assert.That(sounds, Is.EqualTo(4));
                Assert.That(sounds, Is.EqualTo(feet.FootprintCount));
                feet.RecordPose(snow, Vector3.forward * 2.2f, Quaternion.Euler(0, 90, 0), true);
                feet.RecordPose(snow, Vector3.forward * 10, Quaternion.identity, true);
                feet.RecordPose(snow, Vector3.forward * 11, Quaternion.identity, false);
                Assert.That(sounds, Is.EqualTo(4));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(player);
                UnityEngine.Object.DestroyImmediate(floor);
                UnityEngine.Object.DestroyImmediate(root);
            }
        }
    }
}
