using UnityEditor;
using UnityEngine;
using System.Collections.Generic;
using System.IO;

// Run after RinkBuilder in the same isolated Unity project.
public static class RinkGate
{
    const string Dir="Assets/Driving/Models/Hockey/";
    const string Path=Dir+"Hockey Rink.prefab";
    const float Angle=90;

    class Panel
    {
        readonly List<CombineInstance> boards=new(), hardware=new();
        readonly Mesh cube=Resources.GetBuiltinResource<Mesh>("Cube.fbx");

        public void Add(Vector3 center, Vector3 size, string type="wood", float angle=0)
        {
            var mesh=Object.Instantiate(cube);
            var vertices=mesh.vertices;
            var normals=mesh.normals;
            var uv=mesh.uv;
            for(int i=0;i<vertices.Length;i++)
            {
                var p=Vector3.Scale(vertices[i],size);
                float x=Mathf.Abs(normals[i].x)>.9f?p.z:p.x;
                float y=Mathf.Abs(normals[i].y)>.9f?p.z:p.y;
                float u=.49f+.40f*(center.x+x);
                float v=.38f+.36f*y;
                if(type=="plank" && normals[i].z>.9f) v=.79f+.405f*y;
                if(type=="cap") v=.09f+.6f*y;
                if(type=="rail") {u=.25f+.55f*center.y+.5f*y; v=.38f+.25f*x;}
                uv[i]=new Vector2(u,v);
            }
            mesh.uv=uv;
            (type=="iron"?hardware:boards).Add(new CombineInstance{
                mesh=mesh, transform=Matrix4x4.TRS(center,Quaternion.Euler(0,0,angle),size)});
        }

        public void Planks(float start, float bottom, float top, int count)
        {
            for(int i=0;i<count;i++)
            {
                float x=start+(i+.5f)*.12f;
                Add(new Vector3(x,(bottom+top)/2,0),new Vector3(.119f,top-bottom,.036f),"plank");
                foreach(float h in new[]{.115f,.825f})
                {
                    Add(new Vector3(x,h,.018f),new Vector3(.01f,.01f,.003f),"iron");
                    Add(new Vector3(x,h,-.058f),new Vector3(.012f,.012f,.004f),"iron");
                }
            }
            foreach(float h in new[]{.115f,.825f})
                Add(new Vector3(start+count*.06f,h,-.038f),new Vector3(count*.12f,.08f,.04f),"rail");
        }

        public void Finish(GameObject go,string name)
        {
            var wood=new Mesh();
            var metal=new Mesh();
            wood.CombineMeshes(boards.ToArray());
            metal.CombineMeshes(hardware.ToArray());
            var mesh=new Mesh {name=name};
            mesh.CombineMeshes(new[]{new CombineInstance{mesh=wood},new CombineInstance{mesh=metal}},false,false);
            mesh.RecalculateTangents();
            AssetDatabase.CreateAsset(mesh,Dir+name+".asset");
            go.AddComponent<MeshFilter>().sharedMesh=mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials=new[]{
                AssetDatabase.LoadAssetAtPath<Material>(Dir+"Paint.mat"),
                AssetDatabase.LoadAssetAtPath<Material>(Dir+"Iron.mat")};
        }
    }

