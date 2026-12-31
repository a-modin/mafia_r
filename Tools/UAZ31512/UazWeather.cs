// Editor-only generator. Run in a validation copy with UazImport.cs.
using System;
using System.Collections.Generic;
using System.Linq;
using Driving;
using UnityEditor;
using UnityEngine;
using static UnityEngine.Mathf;
using Object = UnityEngine.Object;

public static class UazWeather
{
    const string Dir = "Assets/Driving/Models/UAZ31512/";
    const string Folder = Dir + "Snow/";
    // The top-pivot blades sweep a tall, near-vertical pane. Project along it.
    static readonly Vector3 Projection = new(.92f, -.392f, -.72f);

    public static void Build()
    {
        string prefab = Dir + "UAZ31512Parked.prefab";
        using (var edit = new PrefabUtility.EditPrefabContentsScope(prefab))
            Apply(edit.prefabContentsRoot);
        AssetDatabase.SaveAssets();
        VehicleLodBuilder.Build();
    }

    static T Save<T>(T obj, string name) where T : Object
    {
        obj.name = name;
        string path = Folder + name + ".asset";
        var saved = AssetDatabase.LoadAssetAtPath<T>(path);
        if (!saved)
        {
            AssetDatabase.CreateAsset(obj, path);
            return obj;
        }
        EditorUtility.CopySerialized(obj, saved);
        Object.DestroyImmediate(obj);
        EditorUtility.SetDirty(saved);
        return saved;
    }

    // Sample the rubber strip's endpoints (wheels.py) through the actual clip.
    // 255 remains outside the swept area, 0..253 are first contact codes.
    static Texture2D Sweep(Transform model, AnimationClip clip)
    {
        const int w = 1024, h = 512;
        var pixels = new byte[w*h];
        Array.Fill(pixels, (byte)255);
        var arms = new[] {model.Find("Wiper_L"), model.Find("Wiper_R")};
        var rest = arms.Select(t => t.localRotation).ToArray();
        Vector3 Tip(float x, float y) => new(x,y,.625f-(y-1.301f)*192/451+.0137f*(1-Sqr(x/.703f)));
        Vector2 Project(Vector3 p) => new((.5f+.5f*p.x)*w, (Projection.x*p.y+Projection.y*p.z+Projection.z)*h);
        var a = new Vector3[2];
        var b = new Vector3[2];
        for (int i=0;i<2;i++)
        {
            float x = arms[i].localPosition.x;
            a[i] = Tip(x+.267f,1.359f)-arms[i].localPosition;
            b[i] = Tip(x+.050f,1.693f)-arms[i].localPosition;
        }
        for (int j=0;j<=253;j++)
        {
            clip.SampleAnimation(model.gameObject,clip.length*j/253f);
            for (int i=0;i<2;i++)
            {
                var arm=arms[i];
                var p=Project(arm.localPosition+arm.localRotation*a[i]);
                var q=Project(arm.localPosition+arm.localRotation*b[i]);
                int n=CeilToInt((q-p).magnitude*2);
                for (int k=0;k<=n;k++)
                {
                    var r=Vector2.Lerp(p,q,k/(float)n);
                    for (int y=(int)r.y-3;y<=(int)r.y+3;y++)
                    for (int x=(int)r.x-3;x<=(int)r.x+3;x++)
                        if (x>=0 && x<w && y>=0 && y<h && Sqr(x+.5f-r.x)+Sqr(y+.5f-r.y)<=7)
                            pixels[y*w+x]=(byte)Min(pixels[y*w+x],j);
                }
            }
        }
        for (int i=0;i<2;i++) arms[i].localRotation=rest[i];
        var tex = new Texture2D(w,h,TextureFormat.R8,false,true) {
            filterMode=FilterMode.Point, wrapMode=TextureWrapMode.Clamp
        };
        tex.SetPixelData(pixels,0);
        tex.Apply(false);
        return Save(tex,"Wiper contact");
    }

    static float Sqr(float x) => x*x;
    static float Ripple(Vector3 p) => .062f*Sin(9*p.x+3*p.z)+.037f*Cos(13*p.z-5*p.x)+.025f*Sin(21*p.z+17*p.x);

