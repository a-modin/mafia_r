using NUnit.Framework;
using UnityEngine;
using UnityEngine.Audio;

namespace Driving.Tests
{
    public class GameAudioTests
    {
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
