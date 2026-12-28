// Run after RinkGoals in the isolated editor project with Driving.Runtime available.
using UnityEditor;
using UnityEngine;
using System.Collections.Generic;
using System.IO;
using Driving;

public static class RinkLights
{
    const string Dir="Assets/Driving/Models/Hockey/";
    const string Path=Dir+"Hockey Rink.prefab";
    static Material Material(string name,Color color)
    {
        var m=new Material(Shader.Find("Standard")){color=color};
        m.SetFloat("_Glossiness",.28f);
        AssetDatabase.CreateAsset(m,Dir+name+".mat");
        return m;
    }

    static GameObject Build()
    {
        var post=new GameObject("Rink Floodlights");
        var steel=Material("Lamp Steel",new Color(.23f,.25f,.245f));
        var glass=Material("Lamp Glass",new Color(.54f,.52f,.45f));
        glass.EnableKeyword("_EMISSION");
        glass.SetColor("_EmissionColor",new Color(2,1.48f,.8f));
        glass.globalIlluminationFlags=MaterialGlobalIlluminationFlags.None;
        EditorUtility.SetDirty(glass);
        var parts=new List<CombineInstance>();
        void Part(Vector3 p,Vector3 scale,Quaternion q,bool round=true)
        {
            if(round) scale.y*=.5f;
            parts.Add(new CombineInstance{mesh=Resources.GetBuiltinResource<Mesh>(round?"Cylinder.fbx":"Cube.fbx"),
                transform=Matrix4x4.TRS(p,q,scale)});
        }
        void Pole(float y,float height,float width) =>
            Part(Vector3.up*y,new Vector3(width,height,width),Quaternion.identity);
        Pole(3.55f,7.1f,.14f);
        Pole(.56f,1.12f,.205f);
        Pole(.07f,.14f,.29f);
        foreach(var y in new[]{.21f,1.1f,3.8f,6.85f,7.07f}) Pole(y,.055f,y<1.2f?.226f:.165f);
        Part(Vector3.up*7,new Vector3(1.72f,.09f,.09f),Quaternion.identity,false);
        Part(new Vector3(0,1.44f,-.1f),new Vector3(.195f,.33f,.13f),Quaternion.identity,false);
        var collision=post.AddComponent<CapsuleCollider>();
        collision.center=Vector3.up*3.55f;
        collision.radius=.105f;
        collision.height=7.1f;
        var controller=post.AddComponent<RinkFloodlights>();
        var lamps=new List<Light>();
        var lenses=new List<Renderer>();
        foreach(int s in new[]{-1,1})
        {
            var pivot=new Vector3(s*.485f,7.47f,0);
            var q=Quaternion.LookRotation(new Vector3(s*6.1f,-7.47f,7.1f));
            var axis=q*Quaternion.Euler(90,0,0);
            void Drum(float z,float width,float depth) =>
                Part(pivot+q*Vector3.forward*z,new Vector3(width,depth,width),axis);
            Drum(-.045f,.55f,.39f);
            Drum(-.25f,.41f,.09f);
            Drum(-.34f,.23f,.12f);
            Drum(.14f,.61f,.07f);
            for(int i=0;i<4;i++) Drum(-.2f+i*.045f,.577f,.014f);
            for(int i=-1;i<=1;i+=2)
            {
                Part(pivot+new Vector3(i*.305f,-.21f,0),new Vector3(.038f,.47f,.064f),Quaternion.identity,false);
                Part(pivot+Vector3.right*(i*.30f),new Vector3(.10f,.10f,.10f),Quaternion.Euler(0,0,90));
            }
            var lens=GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Object.DestroyImmediate(lens.GetComponent<Collider>());
            lens.name="Lens";
            lens.transform.SetParent(post.transform,false);
            lens.transform.localPosition=pivot+q*Vector3.forward*.178f;
            lens.transform.localRotation=axis;
            lens.transform.localScale=new Vector3(.515f,.005f,.515f);
            var renderer=lens.GetComponent<Renderer>();
            renderer.sharedMaterial=glass;
            lenses.Add(renderer);
            var beam=new GameObject("Floodlight").AddComponent<Light>();
            beam.transform.SetParent(post.transform,false);
            beam.transform.localPosition=pivot+q*Vector3.forward*.21f;
            beam.transform.localRotation=q;
            beam.type=LightType.Spot;
            beam.spotAngle=88;
            beam.innerSpotAngle=35;
            beam.range=21;
            beam.intensity=controller.intensity;
            beam.color=new Color(1,.795f,.535f);
            beam.renderMode=LightRenderMode.ForcePixel;
            beam.shadows=LightShadows.None;
            lamps.Add(beam);
        }
        controller.lamps=lamps.ToArray();
        controller.lenses=lenses.ToArray();
        var mesh=new Mesh{name="Floodlight Pole"};
        mesh.CombineMeshes(parts.ToArray());
        AssetDatabase.CreateAsset(mesh,Dir+"Floodlight Pole.asset");
        post.AddComponent<MeshFilter>().sharedMesh=mesh;
        post.AddComponent<MeshRenderer>().sharedMaterial=steel;
        AssetDatabase.SaveAssets();
        var prefab=PrefabUtility.SaveAsPrefabAsset(post,Dir+"Rink Floodlights.prefab");
        Object.DestroyImmediate(post);
        return prefab;
    }

