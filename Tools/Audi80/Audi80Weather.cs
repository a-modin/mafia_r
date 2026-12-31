// Editor-only generator. Run in a validation copy with Audi80Import.cs.
using System;
using System.Collections.Generic;
using System.Linq;
using Driving;
using UnityEditor;
using UnityEngine;
using static UnityEngine.Mathf;
using Object = UnityEngine.Object;

public static class Audi80Weather
{
    const string Dir = "Assets/Driving/Models/Audi80/";
    const string Folder = Dir + "Snow/";
    // Project onto the sloped windscreen along the direction of the blades.
    static readonly Vector3 Projection = new(.533f, -.846f, .386f);

    public static void Build()
    {
        string prefab = Dir + "Audi80 Parked.prefab";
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
            var normal = new Vector3(.375f*x, .68f/.428f, 1).normalized;
            var up = new Vector3(0, 1, -.68f/.428f).normalized;
            var across = Vector3.Cross(up, normal);
            Vector3 Tip(float t) => across*t + up*.093f + normal*(.002f - .099f*t*t);
            a[i] = Tip(.134f);
            b[i] = Tip(.622f);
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

    [Serializable] class Sheet
    {
        public string name, parent;
        public int cols, rows;
        public float[] seat, full;

        public Mesh Bake(Transform panel)
        {
            Vector3[] Points(float[] coords) => Enumerable.Range(0, coords.Length/3)
                .Select(i => new Vector3(coords[3*i], coords[3*i+1], coords[3*i+2])).ToArray();
            var faces = new List<int>();
            for (int j = 0; j < rows; j++)
            for (int i = 0; i < cols; i++)
            {
                int a = j * (cols + 1) + i, b = a + cols + 1;
                faces.Add(a); faces.Add(a+1); faces.Add(b+1);
                faces.Add(a); faces.Add(b+1); faces.Add(b);
            }
            return Layer(panel, Points(seat), Points(full), faces);
        }
    }

    [Serializable] class Covers { public Sheet[] items; }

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
        // Follow the local crown of each pane, including the swept corners.
        var normals = new Vector3[vertices.Count];
        for (int i = 0; i < faces.Count; i += 3)
        {
            int a = faces[i], b = faces[i+1], c = faces[i+2];
            var n = Vector3.Cross(vertices[b]-vertices[a], vertices[c]-vertices[a]);
            normals[a] += n; normals[b] += n; normals[c] += n;
        }
        float lo = vertices.Min(p => p.y), hi = vertices.Max(p => p.y);

        var edge = new Vector2[vertices.Count];
        var seat = new Vector3[vertices.Count]; var top = new Vector3[vertices.Count];
        for (int i = 0; i < vertices.Count; i++)
        {
            var p = vertices[i]; float t = InverseLerp(lo, hi, p.y);
            edge[i] = new Vector2(t, 0);
            seat[i] = p + normals[i].normalized * (side ? .0025f : .0018f);
            top[i] = seat[i];
        }
        return Layer(panel, seat, top, faces, edge);
    }

    public static void Apply(GameObject root)
    {
        if (!AssetDatabase.IsValidFolder(Dir + "Snow")) AssetDatabase.CreateFolder(Dir.TrimEnd('/'), "Snow");
        var snow = AssetDatabase.LoadAssetAtPath<Material>("Assets/Driving/Models/Bench/Resources/Bench Snow.mat");
        var side = AssetDatabase.LoadAssetAtPath<Material>("Assets/Driving/Materials/Vehicles/Side Window Snow.mat");
        var model = root.transform.Find("Audi80");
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
        var sheets = JsonUtility.FromJson<Covers>(System.IO.File.ReadAllText("Artifacts/Audi80/caps.json"));
        foreach (var sheet in sheets.items)
        {
            var panel = model.Find(sheet.parent);
            Add(panel, "Снег · Audi80 " + sheet.name, sheet.Bake(panel), snow);
        }
        foreach (var f in model.GetComponentsInChildren<MeshFilter>(true).Where(f => f.name.StartsWith("Glass_")))
        {
            var pane = f.transform;
            bool front = f.name == "Glass_Windshield";
            bool lateral = !front && f.name != "Glass_Rear";
            var normal = lateral ? new Vector3(f.name.EndsWith("L") ? -1 : 1, .21f, 0).normalized :
                front ? new Vector3(0, 1.589f, 1f).normalized : new Vector3(0, 1.80f, -1).normalized;
            if (lateral) Add(pane, "Glass edge snow " + f.name, Pane(pane, normal, true), side);
            else
            {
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
        root.GetComponent<VehicleGrime>().Percent = 15;
        Debug.Log($"Audi80 weather: {caps.arraySize} layers");
    }
}
