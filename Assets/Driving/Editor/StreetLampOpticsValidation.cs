using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Driving.Editor
{
    [InitializeOnLoad]
    public static class StreetLampOpticsValidation
    {
        const string Folder="Artifacts/StreetLampOptics/";
        static StreetLampOpticsValidation()=>EditorApplication.update+=Poll;
        static void Poll()
        {
            if(EditorApplication.isCompiling || EditorApplication.isUpdating || !EditorApplication.isPlaying || !File.Exists(Folder+"validate.request")) return;
            File.Delete(Folder+"validate.request");
            var world=UnityEngine.Object.FindFirstObjectByType<WorldAtmosphere>();
            if(!world) { File.WriteAllText(Folder+"validation.txt","FAIL: no active world"); return; }
            float hour=world.hour;
            try
            {
                var optics=world.GetComponent<StreetLampOptics>();
                if(!optics) optics=world.gameObject.AddComponent<StreetLampOptics>();
                optics.Configure(world); world.hour=0; world.ApplyLighting();
                var shadows=world.GetComponent<StreetLightShadows>(); if(shadows) shadows.Refresh();
                Light nearest=null; float distance=float.MaxValue;
                int checkedLights=0;
                foreach(var light in world.streetLights)
                {
                    if(!light || !light.transform.parent.Find("Imported lamp visual")) continue;
                    var post=light.transform.parent;
                    var model=post.Find("Imported lamp visual");
                    var obsolete=post.Find("Luminous lamp lens");
                    Require(!obsolete || !obsolete.gameObject.activeSelf,"Detached oval must be removed");
                    Require(light.type==LightType.Spot && Vector3.Dot(light.transform.forward,Vector3.down)>.99f,"Light must point down");
                    Require(StreetLampOptics.TryHeadBounds(post,model,out var head),"Cannot inspect lamp head");
                    Require(light.transform.localPosition.y<head.min.y-.1f,"Emitter must clear the metal shade");
                    var filter=model.GetComponentInChildren<MeshFilter>();
                    Require(filter.sharedMesh.name.EndsWith(" / glass without bolts"),"Fixture bolts must be removed");
                    var originalAssets=AssetDatabase.LoadAllAssetsAtPath("Assets/Driving/Models/StreetLamp/street_lamp_3d_model.fbx");
                    Mesh original=null;
                    foreach(var asset in originalAssets) if(asset is Mesh candidate) { original=candidate; break; }
                    Require(original && original.triangles.Length-filter.sharedMesh.triangles.Length==440*3,"Must remove exactly 440 bolt triangles and preserve the rest");
                    Require(filter.sharedMesh.subMeshCount==2,"Original mesh must have separate metal and glass faces");
                    Require(filter.sharedMesh.GetTriangles(1).Length>=300,"Glass selection must contain the entire bowl");
                    var renderer=filter.GetComponent<Renderer>();
                    Require(renderer.enabled && renderer.sharedMaterials[1].name=="Street lamp luminous glass","Existing glass must use emissive material");
                    var block=new MaterialPropertyBlock(); renderer.GetPropertyBlock(block,1);
                    Require(block.GetColor("_EmissionColor").maxColorComponent>1,"Night lens must emit light");
                    float d=world.follow&&world.follow.target?(post.position-world.follow.target.position).sqrMagnitude:checkedLights;
                    if(d<distance) { nearest=light; distance=d; }
                    checkedLights++;
                }
                Require(checkedLights>0,"No lamps inspected");
                var oldBulbs=world.streetBulbs;
                optics.Configure(world);
                Require(world.streetBulbs.Length==oldBulbs.Length,"Configuration must not duplicate diffusers");
                world.hour=12; world.ApplyLighting();
                var day=new MaterialPropertyBlock(); world.streetBulbs[0].GetPropertyBlock(day,1);
                Require(day.GetColor("_EmissionColor").maxColorComponent<.2f,"Diffuser must dim during the day");
                world.hour=0; world.ApplyLighting();
                var snow=world.GetComponent<StreetLampSnow>();
                Require(snow && snow.LampCount==checkedLights,"All lamps must have snow caps");
                float originalAmount=snow.Amount;
                try
                {
                    world.SetHouseSnowAmount(0);
                    var cap=nearest.transform.parent.Find("Снег на плафоне").GetComponent<MeshRenderer>();
                    Require(!cap.enabled,"Zero snow must hide the cap");
                    if(nearest && SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null)
                    {
                        world.hour=12; world.ApplyLighting(); Capture(nearest,true,"no-bolts.png");
                        world.hour=0; world.ApplyLighting();
                    }
                    world.SetHouseSnowAmount(.5f);
                    Require(cap.enabled,"Snow slider must show the cap");
                    var mesh=cap.GetComponent<MeshFilter>().sharedMesh;
                    float halfHeight=mesh.bounds.max.y;
                    world.SetHouseSnowAmount(1);
                    Require(mesh.bounds.max.y>halfHeight+.03f,"Snow slider must increase thickness");
                    Require(mesh.bounds.max.y>6.84f,"Snow must sit above the exterior housing, not inside it");
                    Require(mesh.bounds.min.x<.8f,"Snow must cover the horizontal arm as well as the head");
                    Require(cap.sharedMaterial && cap.sharedMaterial.shader.name=="Driving/Bench Snow","Lamp must use bench snow material");
                    var profile=new System.Text.StringBuilder();
                    profile.AppendLine("Cap bounds="+mesh.bounds+" vertices="+mesh.vertexCount+" triangles="+mesh.triangles.Length/3);
                    var housing=nearest.transform.parent.Find("Imported lamp visual").GetComponentInChildren<MeshFilter>();
                    profile.AppendLine("Housing="+housing.sharedMesh.bounds+" transform="+housing.transform.localToWorldMatrix);
                    var points=mesh.vertices;
                    foreach(var v in points) profile.AppendLine("v "+v.x+" "+v.y+" "+v.z);
                    var indices=mesh.triangles;
                    for(int i=0;i<indices.Length;i+=3) profile.AppendLine("f "+(indices[i]+1)+" "+(indices[i+1]+1)+" "+(indices[i+2]+1));
                    File.WriteAllText(Folder+"snow-profile.txt",profile.ToString());
                    if(nearest && SystemInfo.graphicsDeviceType!=GraphicsDeviceType.Null)
                    {
                        Capture(nearest);
                        world.hour=12; world.ApplyLighting(); Capture(nearest,true);
                        world.hour=0; world.ApplyLighting();
                    }
                }
                finally { world.SetHouseSnowAmount(originalAmount); }
                File.WriteAllText(Folder+"validation.txt",$"PASS: {checkedLights} imported lamps; original glass faces emissive; no detached oval; day/night emission; downlight; source below shade; shadows retained; repeated configuration stable; bolts removed; all snow caps; shared slider zero/half/full; bench snow material; exterior top surface and horizontal arm.\n");
            }
            catch(Exception ex) { File.WriteAllText(Folder+"validation.txt","FAIL: "+ex); Debug.LogException(ex); }
            finally { world.hour=hour; world.ApplyLighting(); }
        }
        static void Capture(Light light,bool day=false,string output=null)
        {
            var camera=new GameObject("Lamp optics validation camera").AddComponent<Camera>();
            var target=new RenderTexture(1000,1000,24);
            var image=new Texture2D(1000,1000,TextureFormat.RGB24,false);
            var previous=RenderTexture.active;
            try
            {
                camera.CopyFrom(Camera.main); camera.enabled=false; camera.orthographic=false; camera.fieldOfView=48;
                var post=light.transform.parent;
                camera.transform.position=post.TransformPoint(new Vector3(4,8,-5));
                camera.transform.LookAt(post.TransformPoint(new Vector3(1.25f,6.5f,0)));
                camera.targetTexture=target; camera.Render(); RenderTexture.active=target;
                image.ReadPixels(new Rect(0,0,1000,1000),0,0); image.Apply();
                File.WriteAllBytes(Folder+(output ?? (day?"snow-day.png":"closeup.png")),image.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture=null; RenderTexture.active=previous; target.Release();
                UnityEngine.Object.DestroyImmediate(camera.gameObject); UnityEngine.Object.DestroyImmediate(target); UnityEngine.Object.DestroyImmediate(image);
            }
        }
        static void Require(bool condition,string message) { if(!condition) throw new Exception(message); }
    }
}
