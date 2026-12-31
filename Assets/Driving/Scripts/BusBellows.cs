using UnityEngine;

namespace Driving
{
    [DefaultExecutionOrder(510)] // Follow cover erosion and the roof LOD in the same frame.
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class BusBellows : MonoBehaviour
    {
        public Transform rear;
        public const float HalfGap = .86f;
        internal const int FoldsPerHalf = 8;
        internal const int HalfPanels = 2 * FoldsPerHalf;
        internal const float FrameHalfWidth = .064f;
        // Front seat, shoulder, bevels and rear seat of the painted hoop.
        static readonly Vector2[] FrameSection =
        {
            new(FrameHalfWidth, 0), new(FrameHalfWidth, .89f), new(.053f, 1),
            new(-.053f, 1), new(-FrameHalfWidth, .89f), new(-FrameHalfWidth, 0)
        };
        const int RearStart = HalfPanels + 1;
        const float Panel = .111f;
        // The skirt follows the body sill, independently of the passenger deck.
        const float Sill = -.60f, Deck = .105f, InnerWidth = 1.115f;
        static readonly Vector3[] Profile =
        {
            new(InnerWidth, Sill + .035f, 0), new(InnerWidth, 1.89f, 0), new(1.02f, 1.985f, 0),
            new(-1.02f, 1.985f, 0), new(-InnerWidth, 1.89f, 0), new(-InnerWidth, Sill + .035f, 0),
            new(-1.08f, Sill, 0), new(1.08f, Sill, 0)
        };
        // Right half, from the sill to the roof centre. XY follows the octagonal
        // fabric seat. ZW follows the rolled eave and crown of the FBX sections.
        static readonly Vector4[] FrameSide =
        {
            new(1.080f, Sill, 1.175f, Sill),
            new(InnerWidth, Sill + .035f, 1.203f, -.565f),
            new(InnerWidth, -.320f, 1.227f, -.320f),
            new(InnerWidth, .825f, 1.231f, .825f),
            new(InnerWidth, 1.840f, 1.161f, 1.930f),
            new(InnerWidth, 1.890f, 1.157f, 2.025f),
            new(1.100f, 1.905f, 1.151f, 2.051f),
            new(1.080f, 1.925f, 1.134f, 2.078f),
            new(1.060f, 1.945f, 1.105f, 2.099f),
            new(1.040f, 1.965f, 1.067f, 2.110f),
            new(1.020f, 1.985f, 1.030f, 2.116f),
            new(.940f, 1.985f, .980f, 2.116f),
            new(.710f, 1.985f, .735f, 2.1335f),
            new(.470f, 1.985f, .490f, 2.146f),
            new(.235f, 1.985f, .245f, 2.1535f),
            new(0, 1.985f, 0, 2.156f)
        };
        static int FramePoints => 2 * FrameSide.Length - 1;

        static Vector3[] MakeFrame()
        {
            // Share vertices along the curved perimeter, split across the bevel.
            // The final strip joins the two seats on the passenger side.
            int n = FramePoints;
            var frame = new Vector3[FrameSection.Length * 2 * n];
            for (int i = 0; i < FrameSection.Length; i++)
            for (int k = 0; k < 2; k++)
            for (int j = 0; j < n; j++)
            {
                Vector2 section = FrameSection[(i+k) % FrameSection.Length];
                bool left = j >= FrameSide.Length;
                Vector4 p = FrameSide[left ? n-1-j : j];
                float x = Mathf.Lerp(p.x, p.z, section.y);
                frame[(2*i+k)*n+j] = new Vector3(left ? -x : x, Mathf.Lerp(p.y,p.w,section.y), section.x);
            }
            return frame;
        }
        static readonly Vector3[] Frame = MakeFrame();
        static readonly Vector3[] Outward =
        {
            Vector3.right, new(.49f, 1, 0), new(.4f, 1, 0), new(-.4f, 1, 0),
            new(-.49f, 1, 0), Vector3.left, Vector3.left, Vector3.right
        };
        readonly Vector3[] rings = new Vector3[(RearStart + HalfPanels + 1) * Profile.Length];
        // Opposite winding and independent normals on the passenger side.
        static int SkinSize => 2 * HalfPanels * Profile.Length * 4;
        static int FrameStart => SkinSize * 2 + 8; // two deck quads
        readonly Vector3[] vertices = new Vector3[FrameStart + Frame.Length];
        Mesh mesh;
        SnowBridge snow;
        bool shaped;
        Vector3 shapedOffset;
        Quaternion shapedBend;

        void Awake()
        {
            mesh = new Mesh { name = "Ikarus • bellows" };
            mesh.MarkDynamic();
            GetComponent<MeshFilter>().sharedMesh = mesh;
            var fabric = new int[FrameStart / 4 * 6];
            var relief = new Color32[vertices.Length];
            Color32 valley = new(65,65,65,255);
            for (int v = 0, t = 0; v < FrameStart; v += 4)
            {
                bool inside = v >= SkinSize && v < 2 * SkinSize;
                int b = inside ? v+3 : v+1, d = inside ? v+1 : v+3;
                fabric[t++] = v; fabric[t++] = b; fabric[t++] = v+2;
                fabric[t++] = v; fabric[t++] = v+2; fabric[t++] = d;
                bool rising = (v / (4 * Profile.Length)) % 2 == 0;
                relief[v] = relief[v+3] = rising != inside ? valley : Color.white;
                relief[v+1] = relief[v+2] = rising != inside ? Color.white : valley;
            }
            for (int v = 2 * SkinSize; v < vertices.Length; v++) relief[v] = Color.white;
            int n = FramePoints;
            var hoop = new int[FrameSection.Length * n * 6];
            int index = 0;
            for (int i = 0; i < FrameSection.Length; i++)
            for (int j = 0; j < n; j++)
            {
                int start = FrameStart + 2*i*n;
                int a = start+j, b = start+(j+1)%n;
                hoop[index++] = a; hoop[index++] = a+n; hoop[index++] = b+n;
                hoop[index++] = a; hoop[index++] = b+n; hoop[index++] = b;
            }
            mesh.vertices = vertices;
            mesh.colors32 = relief;
            mesh.subMeshCount = 2;
            mesh.SetTriangles(fabric, 0);
            mesh.SetTriangles(hoop, 1);
            var cover = GetComponentInParent<VehicleSnowCover>();
            if (cover && cover.transform.Find("Body/Снег · Body") is Transform roof)
                snow = new SnowBridge(transform, cover, roof.GetComponent<MeshRenderer>());
            LateUpdate();
        }

        void LateUpdate()
        {
            if (!rear) return;
            var camera = Application.isPlaying ? Camera.main : null;
            TopDownCamera view = null;
            if (camera) camera.TryGetComponent(out view);
            RefreshShape(view);
        }

        internal bool RefreshShape(TopDownCamera view)
        {
            var bend = Quaternion.Inverse(transform.rotation) * rear.rotation;
            if (shaped && view && !view.SphereReachesView(transform.position, 6f))
            {
                // A turn out of sight can still split the snow on the roof.
                snow?.ObserveBend(bend);
                return false;
            }
            var offset = transform.InverseTransformPoint(rear.position);
            // Compare in joint space so that moving both sections together is free.
            if (shaped && (offset - shapedOffset).sqrMagnitude < 1e-8f &&
                (shapedBend.Equals(bend) || Mathf.Abs(Quaternion.Dot(shapedBend, bend)) >= .99999994f))
            {
                snow?.Update(shapedOffset, shapedBend, rings);
                return false;
            }
            Shape(offset, bend);
            shaped = true;
            shapedOffset = offset;
            shapedBend = bend;
            mesh.vertices = vertices;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return true;
        }

        internal void Shape(Vector3 offset, Quaternion bend)
        {
            int n = Profile.Length;
            Quaternion middle = Quaternion.Slerp(Quaternion.identity, bend, .5f);
            Vector3 pivot = offset * .5f;
            ShapeHalf(0, Vector3.zero, Quaternion.identity, HalfGap, pivot, middle, FrameHalfWidth);
            ShapeHalf(RearStart, pivot, middle, -FrameHalfWidth, offset, bend, -HalfGap);

            for (int i = 0; i < Frame.Length; i++)
                vertices[FrameStart+i] = pivot + middle * Frame[i];

            int v = 0;
            for (int half = 0; half < 2; half++)
            for (int i = 0; i < HalfPanels; ++i)
            for (int j = 0; j < n; ++j)
            {
                int start = (half * RearStart + i) * n;
                int a = start+j, b = start+(j+1)%n;
                vertices[v++] = rings[a]; vertices[v++] = rings[a+n];
                vertices[v++] = rings[b+n]; vertices[v++] = rings[b];
            }
            System.Array.Copy(vertices, 0, vertices, v, v);
            v *= 2;

            // Both deck halves share the centre seam and meet the floors above the drawbar.
            Vector3 right = new(InnerWidth, Deck, 0), left = new(-InnerWidth, Deck, 0);
            Vector3 front = Vector3.forward * HalfGap;
            vertices[v++] = right + front;
            vertices[v++] = pivot + middle * right;
            vertices[v++] = pivot + middle * left;
            vertices[v++] = left + front;
            vertices[v++] = pivot + middle * right;
            vertices[v++] = offset + bend * (right - front);
            vertices[v++] = offset + bend * (left - front);
            vertices[v] = pivot + middle * left;
            snow?.Update(offset, bend, rings);
        }

        void ShapeHalf(int start, Vector3 from, Quaternion first, float z0,
            Vector3 to, Quaternion last, float z1)
        {
            int n = Profile.Length;
            for (int i = 0; i <= FoldsPerHalf; i++)
            {
                float t = (float)i / FoldsPerHalf;
                Quaternion rotation = Quaternion.Slerp(first, last, t);
                Vector3 centre = Vector3.Lerp(from, to, t) + rotation * Vector3.forward * Mathf.Lerp(z0, z1, t);
                for (int j = 0; j < n; j++)
                    rings[(start + 2*i)*n+j] = centre + rotation * Profile[j];
            }

            // Each rib is the apex of an isosceles triangle. Solve it separately
            // around the perimeter so pitch, roll and yaw can act together.
            for (int i = 0; i < FoldsPerHalf; i++)
            {
                Quaternion mid = Quaternion.Slerp(first, last, (i + .5f) / FoldsPerHalf);
                for (int j = 0; j < n; j++)
                {
                    int k = (start + 2*i)*n+j;
                    Vector3 span = rings[k+2*n] - rings[k];
                    Vector3 normal = Vector3.ProjectOnPlane(mid * Outward[j], span).normalized;
                    float depth = Mathf.Sqrt(Mathf.Max(0, Panel * Panel - .25f * span.sqrMagnitude));
                    rings[k+n] = rings[k] + .5f * span + normal * depth;
                }
            }
        }

        internal Vector3 Point(bool trailer, int ring, int corner) =>
            rings[((trailer ? RearStart : 0) + ring) * Profile.Length + corner];

        // The editor generator and the moving joint share the very same edge
        // vertices. Both the thick drift and the residual film must meet.
        public const int SnowColumns = 40;
        public static Vector3 RoofSnowEdge(int column, bool thin)
        {
            float u = Mathf.Sin(Mathf.PI * (column/(float)SnowColumns - .5f));
            float side = 1 - Mathf.Sqrt(Mathf.Max(0, 1 - Mathf.Pow(u, 16)));
            float x = u * (thin ? 1.154f : 1.168f);
            float crown = 2.156f - .04f * Mathf.Min(1, x*x/.9604f);
            float y = crown + (thin ? .014f - .086f*side*side*side : .135f - .185f*side);
            return new Vector3(x,y,0);
        }

        // The two roof profiles and the four index buffers depend only on the
        // bus design. Warm them behind the loading screen for streamed buses.
        internal static void PrepareSnowGeometry() => SnowBridge.Prepare();

        // A fresh drift bridges the roofs. After the first bend its strips ride
        // the same solved edge vertices as the rubber, including under pitch/roll.
        sealed class SnowBridge
        {
            const int Stride = SnowColumns + 3;
            const float BreakAngle = 7f;
            // Each panel runs between a crest and a valley. Separate the two
            // skirts at the middle of the panel so each strip ends on the fabric.
            static readonly float[] Along = { 0, .28f, .46f, .493f, .507f, .54f, .72f };
            static readonly float[] Rib = { 1, 1.14f, .99f, 0 };
            static readonly float[] Pocket = { 1, .60f, .23f, 0 };
            const int RowsPerPanel = 7;
            const int FabricRows = HalfPanels * RowsPerPanel;
            const int HalfRows = FabricRows + 1;
            const int Count = (2 * HalfRows + 1) * Stride;
            static readonly Vector3[] full = new Vector3[Count], thin = new Vector3[Count];
            readonly Vector3[] points = new Vector3[Count];
            static readonly Vector2[] thickness = new Vector2[Count];
            static readonly (int corner, float fraction)[] across = new (int, float)[Stride];
            static readonly int[] continuous = Indices(false, false), strips = Indices(false, true);
            static readonly int[] distant = Indices(true, false), distantStrips = Indices(true, true);
            VehicleLod lod;
            bool far;

            // Both roof ends use the same columns. After a bend, keep every crest,
            // valley and cut, but skip the intermediate samples inside each panel.
            static int[] Indices(bool low, bool split)
            {
                var indices = new System.Collections.Generic.List<int>();
                int previous = -1;
                for (int j = -HalfRows; j <= HalfRows; j++)
                {
                    int row = Mathf.Abs(j) - 1;
                    int sample = row % RowsPerPanel;
                    if (row > 0 && row < FabricRows)
                    {
                        if (split && sample != 0 && sample != 3 && sample != 4) continue;
                        if (!split && row % (RowsPerPanel * (low ? 8 : 2)) != 0) continue;
                    }
                    int current = (j + HalfRows) * Stride;
                    bool cut = split && (j > 0 ? sample == 4 : sample == 3);
                    if (previous >= 0 && !cut)
                    {
                        int left = 0;
                        for (int right = 1; right < Stride; right++)
                        {
                            int column = right - 1;
                            if (right < Stride - 1 && column % VehicleSnowGrid.RoofStep(low) != 0 &&
                                column != 2 && column != SnowColumns - 2) continue;
                            indices.Add(previous + left); indices.Add(current + left); indices.Add(current + right);
                            indices.Add(previous + left); indices.Add(current + right); indices.Add(previous + right);
                            left = right;
                        }
                    }
                    previous = current;
                }
                return indices.ToArray();
            }
            readonly MeshFilter filter;
            bool broken, meshBroken;
            int initialPercent;
            readonly VehicleSnowCover cover;
            readonly MeshRenderer roof, surface;
            readonly MaterialPropertyBlock block = new();
            public readonly Mesh mesh = new() { name = "Ikarus • bellows snow" };
            float lastLoss = -1;
            Vector3 lastOffset;
            Quaternion lastBend;

            public SnowBridge(Transform parent, VehicleSnowCover cover, MeshRenderer roof)
            {
                this.cover = cover;
                this.roof = roof;
                // A live scene copy can already contain the source bus's frozen
                // snow child. Reuse its renderer but always give it its own mesh.
                var child = parent.Find("Снег · Bellows");
                if (!child)
                {
                    child = new GameObject("Снег · Bellows", typeof(MeshFilter), typeof(MeshRenderer)).transform;
                    child.gameObject.layer = parent.gameObject.layer;
                    child.SetParent(parent, false);
                }
                filter = child.GetComponent<MeshFilter>();
                filter.sharedMesh = mesh;
                surface = child.GetComponent<MeshRenderer>();
                surface.sharedMaterial = roof.sharedMaterial;

                mesh.MarkDynamic();
                mesh.vertices = full;
                mesh.SetUVs(0, full);
                mesh.triangles = continuous;
            }

            // Calling this method triggers the explicit static constructor once.
            internal static void Prepare() { }

            static SnowBridge()
            {
                for (int i = 0; i < Stride; ++i)
                {
                    float x = InnerWidth * Mathf.Sin(Mathf.PI * (Mathf.Clamp(i-1, 0, SnowColumns)/(float)SnowColumns - .5f));
                    int corner = x > Profile[2].x ? 1 : x < Profile[3].x ? 3 : 2;
                    across[i] = (corner, Mathf.InverseLerp(Profile[corner].x, Profile[corner+1].x, x));
                }
                for (int j = -HalfRows; j <= HalfRows; j++)
                {
                    int row = Mathf.Abs(j) - 1;
                    int panel = Mathf.Max(0, row) / RowsPerPanel;
                    int sample = Mathf.Max(0, row) % RowsPerPanel;
                    float along = (panel + Along[sample]) / HalfPanels;
                    int nearest = panel + (sample > 3 ? 1 : 0);
                    int edge = Mathf.Min(sample, RowsPerPanel - sample);
                    bool rib = (nearest & 1) != 0;
                    float z = row < 0 ? 0 : Mathf.Lerp(FrameHalfWidth, HalfGap, along);
                    float sag = Mathf.Sin(Mathf.PI * along);
                    float valley = Mathf.Abs(Mathf.PingPong(along * HalfPanels, 2f) - 1f);
                    for (int i = 0; i < Stride; i++)
                    {
                        int k = (j + HalfRows) * Stride + i;
                        int column = Mathf.Clamp(i-1, 0, SnowColumns);
                        var top = RoofSnowEdge(column, false);
                        var seat = RoofSnowEdge(column, true);
                        float u = top.x / 1.168f;
                        float roll = i == 0 || i == Stride-1 ? 1 : 0;
                        // Ease into each roof, then roll the side down into the pleats.
                        float dip = sag*sag;
                        top.x -= u*(.035f*dip + .096f*roll);
                        float topDip = dip * (.049f + .002f * valley);
                        float seatDip = dip * (.046f + .015f * valley) * (1 - .55f*u*u*u*u);
                        top.y -= topDip + .15f*roll;
                        seat.x -= u*(.016f*dip + .095f*roll);
                        seat.y -= seatDip + .16f*roll;
                        top.z = seat.z = Mathf.Sign(j)*z;
                        full[k] = top;
                        thin[k] = seat;
                        // The top spans corners 3..2, then wraps over the
                        // bevels to corners 4 and 1. The last row tucks inside.
                        float variation = .009f * Mathf.Sin(11f*u + 19f*top.z) +
                                          .006f * Mathf.Sin(21f*u - 43f*top.z);
                        float weight = (rib ? Rib[edge] : Pocket[edge]) * (1f - .4f*u*u*u*u);
                        thickness[k] = roll > 0 || edge == 3 ? new Vector2(-.005f, -.005f) :
                            new Vector2(weight * ((rib ? .114f : .092f) + variation),
                                        weight * ((rib ? .019f : .012f) + .3f*variation));
                    }
                }
            }

            void PlaceStrip(Vector3[] rings, int row, int first, bool rear, Vector3 up, float loss)
            {
                int panel = row / RowsPerPanel;
                float t = Along[row % RowsPerPanel];
                // ShapeHalf traverses the front half from body to hoop, and
                // the rear half from hoop to body. Follow the actual diagonal
                // of each pair of triangles, even when the quad twists.
                if (!rear) t = 1f - t;
                int start = (rear ? RearStart + panel : HalfPanels - 1 - panel) * Profile.Length;
                for (int i = 0; i < Stride; ++i)
                {
                    var (corner, s) = across[i];
                    int a = start + corner, b = a + Profile.Length;
                    Vector3 foot = t >= s
                        ? rings[a] * (1f-t) + rings[b] * (t-s) + rings[b+1] * s
                        : rings[a] * (1f-s) + rings[a+1] * (s-t) + rings[b+1] * t;
                    int k = first + i;
                    Vector2 h = thickness[k];
                    points[k] = foot + up * Mathf.LerpUnclamped(h.x, h.y, loss);
                }
            }

            public void ObserveBend(Quaternion bend)
            {
                if (!cover.isActiveAndEnabled || !roof.enabled)
                {
                    if (cover.RemainingPercent == 0) initialPercent = 0;
                    return;
                }
                // A straightened joint cannot put the broken drift back together.
                // A fresh layer can. Ignore pitch and roll over bumps.
                if (initialPercent != cover.InitialPercent) broken = false;
                initialPercent = cover.InitialPercent;
                var forward = bend * Vector3.forward;
                if (Mathf.Abs(Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg) >= BreakAngle) broken = true;
            }

            public void Update(Vector3 offset, Quaternion bend, Vector3[] rings)
            {
                ObserveBend(bend);
                // Keep the dynamic buffer bound even if another script accessed MeshFilter.mesh.
                if (filter.sharedMesh != mesh) filter.sharedMesh = mesh;
                surface.enabled = cover.isActiveAndEnabled && roof.enabled;
                if (!surface.enabled) return;
                roof.GetPropertyBlock(block);
                surface.SetPropertyBlock(block);
                float loss = cover.ThicknessLoss;
                if (!lod) lod = cover.GetComponent<VehicleLod>();
                bool low = lod && lod.DistantSnow;
                if (far == low && broken == meshBroken && loss == lastLoss && offset == lastOffset && bend.Equals(lastBend)) return;
                lastLoss = loss;
                lastOffset = offset;
                lastBend = bend;
                if (far != low || broken != meshBroken)
                {
                    meshBroken = broken;
                    far = low;
                    mesh.triangles = far ? (broken ? distantStrips : distant) : (broken ? strips : continuous);
                    SceneMeshView.InvalidateEdges(mesh);
                }
                for (int j = -HalfRows; j <= HalfRows; j++)
                {
                    int row = Mathf.Abs(j) - 1;
                    int first = (j + HalfRows) * Stride;
                    float along = row <= 0 ? 0f : (row / RowsPerPanel + Along[row % RowsPerPanel]) / HalfPanels;
                    float t = .5f - .5f * Mathf.Sign(j) * along;
                    var rotation = Quaternion.Slerp(Quaternion.identity, bend, t);
                    if (broken && row > 0 && row < FabricRows)
                    {
                        PlaceStrip(rings, row, first, j < 0, rotation * Vector3.up, loss);
                        continue;
                    }
                    var origin = offset * t;
                    for (int k = first; k < first + Stride; k++)
                        points[k] = origin + rotation * Vector3.LerpUnclamped(full[k], thin[k], loss);
                }
                mesh.vertices = points;
                SceneMeshView.RefreshVertices(mesh, points);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
            }
        }

        void OnDestroy()
        {
            if (snow != null && snow.mesh)
            {
                if (Application.isPlaying) Destroy(snow.mesh); else DestroyImmediate(snow.mesh);
            }
            if (mesh) Destroy(mesh);
        }
    }
}
