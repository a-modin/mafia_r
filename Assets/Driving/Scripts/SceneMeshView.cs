using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Driving
{
    [RequireComponent(typeof(Camera))]
    public sealed class SceneMeshView : MonoBehaviour
    {
        public enum Mode { Normal, Wire, ClayWire }
        public Mode Current { get; private set; }
        readonly Dictionary<Mesh,Mesh> edges = new();
        readonly HashSet<(int, int)> uniqueEdges = new();
        readonly Dictionary<SkinnedMeshRenderer,Mesh> poses = new();
        readonly Plane[] planes = new Plane[6];
        readonly Dictionary<Renderer, (LODGroup group, int mask)> membership = new();
        readonly Dictionary<LODGroup, LOD[]> groups = new();
        readonly Dictionary<LODGroup, int> selected = new();
        MeshFilter[] filters;
        SkinnedMeshRenderer[] skins;
        float nextScan;
        Camera view;
        Material ink;
        CommandBuffer lines;

        public static SceneMeshView For(Camera camera)
        {
            return camera.TryGetComponent<SceneMeshView>(out var result) ? result : camera.gameObject.AddComponent<SceneMeshView>();
        }

        public void SetMode(Mode mode)
        {
            if (Current == mode) return;
            view = GetComponent<Camera>();
            if (Current == Mode.ClayWire) view.ResetReplacementShader();
            if (mode == Mode.ClayWire) view.SetReplacementShader(Resources.Load<Shader>("InspectionClay"), "RenderType");
            if (mode != Mode.Normal && lines == null)
            {
                ink = new Material(Resources.Load<Shader>("InspectionWire"));
                lines = new CommandBuffer { name = "Model triangle edges" };
                view.AddCommandBuffer(CameraEvent.AfterForwardAlpha, lines);
                VerticesChanged += RefreshEdges;
                nextScan = 0;
            }
            Current = mode;
            if (mode == Mode.Normal) Release();
        }

        static event System.Action<Mesh, Vector3[]> VerticesChanged;
        internal static void RefreshVertices(Mesh source, Vector3[] vertices) => VerticesChanged?.Invoke(source, vertices);

        // An index-only LOD change leaves vertexCount unchanged.
        internal static void InvalidateEdges(Mesh source) => VerticesChanged?.Invoke(source, null);

        void RefreshEdges(Mesh source, Vector3[] vertices)
        {
            if (!edges.TryGetValue(source, out var outline)) return;
            if (vertices != null) outline.vertices = vertices;
            else
            {
                edges.Remove(source);
                DisposeResource(outline);
            }
        }

        Mesh Edges(Mesh source)
        {
            if (edges.TryGetValue(source, out var result))
            {
                if (result.vertexCount == source.vertexCount) return result;
                edges.Remove(source);
                DisposeResource(result);
            }
            if (!source.isReadable) return null;
            result = new Mesh { name = source.name + " edges", indexFormat = source.indexFormat };
            result.vertices = source.vertices;
            var indices = new List<int>();
            uniqueEdges.Clear();
            void Line(int a, int b)
            {
                if (!uniqueEdges.Add(a < b ? (a,b) : (b,a))) return;
                indices.Add(a);
                indices.Add(b);
            }
            for (int sub = 0; sub < source.subMeshCount; sub++)
            {
                if (source.GetTopology(sub) != MeshTopology.Triangles) continue;
                var tris = source.GetTriangles(sub);
                for (int i = 0; i < tris.Length; i += 3)
                {
                    int a = tris[i], b = tris[i+1], c = tris[i+2];
                    Line(a, b);
                    Line(b, c);
                    Line(c, a);
                }
            }
            result.SetIndices(indices, MeshTopology.Lines, 0);
            edges.Add(source, result);
            return result;
        }

        bool Visible(Renderer r) => r && r.enabled && !TrafficBodyBatch.Hidden(r) && r.shadowCastingMode != ShadowCastingMode.ShadowsOnly && r.gameObject.activeInHierarchy &&
            (view.cullingMask & (1 << r.gameObject.layer)) != 0 && GeometryUtility.TestPlanesAABB(planes, r.bounds);

        // CommandBuffer.DrawMesh bypasses Unity's LOD culling. Cache membership
        // with the scene scan, but select a level for this camera on every draw.
        internal void ScanLevels()
        {
            membership.Clear();
            selected.Clear();
            groups.Clear();
            foreach (var group in FindObjectsByType<LODGroup>(FindObjectsSortMode.None))
            {
                var levels = group.GetLODs();
                groups.Add(group, levels);
                for (int i = 0; i < levels.Length; i++)
                    foreach (var renderer in levels[i].renderers)
                        if (renderer is MeshRenderer)
                        {
                            // A physical glass pane can belong to several visual LODs.
                            membership.TryGetValue(renderer, out var previous);
                            membership[renderer] = (group, (previous.group == group ? previous.mask : 0) | (1 << i));
                        }
            }
        }

        internal bool SelectedForCamera(Renderer renderer, Camera camera)
        {
            if (!membership.TryGetValue(renderer, out var item) || !item.group || !item.group.enabled) return true;
            if (!selected.TryGetValue(item.group, out int index))
            {
                var group = item.group;
                var levels = groups[group];
                var t = group.transform;
                var scale = t.lossyScale;
                float size = group.size * Mathf.Max(Mathf.Abs(scale.x), Mathf.Max(Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
                float half = camera.orthographic ? camera.orthographicSize :
                    Vector3.Distance(t.TransformPoint(group.localReferencePoint), camera.transform.position)
                    * Mathf.Tan(camera.fieldOfView * Mathf.Deg2Rad * .5f);
                float fraction = size * QualitySettings.lodBias / Mathf.Max(.001f, 2 * half);
                index = Mathf.Min(QualitySettings.maximumLODLevel, levels.Length - 1);
                while (index >= 0 && index < levels.Length && fraction < levels[index].screenRelativeTransitionHeight) index++;
                selected.Add(group, index);
            }
            return (item.mask & (1 << index)) != 0;
        }

        void OnPreCull()
        {
            if (lines == null) return;
            if (filters == null || Time.unscaledTime >= nextScan)
            {
                ScanLevels();
                filters = FindObjectsByType<MeshFilter>(FindObjectsSortMode.None);
                skins = FindObjectsByType<SkinnedMeshRenderer>(FindObjectsSortMode.None);
                nextScan = Time.unscaledTime + .5f;
            }
            selected.Clear();
            lines.Clear();
            GeometryUtility.CalculateFrustumPlanes(view, planes);
            foreach (var f in filters)
            {
                if (!f || !f.sharedMesh || !f.TryGetComponent<MeshRenderer>(out var r) || !Visible(r) || !SelectedForCamera(r, view)) continue;
                var mesh = Edges(f.sharedMesh);
                if (mesh) lines.DrawMesh(mesh, f.transform.localToWorldMatrix, ink, 0, 0);
            }
            foreach (var skin in skins)
            {
                if (!Visible(skin) || !skin.sharedMesh) continue;
                var lod = skin.GetComponentInParent<CharacterLod>();
                if (lod && !lod.SelectedForCamera(skin, view)) continue;
                if (!poses.TryGetValue(skin, out var pose)) poses.Add(skin, pose = new Mesh());
                var matrix = BakeWirePose(skin, pose);
                var mesh = Edges(pose);
                mesh.vertices = pose.vertices;
                lines.DrawMesh(mesh, matrix, ink, 0, 0);
            }
        }

        internal static Matrix4x4 BakeWirePose(SkinnedMeshRenderer skin, Mesh pose)
        {
            // Compensate for scale during baking. DrawMesh applies it once via the matrix.
            skin.BakeMesh(pose, useScale: true);
            return skin.transform.localToWorldMatrix;
        }

        static void DisposeResource(Object asset)
        {
            if (Application.isPlaying) Destroy(asset);
            else DestroyImmediate(asset);
        }

        void OnDisable() => SetMode(Mode.Normal);
        void Release()
        {
            if (lines == null) return;
            VerticesChanged -= RefreshEdges;
            view.RemoveCommandBuffer(CameraEvent.AfterForwardAlpha, lines);
            lines.Release(); lines = null;
            foreach (var mesh in edges.Values) DisposeResource(mesh);
            foreach (var mesh in poses.Values) DisposeResource(mesh);
            edges.Clear(); poses.Clear(); filters = null;
            membership.Clear(); groups.Clear(); selected.Clear();
            uniqueEdges.Clear();
            uniqueEdges.TrimExcess();
            DisposeResource(ink);
        }
    }
}
