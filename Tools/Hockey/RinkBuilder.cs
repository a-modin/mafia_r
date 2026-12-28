// Run in a separate Unity editor project with Assets/Driving/Models/Hockey copied in.
using UnityEditor;
using UnityEngine;
using System.Collections.Generic;
using System.IO;

public static class RinkBuilder
{
    const string Dir = "Assets/Driving/Models/Hockey/";
    const float Radius = 5, HalfAngle = Mathf.PI / 16;
    static Quaternion Turn(float x) => Quaternion.Euler(0, -x * HalfAngle * Mathf.Rad2Deg, 0);
    static Vector3 Bend(Vector3 p) => Vector3.forward * Radius +
        Turn(p.x) * new Vector3(0, p.y, p.z - Radius);

    struct Vertex
    {
        public Vector3 p, n;
        public Vector2 uv;
        public static Vertex Cut(Vertex a, Vertex b, float x)
        {
            float t = (x-a.p.x)/(b.p.x-a.p.x);
            return new Vertex { p=Vector3.Lerp(a.p,b.p,t), n=Vector3.Lerp(a.n,b.n,t),
                uv=Vector2.Lerp(a.uv,b.uv,t) };
        }
    }

    // Split long rails at plank boundaries before bending, keeping the original UVs.
    static Mesh Curve(Mesh source)
    {
        var pos=source.vertices;
        var normals=source.normals;
        var uv=source.uv;
        var points=new List<Vector3>();
        var directions=new List<Vector3>();
        var coords=new List<Vector2>();
        var mesh=new Mesh { name="Curved Section", subMeshCount=source.subMeshCount };
        for(int s=0;s<source.subMeshCount;s++)
        {
            var indices=new List<int>();
            var triangles=source.GetTriangles(s);
            void Emit(Vertex a, Vertex b, Vertex c, int step)
            {
                for(;step<16;step++)
                {
                    float x=step/8f-1;
                    float lo=Mathf.Min(a.p.x,b.p.x,c.p.x), hi=Mathf.Max(a.p.x,b.p.x,c.p.x);
                    if(x>=hi-.00001f) break;
                    if(x<=lo+.00001f) continue;
                    if((a.p.x<x)==(b.p.x<x)) (a,b,c)=(c,a,b);
                    else if((a.p.x<x)==(c.p.x<x)) (a,b,c)=(b,c,a);
                    var ab=Vertex.Cut(a,b,x);
                    var ac=Vertex.Cut(a,c,x);
                    Emit(a,ab,ac,step+1);
                    Emit(ab,b,c,step+1);
                    Emit(ab,c,ac,step+1);
                    return;
                }
                if(Vector3.Cross(b.p-a.p,c.p-a.p).sqrMagnitude<1e-18f) return;
                foreach(var v in new[]{a,b,c})
                {
                    indices.Add(points.Count);
                    points.Add(Bend(v.p));
                    directions.Add(Turn(v.p.x)*v.n);
                    coords.Add(v.uv);
                }
            }
            Vertex At(int i) => new Vertex {p=pos[i],n=normals[i],uv=uv[i]};
            for(int i=0;i<triangles.Length;i+=3)
                Emit(At(triangles[i]),At(triangles[i+1]),At(triangles[i+2]),1);
            mesh.SetVertices(points);
            mesh.SetTriangles(indices,s);
        }
        mesh.SetNormals(directions);
        mesh.SetUVs(0,coords);
        mesh.RecalculateTangents();
        return mesh;
    }

