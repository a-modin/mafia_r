using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Driving.Tests
{
    public class SoundLibraryTests
    {
        [Test]
        public void CatalogCoversAudioAndRendersEveryMotor()
        {
            Assert.IsTrue(EditorBuildSettings.scenes.Any(s => s.enabled && s.path == SceneModeSwitch.SoundPath));
            var scene = EditorSceneManager.OpenPreviewScene(SceneModeSwitch.SoundPath);
            try
            {
                var library = scene.GetRootGameObjects().Single().GetComponent<SoundLibrary>();
                var catalog = new SerializedObject(library).FindProperty("entries");
                var clips = new HashSet<AudioClip>();
                for (int i = 0; i < catalog.arraySize; i++)
                {
                    var item = catalog.GetArrayElementAtIndex(i);
                    var bank = item.FindPropertyRelative("bank").objectReferenceValue as EngineSoundBank;
                    if (!bank)
                    {
                        var clip = item.FindPropertyRelative("clip").objectReferenceValue as AudioClip;
                        Assert.IsNotNull(clip, item.FindPropertyRelative("title").stringValue);
                        Assert.IsTrue(clips.Add(clip), clip.name);
                        if (clip.loadType != AudioClipLoadType.DecompressOnLoad)
                            Assert.AreEqual(128, item.FindPropertyRelative("waveform").arraySize);
                        continue;
                    }
                    Assert.AreEqual(48, bank.Count);
                    for (int j = 0; j < bank.Count; j++) Assert.IsTrue(clips.Add(bank.Loop(j)));
                    var mixer = bank.CreateMixer();
                    var samples = new float[48000];
                    foreach (float load in new[] { 0f, 1f, 0f })
                    {
                        mixer.SetControls(Mathf.Lerp(bank.Idle, bank.Limit, load), load);
                        mixer.Render(samples);
                        Assert.IsTrue(samples.Any(x => Mathf.Abs(x) > .001f), bank.name);
                        Assert.IsTrue(samples.All(float.IsFinite), bank.name);
                    }
                }
                CollectionAssert.AreEquivalent(AssetDatabase.FindAssets("t:AudioClip", new[] {"Assets/Driving/Audio"})
                    .Select(id => AssetDatabase.LoadAssetAtPath<AudioClip>(AssetDatabase.GUIDToAssetPath(id))), clips);
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }
    }
}
