// Editor-only generator. Run in a validation copy with Lc80Import.cs.
using System;
using System.Collections.Generic;
using System.Linq;
using Driving;
using UnityEditor;
using UnityEngine;
using static UnityEngine.Mathf;
using Object = UnityEngine.Object;

public static class Lc80Weather
{
    const string Dir = "Assets/Driving/Models/LC80/";
    const string Folder = Dir + "Snow/";
    // Project onto the sloped windscreen along the direction of the blades.
    static readonly Vector3 Projection = new(.7102f, -.704f, -.274f);

    public static void Build()
    {
        string prefab = Dir + "LC80 Parked.prefab";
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

    // Sample the rubber strip's endpoints (wipers.py) through the actual clip.
    // 255 remains outside the swept area, 0..253 are first contact codes.
    static Texture2D Sweep(Transform model, AnimationClip clip)
    {
        const int w = 1024, h = 512;
        var pixels = new byte[w * h];
        Array.Fill(pixels, (byte)255);
        var arms = new[] { model.Find("Wiper_L"), model.Find("Wiper_R") };
        var rest = arms.Select(t => t.localRotation).ToArray();
        Vector2 Project(Vector3 p) => new((.5f + .5f * p.x) * w, (Projection.x * p.y + Projection.y * p.z + Projection.z) * h);
        var a = new Vector3[2];
        var b = new Vector3[2];
        for (int i = 0; i < 2; i++)
        {
            float x = arms[i].localPosition.x;
            var normal = new Vector3(.142f*x, .564f/.569f, 1).normalized;
            var up = new Vector3(0, 1, -.564f/.569f).normalized;
            var across = Vector3.Cross(up, normal);
            Vector3 Tip(float t) => across*t + up*.093f + normal*(.002f - .0505f*t*t);
            a[i] = Tip(.152f);
            b[i] = Tip(.680f);
        }
        for (int j = 0; j <= 253; j++)
        {
            clip.SampleAnimation(model.gameObject, clip.length * j / 253f);
            for (int i = 0; i < 2; i++)
            {
                var arm = arms[i];
                var p = Project(arm.localPosition + arm.localRotation * a[i]);
                var q = Project(arm.localPosition + arm.localRotation * b[i]);
                int n = CeilToInt((q - p).magnitude * 2);
                for (int k = 0; k <= n; k++)
                {
                    var r = Vector2.Lerp(p, q, k / (float)n);
                    for (int y = (int)r.y - 3; y <= (int)r.y + 3; y++)
                        for (int x = (int)r.x - 3; x <= (int)r.x + 3; x++)
                            if (x >= 0 && x < w && y >= 0 && y < h && Sqr(x + .5f - r.x) + Sqr(y + .5f - r.y) <= 7)
                                pixels[y * w + x] = (byte)Min(pixels[y * w + x], j);
                }
            }
        }
        for (int i = 0; i < 2; i++) arms[i].localRotation = rest[i];
        var tex = new Texture2D(w, h, TextureFormat.R8, false, true)
        {
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp
        };
        tex.SetPixelData(pixels, 0);
        tex.Apply(false);
        return Save(tex, "Wiper contact");
    }

    static float Sqr(float x) => x * x;
    static float Ripple(Vector3 p) => .062f * Sin(9 * p.x + 3 * p.z) + .037f * Cos(13 * p.z - 5 * p.x) + .025f * Sin(21 * p.z + 17 * p.x);

    // Keep shader noise fixed in car coordinates. UV2 and UV3 store the settled
    // surface and its normals, as expected by VehicleSnowCover.SettlingMesh.
    static Mesh Layer(Transform panel, Vector3[] basePts, Vector3[] full, List<int> indices, Vector2[] edge = null)
    {
        var car = panel.root;
        var local = panel.worldToLocalMatrix * car.localToWorldMatrix;
        var mesh = new Mesh { vertices = Array.ConvertAll(basePts, p => local.MultiplyPoint3x4(p)) };
        mesh.SetTriangles(indices, 0);
        mesh.RecalculateNormals();
        mesh.SetUVs(2, mesh.vertices);
        mesh.SetUVs(3, mesh.normals);
        mesh.SetUVs(0, basePts);
        if (edge != null) mesh.uv2 = edge;
        mesh.vertices = Array.ConvertAll(full, p => local.MultiplyPoint3x4(p));
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    // Contiguous cross-sections over hood, fixed fenders, windshield, roof and hatch.
    // The seams overlap by a few millimetres. Only the outside edges roll under.
    static Mesh Cap(Transform panel, int cols, int rows, Func<float, float, int, (Vector3,Vector3)> shape, bool flip = false)
    {
        var seat = new Vector3[(cols + 1) * (rows + 1)];
        var top = new Vector3[seat.Length];
        var faces = new List<int>();
        for (int j = 0; j <= rows; j++)
            for (int i = 0; i <= cols; i++)
            {
                int k = j * (cols + 1) + i;
                float u = -Cos(PI * i / cols), v = .5f - .5f * Cos(PI * j / rows);
                (seat[k], top[k]) = shape(flip ? -u : u, v, j);
                if (i == 0 || j == 0) continue;
                int a = k - cols - 2;
                faces.Add(a); faces.Add(a+1); faces.Add(k);
                faces.Add(a); faces.Add(k); faces.Add(k-1);
            }
        return Layer(panel, seat, top, faces);
    }

    static float Height(float y, params (float at, float height)[] points)
    {
        for (int i = 1; i < points.Length; i++)
            if (y <= points[i].at) return Lerp(points[i-1].height, points[i].height, InverseLerp(points[i-1].at, points[i].at, y));
        return points[^1].height;
    }

    // At 50% the contact sheet follows the metal, without the rolled edges of the
    // full drift. Align the rows retained by VehicleSnowGrid with the changes of
    // slope in body.py. Longitudinal stations are in car-local metres.
    static readonly (float hood, float fender)[] DeckRows = {
        (2.124f,2.074f), (2.110f,2.055f), (2.086f,2.022f), (1.950f,1.966f),
        (1.810f,1.810f), (1.625f,1.625f), (1.425f,1.425f), (1.260f,1.260f),
        (1.085f,1.085f), (.960f,.960f), (.900f,.900f), (.810f,.810f),
        (.760f,.755f), (.741f,.700f)
    };
    static readonly float[] RoofRows = {
        .211f,.184f,.146f,.110f,.065f,.020f,-.020f,-.205f,-.385f,-.550f,-.820f,
        -1.110f,-1.425f,-1.600f,-1.760f,-1.910f,-2.000f,-2.050f,-2.100f,-2.160f,-2.200f
    };

    static float HoodHeight(float z) =>
        Height(-z,(-2.12f,1.124f),(-2.086f,1.147f),(-1.95f,1.171f),(-1.425f,1.208f),(-.755f,1.262f));

    static Vector3 DeckFoot(float x, int row, int wing)
    {
        var (nose, z) = DeckRows[row];
        if (wing == 0)
        {
            float crown = Clamp01(Sqr(x/.715f));
            z = nose - crown*Lerp(.042f,.050f,InverseLerp(.760f,2.120f,nose));
            float lip = .006f*InverseLerp(2.020f,2.086f,z);
            return new Vector3(x,HoodHeight(z)-.019f*crown+.004f+lip,z);
        }

        // The fixed wings rise to the belt line and taper towards both ends.
        float side = InverseLerp(.719f,.898f,Abs(x));
        float rim = .911f - .044f*InverseLerp(1.966f,2.055f,z) - .012f*InverseLerp(1.330f,.755f,z);
        float belt = Height(-z,(-2.056f,1.116f),(-1.966f,1.163f),(-1.425f,1.200f),(-.755f,1.245f));
        float y = Lerp(HoodHeight(z)-.019f+.004f,belt+.005f,side) + .004f*Sin(PI*side);
        y += .004f*InverseLerp(.845f,.750f,z) + .003f*InverseLerp(1.900f,1.966f,z);
        return new Vector3(wing*Lerp(.711f,rim,InverseLerp(.711f,.919f,Abs(x))),y,z);
    }

    static (Vector3,Vector3) Deck(float u, float t, int row, int wing)
    {
        float x = wing == 0 ? .719f*u : wing*Lerp(.711f,.919f,.5f+.5f*u);
        // Keep the shoulder covered until the outermost row rolls down.
        float edge = Pow(Clamp01((Abs(x)-.841f)/.068f),5);
        float f = Min(1, Sqr(x/.715f));
        float z = Lerp(2.135f-.054f*f, .731f-.048f*f, t);
        float h = HoodHeight(z);
        var seat = new Vector3(x,h-.019f*f-.039f*edge*edge,z);
        float roll = Min(1-edge, Clamp01(23*t));
        var top = seat + Vector3.up*(.081f*Sqrt(roll)*(1+Ripple(seat))-.023f*(1-roll));
        top.z += .053f*Pow(1-t,15);
        if (wing != 0) top.y += .032f*SmoothStep(0,1,InverseLerp(.728f,.88f,Abs(x)))*Pow(1-edge, .23f);
        return (DeckFoot(x,row,wing),top);
    }

    static float RoofHeight(float z) =>
        Height(-z,(-.19f,1.825f),(-.11f,1.857f),(.02f,1.876f),(.55f,1.89f),(1.425f,1.885f),(2.10f,1.862f),(2.218f,1.834f));

    static Vector3 RoofFoot(float u, int row)
    {
        float x = .774f*u, z = RoofRows[row];
        float r = x/.757f;
        float crown = RoofHeight(z)-.025f*r*r-.015f*Pow(r,10);
        float gutter = .011f*InverseLerp(.680f,.754f,Abs(x));
        float y = Max(1.825f,crown+gutter+.005f);
        // Bridge the rolled header over the tailgate on both LODs.
        y += .005f*InverseLerp(1.840f,2.070f,-z)
           + .003f*InverseLerp(.600f,.680f,Abs(x))*InverseLerp(2.080f,2.150f,-z);
        z -= .048f*Sqr(x/.822f)*InverseLerp(.068f,.190f,z);
        return new Vector3(x,y,z);
    }

    static (Vector3,Vector3) Roof(float u, float t, int row)
    {
        float z = Lerp(.22f,-2.253f,t);
        float x = .799f*u;
        float y = RoofHeight(z);
        z -= .048f*Sqr(x/.822f)*Pow(1-t,22);
        var seat = new Vector3(x,y-.025f*u*u-.019f*Pow(u,10),z);
        float depth = .109f*(1+Ripple(seat))-.113f*Pow(u,26);
        return (RoofFoot(u,row),seat+Vector3.up*depth);
    }

    static (Vector3,Vector3) Screen(float u, float t, bool front)
    {
        float v = front ? t : 1-t;
        float x = u * (front ? Lerp(.896f,.798f,v) : Lerp(.868f,.795f,v));
        float y = front ? Lerp(1.222f,1.839f,v) : Lerp(1.135f,1.85f,v);
        float z = front ? .754f-(y-1.25f)*(.564f/.569f)-.048f*Sqr(x/.822f) :
            -Height(y,(1.135f,2.45f),(1.25f,2.403f),(1.8f,2.223f),(1.85f,2.218f))+.021f*Sqr(x/.73f);
        var seat = new Vector3(x,y,z);
        float edge = Pow(u,22);
        float depth = (front ? .069f : .067f)*(1+Ripple(seat)) - .071f*edge;
        var top = seat + new Vector3(0,(front ? .76f : .34f)*depth+.052f*Pow(v,9), (front ? .70f : -.94f)*depth);
        if (!front) top.z += .077f*Pow(1-v,14);
        // Clear the curved panes until the separate contact film takes over.
        seat += .002f * (front ? new Vector3(0,.704f,.7102f) : new Vector3(0,.311f,-.950f));
        return (seat,top);
    }

    // Reuse only the outward triangles of the actual panes. The thin film lies
    // flush against the glass even as the thicker bank melts away above it.
    static Mesh Pane(Transform panel, Vector3 normal, bool side)
    {
        var src = panel.GetComponent<MeshFilter>().sharedMesh;
        var toCar = panel.root.worldToLocalMatrix * panel.localToWorldMatrix;
        var pts = Array.ConvertAll(src.vertices, p => toCar.MultiplyPoint3x4(p));
        var tris = src.triangles;
        var faces = new List<int>();
        var vertices = new List<Vector3>();
        var lookup = new Dictionary<Vector3, int>();
        int Index(Vector3 p)
        {
            if (lookup.TryGetValue(p, out int index)) return index;
            lookup[p] = index = vertices.Count; vertices.Add(p); return index;
        }
        for (int i = 0; i < tris.Length; i += 3)
        {
            var a = pts[tris[i]]; var b = pts[tris[i + 1]]; var c = pts[tris[i + 2]];
            if (Vector3.Dot(Vector3.Cross(b - a, c - a).normalized, normal) > .85f)
                { faces.Add(Index(a)); faces.Add(Index(b)); faces.Add(Index(c)); }
        }
        float lo = vertices.Min(p => p.y), hi = vertices.Max(p => p.y);

        var edge = new Vector2[vertices.Count];
        var seat = new Vector3[vertices.Count]; var top = new Vector3[vertices.Count];
        for (int i = 0; i < vertices.Count; i++)
        {
            var p = vertices[i]; float t = InverseLerp(lo, hi, p.y);
            edge[i] = new Vector2(t, 0);
            seat[i] = p + normal * (side ? .0025f : .0018f);
            top[i] = seat[i];
        }
        return Layer(panel, seat, top, faces, edge);
    }

    public static void Apply(GameObject root)
    {
        if (!AssetDatabase.IsValidFolder(Dir + "Snow")) AssetDatabase.CreateFolder(Dir.TrimEnd('/'), "Snow");
        var snow = AssetDatabase.LoadAssetAtPath<Material>("Assets/Driving/Models/Bench/Resources/Bench Snow.mat");
        var side = AssetDatabase.LoadAssetAtPath<Material>("Assets/Driving/Materials/Vehicles/Side Window Snow.mat");
        var model = root.transform.Find("LC80");
        var renderers = new List<MeshRenderer>();
        void Add(Transform panel, string label, Mesh mesh, Material mat)
        {
            var child = panel.Find(label);
            if (!child)
            {
                child = new GameObject(label, typeof(MeshFilter), typeof(MeshRenderer)).transform;
                child.SetParent(panel, false);
            }
            child.GetComponent<MeshFilter>().sharedMesh = Save(mesh, label.Replace("Снег · ", "Snow "));
            var r = child.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat; r.enabled = false; renderers.Add(r);
        }
        var body = model.Find("Body"); var hood = model.Find("Hood");
        Add(body,"Снег · LC80 Body",Cap(body,22,RoofRows.Length-1,Roof),snow);
        Add(hood,"Снег · LC80 Hood",Cap(hood,18,DeckRows.Length-1,(u,v,j)=>Deck(u,v,j,0)),snow);
        foreach (int sideSign in new[] {-1,1})
            Add(body,"Снег · LC80 Fender "+sideSign,Cap(body,6,DeckRows.Length-1,(u,v,j)=>Deck(u,v,j,sideSign),sideSign<0),snow);
        foreach (var f in model.GetComponentsInChildren<MeshFilter>(true).Where(f => f.name.StartsWith("Glass_")))
        {
            var pane = f.transform;
            if (f.name == "Glass_Sunroof") continue; // Roof covers the closed sunroof.
            bool front = f.name == "Glass_Windshield";
            bool lateral = !front && f.name != "Glass_Rear";
            var normal = lateral ? new Vector3(f.name.EndsWith("L") ? -1 : 1, .21f, 0).normalized :
                front ? new Vector3(0, .991f, 1f).normalized : new Vector3(0, .327f, -1).normalized;
            if (lateral) Add(pane, "Glass edge snow " + f.name, Pane(pane, normal, true), side);
            else
            {
                Add(pane, "Снег · LC80 " + f.name, Cap(pane,20,10,(u,v,_)=>Screen(u,v,front)), snow);
                Add(pane, "Contact snow " + f.name, Pane(pane, normal, false), snow);
            }
        }
        var so = new SerializedObject(root.GetComponent<VehicleSnowCover>());
        var caps = so.FindProperty("caps");
        caps.arraySize = renderers.Count;
        for (int i = 0; i < renderers.Count; i++) caps.GetArrayElementAtIndex(i).objectReferenceValue = renderers[i];
        so.FindProperty("covered").boolValue = false;
        so.FindProperty("glassPatterns").arraySize = 0;
        so.FindProperty("wiperProjection").vector3Value = Projection;
        so.FindProperty("wiperContactMap").objectReferenceValue = Sweep(model, AssetDatabase.LoadAssetAtPath<AnimationClip>(Dir + "Sweep.anim"));
        so.ApplyModifiedPropertiesWithoutUndo();
        root.GetComponent<VehicleGrime>().Percent = 18;
        Debug.Log($"LC80 weather: {caps.arraySize} layers");
    }
}
