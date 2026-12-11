using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public sealed class DoorAudioTests
    {
        [UnityTest]
        public IEnumerator DoorKeepsTheSameDistanceRolloffThroughFirstExitAndReentry()
        {
            yield return new EnterPlayMode();
            var car = new GameObject("Door audio test Zhiguli");
            try
            {
                var door = new GameObject("Driver door").transform;
                door.SetParent(car.transform, false);
                var controls = car.AddComponent<VehicleInteractions>();
                controls.useZhiguliDrivingPose = true;
                controls.panels = new[] { door };
                var audio = car.AddComponent<VehicleAudio>();

                controls.SetPanelProgress(0, .5f);
                var source = door.GetComponentInChildren<AudioSource>();
                Assert.That(source, Is.Not.Null);
                Assert.That(source.transform.parent, Is.SameAs(door));
                AssertDistanceRolloff(source, "First opening while seated");

                controls.SetPanelProgress(0, 0f);
                AssertDistanceRolloff(source, "First closing");
                VehicleAudio.SetPerspective(source, audio, false);
                AssertDistanceRolloff(source, "After exiting");

                controls.SetPanelProgress(0, .5f);
                VehicleAudio.SetPerspective(source, audio, true);
                controls.SetPanelProgress(0, 0f);
                AssertDistanceRolloff(source, "After getting back in and closing the door");
                Assert.That(door.GetComponentsInChildren<AudioSource>(), Is.EqualTo(new[] { source }));
            }
            finally
            {
                Object.Destroy(car);
            }
            yield return new ExitPlayMode();
        }

        static void AssertDistanceRolloff(AudioSource source, string stage)
        {
            Assert.That(source.spatialBlend, Is.EqualTo(1f), stage);
            Assert.That(source.rolloffMode, Is.EqualTo(AudioRolloffMode.Custom), stage);
            Assert.That(source.minDistance, Is.EqualTo(3f), stage);
            Assert.That(source.maxDistance, Is.EqualTo(75f), stage);
            Assert.That(source.dopplerLevel, Is.Zero, stage);

            var gain = source.GetCustomCurve(AudioSourceCurveType.CustomRolloff);
            Assert.That(gain.Evaluate(3f / source.maxDistance), Is.EqualTo(1f).Within(.001f), stage);
            Assert.That(gain.Evaluate(30f / source.maxDistance), Is.EqualTo(.24f).Within(.001f), stage);
            Assert.That(gain.Evaluate(1f), Is.Zero.Within(.001f), stage);
            for (int i = 1; i <= 75; i++)
                Assert.That(gain.Evaluate(i / source.maxDistance),
                    Is.LessThanOrEqualTo(gain.Evaluate((i - 1) / source.maxDistance) + .00001f), stage);

            var filter = source.GetComponent<AudioLowPassFilter>();
            Assert.That(filter, Is.Not.Null, stage);
            var cutoff = filter.customCutoffCurve;
            Assert.That(cutoff.Evaluate(0f), Is.EqualTo(1f).Within(.001f), stage);
            Assert.That(cutoff.Evaluate(30f / source.maxDistance) * 21990f + 10f,
                Is.EqualTo(5500f).Within(2f), stage);
        }
    }
}
