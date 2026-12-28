// Final pass in the isolated editor project with Driving.Runtime and readable Section.fbx.
// Run once after RinkLights. The source section remains intact.
using UnityEditor;
using UnityEngine;
using System.Collections.Generic;
using static UnityEngine.Mathf;

public static class RinkWear
{
    const string Dir="Assets/Driving/Models/Hockey/";
    const string Path=Dir+"Hockey Rink.prefab";
    const string Library=Dir+"Worn Boards.asset";
    static Mesh Frame(Mesh src,bool curved)
    {
        var mesh=Object.Instantiate(src);
        var pos=mesh.vertices;
        float Depth(Vector3 p) => curved ? 5f-new Vector2(p.x,p.z-5f).magnitude : p.z;
        // Retain the cap, rails, exterior fasteners, posts and kickers.
        for(int s=0;s<mesh.subMeshCount;s++)
        {
            var tris=mesh.GetTriangles(s);
            var keep=new List<int>();
            for(int i=0;i<tris.Length;i+=3)
            {
                var a=pos[tris[i]]; var b=pos[tris[i+1]]; var c=pos[tris[i+2]];
                if(s==0 ? (a.y+b.y+c.y)/3<.965f && Min(Depth(a),Depth(b),Depth(c))>-.019f
                        : Depth(a)>0) continue;
                keep.Add(tris[i]); keep.Add(tris[i+1]); keep.Add(tris[i+2]);
            }
            mesh.SetTriangles(keep,s);
        }
        mesh.name=curved?"Corner supports":"Straight supports";
        return mesh;
    }