    public static void Run()
    {
        var post=Build();
        var root=PrefabUtility.LoadPrefabContents(Path);
        foreach(var old in root.GetComponentsInChildren<RinkFloodlights>()) Object.DestroyImmediate(old.gameObject);
        foreach(int x in new[]{-9,9})
        foreach(int z in new[]{-1,1})
        {
            var p=(GameObject)PrefabUtility.InstantiatePrefab(post,root.transform);
            p.transform.localPosition=new Vector3(x,0,z*10.15f);
            p.transform.localRotation=Quaternion.Euler(0,z>0?180:0,0);
        }
        PrefabUtility.SaveAsPrefabAsset(root,Path);
        PrefabUtility.UnloadPrefabContents(root);
        var rink=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Path));
        if(rink.GetComponentsInChildren<Light>().Length!=8 || !rink.transform.Find("Gate") ||
            rink.transform.childCount!=56) throw new System.Exception("Rink contents");
        foreach(var pole in rink.GetComponentsInChildren<RinkFloodlights>())
        {
            foreach(var lamp in pole.lamps)
            {
                var t=lamp.transform;
                var aim=t.position-t.forward*(t.position.y/t.forward.y);
                if(Mathf.Abs(aim.x)>17 || Mathf.Abs(aim.z)>4) throw new System.Exception("Beam aim");
            }
            pole.SetLevel(0f);
            if(pole.lamps[0].enabled) throw new System.Exception("Switch off");
            pole.SetLevel(1f);
            if(!pole.lamps[1].enabled) throw new System.Exception("Switch on");
        }
        Debug.Log("Rink floodlights OK");
        var cam=new GameObject().AddComponent<Camera>();
        cam.orthographic=true;
        cam.clearFlags=CameraClearFlags.SolidColor;
        cam.backgroundColor=new Color(.64f,.69f,.74f);
        var light=new GameObject().AddComponent<Light>();
        light.type=LightType.Directional;
        light.intensity=.7f;
        light.transform.rotation=Quaternion.LookRotation(new Vector3(.55f,-.8f,.55f));
        var target=new RenderTexture(2000,1050,24){antiAliasing=4};
        cam.targetTexture=target;
        void Save(string name,float size,Vector3 position,Vector3 look)
        {
            cam.orthographicSize=size;
            cam.transform.position=position;
            cam.transform.LookAt(look);
            cam.Render();
            RenderTexture.active=target;
            var img=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
            img.ReadPixels(new Rect(0,0,target.width,target.height),0,0);
            File.WriteAllBytes(name+".png",img.EncodeToPNG());
        }
        Save("Rink",13.5f,new Vector3(14,32,-45),Vector3.up*3);
        var ground=GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.transform.localScale=Vector3.one*12;
        var snow=new Material(Shader.Find("Standard")){color=new Color(.8f,.83f,.89f)};
        snow.SetFloat("_Glossiness",.04f);
        ground.GetComponent<Renderer>().sharedMaterial=snow;
        RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight=new Color(.11f,.15f,.25f);
        light.color=new Color(.5f,.64f,1);
        light.intensity=.23f;
        Save("Rink Evening",12.5f,new Vector3(13,25,-45),Vector3.up*3);
        Save("Lamps",1.1f,new Vector3(6,5,4),new Vector3(9,7.22f,10.15f));
    }
}
