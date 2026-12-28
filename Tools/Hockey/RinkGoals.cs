using UnityEditor;
using UnityEngine;
using System.Collections.Generic;
using System.IO;
using static UnityEngine.Mathf;

// Run in the isolated editor project after RinkGate.
public static class RinkGoals
{
    const string Dir="Assets/Driving/Models/Hockey/";
    const string Path=Dir+"Hockey Rink.prefab";
    const float W=.94f, H=1.245f, Bottom=.018f, Back=.84f, Top=.40f;

    class Tubes
    {
        readonly List<Vector3> pos=new(), normals=new();
        readonly List<Vector2> uv=new();
        readonly List<int> triangles=new();

        int strip;
        public void Pipe(float radius, int sides, params Vector3[] path)
        {
            var axis=(path[1]-path[0]).normalized;
            var refDir=Abs(axis.y)>.9f ? Vector3.right : Vector3.up;
            var normal=Vector3.Cross(axis,refDir).normalized;
            float distance=0;
            for(int i=0;i<path.Length;i++)
            {
                var tangent=(path[Min(i+1,path.Length-1)]-path[Max(i-1,0)]).normalized;
                normal=Vector3.ProjectOnPlane(normal,tangent).normalized;
                if(i>0) distance+=Vector3.Distance(path[i],path[i-1]);
                var cross=Vector3.Cross(tangent,normal);
                for(int j=0;j<=sides;j++)
                {
                    float t=(float)j/sides, a=2*PI*t;
                    var n=normal*Cos(a)+cross*Sin(a);
                    int k=pos.Count;
                    pos.Add(path[i]+radius*n);
                    normals.Add(n);
                    uv.Add(radius < .01f ? Vector2.zero : new Vector2((1+distance*460)/2048, (strip*112+12+t*88)/1024));
                    if(i==0 || j==0) continue;
                    int b=k-sides-1;
                    triangles.AddRange(new[]{b-1,b,k,k,k-1,b-1});
                }
            }
            strip++;
        }

        // Two families of diagonal cords clipped at the panel edges.
        public void Net(int cols,int rows,System.Func<float,float,Vector3> surface)
        {
            for(int d=-1;d<=1;d+=2)
            for(int offset=1-cols;offset<rows;offset++)
            {
                int lo=Max(0,-offset),hi=Min(cols,rows-offset);
                int count=Max(1,(hi-lo+2)/3);
                var strand=new Vector3[count+1];
                for(int i=0;i<=count;i++)
                {
                    float x=Lerp(lo,hi,(float)i/count);
                    strand[i]=surface(d==1?x/cols:1-x/cols,(x+offset)/rows);
                }
                Pipe(.0026f,4,strand);
            }
        }

        public void Attach(GameObject root,string name,Material material)
        {
            var mesh=new Mesh{name=name};
            mesh.SetVertices(pos);
            mesh.SetNormals(normals);
            mesh.SetUVs(0,uv);
            mesh.SetTriangles(triangles,0);
            mesh.RecalculateTangents();
            AssetDatabase.CreateAsset(mesh,Dir+name+".asset");
            var child=new GameObject(name);
            child.transform.SetParent(root.transform,false);
            child.AddComponent<MeshFilter>().sharedMesh=mesh;
            child.AddComponent<MeshRenderer>().sharedMaterial=material;
            Debug.Log(name+" triangles "+triangles.Count/3);
        }
    }

    // Each pipe occupies one strip of the atlas. Paint loss follows welds and ground contact.
    static Material RustedSteel()
    {
        const int width=2048, height=1024;
        var atlas=new Texture2D(width,height,TextureFormat.RGB24,false);
        var pixels=new Color32[width*height];
        var random=new System.Random(1982);
        for(int y=0;y<height;y++)
        for(int x=0;x<width;x++)
        {
            int strip=y/112;
            float m=x/460f, v=y*.023f, u=x*.018f;
            float length=strip==0?4.32f:strip>=7?1.88f:(strip%3==1?Back:strip%3==2?Top:1.304f);
            float joint=Min(m,Abs(length-m));
            if(strip==0) joint=Min(joint,Abs(Min(m,length-m)-H));
            float low=strip==0?Min(m,length-m):strip==7||strip==1||strip==4?0:
                strip==3||strip==6?m:1;
            float grain=(float)random.NextDouble();
            float patches=PerlinNoise(u,v)*.58f+PerlinNoise(u*4,v*4)*.26f+
                PerlinNoise(u*12,v*12)*.10f+grain*.06f;
            float wear=patches+.16f*Exp(-joint*14)+.13f*Exp(-low*5);
            var paint=Color.Lerp(new Color(.49f,.105f,.068f),new Color(.81f,.36f,.25f),PerlinNoise(u*.47f,v*.51f));
            var oxide=Color.Lerp(new Color(.18f,.095f,.055f),new Color(.74f,.35f,.105f),
                Clamp01(.8f*PerlinNoise(u*2+14,v*2)+.55f*grain-.16f));
            var c=Color.Lerp(paint,new Color(.72f,.60f,.47f),SmoothStep(0,1,(wear-.512f)*50));
            c=Color.Lerp(c,oxide,SmoothStep(0,1,(wear-.535f)*60));
            pixels[y*width+x]=c*(.82f+.23f*grain);
        }
        atlas.SetPixels32(pixels);
        string file=Dir+"Goal Rust.png";
        File.WriteAllBytes(file,atlas.EncodeToPNG());
        Object.DestroyImmediate(atlas);
        AssetDatabase.ImportAsset(file);
        var rust=new Material(Shader.Find("Standard"));
        rust.mainTexture=AssetDatabase.LoadAssetAtPath<Texture2D>(file);
        rust.SetFloat("_Glossiness",.13f);
        AssetDatabase.CreateAsset(rust,Dir+"Goal Steel.mat");
        return rust;
    }

