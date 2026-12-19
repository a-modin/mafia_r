using NUnit.Framework;
using System;
using System.Collections;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public class EngineSoundBankTests
    {
        [Test]
        public void TrafficPitchTracksApproachAndDepartureAtConstantRpm()
        {
            var wave = new float[4800];
            for (int i = 0; i < wave.Length; i++)
                wave[i] = (float)Math.Sin(2 * Math.PI * 20 * i / wave.Length);
            var mixer = new EngineLoopMixer(new[] { 1200f, 2400f }, new[] { 0f, 1f },
                new[] { wave, wave, wave, wave });
            var buffer = new float[EngineLoopMixer.SampleRate];
            int Frequency(float speed)
            {
                mixer.SetRadialSpeed(speed);
                mixer.Render(buffer);
                mixer.Render(buffer);
                int rises = 0;
                for (int i = 1; i < buffer.Length; i++)
                    if (buffer[i-1] <= 0 && buffer[i] > 0) rises++;
                return rises;
            }
            Assert.That(Frequency(10), Is.EqualTo(206).Within(1));
            Assert.That(Frequency(-10), Is.EqualTo(194).Within(1));
            Assert.That(Frequency(0), Is.EqualTo(200).Within(1));
        }

        [Test]
        public void TrafficFadesAtBothEndsOfTheRoute()
        {
            Assert.That(TrafficDriver.TrafficGain(10f, 3f), Is.Zero);
            Assert.That(TrafficDriver.TrafficGain(10f, 8.5f), Is.EqualTo(.5f).Within(.001f));
            Assert.That(TrafficDriver.TrafficGain(0f, 50f), Is.Zero);
            Assert.That(TrafficDriver.TrafficGain(.35f, 50f), Is.Zero);
            Assert.That(TrafficDriver.TrafficGain(1.35f, 50f), Is.EqualTo(.5f).Within(.001f));
            Assert.That(TrafficDriver.TrafficGain(2.35f, 50f), Is.EqualTo(1f).Within(.001f));
        }

        [UnityTest]
        public IEnumerator ZhiguliHeadlightsAndDriveWaitForIgnition()
        {
            yield return new EnterPlayMode();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab");
            var car = UnityEngine.Object.Instantiate(prefab).GetComponent<VehicleController>();
            car.GetComponent<ParkedVehicle>().enabled = false;
            var controls = car.GetComponent<VehicleInteractions>();
            car.SetEngineRunning(false);
            controls.StartEngineWithHeadlights();
            car.SetInput(1f, 0f, false);
            yield return new WaitForFixedUpdate();
            Assert.That(car.EngineStarting, Is.True);
            Assert.That(car.EngineRunning, Is.False);
            Assert.That(controls.ResolveHeadlights(true), Is.False);
            foreach (var wheel in car.wheels) Assert.That(wheel.motorTorque, Is.Zero);
            controls.ToggleEngine();
            Assert.That(car.EngineStarting, Is.False);
            controls.ToggleEngine();
            car.AdvanceIgnition(2f);
            yield return new WaitForFixedUpdate();
            Assert.That(car.EngineRunning, Is.True);
            Assert.That(controls.ResolveHeadlights(true), Is.True);
            Assert.That(car.wheels[2].motorTorque, Is.GreaterThan(0f));
            car.SetEngineRunning(false);
            Assert.That(controls.ResolveHeadlights(true), Is.False);
            UnityEngine.Object.Destroy(car.gameObject);
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator BothDrivePedalsStartTheZhiguliAndWaitForIgnition()
        {
            yield return new EnterPlayMode();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab");
            var car = UnityEngine.Object.Instantiate(prefab).GetComponent<VehicleController>();
            var driver = new GameObject("Ignition pedal test").AddComponent<VehicleInput>();
            driver.enabled = false;
            driver.vehicle = car;
            car.GetComponent<ParkedVehicle>().enabled = false;
            var controls = car.GetComponent<VehicleInteractions>();
            try
            {
                foreach (float throttle in new[] { -1f, 1f })
                {
                    var pedal = new GamepadControls.Frame { Throttle = throttle };
                    car.SetEngineRunning(false);
                    driver.HandleDrivingInput(pedal);
                    Assert.That(car.EngineStarting, Is.True, $"Pedal direction {throttle}");
                    Assert.That(controls.ResolveHeadlights(true), Is.False);
                    yield return new WaitForFixedUpdate();
                    Assert.That(car.EngineRunning, Is.False);
                    foreach (var wheel in car.wheels) Assert.That(wheel.motorTorque, Is.Zero);

                    car.AdvanceIgnition(2f);
                    for (int i = 0; i < 15 && car.wheels[2].motorTorque * throttle <= 0f; i++)
                        yield return new WaitForFixedUpdate();
                    Assert.That(car.EngineRunning, Is.True);
                    Assert.That(controls.ResolveHeadlights(true), Is.True);
                    Assert.That(car.wheels[2].motorTorque * throttle, Is.GreaterThan(0f));

                    car.SetEngineRunning(false);
                    driver.HandleDrivingInput(pedal);
                    Assert.That(car.EngineStarting || car.EngineRunning, Is.False, "A held pedal must not restart a stalled engine");
                }
            }
            finally
            {
                UnityEngine.Object.Destroy(driver.gameObject);
                UnityEngine.Object.Destroy(car.gameObject);
            }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator ZhiguliIgnitionAndEngineKeepTheSameDistanceResponseWhenBoarding()
        {
            yield return new EnterPlayMode();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/VAZ2107/VAZ2107 Parked.prefab");
            var car = UnityEngine.Object.Instantiate(prefab).GetComponent<VehicleController>();
            var audio = car.GetComponent<VehicleAudio>();
            car.SetEngineRunning(false);
            car.SetEngineRunning(true);
            var motor = audio.loadedEngine;
            var starter = motor.transform.Find("Engine start audio").GetComponent<AudioSource>();
            Assert.That(starter.transform.position, Is.EqualTo(motor.transform.position));
            foreach (bool occupied in new[] { true, false })
            foreach (var source in new[] { motor, starter })
            {
                VehicleAudio.SetPerspective(source, audio, occupied);
                Assert.That(source.spatialBlend, Is.EqualTo(1f));
                Assert.That(source.rolloffMode, Is.EqualTo(AudioRolloffMode.Custom));
                var gain = source.GetCustomCurve(AudioSourceCurveType.CustomRolloff);
                var cutoff = source.GetComponent<AudioLowPassFilter>().customCutoffCurve;
                float overhead = 30f / source.maxDistance;
                Assert.That(gain.Evaluate(0), Is.EqualTo(1f).Within(.001f));
                Assert.That(gain.Evaluate(overhead), Is.EqualTo(.45f).Within(.001f));
                Assert.That(gain.Evaluate(1), Is.Zero.Within(.001f));
                Assert.That(cutoff.Evaluate(0), Is.EqualTo(1f).Within(.001f));
                Assert.That(cutoff.Evaluate(overhead) * 21990f + 10f, Is.EqualTo(4500f).Within(2f));
            }
            UnityEngine.Object.Destroy(car.gameObject);
            yield return new ExitPlayMode();
        }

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
        [TestCase("MercedesW140/MercedesW140 FiveSpoke")]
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
