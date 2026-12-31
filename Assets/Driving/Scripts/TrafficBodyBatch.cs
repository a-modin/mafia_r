using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Driving
{
    // A render-only representation of an undamaged car in its initial pose. Keep the
    // real filters and slots for panel picking, dents, glass, decals and repairs.
    internal sealed class TrafficBodyBatch
    {
        static readonly HashSet<Renderer> batched = new();
        internal static bool Hidden(Renderer part) => part.forceRenderingOff && !batched.Contains(part);

        readonly List<MeshRenderer> sources = new();
        readonly List<MeshRenderer> shadowSources = new();
        readonly List<(MeshRenderer renderer, MeshFilter filter, Material material, int slot)> paint = new();
        readonly List<Material> trim = new();
        readonly int layer;
        readonly Geometry geometry;
        readonly VehiclePaint finish;
        readonly int colour;
        readonly MaterialPropertyBlock block = new();
        readonly TrafficDriver driver;
        readonly VehicleGrime grime;
        readonly VehicleInteractions controls;
        readonly Transform root;
        readonly int includedPanels;
        bool active, combined;

        internal TrafficBodyBatch(TrafficDriver driver, VehicleInteractions controls, Dictionary<MeshFilter, Mesh> low,
            List<MeshRenderer> engine)
        {
            this.driver = driver;
            this.controls = controls;
            root = controls.transform;
            grime = controls.GetComponent<VehicleGrime>();
            var standard = Shader.Find("Standard");
            var enamel = Shader.Find("Driving/Vehicle enamel");
            finish = controls.GetComponent<VehiclePaint>();
            if (finish) colour = finish.colourIndex;
            var damage = controls.GetComponent<VehicleDamage>();
            var pieces = new List<Piece>();
            var full = new List<Mesh>();
            var slots = new List<Material>();
            var effects = controls.GetComponent<VehicleEffects>();
            var wheels = controls.GetComponent<VehicleVisuals>();
            foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>())
            {
                if (!renderer.enabled || renderer.forceRenderingOff || engine.Contains(renderer) ||
                    renderer.shadowCastingMode != ShadowCastingMode.On ||
                    !renderer.receiveShadows || !renderer.TryGetComponent<MeshFilter>(out var filter)) continue;
                var mesh = filter.sharedMesh;
                if (!mesh || !mesh.isReadable || mesh.subMeshCount == 0 ||
                    !mesh.HasVertexAttribute(VertexAttribute.Normal)) continue;
                var t = renderer.transform;
                if (renderer.name.StartsWith("Снег", System.StringComparison.Ordinal) ||
                    renderer.name.StartsWith("Contact snow ", System.StringComparison.Ordinal) ||
                    mesh.name.StartsWith("Snow ", System.StringComparison.Ordinal)) continue;
                if (Moving(t) || (effects && renderer == effects.taxiSign)) continue;
                bool lamp = renderer.name is "Headlight" or "Tail light" or "Reverse light" or "TailLamp_L" or "TailLamp_R" ||
                    Includes(controls.indicatorLenses, renderer) ||
                    (effects && (Includes(effects.brakeLenses, renderer) ||
                        Includes(effects.runningLenses, renderer) || Includes(effects.reverseLenses, renderer)));
                // A repaired lens can use a different shader from its broken replacement.
                if (lamp && damage && damage.IsLampBroken(renderer)) continue;
                renderer.GetSharedMaterials(slots);
                if (slots.Count != mesh.subMeshCount) continue;
                bool eligible = true, painted = false, shadowOnly = lamp;
                for (int i = 0; i < slots.Count; i++)
                {
                    var mat = slots[i];
                    if (!mat || mat.renderQueue > 2000 || !mat.GetShaderPassEnabled("ShadowCaster"))
                    { eligible = false; break; }
                    if (mat.shader == enamel) { painted = true; continue; }
                    if (mat.shader != standard || mat.GetFloat("_Mode") != 0 || mat.IsKeywordEnabled("_ALPHATEST_ON"))
                    { eligible = false; break; }
                    // Textures, dashboard dials and emissive lamps need their
                    // authored colour passes, but cast solid Standard shadows.
                    shadowOnly |= mat.mainTexture || mat.IsKeywordEnabled("_NORMALMAP") ||
                        mat.IsKeywordEnabled("_METALLICGLOSSMAP") || mat.IsKeywordEnabled("_DETAIL_MULX2") ||
                        mat.GetTexture("_EmissionMap") || mat.GetTexture("_OcclusionMap");
                }
                if (!eligible || (!painted && !lamp && renderer.HasPropertyBlock())) continue;
                var matrix = Matrix4x4.identity;
                if (shadowSources.Count > 0 && renderer.gameObject.layer != layer) continue;
                int panels = 0;
                for (var p = t; p != root; p = p.parent)
                {
                    // Doors saved open can swing even on a parked car. Keep their
                    // whole hierarchy separate, so the rest can stay batched.
                    int panel = System.Array.IndexOf(controls.panels, p);
                    if (panel >= 0)
                    {
                        if (controls.IsPanelOpen(panel) || p.localRotation != controls.ClosedPanelRotation(panel))
                        { eligible = false; break; }
                        panels |= 1 << panel;
                    }
                    matrix = Matrix4x4.TRS(p.localPosition, p.localRotation, p.localScale) * matrix;
                }
                if (!eligible || matrix.determinant <= 0) continue;
                includedPanels |= panels;
                layer = renderer.gameObject.layer;
                shadowSources.Add(renderer);
                int[] indices = new int[slots.Count];
                // Key by asset, but pack the pristine runtime normals from VehicleDamage.
                var source = damage ? damage.PanelSource(filter, out _) : mesh;
                full.Add(mesh);
                low.TryGetValue(filter, out var small);
                pieces.Add(new Piece(source, small, matrix, indices));
                // Keep all original slots and live colour overrides for lamps,
                // textured trim and single-slot paint. Pack only their shadows.
                if (shadowOnly || (painted && slots.Count == 1))
                {
                    System.Array.Fill(indices, -1);
                    continue;
                }
                sources.Add(renderer);
                for (int i = 0; i < slots.Count; i++)
                {
                    var mat = slots[i];
                    // Paint needs the original panel coordinates, grime and livery.
                    if (mat.shader == enamel) { paint.Add((renderer, filter, mat, i)); indices[i] = -1; continue; }
                    int id = trim.IndexOf(mat);
                    if (id < 0) { id = trim.Count; trim.Add(mat); }
                    indices[i] = id;
                }
            }

            if (trim.Count > 0) geometry = Geometry.Acquire(pieces, full, trim.Count);

            static bool Includes(Renderer[] lenses, Renderer r) => lenses != null && System.Array.IndexOf(lenses, r) >= 0;

            bool Moving(Transform part)
            {
                for (var t = part; t != root; t = t.parent)
                {
                    if (wheels && wheels.visuals != null && System.Array.IndexOf(wheels.visuals, t) >= 0) return true;
                    if (t.name is "BrushGuard" or "Windshield wipers" or "Steering_Wheel" or "NPC driver" or "Front registration"
                        or "Rear registration" or VehicleAntenna.PartName || t.TryGetComponent<VehicleLightbar>(out _) ||
                        t.TryGetComponent<WalkingPlayer>(out _)) return true;
                }
                return false;
            }
        }

        internal bool IncludesShadow(Renderer part) =>
            part is MeshRenderer renderer && shadowSources.Contains(renderer);

        // Only immutable geometry is shared. Each car retains its own renderers,
        // materials, property blocks and damage state. The last user frees both LODs.
        readonly struct Piece
        {
            public readonly Mesh mesh, low;
            public readonly Matrix4x4 matrix;
            public readonly int[] slots;

            public Piece(Mesh mesh, Mesh low, Matrix4x4 matrix, int[] slots)
            {
                this.mesh = mesh;
                this.low = low;
                this.matrix = matrix;
                this.slots = slots;
            }

            public bool Matches(Piece other) =>
                mesh == other.mesh && low == other.low && matrix.Equals(other.matrix) &&
                System.MemoryExtensions.SequenceEqual<int>(new System.ReadOnlySpan<int>(slots), other.slots);
        }

        sealed class Geometry
        {
            static readonly List<Geometry> resident = new();
            readonly List<Piece> pieces;
            public readonly Mesh near, far;
            int users = 1;

            Geometry(List<Piece> pieces, List<Mesh> full, int count)
            {
                this.pieces = pieces;
                var builder = TrimMesh.Begin(count);
                for (int i = 0; i < pieces.Count; i++) builder.Add(full[i], pieces[i].matrix, pieces[i].slots);
                near = builder.Build();
                for (int i = 0; i < pieces.Count; i++)
                    builder.Add(pieces[i].low ?? full[i], pieces[i].matrix, pieces[i].slots);
                far = builder.Build();
            }

            public static Geometry Acquire(List<Piece> pieces, List<Mesh> full, int count)
            {
                foreach (var entry in resident)
                {
                    if (entry.pieces.Count != pieces.Count) continue;
                    int i = 0;
                    while (i < pieces.Count && entry.pieces[i].Matches(pieces[i])) i++;
                    if (i != pieces.Count) continue;
                    entry.users++;
                    return entry;
                }
                var created = new Geometry(pieces, full, count);
                resident.Add(created);
                return created;
            }

            public void Release()
            {
                if (--users > 0) return;
                resident.Remove(this);
                Object.Destroy(near);
                Object.Destroy(far);
            }
        }

        // CombineMeshes copies the entire vertex buffer for every material slot.
        // Pack only referenced vertices, once per source. Plain Standard finishes
        // have no texture inputs, so positions and the authored normals suffice.
        sealed class TrimMesh
        {
            readonly List<Vector3> vertices = new(), normals = new(), positions = new(), directions = new();
            readonly List<int> indices = new();
            readonly List<List<int>> faces = new();
            int subMeshes;
            int[] map = System.Array.Empty<int>();

            // Both detail levels are built synchronously on Unity's main
            // thread. Retain buffers only for the largest single car.
            static readonly TrimMesh scratch = new();
            public static TrimMesh Begin(int count)
            {
                scratch.vertices.Clear();
                scratch.normals.Clear();
                scratch.subMeshes = count + 1;
                while (scratch.faces.Count < scratch.subMeshes) scratch.faces.Add(new List<int>());
                foreach (var list in scratch.faces) list.Clear();
                return scratch;
            }

            public void Add(Mesh mesh, Matrix4x4 matrix, int[] slots)
            {
                mesh.GetVertices(positions);
                mesh.GetNormals(directions);
                if (map.Length < positions.Count) map = new int[positions.Count];
                else System.Array.Clear(map, 0, positions.Count);
                var normalMatrix = matrix.inverse.transpose;
                for (int i = 0; i < slots.Length; i++)
                {
                    var dest = slots[i] < 0 ? null : faces[slots[i]];
                    mesh.GetTriangles(indices, i);
                    foreach (int src in indices)
                    {
                        if (map[src] == 0)
                        {
                            vertices.Add(matrix.MultiplyPoint3x4(positions[src]));
                            normals.Add(normalMatrix.MultiplyVector(directions[src]).normalized);
                            map[src] = vertices.Count;
                        }
                        dest?.Add(map[src] - 1);
                        faces[subMeshes - 1].Add(map[src] - 1);
                    }
                }
            }

            public Mesh Build()
            {
                var mesh = new Mesh { name = "Traffic trim", indexFormat = vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                mesh.SetVertices(vertices);
                mesh.SetNormals(normals);
                mesh.subMeshCount = subMeshes;
                for (int i = 0; i < subMeshes; i++)
                {
                    mesh.SetTriangles(faces[i], i, false);
                    faces[i].Clear();
                }
                mesh.RecalculateBounds();
                mesh.UploadMeshData(true);
                vertices.Clear();
                normals.Clear();
                return mesh;
            }
        }

        void CombineColour(bool value)
        {
            if (combined == value) return;
            combined = value;
            foreach (var r in sources)
            {
                if (value) batched.Add(r);
                else batched.Remove(r);
                if (r) r.forceRenderingOff = value;
            }
        }

        internal void Restore()
        {
            if (!active) return;
            active = false;
            CombineColour(false);
            foreach (var r in shadowSources)
                if (r) r.shadowCastingMode = ShadowCastingMode.On;
        }

        internal void Draw(bool far, bool visible)
        {
            if ((driver && (!driver.enabled || !driver.StreetRoute)) || geometry == null || (finish && finish.colourIndex != colour) ||
                (grime && grime.SootPercent != 0) || !controls || !controls.ClosedForBatch(includedPanels))
            {
                Restore();
                return;
            }
            if (!active)
            {
                foreach (var r in shadowSources) r.shadowCastingMode = ShadowCastingMode.Off;
                active = true;
            }
            // Outside the main view, let Unity cull the original colour passes
            // (including reflections), but keep the one combined shadow caster.
            CombineColour(visible);
            var matrix = root.localToWorldMatrix;
            var rp = new RenderParams(null)
            {
                shadowCastingMode = ShadowCastingMode.ShadowsOnly, receiveShadows = true,
                lightProbeUsage = LightProbeUsage.BlendProbes, reflectionProbeUsage = ReflectionProbeUsage.BlendProbes
            };
            var mesh = far ? geometry.far : geometry.near;
            // Opaque trim and enamel have the same solid shadow silhouette.
            rp.material = trim[0];
            rp.layer = layer;
            Graphics.RenderMesh(rp, mesh, trim.Count, matrix);
            if (!visible) return;
            rp.shadowCastingMode = ShadowCastingMode.Off;
            for (int i = 0; i < trim.Count; i++)
            {
                rp.material = trim[i];
                Graphics.RenderMesh(rp, mesh, i, matrix);
            }
            rp.matProps = block;
            foreach (var part in paint)
            {
                rp.material = part.material;
                part.renderer.GetPropertyBlock(block);
                Graphics.RenderMesh(rp, part.filter.sharedMesh, part.slot, part.renderer.localToWorldMatrix);
            }
        }

        internal void Dispose()
        {
            Restore();
            geometry?.Release();
        }
    }
}
