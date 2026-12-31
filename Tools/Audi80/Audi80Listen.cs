using System.Collections;
using System.IO;
using NUnit.Framework;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public sealed class Audi80Listen
    {
        [UnityTest]
        public IEnumerator RecordedDrive()
        {
            EditorSceneManager.playModeStartScene = null;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            yield return new EnterPlayMode();
            var road = GameObject.CreatePrimitive(PrimitiveType.Cube);
            road.transform.localScale = new Vector3(80, 1, 1000);
            road.transform.position = Vector3.down * .5f;
            var listener = new GameObject("Listener").AddComponent<AudioListener>();
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Driving/Models/Audi80/Audi80 Parked.prefab");
            var rate = AudioSettings.outputSampleRate;
            var fps = Time.captureFramerate;
            Time.captureFramerate = 50;
            yield return null;
            int channels = (int)AudioSettings.speakerMode;
            Debug.Log($"Audi80 capture {rate} Hz, channels {channels}");
            Assert.IsTrue(AudioRenderer.Start(), "Audio output capture unavailable");
            try
            {
                foreach (string pose in new[] { "Cabin", "Outside" })
                {
                    var go = Object.Instantiate(prefab, Vector3.up * .08f, Quaternion.identity);
                    var car = go.GetComponent<VehicleController>();
                    listener.transform.SetParent(car.transform, false);
                    listener.transform.localPosition = pose == "Cabin" ? new Vector3(-.355f, 1.137f, -.125f) : new Vector3(-3.7f, 1.65f, -5f);
                    listener.transform.localRotation = pose == "Cabin" ? Quaternion.identity : Quaternion.Euler(14, 39, 0);
                    Directory.CreateDirectory("Artifacts");
                    using (var writer = new BinaryWriter(File.Create("Artifacts/Audi80" + pose + ".f32")))
                    {
                        float peak = 0;
                        for (int i = 0; i < 575; i++)
                        {
                            if (i == 17) car.GetComponent<VehicleInteractions>().StartEngineWithHeadlights();
                            if (i == 145) car.SetInput(1, 0, false);
                            if (i == 443) car.SetInput(0, 0, false);
                            yield return null;
                            int n = AudioRenderer.GetSampleCountForCaptureFrame();
                            if (i % 100 == 0) Debug.Log($"Audi80 capture frame {i} samples {n}, dt {Time.captureDeltaTime:F3} dsp {AudioSettings.dspTime:F3}");
                            if (n == 0)
                            {
                                using var empty = new NativeArray<float>(0, Allocator.Temp);
                                AudioRenderer.Render(empty);
                                continue;
                            }
                            using var data = new NativeArray<float>(n * channels, Allocator.Temp);
                            Assert.IsTrue(AudioRenderer.Render(data));
                            for (int j = 0; j < data.Length; j++)
                            {
                                peak = Mathf.Max(peak, Mathf.Abs(data[j]));
                                writer.Write(data[j]);
                            }
                        }
                        Debug.Log($"Audi80 capture {pose} peak {peak}, speed {car.SpeedKph}");
                        Assert.Greater(peak, .00001f);
                    }
                    listener.transform.SetParent(null);
                    Object.Destroy(go);
                    yield return null;
                }
            }
            finally
            {
                AudioRenderer.Stop();
                Time.captureFramerate = fps;
            }
            yield return new ExitPlayMode();
        }
    }
}
