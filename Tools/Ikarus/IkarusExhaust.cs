using UnityEngine;
using UnityEditor;
using Driving;

// Extend the existing pipe from complete.py below the left skirt of the tractor.
public static class IkarusExhaust
{
    const string Dir = "Assets/Driving/Models/Ikarus/";
    static readonly Vector3 Exit = new(-1.265f, -.655f, 2.337f);
    static readonly Vector3 Axis = new Vector3(-1, -.045f, -.38f).normalized;

    static Mesh MakeTip()
    {
        const int steps = 20;
        var centres = new Vector3[] {
            new(-.951f,-.449f,2.469f), new(-1.015f,-.485f,2.439f),
            new(-1.043f,-.572f,2.423f), new(-1.067f,-.621f,2.411f),
            Exit-.153f*Axis, Exit-.054f*Axis, Exit-.049f*Axis, Exit-.042f*Axis,
            Exit-.005f*Axis, Exit, Exit, Exit-.005f*Axis, Exit-.132f*Axis, Exit-.148f*Axis
        };
        float[] radii = { .04f,.045f,.048f,.049f,.049f,.049f,.053f,.052f,.052f,.050f,.045f,.044f,.043f,0 };
        var points = new Vector3[centres.Length*steps];
        var colors = new Color[points.Length];
        var faces = new System.Collections.Generic.List<int>();
        for (int j=0; j<centres.Length; j++)
        {
            var axis = j >= 5 ? Axis : (centres[j+1]-centres[Mathf.Max(0,j-1)]).normalized;
            var side = Vector3.Cross(axis, Vector3.up).normalized;
            var up = Vector3.Cross(side, axis);
            float shade = j >= 11 ? .009f : j >= 9 ? .27f : j >= 6 ? .15f : .087f;
            for (int i=0; i<steps; i++)
            {
                float a = i * (2*Mathf.PI/steps);
                int k = j*steps+i;
                points[k] = centres[j] + radii[j]*(up*Mathf.Cos(a)+side*Mathf.Sin(a));
                colors[k] = new Color(shade,shade*.96f,shade*.91f,j>=11 ? .06f : .34f);
                if (j==0) continue;
                int next = j*steps+(i+1)%steps;
                faces.Add(k-steps); faces.Add(next-steps); faces.Add(k);
                if (radii[j]>0) { faces.Add(k); faces.Add(next-steps); faces.Add(next); }
            }
        }
        var mesh = new Mesh { name="Exhaust tip", vertices=points, colors=colors };
        mesh.SetTriangles(faces,0);
        mesh.RecalculateNormals();
        return mesh;
    }

    public static void Install()
    {
        using var edit = new PrefabUtility.EditPrefabContentsScope(Dir+"Ikarus 280.prefab");
        Apply(edit.prefabContentsRoot);
        AssetDatabase.SaveAssets();
    }

    public static void Apply(GameObject root)
    {
        const string path = Dir+"Exhaust tip.asset";
        var mesh = MakeTip();
        var asset = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (!asset) AssetDatabase.CreateAsset(asset=mesh,path);
        else
        {
            EditorUtility.CopySerialized(mesh,asset);
            EditorUtility.SetDirty(asset);
            Object.DestroyImmediate(mesh);
        }
        var chassis = root.transform.Find("Chassis");
        var tip = chassis.Find("Exhaust_Tips");
        if (!tip)
        {
            tip = new GameObject("Exhaust_Tips",typeof(MeshFilter),typeof(MeshRenderer)).transform;
            tip.SetParent(chassis,false);
        }
        tip.GetComponent<MeshFilter>().sharedMesh = asset;
        tip.GetComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(Dir+"Metal.mat");
        var outlet = tip.Find("Exhaust");
        if (!outlet)
        {
            outlet = new GameObject("Exhaust",typeof(ParticleSystem)).transform;
            outlet.SetParent(tip,false);
        }
        outlet.localPosition = Exit;
        outlet.localRotation = Quaternion.LookRotation(Axis);
        var exhaust = outlet.GetComponent<ParticleSystem>();
        var emission = exhaust.emission;
        emission.rateOverTime = 0;
        outlet.GetComponent<ParticleSystemRenderer>().sharedMaterial = Resources.Load<Material>("ExhaustVapour");
        root.GetComponent<VehicleEffects>().exhaust = exhaust;
    }
}
