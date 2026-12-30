using Driving.Streets;
using NUnit.Framework;
using System.Collections;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine;
using UnityEditor;

namespace Driving.Tests
{
    public sealed class CityMapTests
    {
        [Test]
        public void ZoomAndPointerUseWorldMetresWithNorthUp()
        {
            Assert.AreEqual(80, CityMap.Radius(false, 90));
            Assert.AreEqual(150, CityMap.Radius(true, 0));
            Assert.AreEqual(225, CityMap.Radius(true, 70));
            Assert.AreEqual(300, CityMap.Radius(true, 150));
            var rect = new Rect(50, 20, 400, 400);
            Assert.AreEqual(new Vector2(70, 130), CityMap.WorldAt(rect,new Vector2(350,120),new Vector2(20,80),100));
        }

        [Test]
        public void AtlasFollowsCurvesPavementAndRotatedBuildings()
        {
            var street = new Street(Feature.Road,new(-40,0),new(40,0)) { curved = true, control = new(0,40) };
            var atlas = new CityAtlas(new StreetPlan { items = { street,
                new Street(Feature.Path,new(-30,-20),new(30,-20)),
                new Street(Feature.Road,new(40,40),new(60,40)) { mode = DrawMode.Outline,
                    stroke = new Vector2[] { new(40,40),new(60,40),new(60,60),new(40,60) } } } });
            atlas.AddHouse(new Vector3(100,0,100),90,56);
            var raster = new CityAtlas.Raster();
            raster.Draw(atlas);
            const int size = CityAtlas.Raster.Size;
            int Pixel(float m) => Mathf.FloorToInt((m+StreetPlan.Limit)*size/(2*StreetPlan.Limit));
            Color32 At(float x,float z) => raster.Pixels[Pixel(z)*size+Pixel(x)];
            var empty = At(0,0);
            Assert.AreNotEqual(empty,At(0,20));
            Assert.AreEqual(At(0,20),At(50,50));
            Assert.AreNotEqual(empty,At(0,-20));
            Assert.AreNotEqual(empty,At(0,25));
            Assert.AreNotEqual(empty,At(100,125));
            Assert.AreEqual(empty,At(125,100));
            Assert.AreEqual(empty,At(100,129));
        }

        [UnityTest]
        public IEnumerator CityMapAcceptsPinsAndRestoresPause()
        {
            yield return SceneModeSwitchTests.EnterSparring();
            var modes = Object.FindFirstObjectByType<SceneModeSwitch>();
            modes.SwitchTo(SceneModeSwitch.CourtyardPath);
            float limit = Time.realtimeSinceStartup + 60;
            while (modes.IsLoading && Time.realtimeSinceStartup < limit) yield return null;
            Assert.IsFalse(modes.IsLoading);
            yield return null;
            var editor = Camera.main.GetComponent<CourtyardObjectEditor>();
            Assert.IsTrue(editor.MapDriver, "Missing map driver");
            Assert.IsFalse(editor.MapDriver.IsTransitioning);
            Assert.IsTrue(modes.Map.Ready, "Atlas was not prepared in the city scene");
            // Give the synthetic devices their own input update in the headless editor.
            var input = new InputTestFixture();
            input.Setup();
            var keyboard = InputSystem.AddDevice<Keyboard>();
            var mouse = InputSystem.AddDevice<Mouse>();
            void Frame()
            {
                InputSystem.Update();
                modes.SendMessage("Update");
                modes.SendMessage("LateUpdate");
            }
            try
            {
                var centre = new Vector2(Screen.width,Screen.height)*.5f;
                InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.M));
                Frame();
                Assert.IsTrue(SceneModeSwitch.IsPaused, $"Keyboard active: {keyboard == Keyboard.current}, held: {keyboard.mKey.isPressed}, map: {modes.Map.Open}");
                Assert.IsTrue(modes.Map.Open);
                InputSystem.QueueStateEvent(keyboard,new KeyboardState());
                InputSystem.QueueStateEvent(mouse,new MouseState { position = centre, buttons = 1 });
                Frame();
                Assert.AreEqual(Vector2.zero,modes.Map.Destination);
                InputSystem.QueueStateEvent(mouse,new MouseState { position = centre, buttons = 2 });
                Frame();
                Assert.IsNull(modes.Map.Destination);
                InputSystem.QueueStateEvent(mouse,new MouseState { position = centre });
                InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.Escape));
                Frame();
                Assert.IsFalse(modes.Map.Open);
                Assert.IsFalse(SceneModeSwitch.IsPaused);
                modes.SetPaused(true);
                for (int i = 0; i < 2; i++)
                {
                    InputSystem.QueueStateEvent(keyboard,new KeyboardState());
                    Frame();
                    InputSystem.QueueStateEvent(keyboard,new KeyboardState(Key.M));
                    Frame();
                    Assert.AreEqual(i == 0,modes.Map.Open);
                    Assert.IsTrue(SceneModeSwitch.IsPaused);
                }
            }
            finally
            {
                input.TearDown();
                modes.SetPaused(false);
            }
            yield return new ExitPlayMode();
        }

        [Test]
        public void NorthAndEastProjectToTheExpectedScreenEdges()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device");
            var shader = Resources.Load<Shader>("CityMap");
            var mat = new Material(shader);
            var image = new Texture2D(256,256,TextureFormat.RGBA32,false);
            var target = RenderTexture.GetTemporary(256,256,0);
            var old = RenderTexture.active;
            GL.PushMatrix();
            try
            {
                RenderTexture.active = target;
                GL.LoadPixelMatrix(0,256,256,0);
                mat.SetVector("_View",new Vector4(0,0,100,500));
                mat.SetVector("_Player",new Vector4(0,0,0,0));
                mat.SetVector("_Pin",new Vector4(0,50,1,0));
                for (int i = 0; i < 2; i++)
                {
                    mat.SetVector("_Axes",new Vector4(1-i,i,256,1));
                    Graphics.DrawTexture(new Rect(0,0,256,256),Texture2D.blackTexture,mat);
                    image.ReadPixels(new Rect(0,0,256,256),0,0);
                    var pin = image.GetPixel(134-64*i,192-64*i);
                    Assert.Greater(pin.r,.8f);
                    Assert.Less(pin.b,.5f);
                    Assert.Greater(image.GetPixel(128,133).b,.8f);
                }
            }
            finally
            {
                GL.PopMatrix();
                RenderTexture.active = old;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(mat);
                Object.DestroyImmediate(image);
            }
        }

        [Test]
        public void ShaderIsAvailableToPlayer()
        {
            var shader = Resources.Load<Shader>("CityMap");
            Assert.IsNotNull(shader);
            Assert.IsFalse(ShaderUtil.ShaderHasError(shader));
        }
    }
}
