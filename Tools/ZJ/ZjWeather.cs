// Editor-only generator. Run in a validation copy with ZjImport.cs.
using System;
using System.Collections.Generic;
using System.Linq;
using Driving;
using UnityEditor;
using UnityEngine;
using static UnityEngine.Mathf;
using Object = UnityEngine.Object;

public static class ZjWeather
{
    const string Dir = "Assets/Driving/Models/ZJ/";
    const string Folder = Dir + "Snow/";
    // Project onto the sloped windscreen along the direction of the blades.
    static readonly Vector3 Projection = new(.594f, -.8045f, .016f);

    public static void Build()
    {
        string prefab = Dir + "ZJ Parked.prefab";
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
            var normal = new Vector3(.165f*x, .577f/.426f, 1).normalized;
            var up = new Vector3(0, 1, -.577f/.426f).normalized;
            var across = Vector3.Cross(up, normal);
            Vector3 Tip(float t) => across*t + up*.093f + normal*(.002f - .048f*t*t);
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

    // The full drifts roll over the edges. At 50% the contact sheet follows the
    // narrower metal instead. Place the rows retained by VehicleSnowGrid at the
    // changes of slope in body.py, after sections.py has reshaped the nose and tail.
    // (longitudinal position, height) in metres, including clearance for LOD chords.
    static readonly (float z, float y)[] DeckContact = {
        (2.040f,.971f), (2.030f,.983f), (2.001f,1.000f), (1.872f,1.046f),
        (1.831f,1.052f), (1.791f,1.058f), (1.750f,1.066f), (1.593f,1.083f),
        (1.437f,1.101f), (1.280f,1.120f), (1.078f,1.1335f), (.875f,1.147f),
        (.795f,1.152f), (.754f,1.154f)
    };
    static readonly (float z, float y)[] RoofContact = {
        (.193f,1.615f), (.178f,1.616f), (.150f,1.622f), (.096f,1.633f),
        (.034f,1.637f), (-.028f,1.640f), (-.090f,1.644f), (-.270f,1.647f),
        (-.450f,1.650f), (-.630f,1.653f), (-.817f,1.652f), (-1.003f,1.650f),
        (-1.190f,1.649f), (-1.377f,1.646f), (-1.565f,1.642f), (-1.752f,1.639f),
        (-1.795f,1.634f), (-1.837f,1.628f), (-1.880f,1.623f), (-1.915f,1.618f),
        (-1.924f,1.614f)
    };

    static Vector3 DeckFoot(float u, int row, int wing)
    {
        var (z, y) = DeckContact[row];
        float x = wing == 0 ? .719f*u : wing*Lerp(.707f,.853f,.5f+.5f*u);
        float crown = Min(1, Sqr(x/.711f));
        float rake = .029f*InverseLerp(.46f,.825f,Abs(x))*InverseLerp(1.872f,1.921f,z);
        float bow = Lerp(.019f,.042f,InverseLerp(2.038f,.774f,z));
        y -= .005f*crown;
        if (wing == 0)
            // Bridge the narrow raised spine even between collapsed vertices.
            y += .0055f*InverseLerp(.335f,.155f,Abs(x))*InverseLerp(2.001f,1.921f,z);
        else
        {
            float side = InverseLerp(.715f,.851f,Abs(x));
            y += (.011f+.009f*side)*InverseLerp(1.920f,2.010f,z) - .018f*side;
            // The roots of the A-pillars stand proud of the sloped fender.
            y += .012f*InverseLerp(.950f,.835f,z);
        }
        return new Vector3(x,y,z-crown*(bow+rake));
    }

    static (Vector3,Vector3) Deck(float u, float t, int row, int wing)
    {
        float x = wing == 0 ? .719f*u : wing*Lerp(.698f,.875f,.5f+.5f*u);
        float edge = Clamp01((Abs(x)-.825f)/.048f);
        float f = Min(1, Sqr(x/.715f));
        float z = Lerp(2.132f-.016f*f, .722f-.055f*f, t);
        float h = Height(-z,(-2.122f,.965f),(-2.085f,.992f),(-2.043f,1.003f),(-1.75f,1.062f),(-1.28f,1.117f),(-.748f,1.152f));
        // Match the curved leading edge and the raked lamp corners (sections.py).
        z -= (.084f+.029f*InverseLerp(.46f,.825f,Abs(x)))*InverseLerp(1.87f,1.995f,z);
        var seat = new Vector3(x,h-.009f*f-.039f*edge*edge,z);
        float roll = Min(1-edge, Clamp01(23*t));
        var top = seat + Vector3.up*(.081f*Sqrt(roll)*(1+Ripple(seat))-.023f*(1-roll));
        top.z += .053f*Pow(1-t,15);
        if (wing != 0) top.y += .032f*SmoothStep(0,1,InverseLerp(.728f,.88f,Abs(x)))*Pow(1-edge, .23f);
        return (DeckFoot(u,row,wing),top);
    }

    static Vector3 RoofFoot(float u, int row)
    {
        var (z, y) = RoofContact[row];
        float x = .722f*u;
        float header = InverseLerp(.080f,.140f,z)*InverseLerp(.500f,.640f,Abs(x));
        float gutter = InverseLerp(.637f,.695f,Abs(x));
        y += .011f*gutter + .004f*header - .019f*Sqr(x/.712f) - .012f*Pow(x/.712f,10);
        // Cover the shallow luggage runners behind the sunroof, leaving the rack exposed.
        y += .0065f*InverseLerp(.365f,.625f,-z)*InverseLerp(1.910f,1.750f,-z)*InverseLerp(.590f,.420f,Abs(x));
        z -= .055f*Sqr(x/.817f)*InverseLerp(.043f,.183f,z);
        return new Vector3(x,y,z);
    }

    static (Vector3,Vector3) Roof(float u, float t, int row)
    {
        float z = Lerp(.218f,-1.988f,t);
        float x = .751f*u;
        float y = Height(-z,(-.183f,1.61f),(-.096f,1.628f),(.09f,1.639f),(.63f,1.648f),(1.19f,1.644f),(1.752f,1.631f),(1.95f,1.603f));
        z -= .055f*Sqr(x/.817f)*Pow(1-t,22);
        var seat = new Vector3(x,y-.025f*u*u-.019f*Pow(u,10),z);
        float depth = .109f*(1+Ripple(seat))-.113f*Pow(u,26);
        // Roll the ends into the banks on the two screens. The raked hatch
        // moves the outer snow surface aft even when the panes meet at rest.
        float front = Pow(1-t, 48), rear = Pow(t, 48);
        var top = seat + Vector3.up*depth;
        top.y -= .037f*front*(1-Pow(u,12));
        if (rear > 0)
        {
            var seam = Screen(u, 0, false).Item2;
            top.z += (seam.z + 1.988f - .006f)*rear;
            top.y = Lerp(top.y, seam.y - .008f, rear);
        }
        return (RoofFoot(u,row),top);
    }

    static (Vector3,Vector3) Screen(float u, float t, bool front)
    {
        float v = front ? t : 1-t;
        float x = u * (front ? Lerp(.863f,.751f,v) : Lerp(.85f,.751f,v));
        float y = front ? Lerp(1.125f,1.606f,v) : Lerp(1.036f,1.616f,v);
        float z = front ? .760f-(y-1.148f)*(.577f/.426f)-.055f*Sqr(x/.817f) :
            -2.273f + (y-1.048f)*.573f+.015f*Sqr(x/.653f);
        if (!front) y += .038f*InverseLerp(1.019f,1.069f,y)*InverseLerp(1.56f,1.07f,y);
        var seat = new Vector3(x,y,z);
        float edge = Pow(u,22);
        float depth = (front ? .069f : .067f)*(1+Ripple(seat)) - .071f*edge;
        var top = seat + new Vector3(0,(front ? .76f : .50f)*depth+.052f*Pow(v,9), (front ? .70f : -.87f)*depth);
        if (!front) top.z += .077f*Pow(1-v,14);
        // Allow for chord error in the last frame before the blade-contact film takes over.
        seat += .002f * (front ? new Vector3(0,.8045f,.594f) : new Vector3(0,.50f,-.87f));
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
        var model = root.transform.Find("ZJ");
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
        Add(body,"Снег · ZJ Body",Cap(body,22,RoofContact.Length-1,Roof),snow);
        Add(hood,"Снег · ZJ Hood",Cap(hood,18,DeckContact.Length-1,(u,v,j)=>Deck(u,v,j,0)),snow);
        foreach (int sideSign in new[] {-1,1})
            Add(body,"Снег · ZJ Fender "+sideSign,Cap(body,6,DeckContact.Length-1,(u,v,j)=>Deck(u,v,j,sideSign),sideSign<0),snow);
        foreach (var f in model.GetComponentsInChildren<MeshFilter>(true).Where(f => f.name.StartsWith("Glass_")))
        {
            var pane = f.transform;
            if (f.name == "Glass_Sunroof") continue; // Roof covers the closed sunroof.
            bool front = f.name == "Glass_Windshield";
            bool lateral = !front && f.name != "Glass_Rear";
            var normal = lateral ? new Vector3(f.name.EndsWith("L") ? -1 : 1, .21f, 0).normalized :
                front ? new Vector3(0, 1.3545f, 1f).normalized : new Vector3(0, .621f, -1).normalized;
            if (lateral) Add(pane, "Glass edge snow " + f.name, Pane(pane, normal, true), side);
            else
            {
                Add(pane, "Снег · ZJ " + f.name, Cap(pane,20,10,(u,v,_)=>Screen(u,v,front)), snow);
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
        Debug.Log($"ZJ weather: {caps.arraySize} layers");
    }
}
