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

        [Test]
        public void IkarusUsesSixCylinderBankAndSeparateAirValves()
        {
            var bus = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/Ikarus/Ikarus 280.prefab");
            var settings = new SerializedObject(bus.GetComponent<ArticulatedBus>());
            string PathOf(string field) => AssetDatabase.GetAssetPath(settings.FindProperty(field).objectReferenceValue);
            Assert.AreEqual("Assets/Driving/Audio/Ikarus/Puff.wav", PathOf("puff"));
            Assert.AreEqual("Assets/Driving/Audio/Ikarus/Release.wav", PathOf("release"));
            Assert.AreEqual("Assets/Driving/Audio/Ikarus/IkarusStarter.wav", PathOf("starter"));
            Assert.AreEqual("Assets/Driving/Audio/Ikarus/Ikarus Engine.asset", PathOf("engineBank"));
            var bank = (EngineSoundBank)settings.FindProperty("engineBank").objectReferenceValue;
            var grid = new SerializedObject(bank);
            var rpm = grid.FindProperty("rpms");
            Assert.AreEqual(700f, rpm.GetArrayElementAtIndex(0).floatValue);
            Assert.AreEqual(2100f, rpm.GetArrayElementAtIndex(rpm.arraySize - 1).floatValue);
            AssertAudibleLoops(bank, new[] { 700f, 900f, 1250f, 1650f, 2100f, 850f });
        }

        [UnityTest]
        public IEnumerator IkarusWaitsForStarterBeforeDriving()
        {
            yield return new EnterPlayMode();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/Ikarus/Ikarus 280.prefab");
            var car = UnityEngine.Object.Instantiate(prefab, Vector3.up * 5, Quaternion.identity).GetComponent<VehicleController>();
            car.SetEngineRunning(false);
            car.BeginIgnition();
            car.SetInput(1f, 0f, false);
            yield return new WaitForFixedUpdate();
            Assert.IsTrue(car.EngineStarting);
            Assert.IsFalse(car.EngineRunning);
            Assert.Zero(car.wheels[2].motorTorque);
            car.SetEngineRunning(false);
            Assert.IsFalse(car.EngineStarting);
            car.BeginIgnition();
            car.AdvanceIgnition(.95f);
            Assert.IsTrue(car.EngineStarting);
            car.AdvanceIgnition(.12f);
            Assert.IsTrue(car.EngineRunning);
            UnityEngine.Object.Destroy(car.gameObject);
            yield return new ExitPlayMode();
        }

        [TestCase("VAZ2106/VAZ2106 Parked")]
        [TestCase("VAZ2107/VAZ2107 Parked")]
        [TestCase("VAZ2109/VAZ2109 Parked")]
        [TestCase("MercedesW140/MercedesW140 FiveSpoke")]
        [TestCase("MercedesW140/MercedesW140 Parked")]
        [TestCase("GAZ3102/GAZ3102 Parked")]
        [TestCase("GAZ3102/GAZ3102 Taxi")]
        [TestCase("BMW_E34/BMW E34 Parked")]
        [TestCase("UAZ31512/UAZ31512Parked")]
        [TestCase("ZAZ968M/ZAZ968M Parked")]
        [TestCase("LC80/LC80 Parked")]
        [TestCase("ZJ/ZJ Parked")]
        [TestCase("Audi80/Audi80 Parked")]
        public void CarRendersAudibleLoopsAcrossTheDrivableRange(string prefab)
        {
            var car = AssetDatabase.LoadAssetAtPath<GameObject>(
                $"Assets/Driving/Models/{prefab}.prefab");
            var bank = car.GetComponent<VehicleAudio>().engineBank;
            Assert.That(bank, Is.Not.Null);
            if (prefab.StartsWith("VAZ2109/"))
            {
                Assert.That(AssetDatabase.GetAssetPath(bank), Is.EqualTo("Assets/Driving/Audio/VAZ2109/VAZ2109 Engine.asset"));
                Assert.That(AssetDatabase.GetAssetPath(car.GetComponent<VehicleAudio>().ignitionClip),
                    Is.EqualTo("Assets/Driving/Audio/VAZ2109/VAZ21083Start.wav"));
            }
            else if (prefab.StartsWith("VAZ"))
                Assert.That(AssetDatabase.GetAssetPath(bank), Is.EqualTo("Assets/Driving/Audio/Zhiguli/Zhiguli Engine.asset"));
            if (prefab.StartsWith("GAZ3102/"))
            {
                Assert.That(AssetDatabase.GetAssetPath(bank), Is.EqualTo("Assets/Driving/Audio/GAZ3102/GAZ3102 Engine.asset"));
                Assert.That(new SerializedObject(car.GetComponent<VehicleController>()).FindProperty("idleRpm").floatValue,
                    Is.EqualTo(650f));
            }
            AssertAudibleLoops(bank, prefab.StartsWith("LC80/")
                ? new[] { 700f, 900f, 1600f, 2550f, 3300f, 4100f, 2500f, 700f }
                : prefab.StartsWith("ZAZ968M/")
                ? new[] { 800f, 950f, 2000f, 3050f, 3800f, 4200f, 1700f, 800f }
                : prefab.StartsWith("UAZ31512/")
                ? new[] { 700f, 900f, 1750f, 2700f, 3600f, 4000f, 2400f, 700f }
                : new[] { 650f, 900f, 1750f, 3600f, 4500f, 6000f, 2400f });
        }

        [TestCase("Audi80", "PM", 850, 5904)]
        [TestCase("ZJ", "Magnum52", 700, 5040)]
        [TestCase("Zil130", "ZIL130", 500, 3200)]
        [TestCase("Kamaz4310", "KamAZ740", 600, 2600)]
        [TestCase("BMW_E34", "M50B25", 750, 6000)]
        [TestCase("UAZ31512", "UMZ4178", 700, 4000)]
        [TestCase("LC80", "1HDFT", 700, 4100)]
        [TestCase("ZAZ968M", "MeMZ968", 800, 4200)]
        public void StandaloneBankHasStarterAndAudibleLoops(string folder, string prefix, int idle, int top)
        {
            string root = $"Assets/Driving/Audio/{folder}";
            var bank = AssetDatabase.LoadAssetAtPath<EngineSoundBank>($"{root}/{folder} Engine.asset");
            var starter = AssetDatabase.LoadAssetAtPath<AudioClip>($"{root}/{prefix}Start.wav");
            Assert.That(bank, Is.Not.Null);
            Assert.That(starter, Is.Not.Null);
            Assert.That(starter.samples, Is.GreaterThan(0));
            AssertAudibleLoops(bank, new[] { (float)idle, (idle + top) * .5f, top, idle });
        }

        static void AssertAudibleLoops(EngineSoundBank bank, float[] speeds)
        {
            var loops = new SerializedObject(bank).FindProperty("loops");
            Assert.That(loops.arraySize, Is.EqualTo(48));
            var unique = new System.Collections.Generic.HashSet<AudioClip>();
            for (int i = 0; i < loops.arraySize; i++)
            {
                var clip = loops.GetArrayElementAtIndex(i).objectReferenceValue as AudioClip;
                Assert.That(clip, Is.Not.Null, $"Missing loop {i}");
                Assert.That(unique.Add(clip), Is.True, $"Repeated loop {clip.name}");
            }
            var mixer = bank.CreateMixer();
            var samples = new float[1024];
            foreach (float rpm in speeds)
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
