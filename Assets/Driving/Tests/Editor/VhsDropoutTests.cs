using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;

namespace Driving.Tests
{
    public sealed class VhsDropoutTests
    {
        [Test]
        public void ShaderIsIncludedInResources()
        {
            var shader = Resources.Load<Shader>("VhsDropout");
            Assert.That(shader, Is.Not.Null);
            Assert.That(UnityEditor.ShaderUtil.ShaderHasError(shader), Is.False);
        }

        [Test]
        public void RetriggerRestartsThreeSecondsAndPauseDoesNotConsumeTime()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Requires graphics");
            var go = new GameObject("VHS timer");
            try
            {
                var tape = go.AddComponent<VhsDropout>();
                tape.Play(1);
                tape.Advance(2.5f);
                tape.Play(2);
                tape.Advance(2.75f);
                tape.Advance(0);
                Assert.That(tape.enabled, Is.True);
                tape.Advance(.25f);
                Assert.That(tape.enabled, Is.False);
                tape.Play(3);
                Assert.That(tape.enabled, Is.True);
                Assert.That(go.GetComponents<VhsDropout>(), Has.Length.EqualTo(1));
            }
            finally { Object.DestroyImmediate(go); }
        }

        [UnityTest]
        public IEnumerator CameraLosesColourDuringDropoutThenReturnsToOriginalImage()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Requires graphics");
            yield return new EnterPlayMode();
            var camera = new GameObject("VHS render").AddComponent<Camera>();
            var previous = RenderTexture.active;
            var target = RenderTexture.GetTemporary(128, 128, 16);
            var pixel = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            try
            {
                camera.enabled = false;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.cullingMask = 0;
                camera.backgroundColor = Color.red;
                camera.targetTexture = target;
                Color Render()
                {
                    camera.Render();
                    RenderTexture.active = target;
                    pixel.ReadPixels(new Rect(64, 64, 1, 1), 0, 0);
                    RenderTexture.active = previous;
                    return pixel.GetPixel(0, 0);
                }

                var original = Render();
                var tape = camera.gameObject.AddComponent<VhsDropout>();
                tape.Play(109);
                tape.Advance(.28f);
                var during = Render();
                Assert.That(during.r - during.g, Is.LessThan(original.r - original.g - .25f));
                tape.Advance(3);
                Assert.That(Render(), Is.EqualTo(original));
            }
            finally
            {
                RenderTexture.active = previous;
                camera.targetTexture = null;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(pixel);
                Object.DestroyImmediate(camera.gameObject);
            }
            yield return new ExitPlayMode();
        }
    }
}
