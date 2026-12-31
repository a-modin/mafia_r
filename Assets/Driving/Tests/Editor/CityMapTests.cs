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
        public void MapTracksCameraOnFootCarWhileDrivingAndNorthWhenOpen()
        {
            foreach (float pitch in new[] { 0f, 60f, 90f })
            {
                var right = Quaternion.Euler(pitch,125,0) * Vector3.right;
                Assert.AreEqual(125,CityMap.MapAngle(false,false,35,right),.001f);
                Assert.AreEqual(35,CityMap.MapAngle(false,true,35,right));
                Assert.Zero(CityMap.MapAngle(true,false,35,right));
                Assert.Zero(CityMap.MapAngle(true,true,35,right));
            }
        }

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

        [Test]
        public void RouteFollowsRoadsAndReroutesWithoutCrossingPaths()
        {
            var raster = new CityAtlas.Raster();
            raster.Draw(new CityAtlas(new StreetPlan { items = {
                new Street(Feature.Road,new(-80,0),new(60,0)),
                new Street(Feature.Road,new(40,-60),new(40,80)) { width = 4 },
                new Street(Feature.Path,new(-80,0),new(-80,80)),
                new Street(Feature.Road,new(-80,80),new(-40,80))
            } }));
            var route = new CityRoute(raster);
            var pin = new Vector2(48,85);
            try
            {
                Assert.True(route.Trace(new(-70,0),pin));
                float beforeTurn = route.RemainingMetres(new(-70,0));
                Assert.That(beforeTurn,Is.InRange(185f,205f));
                Assert.That(beforeTurn-route.RemainingMetres(new(-68,0)),Is.EqualTo(2).Within(.5f));
                route.Paint();
                float At(float x,float y) => route.Overlay.GetPixelBilinear(.5f+x/1000,.5f+y/1000).r;
                Assert.Greater(At(0,0),.7f);
                Assert.Greater(At(40,50),.7f);
                Assert.Zero(At(-15,40));
                Assert.True(route.Trace(new(40,-50),pin));
                Assert.That(route.RemainingMetres(new(40,-50)),Is.InRange(135f,145f));
                route.Paint();
                Assert.Zero(At(0,0));
                Assert.Greater(At(40,-30),.7f);
                Assert.True(route.Trace(new(45,81),pin));
                Assert.AreEqual(5,route.RemainingMetres(new(45,81)));
                Assert.AreEqual(0,route.RemainingMetres(pin));
                Assert.False(route.Trace(new(-70,80),pin));
            }
            finally { Object.DestroyImmediate(route.Overlay); }
        }

        [Test]
        public void CityGoalSurvivesLayoutRoundTripRemovalAndUndo()
        {
            var host = new GameObject("City goal test");
            try
            {
                var editor = host.AddComponent<CourtyardObjectEditor>();
                const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.NonPublic;
                var type = typeof(CourtyardObjectEditor);
                // Keep the test isolated from the player's actual city.
                type.GetField("cityReadFailed",flags).SetValue(editor,true);
                Vector3? RoundTrip()
                {
                    var layout = type.GetMethod("CaptureLayout",flags).Invoke(editor,null);
                    var copy = JsonUtility.FromJson(JsonUtility.ToJson(layout),layout.GetType());
                    Assert.AreEqual(editor.DestinationSize,layout.GetType().GetField("destinationSize").GetValue(copy));
                    return (Vector3?)layout.GetType().GetProperty("Destination").GetValue(copy);
                }
                Assert.IsNull(RoundTrip());
                var point = new Vector3(425,0,410);
                Assert.AreEqual(MarkerSize.Medium,editor.DestinationSize);
                editor.SetDestinationSize(MarkerSize.Large);
                editor.SetDestination(point);
                Assert.AreEqual(point,RoundTrip());
                editor.SetDestinationSize(MarkerSize.Small);
                Assert.AreEqual(point,RoundTrip());
                type.GetMethod("UndoLastEdit",flags).Invoke(editor,null);
                Assert.AreEqual(MarkerSize.Large,editor.DestinationSize);
                Assert.AreEqual(point,RoundTrip());
                editor.SetDestination(null);
                Assert.IsNull(RoundTrip());
                type.GetMethod("UndoLastEdit",flags).Invoke(editor,null);
                Assert.AreEqual(point,RoundTrip());
            }
            finally { Object.DestroyImmediate(host); }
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
                foreach (int i in new[] { 0, 2, 1 })
                {
                    var button = CityMap.SizeButton(i).center;
                    button.y = Screen.height-button.y;
                    InputSystem.QueueStateEvent(mouse,new MouseState { position = button });
                    Frame();
                    InputSystem.QueueStateEvent(mouse,new MouseState { position = button, buttons = 1 });
                    Frame();
                    Assert.AreEqual(CityDestinationMarker.Sizes[i],modes.Map.Size);
                    Assert.AreEqual(Vector2.zero,modes.Map.Destination);
                }
                InputSystem.QueueStateEvent(mouse,new MouseState { position = centre, buttons = 2 });
                Frame();
                Assert.IsNull(modes.Map.Destination);
                Assert.IsFalse(modes.Map.HasRoute);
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
            Texture2D overlay = null;
            var old = RenderTexture.active;
            GL.PushMatrix();
            try
            {
                RenderTexture.active = target;
                GL.LoadPixelMatrix(0,256,256,0);
                mat.SetVector("_View",new Vector4(0,0,100,500));
                mat.SetVector("_Player",new Vector4(0,0,0,0));
                var raster = new CityAtlas.Raster();
                raster.Draw(new CityAtlas(new StreetPlan { items = { new Street(Feature.Road,new(0,0),new(0,50)) } }));
                var route = new CityRoute(raster);
                Assert.True(route.Trace(Vector2.zero,new(0,50)));
                route.Paint();
                overlay = route.Overlay;
                mat.SetTexture("_Route",overlay);
                mat.SetVector("_Ends",new Vector4(0,0,0,50));
                mat.SetVector("_Pin",new Vector4(0,50,1,1));
                for (int i = 0; i < 2; i++)
                {
                    mat.SetVector("_Axes",new Vector4(1-i,i,256,1));
                    Graphics.DrawTexture(new Rect(0,0,256,256),Texture2D.blackTexture,mat);
                    image.ReadPixels(new Rect(0,0,256,256),0,0);
                    // The N moves from the top edge to the left but stays upright.
                    int nx = 128-112*i, ny = 240-112*i;
                    Assert.Greater(image.GetPixel(nx+3,ny+3).b,.8f);
                    Assert.Less(image.GetPixel(nx,ny+4).b,.3f);
                    var line = image.GetPixel(128-32*i,160-32*i);
                    Assert.Greater(line.r,.8f);
                    Assert.Less(line.b,.5f);
                    var pin = image.GetPixel(134-64*i,192-64*i);
                    Assert.Greater(pin.r,.8f);
                    Assert.Less(pin.b,.5f);
                    Assert.Greater(image.GetPixel(128,133).b,.8f);
                }
                mat.SetVector("_Player",new Vector4(0,0,0,1));
                mat.SetVector("_Axes",new Vector4(1,0,256,1));
                Graphics.DrawTexture(new Rect(0,0,256,256),Texture2D.blackTexture,mat);
                image.ReadPixels(new Rect(0,0,256,256),0,0);
                Assert.Less(image.GetPixel(131,243).b,.3f);
            }
            finally
            {
                GL.PopMatrix();
                RenderTexture.active = old;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(overlay);
                Object.DestroyImmediate(mat);
                Object.DestroyImmediate(image);
            }
        }

        [Test]
        public void DestinationGlowsFromAboveAndFromStreetLevel()
        {
            var shader = Resources.Load<Shader>("CityDestination");
            Assert.IsNotNull(shader);
            Assert.IsFalse(ShaderUtil.ShaderHasError(shader));
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
                Assert.Ignore("Needs a graphics device");
            var mesh = CityDestinationMarker.CreateMesh();
            var material = new Material(shader);
            var camera = new GameObject("Marker test").AddComponent<Camera>();
            var target = RenderTexture.GetTemporary(256,256,24);
            var image = new Texture2D(256,256,TextureFormat.RGBA32,false);
            var old = RenderTexture.active;
            try
            {
                camera.enabled = false;
                camera.orthographic = true;
                camera.orthographicSize = 4;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = Color.black;
                camera.targetTexture = target;
                var origin = new Vector3(1000,1000,1000);
                camera.aspect = 1;
                Assert.AreEqual(5,CityDestinationMarker.Height);
                foreach (var (size,diameter) in new[] { (MarkerSize.Small,1), (MarkerSize.Medium,3), (MarkerSize.Large,5) })
                foreach (float pitch in new[] { 0f, 30f, 90f })
                {
                    camera.transform.rotation = Quaternion.Euler(pitch,0,0);
                    camera.transform.position = origin - camera.transform.forward*10;
                    CityDestinationMarker.Draw(camera,mesh,material,origin,size);
                    camera.Render();
                    RenderTexture.active = target;
                    image.ReadPixels(new Rect(0,0,256,256),0,0);
                    var yellow = pitch == 0 ? image.GetPixel(128,154) : image.GetPixel(128+diameter*16-1,128);
                    Assert.Greater(yellow.r,.25f,$"{size} at pitch {pitch}");
                    Assert.Greater(yellow.g,yellow.b*2);
                    Assert.Less(image.GetPixel(12,128).r,.02f);
                }
            }
            finally
            {
                RenderTexture.active = old;
                camera.targetTexture = null;
                RenderTexture.ReleaseTemporary(target);
                Object.DestroyImmediate(camera.gameObject);
                Object.DestroyImmediate(image);
                Object.DestroyImmediate(material);
                Object.DestroyImmediate(mesh);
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
