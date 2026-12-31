// Editor-only generator. Run Build for snow alone, or Apply from ZazImport.
using System;
using System.Collections.Generic;
using System.Linq;
using Driving;
using UnityEditor;
using UnityEngine;
using static UnityEngine.Mathf;
using Object = UnityEngine.Object;

public static class ZazWeather
{
    const string Dir = "Assets/Driving/Models/ZAZ968M/";
    const string Folder = Dir + "Snow/";
    // Project onto the sloped windscreen along the direction of the blades.
    static readonly Vector3 Projection = new(.7885f, -.615f, -.09f);

    public static void Build()
    {
        string prefab = Dir + "ZAZ968M Parked.prefab";
        using (var edit = new PrefabUtility.EditPrefabContentsScope(prefab))
            Apply(edit.prefabContentsRoot);
        AssetDatabase.SaveAssets();
        // A snow-only rebuild must not reorder or regenerate the other cars.
        var catalog = Resources.Load<VehicleLodCatalog>("VehicleLodCatalog");
        var original = catalog.entries.ToArray();
        var engines = catalog.underHood.ToList();
        VehicleLodBuilder.Build();
        bool IsCap(VehicleLodCatalog.Entry entry) =>
            AssetDatabase.GetAssetPath(entry.source).StartsWith(Folder, StringComparison.Ordinal);
        var updated = catalog.entries.Where(IsCap).ToDictionary(e => e.source);
        catalog.entries.Clear();
        foreach (var entry in original)
        {
            if (!IsCap(entry)) catalog.entries.Add(entry);
            else if (updated.Remove(entry.source, out var replacement)) catalog.entries.Add(replacement);
        }
        catalog.entries.AddRange(updated.Values);
        catalog.underHood = engines;
        EditorUtility.SetDirty(catalog);
        AssetDatabase.SaveAssets();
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

    // Sample the rubber strip's endpoints (body.py) through the actual clip.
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
            var normal = new Vector3(0, .78f, 1).normalized;
            var up = new Vector3(0, 1, -.78f).normalized;
            Vector3 Tip(float t) => Vector3.left * t + up * .071f + normal * ((x < 0 ? .004f : -.004f) - .04f * (Sqr(x - t) - x * x));
            a[i] = Tip(.095f);
            b[i] = Tip(.451f);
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

    // Sections in car space, taken from layout.stations and body.py. Build a single
    // surface first. The moving lids and the two panes inherit the same seam
    // positions, settlement targets and normals as the fixed parts of the shell.
    enum Part { Roof, Wings, Front, Rear, Screen, Backlight }
    struct Sample
    {
        public Vector3 seat, snow, normal, settledNormal;
        public Sample(Vector3 seat, Vector3 snow)
        {
            this.seat = seat;
            this.snow = snow + Vector3.up * (.65f * Ripple(seat) * (snow - seat).magnitude);
            normal = settledNormal = default;
        }
    }

    static Dictionary<Part, Mesh> Drifts(Transform model)
    {
        const int half = 7, rim = 5, mid = half + rim, stride = mid * 2 + 1;
        float[] across = { 0, .18f, .36f, .53f, .69f, .83f, .94f, 1 };
        var points = new List<Sample>();
        var pieces = new Dictionary<Part, List<int>>();
        var edges = new Dictionary<(int, int), Part>();
        void Face(Part part, int a, int b, int c)
        {
            if (!pieces.TryGetValue(part, out var faces)) pieces[part] = faces = new();
            faces.Add(a); faces.Add(b); faces.Add(c);
            var p = points[a]; var q = points[b]; var r = points[c];
            // Use centimetres for the area weights. At the rolled corners a cross
            // product in metres can fall below Unity's normalization threshold.
            var n = Vector3.Cross(100 * (q.snow - p.snow), 100 * (r.snow - p.snow));
            var s = Vector3.Cross(100 * (q.seat - p.seat), 100 * (r.seat - p.seat)).normalized;
            p.normal += n; q.normal += n; r.normal += n;
            p.settledNormal += s; q.settledNormal += s; r.settledNormal += s;
            points[a] = p; points[b] = q; points[c] = r;
            edges[(a, b)] = edges[(b, c)] = edges[(c, a)] = part;
        }
        // Each end runs inwards from the rolled lip to the roof header.
        var rows = new List<(Sample[] row, Part panel, Part sides)>();
        void Row(Part panel, Part sides, Func<float, int, Sample> sample)
        {
            var row = new Sample[stride];
            for (int i = -mid; i <= mid; i++)
                row[i + mid] = sample(Sign(i) * across[Min(Abs(i), half)], Max(0, Abs(i) - half));
            rows.Add((row, panel, sides));
        }
        void End(bool front)
        {
            var panel = front ? Part.Front : Part.Rear;
            float sign = front ? 1 : -1;
            float lid = front ? .562f : .572f;
            void Deck(float z, float crown, float width, float waist, float rise, float roll = 0)
            {
                Row(panel, Part.Wings, (u, j) =>
                {
                    float d = j / (float)rim;
                    float arc = Sin(1.48f * d);
                    float x = u * Lerp(lid, width, arc);
                    float y = crown - .018f * u * u;
                    float lip = 1 - Cos(PI * d * .5f);
                    // The ribs on both lids rise 8 mm above the nominal crown.
                    float rib = .008f * Clamp01(1 - Abs(Abs(x) - .335f) / .094f);
                    float footHeight = Lerp(y + .009f + rib, waist, Pow(lip, 2.4f));
                    var foot = new Vector3(x, footHeight, sign * z);
                    float border = waist - .005f + .029f * Ripple(foot);
                    var top = new Vector3(x + u * (.022f * d - .012f * Pow(d, 9)),
                        Lerp(y + rise, border, lip), sign * (z + roll * (1 - .7f * d)));
                    return new Sample(foot, top);
                });
            }
            if (front)
            {
                Deck(1.630f, .843f, .650f, .803f, -.004f);
                Deck(1.629f, .843f, .654f, .803f, .023f, .013f);
                Deck(1.613f, .858f, .663f, .805f, .044f, .016f);
                Deck(1.580f, .872f, .680f, .807f, .052f, .009f);
                Deck(1.540f, .885f, .700f, .810f, .056f);
                Deck(1.435f, .893f, .706f, .812f, .060f);
                Deck(1.300f, .904f, .715f, .815f, .062f);
                Deck(1.080f, .915f, .728f, .820f, .063f);
                Deck(.900f, .920f, .733f, .823f, .064f);
                Deck(.766f, .923f, .736f, .825f, .070f);
            }
            else
            {
                Deck(1.920f, .840f, .660f, .818f, -.004f);
                Deck(1.919f, .841f, .662f, .818f, .023f, .013f);
                Deck(1.903f, .859f, .673f, .819f, .042f, .016f);
                Deck(1.870f, .882f, .696f, .820f, .052f, .009f);
                Deck(1.820f, .900f, .702f, .822f, .056f);
                Deck(1.710f, .914f, .715f, .828f, .059f);
                Deck(1.540f, .927f, .721f, .829f, .061f);
                Deck(1.380f, .931f, .726f, .830f, .063f);
                Deck(1.215f, .935f, .730f, .830f, .067f);
            }
            foreach (float t in new[] { 0f, .10f, .22f, .38f, .55f, .73f, .88f, .96f, 1f })
            {
                var glass = front ? Part.Screen : Part.Backlight;
                Row(t == 0 ? Part.Wings : glass, t == 0 ? Part.Wings : Part.Roof, (u, j) =>
                {
                    float d = j / (float)rim;
                    float h = .919f + .424f * t;
                    float width = .676f - .100f * t;
                    float z = front ? .726f - .331f * t : 1.190f - .275f * t;
                    float f = u * Lerp(.924f, 1, d);
                    float x = width * f;
                    float bow = .064f * f * f;
                    if (front)
                        bow = Lerp(.0507f * x*x + (.064f - .0507f * width*width) * Pow(Abs(f),18),
                                   bow, InverseLerp(.94f, 1, t));
                    float foot = Clamp01(1 - t / .22f);
                    float head = InverseLerp(.76f, 1, t);
                    float edge = 1 - Cos(d * PI * .5f);
                    var seat = new Vector3(x + Sign(u) * foot * d * .053f,
                        h + .003f - edge * (.008f + .057f * foot), sign * (z - bow + .003f));
                    // Offset along the glass normal where the blades sweep. Soften
                    // the turn onto the horizontal cowl and the top of the roof.
                    float inset = Lerp(front ? .045f : .048f, .019f, foot);
                    float lift = Lerp(.036f, front ? .081f : .087f, foot * foot);
                    float outer = h - .036f - .046f * foot + .045f * Ripple(seat);
                    var top = new Vector3(x + Sign(u) * (Sin(2.6f * d) * .026f + (.007f + .053f * foot) * d),
                        Lerp(h + Lerp(lift, .049f, head) - .008f * u*u, outer, edge),
                        sign * (z + Lerp(inset - (front ? .026f : .042f) * f*f, front ? -.094f : -.084f, edge)));
                    return new Sample(seat, top);
                });
            }
        }
        End(true);
        foreach (var (v, crown) in new[] {
            (.019f,1.358f), (.055f,1.374f), (.123f,1.388f), (.232f,1.395f), (.39f,1.399f),
            (.50f,1.400f), (.665f,1.397f), (.82f,1.389f), (.91f,1.380f), (.96f,1.366f), (.983f,1.355f) })
        {
            Row(Part.Roof, Part.Roof, (u,j) =>
            {
                float d = j / (float)rim;
                float f = u * Lerp(.924f, 1, d);
                float z = Lerp(.395f - .064f*f*f, -.915f + .064f*f*f, v);
                float edge = 1 - Cos(d * PI * .5f);
                float rise = crown - 1.343f;
                float y = crown - rise * (.36f * u*u + .64f * edge);
                var seat = new Vector3(.576f*f, y + .010f, z);
                float h = crown + .067f - (.012f + .27f * rise) * u*u;
                var top = new Vector3(.576f*f + Sign(u)*(.026f*Sin(2.6f*d) + .007f*d),
                    Lerp(h,1.312f + .055f * Ripple(seat), edge), z);
                return new Sample(seat, top);
            });
        }
        int start = rows.Count;
        End(false);
        rows.Reverse(start, rows.Count - start);
        // Round both roof headers and the feet of the pillars before splitting.
        // Leave the two narrow end rolls and the settled contact points intact.
        for (int pass = 0; pass < 2; pass++)
        for (int i = 0; i < stride; i++)
        {
            var previous = rows[2].row[i].snow;
            for (int r = 3; r < rows.Count - 3; r++)
            {
                var current = rows[r].row[i].snow;
                var next = rows[r+1].row[i].snow;
                rows[r].row[i].snow = .25f * (previous + 2 * current + next);
                previous = current;
            }
        }
        for (int r = 0; r < rows.Count; r++)
        {
            points.AddRange(rows[r].row);
            if (r == 0) continue;
            var band = rows[r > start ? r - 1 : r];
            for (int i = 0; i < stride-1; i++)
            {
                var part = r == start ? Part.Roof : i < rim || i >= stride-1-rim ? band.sides : band.panel;
                int a = (r - 1) * stride + i, b = a + stride;
                Face(part, a, a + 1, b);
                Face(part, a + 1, b + 1, b);
            }
        }

        Transform Parent(Part p) => model.Find(p switch {
            Part.Front => "Hood", Part.Rear => "Trunk", Part.Screen => "Glass_Windshield",
            Part.Backlight => "Glass_Rear", _ => "Body" });
        var result = new Dictionary<Part, Mesh>();
        foreach (var (part, faces) in pieces)
        {
            var panel = Parent(part);
            var toLocal = panel.worldToLocalMatrix * model.root.localToWorldMatrix;
            var indices = new Dictionary<int, int>();
            var seat = new List<Vector3>(); var top = new List<Vector3>();
            var normals = new List<Vector3>(); var thin = new List<Vector3>();
            var triangles = new List<int>();
            int Index(int i)
            {
                if (indices.TryGetValue(i, out int index)) return index;
                var p = points[i];
                indices[i] = index = seat.Count;
                seat.Add(p.seat); top.Add(p.snow);
                normals.Add(toLocal.MultiplyVector(p.normal).normalized);
                thin.Add(toLocal.MultiplyVector(p.settledNormal).normalized);
                return index;
            }
            foreach (int i in faces) triangles.Add(Index(i));
            // Close the vertical cut exposed when a lid opens. Keep these faces
            // separate from the top so the fold doesn't affect its shading.
            foreach (var ((a,b), owner) in edges)
            {
                if (owner != part || !edges.TryGetValue((b,a), out var other) || other == part) continue;
                if (part != Part.Front && part != Part.Rear && other != Part.Front && other != Part.Rear) continue;
                int k = top.Count;
                var p = points[a]; var q = points[b];
                var n = toLocal.MultiplyVector(Vector3.Cross(100 * (q.snow - p.snow), 100 * (p.snow - p.seat))).normalized;
                foreach (var v in new[] {p, q})
                {
                    var foot = v.seat - .008f * Vector3.up;
                    seat.Add(v.seat); seat.Add(foot);
                    top.Add(Vector3.Lerp(v.snow, v.seat, .006f)); top.Add(foot);
                    normals.Add(n); normals.Add(n); thin.Add(n); thin.Add(n);
                }
                triangles.AddRange(new[] {k+2,k,k+1, k+2,k+1,k+3});
            }
            var mesh = Layer(panel, seat.ToArray(), top.ToArray(), triangles);
            mesh.SetNormals(normals);
            mesh.SetUVs(3, thin);
            result.Add(part, mesh);
        }
        return result;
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
            {
                faces.Add(Index(a)); faces.Add(Index(b)); faces.Add(Index(c));
            }
        }
        float lo = vertices.Min(p => p.y), hi = vertices.Max(p => p.y);
        var edge = new Vector2[vertices.Count];
        var seat = new Vector3[vertices.Count];
        for (int i = 0; i < vertices.Count; i++)
        {
            var p = vertices[i]; float t = InverseLerp(lo, hi, p.y);
            edge[i] = new Vector2(t, 0);
            seat[i] = p + normal * (side ? .0025f : .0018f);
        }
        return Layer(panel, seat, seat, faces, edge);
    }

