// Copy alongside InstallIkarus.cs to an Editor directory. The snow is authored
// in section metres, relative to each Body mesh, including on the trailer.
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Driving;
using static UnityEngine.Mathf;

public static class IkarusSnow
{
    const string Dir = "Assets/Driving/Models/Ikarus/";

    // UV0 carries the undisturbed coordinates for the common erosion shader.
    // UV2/3 are the surface and normals of the last few millimetres of snow.
    static Mesh Sheet(int columns, int rows, Func<int,int,bool,Vector3> sample)
    {
        int step = columns+1;
        var top = new Vector3[step*(rows+1)];
        var seat = new Vector3[top.Length];
        var triangles = new List<int>(6*columns*rows);
        for (int j=0; j<=rows; j++)
        for (int i=0; i<=columns; i++)
        {
            int k = j*step+i;
            top[k] = sample(i,j,false);
            seat[k] = sample(i,j,true);
            if (i==0 || j==0) continue;
            triangles.Add(k-step-1); triangles.Add(k-1); triangles.Add(k);
            triangles.Add(k-step-1); triangles.Add(k); triangles.Add(k-step);
        }
        var mesh = new Mesh {vertices=seat};
        mesh.SetTriangles(triangles,0);
        mesh.RecalculateNormals();
        mesh.SetUVs(2,seat);
        mesh.SetUVs(3,mesh.normals);
        mesh.vertices=top;
        mesh.SetUVs(0,top);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    static float Round(float x) => 1-Sqrt(Max(0,1-x*x));
    static float Ease(float a, float b, float v) => SmoothStep(0,1,InverseLerp(a,b,v));

    static Mesh Roof(bool rear)
    {
        // Match the rolled eave and the five vent covers from complete.py.
        float[] lids = rear ? new[]{2.43f,4.68f} : new[]{2.77f,5.10f,7.43f};
        int rows=rear?90:126;
        const int columns=BusBellows.SnowColumns;
        return Sheet(columns,rows,(i,j,bare)=>{
            var edge=BusBellows.RoofSnowEdge(i,bare);
            float u=Sin(PI*(i/(float)columns-.5f));
            // Both grids run towards +Z, even though the trailer extends aft.
            float v=2f*j/rows-1;
            float side=Round(Pow(Abs(u),8));
            float lip=Round(Pow(Max(0,rear?-v:v),22));
            float end=rear?6.89f:9.433f;
            float z=Lerp(BusBellows.HalfGap,end,((rear?-v:v)+1)*.5f);
            float along=rear ? -z : z;
            float outside=rear ? -v : v;
            float corner=Pow(Abs(u),14)*Pow(Max(0,outside),26);
            float x=edge.x-u*corner*.061f;
            along+=(rear?1:-1)*.115f*corner;
            float lid=0;
            for (int n=0;n<lids.Length;n++)
            {
                float half=rear?n==0?.245f:.39f:n==1?.245f:.39f;
                float gap=Max(Abs(x)-.436f,Abs(along-lids[n])-half);
                lid=Max(lid,1-Ease(-.025f,bare?.052f:.29f,gap));
            }
            float fade=Ease(0,.27f,Abs(along)-BusBellows.HalfGap);
            float outer=Ease(end-.17f,end,along);
            float height;
            if (bare)
                height=edge.y+.064f*lid-.036f*outer*outer;
            else
            {
                float ripple=.006f*Sin(3.9f*z+2.7f*x)+.004f*Cos(9.8f*x-2.2f*z)+.002f*Sin(13*z+7*x);
                height=edge.y+.022f*lid+ripple*fade-.16f*lip-.068f*outer+.10f*side*lip;
            }
            return new Vector3(x,height,along);
        });
    }

    static Mesh Bumper(bool rear)
    {
        // Sweep across the rolled strip, including the corners behind the lamps.
        Vector4[] rail = {
            new(0,95,0,-12), new(440,92,440,-14), new(866,82,866,-24),
            new(1070,69,1058,-44), new(1140,54,1106,-59), new(1194,19,1146,-87),
            new(1232,-32,1175,-130), new(1246,-87,1195,-163),
            rear?new(1247,-182,1206,-191):new(1248,-172,1204,-207),
            new(1248,-258,1214,-258)
        };
        int half=rear?32:36;
        return Sheet(2*half,10,(i,j,bare)=>{
            float f=Abs(i-half)*.25f;
            int k=Min((int)f,rail.Length-2);
            var pair=Vector4.Lerp(rail[k],rail[k+1],f-k);
            float t=Sin(PI*(j*.1f-.5f))*(rear?-1:1);
            float cross=.43f-t*(bare?.38f:.52f);
            float x=LerpUnclamped(pair.x,pair.z,cross)*Sign(i-half);
            float d=LerpUnclamped(pair.y,pair.w,cross);
            float end=Ease(half-4,half,Abs(i-half));
            float ridge=rear?0:1-Ease(56,87,Abs(Abs(x)-661));
            d+=ridge*Max(0,t)*(bare?29:34);
            float rise=bare?4-11*Round(t):46+5*Sin(x*.014f)+3*Cos(x*.023f)-57*Round(t)-40*end;
            float y=(rear?-186:-225)+rise+ridge*8;
            return new Vector3(x,y,rear?-6940-d:9560+d)*.001f;
        });
    }

    static Mesh Mirror(int sign)
    {
        // Mirror housings turn in by different angles on the two sides.
        float angle=(sign<0?18:28)*Deg2Rad;
        return Sheet(20,12,(i,j,bare)=>{
            float u=Sin(PI*(i/20f-.5f));
            float v=Sin(PI*(j/12f-.5f));
            float x=sign*u*(bare?91:101);
            float d=v*(bare?38:47)-2;
            float y=bare?1383:1419+2*Sin(.07f*x+.02f*d);
            y-=(bare?34:62)*Round(Max(0,(Abs(x)-46)/(bare?45:55)));
            y-=(bare?14:44)*Round(v)*(1-.78f*Round(Max(0,(Abs(x)-46)/(bare?45:55))));
            return new Vector3(sign*(1395+x*Cos(angle)+d*Sin(angle)),y,9508-x*Sin(angle)+d*Cos(angle))*.001f;
        });
    }

    public static void Install()
    {
        using var edit=new PrefabUtility.EditPrefabContentsScope(Dir+"Ikarus 280.prefab");
        Apply(edit.prefabContentsRoot);
        AssetDatabase.SaveAssets();
    }

    public static void Apply(GameObject root)
    {
        var snow = AssetDatabase.LoadAssetAtPath<Material>("Assets/Driving/Models/Bench/Resources/Bench Snow.mat");
        var powder = AssetDatabase.LoadAssetAtPath<Material>("Assets/Driving/Materials/Vehicles/Vehicle Snow Dust.mat");
        if (!snow || !powder) throw new InvalidOperationException("Missing vehicle snow materials");
        var bus = root.GetComponent<ArticulatedBus>();
        var renderers = new List<MeshRenderer>();
        void Add(Rigidbody section, string label, string key, Mesh mesh)
        {
            string path=Dir+"Snow "+key+".asset";
            mesh.name="Snow "+key;
            var saved=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (saved)
            {
                EditorUtility.CopySerialized(mesh,saved);
                EditorUtility.SetDirty(saved);
                UnityEngine.Object.DestroyImmediate(mesh);
            }
            else AssetDatabase.CreateAsset(saved=mesh,path);
            var body=section.transform.Find("Body");
            var child=body.Find(label);
            if (!child)
            {
                child=new GameObject(label,typeof(MeshFilter),typeof(MeshRenderer)).transform;
                child.SetParent(body,false);
            }
            child.GetComponent<MeshFilter>().sharedMesh=saved;
            var renderer=child.GetComponent<MeshRenderer>();
            renderer.sharedMaterial=snow;
            renderer.enabled=true;
            renderers.Add(renderer);
        }
        Add(bus.tractor,"Снег · Body","Front Roof",Roof(false));
        Add(bus.trailer,"Снег · Body","Rear Roof",Roof(true));
        Add(bus.tractor,"Bumper snow Body","Front Bumper",Bumper(false));
        Add(bus.trailer,"Bumper snow Body","Rear Bumper",Bumper(true));
        Add(bus.tractor,"Mirror snow L","Mirror L",Mirror(-1));
        Add(bus.tractor,"Mirror snow R","Mirror R",Mirror(1));
        var cover=root.GetComponent<VehicleSnowCover>() ?? root.AddComponent<VehicleSnowCover>();
        var serialized=new SerializedObject(cover);
        var caps=serialized.FindProperty("caps");
        caps.arraySize=renderers.Count;
        for (int i=0;i<renderers.Count;i++) caps.GetArrayElementAtIndex(i).objectReferenceValue=renderers[i];
        serialized.FindProperty("powderMaterial").objectReferenceValue=powder;
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }
}