    static Mesh Planks(bool curve,int seed,System.Random random)
    {
        float Rand() => (float)random.NextDouble();
        var points=new List<Vector3>();
        var uvs=new List<Vector2>();
        var indices=new List<int>();
        Vector3 Bend(Vector3 p) => curve ? Vector3.forward*5f+
            Quaternion.Euler(0,-11.25f*p.x,0)*new Vector3(0,p.y,p.z-5f) : p;
        // A hit can take out a cluster, just the upper or lower half, or a narrow splinter.
        // Leave stretches intact instead of placing one hole in every section.
        var damage=new (bool lower,bool upper,float center,float gap)[16];
        int hits=Rand()<.34f ? 0 : Rand()<.2f ? 2 : 1;
        for(int hit=0;hit<hits;hit++)
        {
            int width=Rand()<.53f ? 1 : Rand()<.78f ? 2 : 3;
            int start=hits==1 ? random.Next(0,17-width) : hit*9+random.Next(0,8-width);
            float center=.32f+.32f*Rand();
            float gap=.11f+.27f*Rand();
            int missing=width>1 && Rand()<.6f ? random.Next(width) : -1;
            for(int j=0;j<width;j++)
            {
                float kind=Rand();
                damage[start+j]=(j!=missing && kind>.18f, j!=missing && kind<.82f,
                    center+(Rand()-.5f)*.1f, gap*(.6f+.65f*Rand()));
            }
        }
        for(int i=0;i<16;i++)
        {
            var hit=damage[i];
            bool split=hit.gap>0;
            if(split && !hit.lower && !hit.upper) continue;
            float mid=(i-7.5f)*.125f;
            float grain=.041f+Rand()*.91f;
            float lean=(Rand()-.5f)*.012f;
            float baseY=Rand()*.032f;
            float topY=.966f-Rand()*.009f;
            float lower=Max(.19f,hit.center-hit.gap*.5f);
            float upper=Min(.76f,hit.center+hit.gap*.5f);
            float slope=(Rand()-.5f)*.26f;
            void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,int face)
            {
                int n=points.Count;
                foreach(var p in new[]{a,b,c,d})
                {
                    points.Add(Bend(p));
                    float u=grain+(p.x-mid)*.47f;
                    uvs.Add(face==0 ? new Vector2(.999f,p.y*.31f+.23f) :
                        new Vector2(u,(face>0?.59f:.20f)+p.y*.385f));
                }
                indices.AddRange(new[]{n,n+1,n+2,n,n+2,n+3});
            }
            void Piece(bool stump)
            {
                int cuts=split?random.Next(4,12):1;
                Vector3 a=default,b=default,c=default,d=default;
                for(int j=0;j<=cuts;j++)
                {
                    float x=mid+.121f*((float)j/cuts-.5f);
                    float bias=slope*((float)j/cuts-.5f);
                    float chip=Rand()*Rand()*.135f;
                    float lo=split&&!stump ? Min(.81f,upper+bias+chip) : baseY;
                    float hi=split&&stump ? Max(.13f,lower+bias-chip) : topY;
                    Vector3 P(float y,float z) => new Vector3(x,y,z+lean*(y-.5f));
                    var e=P(lo,-.018f); var f=P(hi,-.018f);
                    var g=P(hi,.018f); var h=P(lo,.018f);
                    if(j==0) Quad(e,h,g,f,0);
                    else
                    {
                        Quad(a,b,f,e,-1);
                        Quad(d,h,g,c,1);
                        Quad(b,c,g,f,0);
                        Quad(a,e,h,d,0);
                    }
                    if(j==cuts) Quad(e,f,g,h,0);
                    a=e; b=f; c=g; d=h;
                }
            }
            if(!split || hit.upper) Piece(false);
            if(split && hit.lower) Piece(true);
        }
        var result=new Mesh{name="Planks "+seed};
        result.SetVertices(points);
        result.SetUVs(0,uvs);
        result.SetTriangles(indices,0);
        result.RecalculateNormals();
        result.RecalculateTangents();
        return result;
    }

    public static void Run()
    {
        var root=PrefabUtility.LoadPrefabContents(Path);
        var mat=new Material(Shader.Find("Driving/Weathered rink boards"));
        mat.mainTexture=AssetDatabase.LoadAssetAtPath<Texture2D>(Dir+"Paint.png");
        AssetDatabase.CreateAsset(mat,Dir+"Weathered Paint.mat");
        var frames=new Mesh[2];
        var rng=new System.Random(1980);
        int sections=0;
        foreach(Transform part in root.transform)
        {
            if(part.name=="Gate")
            {
                foreach(var renderer in part.GetComponentsInChildren<MeshRenderer>()) renderer.sharedMaterial=mat;
                continue;
            }
            if(!part.Find("Brace")) continue;
            bool arc=part.name=="Curved Section";
            int key=arc?1:0;
            var filter=part.Find("Boards").GetComponent<MeshFilter>();
            if(!frames[key])
            {
                frames[key]=Frame(filter.sharedMesh,arc);
                if(arc) AssetDatabase.AddObjectToAsset(frames[key],Library);
                else AssetDatabase.CreateAsset(frames[key],Library);
            }
            filter.sharedMesh=frames[key];
            filter.GetComponent<Renderer>().sharedMaterial=mat;
            var planks=Planks(arc,sections++,rng);
            AssetDatabase.AddObjectToAsset(planks,Library);
            var panel=new GameObject("Weathered boards");
            panel.transform.SetParent(part,false);
            panel.AddComponent<MeshFilter>().sharedMesh=planks;
            panel.AddComponent<MeshRenderer>().sharedMaterial=mat;
        }
        if(sections!=49) throw new System.Exception("Board count "+sections);
        var snow=new SerializedObject(root.AddComponent(System.Type.GetType("Driving.CourtyardPropSnow, Driving.Runtime")));
        snow.FindProperty("automaticSnow").boolValue=true;
        snow.FindProperty("automaticMaxDepth").floatValue=.068f;
        snow.FindProperty("hockeyRink").boolValue=true;
        snow.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.SaveAssets();
        PrefabUtility.SaveAsPrefabAsset(root,Path);
        PrefabUtility.UnloadPrefabContents(root);
    }
}