    public static void Run()
    {
        var section=AssetDatabase.LoadAssetAtPath<GameObject>(Dir+"Rink Section.prefab");
        var curved=Curve(section.GetComponentInChildren<MeshFilter>().sharedMesh);
        AssetDatabase.CreateAsset(curved,Dir+"Curved Section.asset");
        var root=new GameObject("Hockey Rink");
        Vector3 start=new Vector3(-13,0,-9), cursor=start;
        var rotation=Quaternion.identity;
        for(int side=0;side<4;side++)
        {
            int count=side%2==0?13:4;
            for(int j=0;j<count+4;j++)
            {
                bool arc=j>=count;
                var go=arc?Object.Instantiate(section):(GameObject)PrefabUtility.InstantiatePrefab(section);
                go.transform.SetParent(root.transform,false);
                var q=arc?rotation*Turn(1):rotation;
                var left=arc?Bend(Vector3.left):Vector3.left;
                var right=arc?Bend(Vector3.right):Vector3.right;
                go.transform.SetPositionAndRotation(cursor-q*left,q);
                if(arc)
                {
                    go.name="Curved Section";
                    go.GetComponentInChildren<MeshFilter>().sharedMesh=curved;
                    Object.DestroyImmediate(go.GetComponent<BoxCollider>());
                    for(int i=0;i<4;i++)
                    {
                        float x=-.75f+i*.5f;
                        var part=new GameObject("Board collider").transform;
                        part.SetParent(go.transform,false);
                        part.localPosition=Bend(new Vector3(x,0,-.02f));
                        part.localRotation=Turn(x);
                        var box=part.gameObject.AddComponent<BoxCollider>();
                        box.center=Vector3.up*.5f;
                        box.size=new Vector3(.496f,1,.08f);
                    }
                    var brace=go.transform.Find("Brace");
                    brace.localRotation=Turn(brace.localPosition.x)*brace.localRotation;
                    brace.localPosition=Bend(brace.localPosition);
                    rotation*=Turn(2);
                }
                cursor=go.transform.TransformPoint(right);
            }
        }
        if(Vector3.Distance(cursor,start)>.0001f || root.transform.childCount!=50)
            throw new System.Exception("Rink did not close: "+cursor);
        var prefab=PrefabUtility.SaveAsPrefabAsset(root,Dir+"Hockey Rink.prefab");
        Object.DestroyImmediate(root);
        root=Object.Instantiate(prefab);
        var bounds=new Bounds(Vector3.zero,Vector3.zero);
        foreach(var r in root.GetComponentsInChildren<Renderer>())
        {
            if(!r.sharedMaterials[0] || !r.GetComponent<MeshFilter>().sharedMesh)
                throw new System.Exception("Missing asset");
            if (r.transform.parent.GetComponent<BoxCollider>()) bounds.Encapsulate(r.transform.parent.GetComponent<BoxCollider>().bounds);
        }
        if(root.GetComponentsInChildren<BoxCollider>().Length!=148 ||
            Mathf.Abs(bounds.size.x-36)>.2f || Mathf.Abs(bounds.size.z-18)>.2f)
            throw new System.Exception("Invalid bounds or colliders "+bounds);
        Debug.Log("Rink OK "+bounds+" closure "+Vector3.Distance(cursor,start));
        var cam=new GameObject().AddComponent<Camera>();
        cam.orthographic=true;
        cam.orthographicSize=11;
        cam.clearFlags=CameraClearFlags.SolidColor;
        cam.backgroundColor=new Color(.64f,.69f,.74f);
        cam.transform.position=new Vector3(14,32,-45);
        cam.transform.LookAt(Vector3.up*.45f);
        var light=new GameObject().AddComponent<Light>();
        light.type=LightType.Directional;
        light.intensity=.7f;
        light.transform.rotation=Quaternion.LookRotation(new Vector3(.4f,-.8f,.55f));
        var target=new RenderTexture(2400,1260,24,RenderTextureFormat.Default);
        target.antiAliasing=4;
        cam.targetTexture=target;
        void Save(string name)
        {
            cam.Render();
            RenderTexture.active=target;
            var img=new Texture2D(target.width,target.height,TextureFormat.RGB24,false);
            img.ReadPixels(new Rect(0,0,target.width,target.height),0,0);
            File.WriteAllBytes(name+".png",img.EncodeToPNG());
        }
        Save("Rink");
        cam.orthographicSize=2.7f;
        cam.transform.position=new Vector3(24,7,-14);
        cam.transform.LookAt(new Vector3(16.5f,.5f,-7.5f));
        Save("Corner");
    }
}
