using NUnit.Framework;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public class GameAudioTests
    {
        [TearDown]
        public void RestoreAcoustics() => CourtyardReflections.Bypassed = CourtyardReflections.DefaultBypass;

        [Test]
        public void MixerHasAnExposedFaderAndOutputForEverySoundGroup()
        {
            var mixer = Resources.Load<AudioMixer>("DrivingAudio");
            Assert.That(mixer, Is.Not.Null);
            var emitter = new GameObject("Audio routing test");
            try
            {
                var source = emitter.AddComponent<AudioSource>();
                foreach (SoundGroup group in System.Enum.GetValues(typeof(SoundGroup)))
                {
                    GameAudio.Route(source, group);
                    Assert.That(source.outputAudioMixerGroup.name, Is.EqualTo(group.ToString()));
                    Assert.That(source.outputAudioMixerGroup.audioMixer, Is.SameAs(mixer));
                    Assert.IsTrue(mixer.GetFloat(group.ToString(), out _), group.ToString());
                }
            }
            finally { Object.DestroyImmediate(emitter); }
        }

        [Test]
        public void OutdoorSoundTracksTheCameraWithoutChangingTheSourceOrItsFilter()
        {
            CourtyardReflections.Bypassed = false;
            var root = new GameObject("Car");
            try
            {
                var door = VehicleInteractions.CreateSpatialAudio(root.transform, "Door");
                var filter = door.GetComponent<AudioLowPassFilter>();
                var cutoff = filter.customCutoffCurve.Evaluate(.4f);
                door.volume = .35f;
                CourtyardReflections.Begin(door, false);
                var effect = door.GetComponent<CourtyardReflections>();
                var origin = door.transform.position;
                effect.SetPerspective(origin + Vector3.forward * 26f, 1f);
                var street = effect.mix;
                effect.SetPerspective(origin + new Vector3(0, 24, 10), 1f);
                Assert.Greater(effect.mix, street);
                var high = new float[256];
                var bass = new float[256];
                for (int i = 0; i < high.Length; i++)
                {
                    high[i] = i % 2 == 0 ? 1f : -1f;
                    bass[i] = 1f;
                }
                effect.OnAudioFilterRead(high, 1);
                effect.ResetHistory();
                effect.OnAudioFilterRead(bass, 1);
                Assert.That(bass[^1], Is.InRange(.1f, .16f));
                Assert.Less(Mathf.Abs(high[^1]), bass[^1] * .25f);

                CourtyardReflections.Begin(door, true);
                Assert.AreEqual(1, door.GetComponents<CourtyardReflections>().Length);
                effect.SetPerspective(origin + Vector3.up * 2f, 1f);
                var close = new[] { -.5f, .75f };
                effect.OnAudioFilterRead(close, 2);
                CollectionAssert.AreEqual(new[] { -.5f, .75f }, close);
                Assert.AreEqual(.35f, door.volume);
                Assert.AreEqual(cutoff, filter.customCutoffCurve.Evaluate(.4f));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void OnlyAnInterveningHouseMufflesTheStreetAndTheCry(bool voice)
        {
            CourtyardReflections.Bypassed = false;
            var root = new GameObject("Street at test height");
            try
            {
                root.transform.position = Vector3.up * 150f;
                var cry = voice ? new GunfireCry(root.transform, null) : null;
                if (!voice) CourtyardReflections.Begin(root.AddComponent<AudioSource>(), false);
                var effect = root.GetComponentInChildren<CourtyardReflections>();
                var origin = effect.transform.position;
                var house = new GameObject("House");
                house.transform.SetParent(root.transform, false);
                house.AddComponent<KhrushchevkaWorkshop>();
                var wall = new GameObject("Shell").AddComponent<BoxCollider>();
                wall.transform.SetParent(house.transform, false);
                wall.size = new Vector3(12, 14, 10);
                wall.transform.position = origin + new Vector3(0, 6, 10);
                var car = new GameObject("Parked car").AddComponent<BoxCollider>();
                car.transform.SetParent(root.transform, false);
                car.transform.position = origin + Vector3.forward * 2;
                Physics.SyncTransforms();

                float Level(Vector3 offset, float blend = 1f, bool treble = false)
                {
                    if (voice) cry.SetPerspective(origin + offset, blend);
                    else effect.SetPerspective(origin + offset, blend);
                    effect.ResetHistory();
                    var samples = new float[128];
                    for (int i = 0; i < samples.Length; i++)
                        samples[i] = treble && i % 2 != 0 ? -1f : 1f;
                    effect.OnAudioFilterRead(samples, 1);
                    return Mathf.Abs(samples[^1]);
                }

                Assert.AreEqual(1f, Level(Vector3.forward * 4f));
                var across = Vector3.forward * 20f;
                float clear = Level(Vector3.right * 20f);
                float fading = Level(across, .5f);
                float blocked = Level(across);
                Assert.That(blocked, Is.InRange(clear * .15f, clear * .3f));
                Assert.That(fading, Is.InRange(blocked + .01f, clear - .01f));
                Assert.Less(Level(across, treble: true), blocked * .1f);
                Assert.AreEqual(clear, Level(Vector3.right * 20f));
                var overRoof = new Vector3(0, 60, 20);
                Assert.AreEqual(Level(new Vector3(0, 60, -20)), Level(overRoof));
                wall.isTrigger = true;
                Assert.AreEqual(clear, Level(across));
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void BypassingOutdoorEffectsPassesSamplesThroughAndClearsTheDelayLine()
        {
            CourtyardReflections.Bypassed = false;
            var root = new GameObject("Street");
            try
            {
                var effect = root.AddComponent<CourtyardReflections>();
                effect.Prepare(48000);
                effect.SetPerspective(Vector3.up * 30f, 1f);
                effect.OnAudioFilterRead(new[] { 1f }, 1);
                CourtyardReflections.Bypassed = true;
                Assert.IsFalse(effect.enabled);
                var dry = new[] { .75f, -.5f };
                effect.OnAudioFilterRead(dry, 2);
                CollectionAssert.AreEqual(new[] { .75f, -.5f }, dry);
                CourtyardReflections.Bypassed = false;
                Assert.IsTrue(effect.enabled);
                var silence = new float[6000];
                effect.OnAudioFilterRead(silence, 1);
                Assert.IsTrue(System.Array.TrueForAll(silence, sample => sample == 0f));
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

        [UnityTest]
        public System.Collections.IEnumerator SwitchingAcousticsKeepsPlayingSourcesAndRestoresVoiceFilters()
        {
            yield return new EnterPlayMode();
            var root = new GameObject("Outdoor audio test");
            var clip = AudioClip.Create("Loop", 48000, 1, 48000, false);
            try
            {
                var engine = root.AddComponent<AudioSource>();
                engine.clip = clip;
                engine.loop = true;
                engine.volume = .35f;
                engine.spatialBlend = 1f;
                engine.PlayOutside();
                var effect = engine.GetComponent<CourtyardReflections>();
                Assert.IsTrue(CourtyardReflections.Bypassed);
                Assert.IsFalse(effect.enabled);
                Assert.IsTrue(engine.isPlaying);
                Assert.AreEqual(.35f, engine.volume);
                Assert.AreEqual(1f, engine.spatialBlend);

                var cry = new GunfireCry(root.transform, clip);
                cry.Play();
                var low = root.GetComponentInChildren<AudioLowPassFilter>();
                var high = root.GetComponentInChildren<AudioHighPassFilter>();
                var voice = low.GetComponent<AudioSource>();
                Assert.IsFalse(low.enabled || high.enabled);
                Assert.AreEqual(1f, voice.volume);
                var other = new GameObject("Started during bypass").AddComponent<AudioSource>();
                other.transform.SetParent(root.transform);
                other.clip = clip;
                other.loop = true;
                other.PlayOutside();
                Assert.IsFalse(other.GetComponent<CourtyardReflections>().enabled);

                CourtyardReflections.Bypassed = false;
                cry.Update();
                Assert.IsTrue(low.enabled && high.enabled);
                Assert.IsTrue(effect.enabled && other.GetComponent<CourtyardReflections>().enabled);
                Assert.IsTrue(engine.isPlaying && other.isPlaying && voice.isPlaying);
                CourtyardReflections.Bypassed = true;
                cry.Update();
                Assert.IsFalse(low.enabled || high.enabled);
                Assert.AreEqual(1f, voice.volume);
            }
            finally
            {
                CourtyardReflections.Bypassed = CourtyardReflections.DefaultBypass;
                Object.Destroy(root);
                Object.Destroy(clip);
            }
            yield return new ExitPlayMode();
        }

        [Test]
        public void DefaultsKeepTiresOffAndReduceEngineByTwentyPercent()
        {
            Assert.That(GameAudio.DefaultLevel(SoundGroup.Tires), Is.Zero);
            Assert.That(GameAudio.DefaultLevel(SoundGroup.Engine), Is.EqualTo(80));
            Assert.That(GameAudio.Decibels(0), Is.EqualTo(-80f));
            Assert.That(GameAudio.Decibels(80), Is.EqualTo(-1.9382f).Within(.001f));
            Assert.That(GameAudio.Decibels(100), Is.Zero);
            Assert.That(GameAudio.Decibels(200), Is.EqualTo(6.0206f).Within(.001f));
        }
    }
}
