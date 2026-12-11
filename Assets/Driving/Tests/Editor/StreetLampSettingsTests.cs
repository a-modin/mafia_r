using System;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Driving.Tests
{
    public class StreetLampSettingsTests
    {
        GameObject root;
        WorldAtmosphere world;
        GameObject[] posts;
        static readonly BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        [SetUp] public void Setup()
        {
            root = new GameObject("Lamp settings test");
            world = root.AddComponent<WorldAtmosphere>();
            posts = new GameObject[2];world.streetLights = new Light[2];
            for (int i=0;i<2;i++)
            {
                posts[i]=new GameObject("Post "+i);posts[i].transform.SetParent(root.transform);posts[i].transform.position=Vector3.right*(90+i*10);
                var light = new GameObject("Beam").AddComponent<Light>();light.transform.SetParent(posts[i].transform);world.streetLights[i]=light;
            }
            world.hour=0;world.ApplyLighting();
        }
        [TearDown] public void Cleanup() => Object.DestroyImmediate(root);
        object Settings(string colour, string condition)
        {
            var type=typeof(WorldAtmosphere).Assembly.GetType("Driving.StreetLampSettings");
            Assert.That(type,Is.Not.Null,"Individual lamp settings are missing.");
            var value=Activator.CreateInstance(type);
            foreach(var pair in new[]{("colour",colour),("condition",condition)})
            {
                var field=type.GetField(pair.Item1);field.SetValue(value,Enum.Parse(field.FieldType,pair.Item2));
            }
            return value;
        }
        void Apply(int i,string colour,string condition)
        {
            var value=Settings(colour,condition);
            var method=typeof(WorldAtmosphere).GetMethod("ApplyStreetLampSettings",Hidden);
            Assert.That(method,Is.Not.Null);method.Invoke(world,new[]{posts[i],value});
        }
        void Tick(float time) => typeof(WorldAtmosphere).GetMethod("UpdateStreetLights",Hidden).Invoke(world,new object[]{time});

        [TestCase("White")] [TestCase("Orange")]
        public void ColourEditsAffectOnlySelectedLamp(string colour)
        {
            Apply(1,"Orange","Working");Tick(0);
            var neighbour=world.streetLights[1].color;
            Apply(0,colour,"Working");Tick(0);
            var changed=world.streetLights[0].color;
            if(colour=="Orange") Assert.That(changed.r,Is.GreaterThan(changed.b*2));
            else Assert.That(changed.g,Is.GreaterThan(changed.r));
            Assert.That(world.streetLights[0].intensity,Is.EqualTo(colour=="White" ? 2.635f : 3.1f).Within(.001f));
            Assert.That(world.streetLights[1].color,Is.EqualTo(neighbour));
            Assert.That(world.streetLights[1].intensity,Is.EqualTo(3.1f).Within(.001f));
        }

        [TestCase("Working")] [TestCase("Broken")] [TestCase("Dim")]
        [TestCase("Cycling")] [TestCase("Flicker")]
        public void EachConditionDrivesRealLightOutput(string condition)
        {
            Apply(0,"White",condition);
            float lo=float.MaxValue,hi=0;
            for(int i=0;i<=16000;i++)
            {
                Tick(i*.05f);float output=world.streetLights[0].intensity;lo=Mathf.Min(lo,output);hi=Mathf.Max(hi,output);
            }
            switch(condition)
            {
                case "Working":Assert.That(lo,Is.EqualTo(2.635f).Within(.001f));break;
                case "Broken":Assert.That(hi,Is.Zero);break;
                case "Dim":Assert.That(hi,Is.InRange(.7f,1.5f));Assert.That(lo,Is.EqualTo(hi));break;
                case "Cycling":Assert.That(lo,Is.Zero);Assert.That(hi,Is.EqualTo(2.635f).Within(.001f));break;
                case "Flicker":Assert.That(lo,Is.EqualTo(.6324f).Within(.001f));Assert.That(hi,Is.EqualTo(2.635f).Within(.001f));break;
            }
        }

        [Test] public void AutomaticRestoresOriginalFaultAndDaylightStillSwitchesOffOverrides()
        {
            Tick(6);var old=world.streetLights.Select(l=>(l.intensity,l.color)).ToArray();
            Apply(0,"White","Working");Apply(0,"Automatic","Automatic");Tick(6);
            for(int i=0;i<2;i++) { Assert.That(world.streetLights[i].intensity,Is.EqualTo(old[i].intensity));Assert.That(world.streetLights[i].color,Is.EqualTo(old[i].color)); }
            Apply(0,"Orange","Working");world.hour=12;world.ApplyLighting();Tick(6);
            Assert.That(world.streetLights.All(l=>l.intensity==0),Is.True);
        }

        [Test] public void MaintainedKioskLampCanBeMadeDim()
        {
            posts[0].AddComponent<KioskStreetLamp>();
            typeof(WorldAtmosphere).GetMethod("ConfigureStreetLampFaults",Hidden).Invoke(world,null);
            Apply(0,"White","Dim");Tick(0);
            Assert.That(world.streetLights[0].intensity,Is.InRange(.7f,1.5f),"Kiosk posts have no generated ageing parameters.");
        }

        [Test] public void SettingsSurviveJsonAndReturnIndependentSnapshots()
        {
            Apply(0,"Orange","Flicker");
            var capture=typeof(WorldAtmosphere).GetMethod("CaptureStreetLampSettings",Hidden);
            Assert.That(capture,Is.Not.Null);
            var snapshot=capture.Invoke(world,new object[]{posts[0]});
            var json=JsonUtility.ToJson(snapshot);StringAssert.Contains("colour",json);StringAssert.Contains("condition",json);
            var restored=JsonUtility.FromJson(json,snapshot.GetType());
            var apply=typeof(WorldAtmosphere).GetMethod("ApplyStreetLampSettings",Hidden);
            apply.Invoke(world,new[]{posts[1],restored});Tick(2);
            Assert.That(world.streetLights[1].color,Is.EqualTo(world.streetLights[0].color));
            Apply(0,"White","Broken");
            Assert.That(JsonUtility.ToJson(snapshot),Is.EqualTo(json),"Undo/clipboard snapshot must not mutate with the live lamp.");
            apply.Invoke(world,new[]{posts[0],snapshot});
            Assert.That(JsonUtility.ToJson(capture.Invoke(world,new object[]{posts[0]})),Is.EqualTo(json));
        }

        [Test] public void PlacementEditorCopiesPersistsAndUndoesLampChoices()
        {
            const string key="DrivingPlayground.PlacedObjects.v1";
            bool existed=PlayerPrefs.HasKey(key);string previous=PlayerPrefs.GetString(key);
            var host=new GameObject("Placement settings test");
            try
            {
                var editor=host.AddComponent<CourtyardObjectEditor>();editor.enabled=false;
                var type=typeof(CourtyardObjectEditor);
                type.GetField("weather",Hidden).SetValue(editor,world);
                var itemType=type.GetNestedType("Item",BindingFlags.NonPublic);
                var item=Activator.CreateInstance(itemType,true);
                itemType.GetField("model").SetValue(item,6);
                itemType.GetField("original").SetValue(item,"lamp:settings-test");
                var placed=type.GetMethod("Track",Hidden).Invoke(editor,new[]{posts[0],item,null});
                type.GetField("selected",Hidden).SetValue(editor,placed);
                Apply(0,"White","Working");
                type.GetMethod("RememberSettings",Hidden).Invoke(editor,new[]{placed});
                itemType.GetField("lamp").SetValue(item,Settings("Orange","Flicker"));
                type.GetMethod("ApplySettings",Hidden).Invoke(editor,new[]{placed});
                type.GetMethod("CopySelected",Hidden).Invoke(editor,null);
                var clipboard=type.GetField("clipboard",Hidden).GetValue(editor);
                var lampJson=JsonUtility.ToJson(itemType.GetField("lamp").GetValue(clipboard));
                Assert.That(lampJson,Is.EqualTo(JsonUtility.ToJson(Settings("Orange","Flicker"))));
                var layout=type.GetMethod("CaptureLayout",Hidden).Invoke(editor,null);
                var layoutJson=JsonUtility.ToJson(layout);
                var restored=JsonUtility.FromJson(layoutJson,layout.GetType());
                Assert.That(JsonUtility.ToJson(restored),Is.EqualTo(layoutJson),"Layout JSON retains individual choices.");
                Assert.That((bool)type.GetMethod("UndoLastEdit",Hidden).Invoke(editor,null),Is.True);
                var capture=typeof(WorldAtmosphere).GetMethod("CaptureStreetLampSettings",Hidden);
                Assert.That(JsonUtility.ToJson(capture.Invoke(world,new object[]{posts[0]})),Is.EqualTo(JsonUtility.ToJson(Settings("White","Working"))));
                Assert.That(JsonUtility.ToJson(itemType.GetField("lamp").GetValue(clipboard)),Is.EqualTo(lampJson),"Undo does not change clipboard settings.");
            }
            finally
            {
                Object.DestroyImmediate(host);
                if(existed)PlayerPrefs.SetString(key,previous);else PlayerPrefs.DeleteKey(key);
                PlayerPrefs.Save();
            }
        }
    }
}