    public static void Run()
    {
        var root=PrefabUtility.LoadPrefabContents(Path);
        int sections=root.transform.childCount;
        var entry=new GameObject("Gate");
        entry.transform.SetParent(root.transform,false);
        entry.transform.localPosition=new Vector3(0,0,-9);
        foreach(Transform t in root.transform)
            if(t!=entry.transform && Vector3.Distance(t.localPosition,entry.transform.localPosition)<.01f)
            { Object.DestroyImmediate(t.gameObject); break; }
        var frame=new Panel();
        frame.Planks(-1,0,.965f,6);
        frame.Add(new Vector3(-.64f,.9825f,-.02f),new Vector3(.72f,.035f,.095f),"cap");
        frame.Add(new Vector3(-.325f,.4825f,-.088f),new Vector3(.09f,.965f,.06f));
        frame.Add(new Vector3(1.055f,.48f,-.088f),new Vector3(.09f,.96f,.06f));
        var fixedBox=entry.AddComponent<BoxCollider>();
        fixedBox.center=new Vector3(-.64f,.5f,-.05f);
        fixedBox.size=new Vector3(.72f,1,.14f);
        var leaf=new GameObject("Gate Leaf");
        leaf.transform.SetParent(entry.transform,false);
        leaf.transform.localPosition=new Vector3(-.266f,0,-.134f);
        leaf.transform.localRotation=Quaternion.Euler(0,Angle,0);
        var door=new Panel();
        // Mesh origin sits on the hinge pin. Offset the panel back to the board plane.
        var face=new GameObject("Gate Boards");
        face.transform.SetParent(leaf.transform,false);
        face.transform.localPosition=new Vector3(.012f,0,.134f);
        door.Planks(0,.045f,.94f,10);
        door.Add(new Vector3(.60f,.47f,-.038f),new Vector3(1.235f,.074f,.04f),"rail",28);
        foreach(float y in new[]{.115f,.825f})
        {
            frame.Add(new Vector3(-.266f,y,-.134f),new Vector3(.029f,.117f,.029f),"iron");
            frame.Add(new Vector3(-.318f,y,-.125f),new Vector3(.105f,.048f,.014f),"iron");
            door.Add(new Vector3(.09f,y,-.064f),new Vector3(.18f,.047f,.012f),"iron");
            door.Add(new Vector3(.002f,y,-.1f),new Vector3(.028f,.046f,.075f),"iron");
        }
        frame.Finish(entry,"Gate Frame");
        door.Finish(face,"Gate Boards");
        var box=face.AddComponent<BoxCollider>();
        box.center=new Vector3(.60f,.4925f,-.02f);
        box.size=new Vector3(1.20f,.895f,.08f);
        if(root.transform.childCount!=sections) throw new System.Exception("Wrong section count");
        PrefabUtility.SaveAsPrefabAsset(root,Path);
        PrefabUtility.UnloadPrefabContents(root);
        var rink=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Path));
        Physics.SyncTransforms();
        if(Physics.CheckBox(new Vector3(.44f,.5f,-9.5f),new Vector3(.54f,.48f,1.6f)) ||
           !Physics.CheckSphere(new Vector3(-.5f,.5f,-9),.04f) ||
           !Physics.CheckSphere(rink.transform.Find("Gate/Gate Leaf/Gate Boards").TransformPoint(.60f,.5f,0),.04f))
            throw new System.Exception("Gate collision check failed");
        // Match the walking player in NewCourtyard. Check entry and exit off-centre too.
        foreach(float x in new[]{.30f,.44f,.58f})
        {
            var probe=new GameObject("Gate passage test");
            probe.transform.position=new Vector3(x,0,-11);
            var controller=probe.AddComponent<CharacterController>();
            controller.height=1.8f;
            controller.radius=.29f;
            controller.center=Vector3.up*.9f;
            Physics.SyncTransforms();
            foreach(int direction in new[]{1,-1})
            {
                var targetPosition=probe.transform.position+Vector3.forward*(direction*3);
                for(int i=0;i<60;i++) controller.Move(Vector3.forward*(direction*.05f));
                if(Vector3.Distance(probe.transform.position,targetPosition)>.01f)
                    throw new System.Exception("Blocked player at "+probe.transform.position);
            }
            Object.DestroyImmediate(probe);
        }
        Debug.Log("Gate passage OK");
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
        Save("Gate",1.04f,new Vector3(-3,2.4f,-13),new Vector3(.38f,.48f,-9.5f));
        Save("Rink",13.5f,new Vector3(14,32,-45),Vector3.up*3);
    }
}
