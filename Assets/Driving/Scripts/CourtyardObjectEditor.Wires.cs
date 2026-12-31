using System;
using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    public sealed partial class CourtyardObjectEditor
    {
        [Serializable]
        sealed class LampWire
        {
            public string a, b;
            internal LineRenderer line;
            internal MeshRenderer detail;
            internal Mesh mesh;
            internal int lod;
            internal float snow;
            [NonSerialized] public Vector3 start, end;

            public bool Connects(string first, string second) =>
                a == first && b == second || a == second && b == first;
        }

        List<LampWire> lampWires = new();
        readonly Dictionary<string, PlacedObject> lampPosts = new();
        Material wireMaterial, rubber, steel;
        Material[] bareCable, snowyCable, clampMaterials;
        Mesh clampMesh;
        readonly LampWireGeometry wireGeometry = new();
        readonly Dictionary<string, Transform> clamps = new();
        readonly HashSet<string> visibleClamps = new();
        readonly Dictionary<string, Vector3> wireEnds = new();
        readonly List<string> unusedClamps = new();

        static string LampId(Item item) => string.IsNullOrEmpty(item.original) ? item.copyId : item.original;

        void TrackLamp(PlacedObject placed)
        {
            var item = placed.item;
            if ((Model)item.model != Model.StreetLamp) return;
            if (string.IsNullOrEmpty(LampId(item))) item.copyId = Guid.NewGuid().ToString("N");
            lampPosts[LampId(item)] = placed;
        }

        static bool EditableLamp(PlacedObject post) => (Model)post.item.model == Model.StreetLamp &&
            post.root && post.root.activeInHierarchy && !Locked(post);

        bool HasLampPair => selection.Count == 2 && EditableLamp(selection[0]) && EditableLamp(selection[1]) &&
            LampId(selection[0].item) != LampId(selection[1].item);

        LampWire SelectedWire()
        {
            string a = LampId(selection[0].item), b = LampId(selection[1].item);
            foreach (var wire in lampWires)
                if (wire.Connects(a, b)) return wire;
            return null;
        }

        void DrawLampWireButton()
        {
            if (!HasLampPair) return;
            if (!GUILayout.Button(SelectedWire() == null ? "Соединить проводом" : "Убрать провод")) return;
            ToggleLampWire();
            Save();
        }

        void ToggleLampWire()
        {
            if (!HasLampPair) return;
            var existing = SelectedWire();
            if (existing == null)
            {
                var wire = new LampWire { a = LampId(selection[0].item), b = LampId(selection[1].item) };
                lampWires.Add(wire);
                RememberUndo(() => RemoveWire(wire));
                status = "Фонари соединены";
            }
            else
            {
                RemoveWire(existing);
                RememberUndo(() => { lampWires.Add(existing); return true; });
                status = "Провод убран";
            }
        }

        List<LampWire> DetachLampWires(List<PlacedObject> targets)
        {
            var ids = new HashSet<string>();
            foreach (var post in targets)
                if ((Model)post.item.model == Model.StreetLamp) ids.Add(LampId(post.item));
            var removed = lampWires.FindAll(w => ids.Contains(w.a) || ids.Contains(w.b));
            foreach (var wire in removed) RemoveWire(wire);
            return removed;
        }

        bool RemoveWire(LampWire wire)
        {
            ReleaseSpan(wire);
            return lampWires.Remove(wire);
        }

        static void ReleaseWireResource(UnityEngine.Object resource)
        {
            if (Application.isPlaying) Destroy(resource);
            else DestroyImmediate(resource);
        }

        static void ReleaseSpan(LampWire wire)
        {
            if (wire.mesh) ReleaseWireResource(wire.mesh);
            if (wire.line) ReleaseWireResource(wire.line.gameObject);
            wire.line = null;
            wire.mesh = null;
            wire.detail = null;
        }

        void ClearLampWires()
        {
            foreach (var wire in lampWires) ReleaseSpan(wire);
            foreach (var clamp in clamps.Values)
                if (clamp) ReleaseWireResource(clamp.gameObject);
            clamps.Clear();
            if (clampMesh) ReleaseWireResource(clampMesh);
            if (rubber) ReleaseWireResource(rubber);
            if (steel) ReleaseWireResource(steel);
            if (wireMaterial) ReleaseWireResource(wireMaterial);
        }

        void EnsureWireMaterials()
        {
            if (bareCable != null) return;
            var standard = Shader.Find("Standard");
            rubber = new Material(standard) { color = new Color(.105f,.101f,.096f) };
            rubber.SetFloat("_Glossiness", .29f);
            steel = new Material(standard) { color = new Color(.46f,.44f,.415f) };
            steel.SetFloat("_Metallic", .52f);
            steel.SetFloat("_Glossiness", .34f);
            bareCable = new[] { rubber };
            snowyCable = new[] { rubber, Resources.Load<Material>("Bench Snow") };
            clampMaterials = new[] { steel, rubber };
            clampMesh = wireGeometry.Clamp();
        }

        bool TryWirePost(string id, out Transform post)
        {
            post = null;
            if (string.IsNullOrEmpty(id) || !lampPosts.TryGetValue(id, out var placed) ||
                !placed.root || !placed.root.activeInHierarchy) return false;
            post = placed.root.transform;
            return true;
        }

        // A running camera pulls back while the same wires remain in frame.
        // Keep a margin outside the view so the change happens before they enter it.
        bool InWalkingView(Vector3 centre, float radius) =>
            cameraMode && cameraMode.OverheadView && cameraMode.target && !cameraMode.targetBody &&
            cameraMode.SphereReachesView(centre, radius + 2f);

        Vector3 WireEnd(string id, Transform post, Vector3 side, Vector3 eye)
        {
            if (wireEnds.TryGetValue(id, out var end)) return end;
            // Centre of the imported shaft just below the lamp arm.
            var local = new Vector3(-.012f, 5.35f, .005f);
            var centre = post.TransformPoint(local);
            var rotation = post.rotation;
            if (post.TryGetComponent<StreetLampImpact>(out var impact))
                centre = impact.WireAnchor(local, out rotation);
            var outward = Vector3.ProjectOnPlane(side, rotation * Vector3.up).normalized;
            if (outward == Vector3.zero) outward = rotation * Vector3.right;
            var pose = Quaternion.LookRotation(outward, rotation * Vector3.up);
            if ((eye - centre).sqrMagnitude < 42 * 42 || InWalkingView(centre, .4f))
            {
                if (!clamps.TryGetValue(id, out var clamp) || !clamp)
                {
                    EnsureWireMaterials();
                    clamp = new GameObject("Крепление провода").transform;
                    clamp.SetParent(courtyard, false);
                    clamp.gameObject.AddComponent<MeshFilter>().sharedMesh = clampMesh;
                    clamp.gameObject.AddComponent<MeshRenderer>().sharedMaterials = clampMaterials;
                    clamps[id] = clamp;
                }
                visibleClamps.Add(id);
                if (clamp.position != centre || clamp.rotation != pose)
                    clamp.SetPositionAndRotation(centre, pose);
            }
            return wireEnds[id] = centre + pose * Vector3.forward * LampWireGeometry.Reach;
        }

        void UpdateLampWires()
        {
            var eye = view ? view.transform.position : transform.position;
            visibleClamps.Clear();
            wireEnds.Clear();
            foreach (var wire in lampWires)
            {
                if (!TryWirePost(wire.a, out var first) || !TryWirePost(wire.b, out var second) ||
                    first.position == second.position)
                {
                    if (wire.line && wire.line.gameObject.activeSelf) wire.line.gameObject.SetActive(false);
                    continue;
                }
                var side = Vector3.Cross(Vector3.up, second.position - first.position).normalized;
                if ((Mathf.Abs(side.x) > Mathf.Abs(side.z) ? side.x : side.z) < 0) side = -side;
                var a = WireEnd(wire.a, first, side, eye);
                var b = WireEnd(wire.b, second, side, eye);
                if (!wire.line)
                {
                    if (!wireMaterial) wireMaterial = new Material(Shader.Find("Sprites/Default"))
                        { color = new Color(.09f, .085f, .08f) };
                    wire.line = new GameObject("Провод между фонарями").AddComponent<LineRenderer>();
                    wire.line.transform.SetParent(courtyard, false);
                    wire.line.sharedMaterial = wireMaterial;
                    wire.line.widthMultiplier = .036f;
                    wire.line.positionCount = 7;
                    wire.line.useWorldSpace = true;
                    wire.line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    wire.lod = -1;
                }
                if (!wire.line.gameObject.activeSelf) wire.line.gameObject.SetActive(true);
                DrawSpan(wire, a, b, eye);
            }
            unusedClamps.Clear();
            foreach (var entry in clamps)
                if (!visibleClamps.Contains(entry.Key)) unusedClamps.Add(entry.Key);
            foreach (var id in unusedClamps)
            {
                if (clamps[id]) ReleaseWireResource(clamps[id].gameObject);
                clamps.Remove(id);
            }
        }

        void DrawSpan(LampWire wire, Vector3 a, Vector3 b, Vector3 eye)
        {
            var axis = b - a;
            float sag = Mathf.Min(1.25f, Vector3.ProjectOnPlane(axis, Vector3.up).magnitude * .035f);
            float t = Mathf.Clamp01(Vector3.Dot(eye - a, axis) / Mathf.Max(.0001f, axis.sqrMagnitude));
            float distance = Vector3.Distance(eye, LampWireGeometry.Centre(a, b, sag, t));
            bool twisted = distance < (wire.lod == 0 ? 34 : 30) ||
                InWalkingView((a + b) * .5f, axis.magnitude * .5f + sag);
            int lod = twisted ? 0 : distance < (wire.lod == 2 ? 40 : 45) ? 1 : 2;
            float snow = lod == 2 ? 0 : Mathf.Clamp01(snowAmount);
            bool moved = wire.start != a || wire.end != b;
            if (!moved && wire.lod == lod && wire.snow == snow) return;
            if (moved)
            {
                wire.start = a;
                wire.end = b;
                for (int i = 0; i < wire.line.positionCount; i++)
                    wire.line.SetPosition(i, LampWireGeometry.Centre(a, b, sag, (float)i / (wire.line.positionCount - 1)));
            }
            wire.line.enabled = lod == 2;
            if (lod == 2)
            {
                if (wire.detail) wire.detail.enabled = false;
                if (wire.mesh) wire.mesh.Clear();
            }
            else
            {
                EnsureWireMaterials();
                if (!wire.detail)
                {
                    var child = new GameObject("Жилы провода");
                    child.transform.SetParent(wire.line.transform, false);
                    wire.mesh = new Mesh { name = "Витой провод" };
                    child.AddComponent<MeshFilter>().sharedMesh = wire.mesh;
                    wire.detail = child.AddComponent<MeshRenderer>();
                    wire.detail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                wire.detail.enabled = true;
                wire.detail.transform.position = a;
                wireGeometry.Span(wire.mesh, Vector3.zero, axis, sag, lod == 0, snow);
                wire.detail.sharedMaterials = snow > 0 ? snowyCable : bareCable;
            }
            wire.lod = lod;
            wire.snow = snow;
        }
    }
}