    static GameObject Build()
    {
        var root=new GameObject("Hockey Goal");
        var steel=new Tubes();
        var net=new Tubes();
        var front=new List<Vector3>{new(-W,0,0)};
        const float r=.057f;
        for(int s=-1;s<=1;s+=2)
        for(int i=0;i<=6;i++)
        {
            float a=(s<0?i:6-i)*PI/12;
            front.Add(new Vector3(s*(W-r+r*Cos(a)),H-r+r*Sin(a),0));
        }
        front.Add(new Vector3(W,0,0));
        steel.Pipe(.025f,20,front.ToArray());
        void Box(Vector3 center,Vector3 size,float tilt=0)
        {
            var go=new GameObject("Collision");
            go.transform.SetParent(root.transform,false);
            go.transform.localPosition=center;
            go.transform.localRotation=Quaternion.Euler(tilt,0,0);
            go.AddComponent<BoxCollider>().size=size;
        }
        float h=H-Bottom;
        for(int s=-1;s<=1;s+=2)
        {
            float x=s*W;
            var low=new Vector3(x,Bottom,-Back);
            var high=new Vector3(x,H,-Top);
            steel.Pipe(.018f,12,new Vector3(x,Bottom,0),low);
            steel.Pipe(.016f,12,new Vector3(x,H,0),high);
            steel.Pipe(.016f,12,low,high);
            net.Net(11,21,(u,v)=>new Vector3(x+s*.033f*Sin(PI*u)*Sin(PI*v),
                Bottom+h*v,-u*Lerp(Back,Top,v)));
            Box(new Vector3(x,H/2,0),new Vector3(.05f,H,.05f));
            // Narrow strips follow the slope of the rear edge.
            for(int j=0;j<6;j++)
            {
                float v=(j+.5f)/6, depth=Lerp(Back,Top,v);
                Box(new Vector3(x,Bottom+h*v,-depth/2),new Vector3(.035f,h/6,depth));
            }
        }
        steel.Pipe(.018f,12,new Vector3(-W,Bottom,-Back),new Vector3(W,Bottom,-Back));
        steel.Pipe(.016f,12,new Vector3(-W,H,-Top),new Vector3(W,H,-Top));
        net.Net(32,21,(u,v)=>new Vector3(W*(2*u-1),Bottom+h*v,
            -Lerp(Back,Top,v)-.085f*Sin(PI*u)*Sin(PI*v)));
        net.Net(32,7,(u,v)=>new Vector3(W*(2*u-1),H-.036f*Sin(PI*u)*Sin(PI*v),-Top*v));
        Box(new Vector3(0,H,-Top/2),new Vector3(2*W,.05f,Top+.05f));
        Box(new Vector3(0,Bottom+h/2,-(Back+Top)/2),new Vector3(2*W,
            Sqrt(h*h+(Back-Top)*(Back-Top)),.035f),Atan2(Back-Top,h)*Rad2Deg);
        var rope=new Material(Shader.Find("Standard")){color=new Color(.43f,.39f,.32f)};
        rope.SetFloat("_Glossiness",.09f);
        AssetDatabase.CreateAsset(rope,Dir+"Goal Cord.mat");
        steel.Attach(root,"Goal Frame",RustedSteel());
        net.Attach(root,"Goal Net",rope);
        var prefab=PrefabUtility.SaveAsPrefabAsset(root,Dir+"Hockey Goal.prefab");
        Object.DestroyImmediate(root);
        return prefab;
    }

    public static void Run()
    {
        var goal=Build();
        var root=PrefabUtility.LoadPrefabContents(Path);
        for(int i=root.transform.childCount-1;i>=0;i--)
            if(root.transform.GetChild(i).name=="Hockey Goal")
                Object.DestroyImmediate(root.transform.GetChild(i).gameObject);
        foreach(int s in new[]{-1,1})
        {
            var instance=(GameObject)PrefabUtility.InstantiatePrefab(goal,root.transform);
            instance.transform.localPosition=new Vector3(s*15,0,0);
            instance.transform.localRotation=Quaternion.Euler(0,-s*90,0);
        }
        PrefabUtility.SaveAsPrefabAsset(root,Path);
        PrefabUtility.UnloadPrefabContents(root);
        var rink=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Path));
        Physics.SyncTransforms();
        if(rink.transform.childCount!=52 || !rink.transform.Find("Gate"))
            throw new System.Exception("Rink contents");
        foreach(int s in new[]{-1,1})
        {
            var p=new Vector3(s*14,.6f,0);
            if(!Physics.Raycast(p,Vector3.right*s,out var hit,2) || hit.distance<1.5f ||
               !Physics.Raycast(p+Vector3.forward*W,Vector3.right*s,1.1f))
                throw new System.Exception("Goal opening or frame");
        }
        Debug.Log("Both goals OK");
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
        Save("Rink",11,new Vector3(14,32,-45),Vector3.up*.45f);
        rink.SetActive(false);
        Object.Instantiate(goal);
        light.transform.rotation=Quaternion.LookRotation(new Vector3(.55f,-.8f,-.75f));
        light.intensity=1;
        Save("Goal",.99f,new Vector3(-3.1f,2.1f,4.6f),new Vector3(0,.63f,-.36f));
    }
}
