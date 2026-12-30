using System;
using System.Reflection;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using Driving.Editor;
using Object=UnityEngine.Object;
namespace Driving.Tests
{
    public class SignalsAndWindowsTests
    {
        SimulationMode mode;
        static readonly MethodInfo Tick=typeof(VehicleController).GetMethod("FixedUpdate",BindingFlags.NonPublic|BindingFlags.Instance);
        [SetUp] public void Setup() { mode=Physics.simulationMode; Physics.simulationMode=SimulationMode.Script; }
        [TearDown] public void Cleanup() { EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single); Physics.simulationMode=mode; }
        static Type SignalType()
        {
            var type=typeof(TrafficDriver).Assembly.GetType("Driving.TrafficSignal");
            Assert.That(type,Is.Not.Null,"Intersections need a working signal controller"); return type;
        }
        static void BuildIntersections()
        {
            DrivingSceneBuilder.Build();
            // The playground no longer includes the old three junctions by default.
            TrafficSignalBuilder.Create();
        }

        [Test] public void SomeApartmentWindowsGlowAtNightAndTurnOffInDaylight()
        {
            // The workshop houses use ApartmentLights. Exercise the legacy
            // renderer bindings with the brick prefab that still owns them.
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var district = new GameObject("Khrushchevka courtyard").transform;
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Driving/Models/BrickKhrushchevka/Brick Khrushchevka.prefab");
            for (int i = 0; i < 7; i++)
                Object.Instantiate(prefab, Vector3.right * (50 * i), Quaternion.identity, district);
            var camera = new GameObject("View", typeof(Camera)).AddComponent<TopDownCamera>();
            camera.target = district;
            AtmosphereBuilder.Create(new GameObject("Sun").AddComponent<Light>(), camera, Array.Empty<VehicleController>());
            var world=Object.FindFirstObjectByType<WorldAtmosphere>();
            var field=typeof(WorldAtmosphere).GetField("nightWindows"); Assert.That(field,Is.Not.Null);
            var windows=(Renderer[])field.GetValue(world); Assert.That(windows.Length,Is.GreaterThanOrEqualTo(14));
            var block=new MaterialPropertyBlock(); world.hour=0; world.ApplyLighting();
            foreach(var window in windows)
            {
                window.GetPropertyBlock(block);
                Assert.That(block.GetColor("_EmissionColor").maxColorComponent,Is.GreaterThan(1));
                Assert.That(window.sharedMaterial.IsKeywordEnabled("_EMISSION"),Is.True);
                Assert.That(window.GetComponent<MeshFilter>().sharedMesh.vertexCount,Is.LessThan(120*24),"Only selected apartments should glow");
            }
            world.hour=12; world.ApplyLighting();
            foreach(var window in windows) { window.GetPropertyBlock(block); Assert.That(block.GetColor("_EmissionColor").maxColorComponent,Is.Zero); }
        }
        [Test] public void SignalAlternatesDirectionsWithAmberAndAllRedClearance()
        {
            BuildIntersections(); var type=SignalType();
            var signals=Object.FindObjectsByType(type,FindObjectsSortMode.None); Assert.That(signals.Length,Is.GreaterThanOrEqualTo(3));
            var set=type.GetMethod("SetCycleTime"); var state=type.GetMethod("SignalFor");
            foreach(var signal in signals)
            {
                set.Invoke(signal,new object[]{0f});
                Assert.That(state.Invoke(signal,new object[]{true}).ToString(),Is.EqualTo("Green"));
                Assert.That(state.Invoke(signal,new object[]{false}).ToString(),Is.EqualTo("Red"));
                set.Invoke(signal,new object[]{14.5f}); Assert.That(state.Invoke(signal,new object[]{true}).ToString(),Is.EqualTo("Amber"));
                set.Invoke(signal,new object[]{17.5f});
                Assert.That(state.Invoke(signal,new object[]{true}).ToString(),Is.EqualTo("Red"));
                Assert.That(state.Invoke(signal,new object[]{false}).ToString(),Is.EqualTo("Red"));
                set.Invoke(signal,new object[]{18.5f}); Assert.That(state.Invoke(signal,new object[]{false}).ToString(),Is.EqualTo("Green"));
            }
        }
        [TestCase(90,45,0)]
        [TestCase(0,-90,90)]
        [TestCase(-45,-90,180)]
        public void CityCarBrakesBeforeRedWaitsAndResumesOnGreen(float x,float z,float angle)
        {
            BuildIntersections(); var type=SignalType();
            foreach(var ai in Object.FindObjectsByType<TrafficDriver>(FindObjectsSortMode.None)) ai.gameObject.SetActive(false);
            var centre=new Vector3(x,0,z); var rotation=Quaternion.Euler(0,angle,0); var forward=rotation*Vector3.forward;
            var signal=Array.Find(Object.FindObjectsByType(type,FindObjectsSortMode.None),o=>Vector3.Distance(((Component)o).transform.position,centre)<1);
            Assert.That(signal,Is.Not.Null);
            type.GetMethod("SetCycleTime").Invoke(signal,new object[]{angle==90?0f:18.5f});
            var lane=centre+(rotation*Vector3.right)*(angle==180?0:4);
            var car=DrivingSceneBuilder.CreateHatchback(lane-forward*75+Vector3.up*0.8f); car.transform.rotation=rotation;
            var traffic=car.gameObject.AddComponent<TrafficDriver>(); traffic.vehicle=car; traffic.cruisingSpeed=70;
            traffic.waypoints=new[]{lane-forward*75,lane+forward*40,lane+forward*65};
            traffic.stopLines=Object.FindObjectsByType<TrafficStopLine>(FindObjectsSortMode.None);
            Physics.SyncTransforms();
            for(int i=0;i<150;i++) { Tick.Invoke(car,null); Physics.Simulate(0.02f); }
            car.body.linearVelocity=forward*(70f/3.6f);
            float furthest=-100;
            for(int i=0;i<750;i++) { traffic.DriveStep(); Tick.Invoke(car,null); Physics.Simulate(0.02f); furthest=Mathf.Max(furthest,Vector3.Dot(car.body.position-centre,forward)); }
            Assert.That(furthest,Is.LessThan(-13f-1.9f),"Front bumper must remain behind the stop line");
            Assert.That(car.SpeedKph,Is.LessThan(0.5f));
            Assert.That(Vector3.Dot(car.body.position-centre,forward),Is.GreaterThan(-20f),"Car should stop at the intersection, not far back");
            type.GetMethod("SetCycleTime").Invoke(signal,new object[]{angle==90?18.5f:0f});
            for(int i=0;i<300;i++) { traffic.DriveStep(); Tick.Invoke(car,null); Physics.Simulate(0.02f); }
            Assert.That(Vector3.Dot(car.body.position-centre,forward),Is.GreaterThan(3f),"Green must release the waiting car");
        }
        [Test] public void StoppedCarRechecksRedAfterCommittingToAmber()
        {
            BuildIntersections();
            foreach(var ai in Object.FindObjectsByType<TrafficDriver>(FindObjectsSortMode.None)) ai.gameObject.SetActive(false);
            var signal=Array.Find(Object.FindObjectsByType<TrafficSignal>(FindObjectsSortMode.None),s=>Mathf.Abs(s.transform.position.x-90)<1);
            var car=DrivingSceneBuilder.CreateHatchback(new Vector3(94,0.8f,23));
            var traffic=car.gameObject.AddComponent<TrafficDriver>(); traffic.vehicle=car; traffic.cruisingSpeed=60;
            traffic.waypoints=new[]{new Vector3(94,0,23),new Vector3(94,0,80),new Vector3(94,0,100)};
            traffic.stopLines=Object.FindObjectsByType<TrafficStopLine>(FindObjectsSortMode.None);
            Physics.SyncTransforms();
            for(int i=0;i<150;i++) { Tick.Invoke(car,null); Physics.Simulate(0.02f); }
            signal.SetCycleTime(14.5f); car.body.linearVelocity=Vector3.forward*6; traffic.DriveStep();
            // Reproduce a queue forcing the committed car to stand still before the line.
            car.body.linearVelocity=Vector3.zero; signal.SetCycleTime(18.5f);
            float furthest=car.body.position.z;
            for(int i=0;i<600;i++) { traffic.DriveStep(); Tick.Invoke(car,null); Physics.Simulate(0.02f); furthest=Mathf.Max(furthest,car.body.position.z); }
            Assert.That(furthest,Is.LessThan(30.1f)); Assert.That(car.SpeedKph,Is.LessThan(0.5f));
        }
        [Test] public void ActiveSignalLensIsVisibleFromTheGameCameraAngle()
        {
            if(SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null) Assert.Ignore("Requires GPU rendering");
            BuildIntersections();
            var signal=Array.Find(Object.FindObjectsByType<TrafficSignal>(FindObjectsSortMode.None),s=>Mathf.Abs(s.transform.position.x-90)<1);
            var camera=Object.FindFirstObjectByType<TopDownCamera>().GetComponent<Camera>();
            camera.orthographicSize=1.4f; camera.aspect=1; camera.transform.rotation=Quaternion.Euler(60,0,0);
            var rt=new RenderTexture(128,128,24,RenderTextureFormat.ARGBHalf); var pixels=new Texture2D(128,128,TextureFormat.RGBAFloat,false,true);
            var previous=RenderTexture.active; camera.targetTexture=rt;
            try
            {
                foreach(bool green in new[]{true,false})
                {
                    signal.SetCycleTime(green?0:18.5f);
                    camera.transform.position=signal.heads[0].lenses[green?2:0].transform.position-camera.transform.forward*8;
                    camera.Render(); RenderTexture.active=rt; pixels.ReadPixels(new Rect(0,0,128,128),0,0); pixels.Apply();
                    int bright=0;
                    foreach(var c in pixels.GetPixels()) if(green?(c.g>0.5f&&c.g>c.r*2&&c.g>c.b*2):(c.r>0.5f&&c.r>c.g*2&&c.r>c.b*2)) bright++;
                    Assert.That(bright,Is.GreaterThan(12),"The active "+(green?"green":"red")+" lens must not be hidden by its visor");
                }
            }
            finally { camera.targetTexture=null; RenderTexture.active=previous; Object.DestroyImmediate(rt); Object.DestroyImmediate(pixels); }
        }
    }
}
