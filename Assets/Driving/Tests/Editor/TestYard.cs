using System;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace Driving.Tests
{
    [InitializeOnLoad]
    internal sealed class TestYard : IErrorCallbacks
    {
        static TestYard() => TestRunnerApi.RegisterTestCallback(new TestYard());

        internal static string Key
        {
            get
            {
                var key = CourtyardObjectEditor.YardKey;
                if (key == CourtyardObjectEditor.LiveYardKey)
                    throw new InvalidOperationException("Refusing to edit the live city in a test.");
                return key;
            }
        }

        public void RunStarted(ITestAdaptor tests) =>
            SessionState.SetString(CourtyardObjectEditor.TestYardSession, "Driving.Tests.City." + Guid.NewGuid().ToString("N"));

        public void TestStarted(ITestAdaptor test) { }
        public void TestFinished(ITestResultAdaptor result) { }

        // The runner can abort without sending RunFinished, leaving the editor on an empty test map.
        public void OnError(string message) => EndTestYard();
        public void RunFinished(ITestResultAdaptor result) => EndTestYard();

        static void EndTestYard()
        {
            var key = CourtyardObjectEditor.YardKey;
            if (key == CourtyardObjectEditor.LiveYardKey) return;
            PlayerPrefs.DeleteKey(key);
            PlayerPrefs.Save();
            SessionState.EraseString(CourtyardObjectEditor.TestYardSession);
        }
    }

    public sealed class CityBackupTests
    {
        [Test]
        public void NewPlayerGetsBundledCityWithoutOverwritingSavedMaps()
        {
            string key = TestYard.Key + ".FirstLaunch";
            try
            {
                Assert.IsNull(CourtyardObjectEditor.CityJson(key, false));
                string json = CourtyardObjectEditor.CityJson(key, true);
                var read = typeof(CourtyardObjectEditor).GetMethod("ReadYard",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                Assert.IsNotNull(read.Invoke(null, new object[] { json }));
                Assert.IsFalse(PlayerPrefs.HasKey(key));
                const string custom = "{\"items\":[]}";
                PlayerPrefs.SetString(key, custom);
                Assert.AreEqual(custom, CourtyardObjectEditor.CityJson(key, true));
            }
            finally { PlayerPrefs.DeleteKey(key); }
        }

        [Test]
        public void TestsUsePrivateCityAndSnapshotsPreserveTheFirstStateOfEachInterval()
        {
            Assert.That(TestYard.Key, Does.StartWith("Driving.Tests.City."));
            var folder = Path.Combine(Application.temporaryCachePath, Guid.NewGuid().ToString("N"));
            var now = new DateTime(2026, 12, 22, 16, 0, 0);
            try
            {
                CourtyardObjectEditor.BackupYard(folder, "first", now);
                CourtyardObjectEditor.BackupYard(folder, "second", now.AddMinutes(4));
                CourtyardObjectEditor.BackupYard(folder, "third", now.AddMinutes(5));
                Assert.AreEqual("first", File.ReadAllText(Path.Combine(folder, "city-20261222-1600.json")));
                Assert.AreEqual("third", File.ReadAllText(Path.Combine(folder, "city-20261222-1605.json")));
                Assert.AreEqual("first", File.ReadAllText(Path.Combine(folder, "hourly-20261222-1600.json")));
                Assert.AreEqual(3, Directory.GetFiles(folder).Length);

                File.WriteAllText(Path.Combine(folder, "city-personal-copy.json"), "manual");
                for (int hour = 1; hour <= 11; hour++)
                    CourtyardObjectEditor.BackupYard(folder, "hour " + hour, now.AddHours(hour));
                for (int step = 1; step <= 11; step++)
                    CourtyardObjectEditor.BackupYard(folder, "step " + step, now.AddHours(11).AddMinutes(step * 5));

                Assert.AreEqual(21, Directory.GetFiles(folder).Length);
                Assert.AreEqual(10, Directory.GetFiles(folder, "hourly-*.json").Length);
                Assert.IsFalse(File.Exists(Path.Combine(folder, "hourly-20261222-1700.json")));
                Assert.AreEqual("hour 2", File.ReadAllText(Path.Combine(folder, "hourly-20261222-1800.json")));
                Assert.AreEqual("hour 11", File.ReadAllText(Path.Combine(folder, "hourly-20261223-0300.json")));
                Assert.IsFalse(File.Exists(Path.Combine(folder, "city-20261223-0305.json")));
                Assert.AreEqual("step 2", File.ReadAllText(Path.Combine(folder, "city-20261223-0310.json")));
                Assert.AreEqual("step 11", File.ReadAllText(Path.Combine(folder, "city-20261223-0355.json")));
                Assert.AreEqual("manual", File.ReadAllText(Path.Combine(folder, "city-personal-copy.json")));
            }
            finally
            {
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
            }
        }
    }
}
