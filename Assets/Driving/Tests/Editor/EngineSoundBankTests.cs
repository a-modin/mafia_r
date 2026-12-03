using NUnit.Framework;
using System;
using UnityEditor;
using UnityEngine;

namespace Driving.Tests
{
    public class EngineSoundBankTests
    {
        [TestCase(44100)]
        [TestCase(48000)]
        public void DspPlaybackPreservesStereoGainsAndAdvancesOncePerFrame(int rate)
        {
            var bank = AssetDatabase.LoadAssetAtPath<EngineSoundBank>(
                "Assets/Driving/Audio/Zhiguli/Zhiguli Engine.asset");
            var reference = bank.CreateMixer();
            var live = bank.CreateMixer();
            reference.outputRate = live.outputRate = rate;
            reference.SetControls(2800, .8f);
            live.SetControls(2800, .8f);
            var mono = new float[1024];
            var stereo = new float[mono.Length * 2];
            for (int i = 0; i < mono.Length; i++)
            {
                stereo[2 * i] = .25f;
                stereo[2 * i + 1] = .8f;
            }
            reference.Render(mono);
            live.Render(stereo, 2, true);
            for (int i = 0; i < mono.Length; i++)
            {
                Assert.That(stereo[2 * i], Is.EqualTo(.25f * mono[i]).Within(1e-6f));
                Assert.That(stereo[2 * i + 1], Is.EqualTo(.8f * mono[i]).Within(1e-6f));
            }
        }

        [Test]
        public void FiringRhythmRemainsDominantBetweenRecordedSpeeds()
        {
            var bank = AssetDatabase.LoadAssetAtPath<EngineSoundBank>(
                "Assets/Driving/Audio/Zhiguli/Zhiguli Engine.asset");
            var mixer = bank.CreateMixer();
            var settle = new float[EngineLoopMixer.SampleRate / 2];
            foreach (float rpm in new[] { 1050f, 1600f, 2050f, 2850f, 3450f, 3950f })
            {
                mixer.SetControls(rpm, .88f);
                mixer.Render(settle);
                double firingHz = rpm / 30.0;
                var sample = new float[(int)Math.Round(12 * EngineLoopMixer.SampleRate / firingHz)];
                mixer.Render(sample);
                double firingPower = HarmonicPower(sample, firingHz);
                for (int harmonic = 2; harmonic <= 5; harmonic++)
                    Assert.That(HarmonicPower(sample, harmonic * firingHz), Is.LessThan(firingPower),
                        $"Overtone {harmonic} replaces the firing rhythm at {rpm} RPM");
            }
        }

        static double HarmonicPower(float[] samples, double hz)
        {
            double real = 0, imaginary = 0;
            double step = 2 * Math.PI * hz / EngineLoopMixer.SampleRate;
            for (int i = 0; i < samples.Length; i++)
            {
                real += samples[i] * Math.Cos(step * i);
                imaginary += samples[i] * Math.Sin(step * i);
            }
            return real * real + imaginary * imaginary;
        }

        [TestCase("VAZ2107/VAZ2107 Parked")]
        [TestCase("MercedesW140/MercedesW140 Parked")]
        public void CarRendersAudibleLoopsAcrossTheDrivableRange(string prefab)
        {
            var car = AssetDatabase.LoadAssetAtPath<GameObject>(
                $"Assets/Driving/Models/{prefab}.prefab");
            var bank = car.GetComponent<VehicleAudio>().engineBank;
            Assert.That(bank, Is.Not.Null);
            Assert.That(new SerializedObject(bank).FindProperty("loops").arraySize, Is.EqualTo(48));
            var mixer = bank.CreateMixer();
            var samples = new float[1024];
            foreach (float rpm in new[] { 900f, 1750f, 3600f, 6000f, 2400f })
            foreach (float load in new[] { 1f, 0f, .4f })
            {
                mixer.SetControls(rpm, load);
                for (int i = 0; i < 12; i++) mixer.Render(samples);
                float energy = 0f;
                foreach (var sample in samples)
                {
                    Assert.That(Mathf.Abs(sample), Is.LessThan(1f));
                    energy += sample * sample;
                }
                Assert.That(energy / samples.Length, Is.GreaterThan(.000001f));
            }
        }
    }
}