    // Keep shader noise fixed in car coordinates. UV2 and UV3 store the settled
    // surface and its normals, as expected by VehicleSnowCover.SettlingMesh.
    static Mesh Layer(Transform panel, Vector3[] basePts, Vector3[] full, List<int> indices, Vector2[] edge=null)
    {
        var car=panel.root;
        var local=panel.worldToLocalMatrix*car.localToWorldMatrix;
        var mesh=new Mesh {vertices=Array.ConvertAll(basePts,p=>local.MultiplyPoint3x4(p))};
        mesh.SetTriangles(indices,0);
        mesh.RecalculateNormals();
        mesh.SetUVs(2,mesh.vertices);
        mesh.SetUVs(3,mesh.normals);
        mesh.SetUVs(0,basePts);
        if (edge!=null) mesh.uv2=edge;
        mesh.vertices=Array.ConvertAll(full,p=>local.MultiplyPoint3x4(p));
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    // Sample the exterior sheet directly so the snow follows the crown, folded
    // bonnet and narrow fenders. No colliders or temporary scene geometry.
    static Mesh Drift(Transform panel,int cols,int rows,Vector2 centre,Vector2 half,
                      float depth,float minY,float round)
    {
        var src=panel.GetComponent<MeshFilter>().sharedMesh;
        var toCar=panel.root.worldToLocalMatrix*panel.localToWorldMatrix;
        var vertices=Array.ConvertAll(src.vertices,p=>toCar.MultiplyPoint3x4(p));
        var tris=src.triangles;
        var surface=new List<(Vector3 a,Vector3 b,Vector3 c,float d)>();
        for(int i=0;i<tris.Length;i+=3)
        {
            var a=vertices[tris[i]]; var b=vertices[tris[i+1]]; var c=vertices[tris[i+2]];
            float d=Vector3.Cross(b-a,c-a).y;
            if(d>1e-8f && Max(a.y,Max(b.y,c.y))>minY)surface.Add((a,b-a,c-a,d));
        }
        float Height(float x,float z)
        {
            float y=float.NegativeInfinity;
            foreach(var (a,b,c,d) in surface)
            {
                float u=((z-a.z)*c.x-(x-a.x)*c.z)/d;
                float v=(b.z*(x-a.x)-b.x*(z-a.z))/d;
                if(u>=-.0001f && v>=-.0001f && u+v<=1.0001f)y=Max(y,a.y+u*b.y+v*c.y);
            }
            return y;
        }
        var seat=new Vector3[(cols+1)*(rows+1)];
        var top=new Vector3[seat.Length];
        var faces=new List<int>();
        for(int j=0;j<=rows;j++)
        for(int i=0;i<=cols;i++)
        {
            int k=j*(cols+1)+i;
            float u=-Cos(PI*i/cols),v=-Cos(PI*j/rows);
            float x=centre.x+u*(half.x-round*Pow(Abs(v),10)*Pow(Abs(u),4));
            float z=centre.y+v*half.y;
            float y=Height(x,z);
            if(y<minY)throw new InvalidOperationException($"Off {panel.name} at {x},{z}: {y}");
            float edge=Min((1-Abs(u))*half.x,(1-Abs(v))*half.y);
            float blend=Sqrt(1-Sqr(1-Clamp01(edge/(depth*1.35f))));
            seat[k]=new Vector3(x,y+Lerp(-.003f,.004f,blend),z);
            float rise=depth*(1+Ripple(seat[k]))*blend;
            if(depth>.06f)rise*=Lerp(.21f,1,SmoothStep(0,1,InverseLerp(.08f,.23f,new Vector2(x,z+.177f).magnitude)));
            top[k]=seat[k]+Vector3.up*rise;
            if(i==0||j==0)continue;
            int a=k-cols-2;
            faces.Add(a);faces.Add(k-1);faces.Add(k);
            faces.Add(a);faces.Add(k);faces.Add(a+1);
        }
        return Layer(panel,seat,top,faces);
    }

    // Reuse only the outward triangles of the actual panes. The thin film lies
    // flush against the glass even as the thicker bank melts away above it.
    static Mesh Pane(Transform panel,Vector3 normal,float depth,bool side)
    {
        var src=panel.GetComponent<MeshFilter>().sharedMesh;
        var toCar=panel.root.worldToLocalMatrix*panel.localToWorldMatrix;
        var pts=Array.ConvertAll(src.vertices,p=>toCar.MultiplyPoint3x4(p));
        var tris=src.triangles;
        var faces=new List<int>();
        var vertices=new List<Vector3>();
        var lookup=new Dictionary<Vector3,int>();
        int Index(Vector3 p)
        {
            if(lookup.TryGetValue(p,out int index))return index;
            lookup[p]=index=vertices.Count;vertices.Add(p);return index;
        }
        void Add(Vector3 a,Vector3 b,Vector3 c,int level)
        {
            if(level==0) {faces.Add(Index(a));faces.Add(Index(b));faces.Add(Index(c));return;}
            var ab=(a+b)*.5f;var bc=(b+c)*.5f;var ca=(c+a)*.5f;
            Add(a,ab,ca,level-1);Add(ab,b,bc,level-1);Add(ca,bc,c,level-1);Add(ab,bc,ca,level-1);
        }
        for(int i=0;i<tris.Length;i+=3)
        {
            var a=pts[tris[i]];var b=pts[tris[i+1]];var c=pts[tris[i+2]];
            if(Vector3.Dot(Vector3.Cross(b-a,c-a).normalized,normal)>.85f)
                Add(a,b,c,depth>0?2:0);
        }
        float lo=vertices.Min(p=>p.y),hi=vertices.Max(p=>p.y);
        float extent=vertices.Max(p=>Abs(p.x));
        var edge=new Vector2[vertices.Count];
        var seat=new Vector3[vertices.Count];var top=new Vector3[vertices.Count];
        for(int i=0;i<vertices.Count;i++)
        {
            var p=vertices[i];float t=InverseLerp(lo,hi,p.y);
            edge[i]=new Vector2(t,0);
            seat[i]=p+normal*(side?.0025f:.0018f);
            float lip=Min(Min(t,1-t)*4, (extent-Abs(p.x))*9);
            float bank=Clamp01(lip*2)*Pow(1-t,1.5f)*(1+Ripple(p));
            top[i]=seat[i]+normal*(depth*bank);
        }
        return Layer(panel,seat,top,faces,edge);
    }

    public static void Apply(GameObject root)
    {
        if(!AssetDatabase.IsValidFolder(Dir+"Snow"))AssetDatabase.CreateFolder(Dir.TrimEnd('/'),"Snow");
        var snow=AssetDatabase.LoadAssetAtPath<Material>("Assets/Driving/Models/Bench/Resources/Bench Snow.mat");
        var side=AssetDatabase.LoadAssetAtPath<Material>("Assets/Driving/Materials/Vehicles/Side Window Snow.mat");
        var model=root.transform.Find("UAZ31512");
        var renderers=new List<MeshRenderer>();
        void Add(Transform panel,string label,Mesh mesh,Material mat)
        {
            var child=panel.Find(label);
            if(!child)
            {
                child=new GameObject(label,typeof(MeshFilter),typeof(MeshRenderer)).transform;
                child.SetParent(panel,false);
            }
            child.GetComponent<MeshFilter>().sharedMesh=Save(mesh,label.Replace("Снег · ","Snow "));
            var r=child.GetComponent<MeshRenderer>();
            r.sharedMaterial=mat;r.enabled=false;renderers.Add(r);
        }
        var body=model.Find("Body");var hood=model.Find("Hood");
        Cap(body,"Снег · Body",40,55,new(0,-.685f),new(.727f,1.074f),.083f,1.79f,.13f);
        Cap(hood,"Снег · Hood",35,25,new(0,1.197f),new(.667f,.531f),.055f,1f,.048f);
        foreach(int sign in new[]{-1,1})
            Cap(body,"Fender snow "+(sign<0?"L":"R"),10,25,new(sign*.782f,1.189f),new(.074f,.49f),.034f,.855f,.009f);
        foreach(var f in model.GetComponentsInChildren<MeshFilter>(true).Where(f=>f.name.StartsWith("Glass_")))
        {
            var pane=f.transform;
            bool front=f.name=="Glass_Windshield";
            bool lateral=f.name.StartsWith("Glass_Side");
            var normal=lateral ? new Vector3(f.name.EndsWith("_L")?-1:1,.1195f,0).normalized :
                front ? new Vector3(0,.392f,.92f).normalized : new Vector3(0,.045f,-1).normalized;
            if(lateral)Add(pane,"Glass edge snow "+f.name,Pane(pane,normal,0,true),side);
            else
            {
                Add(pane,"Снег · "+f.name,Pane(pane,normal,front?.053f:.022f,false),snow);
                Add(pane,"Contact snow "+f.name,Pane(pane,normal,0,false),snow);
            }
        }
        var so=new SerializedObject(root.GetComponent<VehicleSnowCover>());
        var caps=so.FindProperty("caps");
        caps.arraySize=renderers.Count;
        for(int i=0;i<renderers.Count;i++)caps.GetArrayElementAtIndex(i).objectReferenceValue=renderers[i];
        so.FindProperty("covered").boolValue=false;
        so.FindProperty("glassPatterns").arraySize=0;
        so.FindProperty("wiperProjection").vector3Value=Projection;
        so.FindProperty("wiperContactMap").objectReferenceValue=Sweep(model,AssetDatabase.LoadAssetAtPath<AnimationClip>(Dir+"Sweep.anim"));
        so.ApplyModifiedPropertiesWithoutUndo();
        root.GetComponent<VehicleGrime>().Percent=50;
        Debug.Log($"UAZ weather: {caps.arraySize} layers");
        void Cap(Transform panel,string label,int cols,int rows,Vector2 centre,Vector2 half,float depth,float minY,float round)
            => Add(panel,label,Drift(panel,cols,rows,centre,half,depth,minY,round),snow);
    }
}
