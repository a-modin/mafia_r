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
        public void SnowBanksProvideShortVariedStepsWithoutImmediateRepeats()
        {
            foreach (string band in new[] { "Loose", "Packed" })
            {
                var clips = Resources.LoadAll<AudioClip>("SnowFootsteps/" + band);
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
                AudioSource emitter = null;
                for (int i = 0; i < 40 && !emitter; i++)
                {
                    walker.Move(Vector2.up, .02f);
                    yield return null;
                    emitter = hero.GetComponentInChildren<AudioSource>();
                }
                Assert.That(emitter, Is.Not.Null, "A grounded foot plant should create the audio emitter.");
                Assert.That(emitter.isPlaying, Is.True);
                Assert.That(emitter.spatialBlend, Is.EqualTo(1f));
                walker.SetWalking(false, hero.transform.position);
                yield return null;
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
        public void ClearingSnowSilencesSnowStepsAtTheEditedPoint()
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
                    Is.EqualTo(FootstepAudio.Surface.None));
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