    public static void Apply(GameObject root)
    {
        if (!AssetDatabase.IsValidFolder(Dir + "Snow")) AssetDatabase.CreateFolder(Dir.TrimEnd('/'), "Snow");
        var snow = AssetDatabase.LoadAssetAtPath<Material>("Assets/Driving/Models/Bench/Resources/Bench Snow.mat");
        var side = AssetDatabase.LoadAssetAtPath<Material>("Assets/Driving/Materials/Vehicles/Side Window Snow.mat");
        var model = root.transform.Find("ZAZ968M");
        var renderers = new List<MeshRenderer>();
        void Add(Transform panel, string label, Mesh mesh, Material mat)
        {
            var child = panel.Find(label);
            if (!child)
            {
                child = new GameObject(label, typeof(MeshFilter), typeof(MeshRenderer)).transform;
                child.SetParent(panel, false);
            }
            child.GetComponent<MeshFilter>().sharedMesh = Save(mesh, label == "Bumper snow Body" ? "Snow Wings" : label.Replace("Снег · ", "Snow "));
            var r = child.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat; r.enabled = false; renderers.Add(r);
        }
        var drifts = Drifts(model);
        Add(model.Find("Body"), "Снег · Body", drifts[Part.Roof], snow);
        // VehicleSnowCover follows body dents on this layer and emits powder only from the roof.
        Add(model.Find("Body"), "Bumper snow Body", drifts[Part.Wings], snow);
        Add(model.Find("Hood"), "Снег · Hood", drifts[Part.Front], snow);
        Add(model.Find("Trunk"), "Снег · Trunk", drifts[Part.Rear], snow);
        foreach (var f in model.GetComponentsInChildren<MeshFilter>(true).Where(f => f.name.StartsWith("Glass_")))
        {
            var pane = f.transform;
            bool front = f.name == "Glass_Windshield";
            bool lateral = !front && f.name != "Glass_Rear";
            var normal = lateral ? new Vector3(f.name.EndsWith("_L") ? -1 : 1, .21f, 0).normalized :
                front ? new Vector3(0, .78f, 1f).normalized : new Vector3(0, .62f, -1).normalized;
            if (lateral) Add(pane, "Glass edge snow " + f.name, Pane(pane, normal, true), side);
            else
            {
                Add(pane, "Снег · " + f.name, drifts[front ? Part.Screen : Part.Backlight], snow);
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
        root.GetComponent<VehicleGrime>().Percent = 50;
        Debug.Log($"ZAZ weather: {caps.arraySize} layers");
    }
}
