using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Driving.Editor
{
    [InitializeOnLoad]
    public static class StreetLightShadowValidation
    {
        const string Folder="Artifacts/StreetLightShadows/";
        static StreetLightShadowValidation() => EditorApplication.update+=Poll;
        static void Poll()
        {
            if(EditorApplication.isCompiling || EditorApplication.isUpdating || !EditorApplication.isPlaying || !File.Exists(Folder+"validate.request")) return;
            File.Delete(Folder+"validate.request");
            GameObject fixture=null, lamps=null;
            try
            {
                fixture=new GameObject("Shadow validation fixture"); fixture.SetActive(false);
                var atmosphere=fixture.AddComponent<WorldAtmosphere>();
                var camera=fixture.AddComponent<Camera>();
                var follow=fixture.AddComponent<TopDownCamera>();
                follow.target=fixture.transform; atmosphere.follow=follow;
                var shadows=fixture.AddComponent<StreetLightShadows>();
                lamps=new GameObject("Shadow validation lights");
                var lights=new Light[4];
                for(int i=0;i<4;i++)
                {
                    lights[i]=new GameObject("Fixture lamp "+i).AddComponent<Light>();
                    lights[i].transform.SetParent(lamps.transform); lights[i].transform.position=new Vector3(i==3?100:5+i*5,6,0);
                    lights[i].intensity=3;
                }
                atmosphere.streetLights=lights; shadows.Refresh();
                Require(shadows.ActiveLights==4,"All lit lamps must cast shadows, including the distant lamp");
                foreach(var light in lights) Require(light.shadows==LightShadows.Soft,"Every lit lamp must use soft shadows");
                fixture.transform.position=new Vector3(150,0,0); shadows.Refresh();
                Require(shadows.ActiveLights==4,"Moving the player must not remove distant shadows");
                atmosphere.follow=null; shadows.Refresh();
                Require(shadows.ActiveLights==4,"Shadows must not require a camera target");
                shadows.SetEnabled(false);
                foreach(var light in lights) Require(light.shadows==LightShadows.None,"Toggle must remove all shadow maps");
                foreach(var light in lights) light.intensity=0;
                shadows.SetEnabled(true); Require(shadows.ActiveLights==0,"Daylight must not allocate shadows");
                File.WriteAllText(Folder+"validation.txt","PASS: all four lamps including distant; target movement keeps all shadows; no camera target required; toggle off; unlit lamps excluded.\n");
            }
            catch(Exception ex) { File.WriteAllText(Folder+"validation.txt","FAIL: "+ex); Debug.LogException(ex); }
            finally
            {
                if(fixture) UnityEngine.Object.DestroyImmediate(fixture);
                if(lamps) UnityEngine.Object.DestroyImmediate(lamps);
            }
            var world=UnityEngine.Object.FindFirstObjectByType<WorldAtmosphere>();
            if(world)
            {
                var shadows=world.GetComponent<StreetLightShadows>();
                if(!shadows) shadows=world.gameObject.AddComponent<StreetLightShadows>();
                shadows.SetEnabled(true);
            }
        }
        static void Require(bool condition,string message) { if(!condition) throw new Exception(message); }
    }
}
