using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    public sealed partial class CourtyardObjectEditor
    {
        readonly System.Random scatterRandom = new();
        List<PlacedObject> scatterStroke;
        Vector3 lastScatterPoint;
        float scatterRadius = .65f;
        int scatterCount = 6;
        readonly List<PlacedObject> fallingCrates = new();
        float quietTime, nextDropTime;
        Bounds? changedPile;

        void MarkPile(Vector3 position)
        {
            // Only neighbours in the same vertical column can gain or lose cover.
            position.y = 0;
            var area = changedPile ?? new Bounds(position, Vector3.zero);
            area.Encapsulate(position);
            changedPile = area;
        }

        void DrawScatterControls()
        {
            bool brush = tool == Tool.Scatter;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("По одному", FlatButtons.Style(!brush)) && brush) ChooseModel(model);
            if (GUILayout.Button("Кисть", FlatButtons.Style(brush)) && !brush)
            {
                SelectOne(null);
                ChooseTool(Tool.Scatter);
            }
            GUILayout.EndHorizontal();
            if (!brush) return;
            GUILayout.Label(fallingCrates.Count > 0 ? $"Падают ящики · {fallingCrates.Count}" : "Удерживай ЛКМ, чтобы насыпать кучу");
            GUILayout.Label($"Радиус · {scatterRadius:0.0} м");
            scatterRadius = GUILayout.HorizontalSlider(scatterRadius, .5f, 4f);
            GUILayout.Label($"За шаг · до {scatterCount} шт.");
            scatterCount = Mathf.RoundToInt(GUILayout.HorizontalSlider(scatterCount, 1, 12));
        }

        // Look through previously scattered boxes so they don't lift the next stamp.
        bool ScatterSurface(Ray ray, float reach, out Vector3 point)
        {
            point = default;
            if (!Physics.Raycast(ray, out var hit, reach, ~(CrateImpact.CrateMask | Physics.IgnoreRaycastLayer), QueryTriggerInteraction.Ignore) ||
                hit.normal.y < .97f || hit.rigidbody || !InsideMap(hit.point)) return false;
            point = hit.point;
            return true;
        }

        void UpdateScatter(Ray ray, bool pressed)
        {
            if (!ScatterSurface(ray, 1000, out var point))
            {
                HideTerrainPreview();
                scatterStroke = null;
                return;
            }
            var center = ScatterBase(point) + Vector3.up * .06f;
            for (int i = 0; i < previewPoints.Length; i++)
            {
                float angle = 2f * Mathf.PI * i / previewPoints.Length;
                previewPoints[i] = center + scatterRadius * new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
            }
            ShowBrushOutline();
            if (pressed)
            {
                clearFieldFocus = true;
                scatterStroke = new List<PlacedObject>();
                lastScatterPoint = point;
                ScatterStamp(point);
                return;
            }
            if (scatterStroke == null) return;

            // Sample by distance, independent of frame rate. Skip jumps between surfaces.
            float step = scatterRadius * .75f;
            var delta = point - lastScatterPoint;
            if ((delta.magnitude < step && Time.time >= nextDropTime) || delta.magnitude > step * 6 || Mathf.Abs(delta.y) > .35f)
            {
                lastScatterPoint = point;
                ScatterStamp(point);
                return;
            }
            while (Vector3.Distance(point, lastScatterPoint) >= step)
            {
                lastScatterPoint = Vector3.MoveTowards(lastScatterPoint, point, step);
                ScatterStamp(lastScatterPoint);
            }
        }

        Vector3 ScatterBase(Vector3 point)
        {
            float ground = streets ? streets.HeightAt(point) : 0f;
            return point.y > ground + .055f ? point : CrateGround(point);
        }

        void ScatterStamp(Vector3 center)
        {
            nextDropTime = Time.time + .5f;
            int added = 0;
            for (int attempt = 0; attempt < scatterCount * 4 && added < scatterCount; attempt++)
            {
                float angle = (float)scatterRandom.NextDouble() * Mathf.PI * 2;
                float radius = scatterRadius * Mathf.Sqrt((float)scatterRandom.NextDouble());
                var sample = center + new Vector3(Mathf.Cos(angle) * radius, .4f, Mathf.Sin(angle) * radius);
                if (!ScatterSurface(new Ray(sample, Vector3.down), .8f, out var surface)) continue;
                var item = ScatterItem(surface, out var size);
                if (!FindDropSpace(item, size)) continue;

                var placed = Spawn(item);
                var stroke = scatterStroke;
                if (stroke.Count == 0)
                    RememberUndo(() =>
                    {
                        if (stroke.Exists(p => !p.root || (!p.item.falling && !SafeToEdit(p)))) return false;
                        foreach (var p in stroke) Remove(p);
                        return true;
                    });
                stroke.Add(placed);
                added++;
                savePending = true;
            }
            status = $"Рассыпано за проход · {scatterStroke.Count}";
        }

        Item ScatterItem(Vector3 surface, out Vector3 size)
        {
            var item = new Item { model = (int)model, position = ScatterBase(surface),
                manualHeight = true, pile = true, falling = true,
                pitch = (float)scatterRandom.NextDouble() * 360f,
                roll = (float)scatterRandom.NextDouble() * 360f,
                yaw = (float)scatterRandom.NextDouble() * 360f };
            switch (model)
            {
                case Model.Crate:
                    var crate = CrateSettings.Default;
                    crate.seed = scatterRandom.Next(1, int.MaxValue);
                    crate.broken = scatterRandom.Next(crate.rows + 1);
                    crate.missing = scatterRandom.Next(crate.rows + 1);
                    crate.customSnow = true;
                    crate.snowDepth = .018f;
                    item.crate = crate;
                    size = MarketCrate.BoxSize(crate.Height);
                    return item;
                default:
                    throw new System.NotSupportedException(model.ToString());
            }
        }

        bool FindDropSpace(Item item, Vector3 size)
        {
            // Reserve a free volume above the pile. Dense stamps start in several layers.
            var half = size * .5f;
            var rotation = item.Rotation;
            var center = item.position + Vector3.up * (1.65f + (float)scatterRandom.NextDouble() * .6f);
            for (int level = 0; level < 9; level++, center.y += .72f)
            {
                if (Physics.CheckBox(center, half + Vector3.one * .025f, rotation, ~0,
                    QueryTriggerInteraction.Ignore)) continue;
                item.position = center - rotation * Vector3.up * half.y;
                return true;
            }
            return false;
        }

        void BeginDrop(PlacedObject placed)
        {
            if (placed.crateBody.Dropping) return;
            var snow = streets ? streets.Banks : DeformableSnow.Active;
            if (streets && snow && !snow.HasStreetSnow) snow = null;
            float Spin() => (float)scatterRandom.NextDouble() * 6f - 3f;
            if (snow) SupportDrop(snow, placed.item.position);
            placed.crateBody.Drop(new Vector3(Spin(), Spin(), Spin()));
            fallingCrates.Add(placed);
            quietTime = 0;
        }

        // Snow is a deformable visual mesh. Give the solver a temporary, continuous
        // contact surface instead of applying lift through the centre of each box.
        readonly Dictionary<Vector2Int, MeshCollider> dropFloors = new();

        void SupportDrop(DeformableSnow snow, Vector3 point)
        {
            const int tile = 4, n = 16, stride = n + 1;
            var center = new Vector2(point.x, point.z);
            var min = Vector2Int.FloorToInt((center - Vector2.one * 2f) / tile);
            var max = Vector2Int.FloorToInt((center + Vector2.one * 2f) / tile);
            for (int z = min.y; z <= max.y; z++)
            for (int x = min.x; x <= max.x; x++)
            {
                var key = new Vector2Int(x, z);
                if (dropFloors.ContainsKey(key)) continue;
                var vertices = new Vector3[stride * stride];
                var triangles = new int[n * n * 6];
                int k = 0;
                for (int j = 0; j <= n; j++)
                for (int i = 0; i <= n; i++)
                {
                    var p = new Vector2(x * tile + i * (float)tile / n, z * tile + j * (float)tile / n);
                    int a = j * stride + i;
                    vertices[a] = new Vector3(p.x, snow.SnowSurfaceY(p) - .012f, p.y);
                    if (i == n || j == n) continue;
                    triangles[k++] = a;
                    triangles[k++] = a + stride;
                    triangles[k++] = a + 1;
                    triangles[k++] = a + 1;
                    triangles[k++] = a + stride;
                    triangles[k++] = a + stride + 1;
                }
                var floor = new GameObject("Опора ящиков на снегу").AddComponent<MeshCollider>();
                floor.gameObject.layer = LayerMask.NameToLayer("Ignore Raycast");
                floor.sharedMesh = new Mesh { vertices = vertices, triangles = triangles };
                floor.includeLayers = CrateImpact.CrateMask;
                floor.excludeLayers = ~CrateImpact.CrateMask;
                dropFloors.Add(key, floor);
            }
        }

        void ClearDropFloors()
        {
            foreach (var floor in dropFloors.Values)
            {
                if (!floor) continue;
                floor.enabled = false;
                Destroy(floor.sharedMesh);
                Destroy(floor.gameObject);
            }
            dropFloors.Clear();
        }

        void UpdatePile()
        {
            if (fallingCrates.Count > 0)
            {
                // A later impact can wake an apparently settled neighbour.
                if (fallingCrates.Exists(p => !p.crateBody.AtRest)) quietTime = 0;
                else quietTime += Time.deltaTime;
                if (quietTime < .35f) return;
                foreach (var placed in fallingCrates)
                {
                    var t = placed.root.transform;
                    var item = placed.item;
                    item.position = t.position;
                    item.Angles = (t.rotation * Quaternion.Inverse(placed.baseRotation)).eulerAngles;
                    item.falling = false;
                    MarkPile(item.position);
                    placed.crateBody.ResetPose(item.position, t.rotation, open || item.noCollisions);
                }
                fallingCrates.Clear();
                savePending = true;
            }
            if (dropFloors.Count != 0) ClearDropFloors();
            if (changedPile.HasValue) RefreshPileSnow();
        }

        void RefreshPileSnow()
        {
            if (!changedPile.HasValue) return;
            var area = changedPile.Value;
            area.Expand(new Vector3(3.2f, 0, 3.2f));
            changedPile = null;
            Physics.SyncTransforms();
            foreach (var placed in objects)
            {
                if (!placed.item.pile || placed.item.falling || !placed.root || placed.crateBody.Loose) continue;
                var p = placed.item.position;
                if (!area.Contains(new Vector3(p.x, 0, p.z))) continue;
                placed.snow.SurfaceChanged();
                ApplySnow(placed);
            }
        }
    }
}
