using System;
using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    public sealed partial class CourtyardObjectEditor
    {
        static readonly string[] GroundTools = { "Новая дорога", "Стереть дорогу", "Насыпать снег", "Убрать снег", "Выровнять", "Тропинка" };
        readonly List<GroundEdit> terrainEdits = new();
        readonly List<GroundEdit> pendingStroke = new();
        readonly Vector3[] previewPoints = new Vector3[48];
        bool hasRoadStart, curvedRoad, hasBend, brushing;
        GroundTool groundTool;
        RoadJoin roadStartJoin;
        bool roadBanks = true, snapRoads = true;
        Vector2 roadStart, roadBend, lastBrushPoint;
        float pathWidth = .8f;
        float ActiveBrushRadius => groundTool == GroundTool.Footpath ? pathWidth * .5f : brushRadius;
        float roadWidth = 8f, brushRadius = 6f, pileHeight = 2.5f, eraseHeight = .20f;
        LineRenderer terrainPreview;
        Material terrainPreviewMaterial;

        internal static IReadOnlyList<GroundEdit> LoadSavedGroundEdits()
        {
            try { return ReadCurrentLayout<Layout>()?.terrain; }
            catch (ArgumentException) { return null; }
        }

        void DrawTerrainTools()
        {
            int choice = GUILayout.SelectionGrid((int)groundTool, GroundTools, 2);
            if (choice != (int)groundTool)
            {
                CancelTerrainAction();
                groundTool = (GroundTool)choice;
                status = null;
            }

            if (groundTool == GroundTool.Road)
            {
                GUILayout.Label($"Ширина дороги · {roadWidth:0.0} м");
                roadWidth = GUILayout.HorizontalSlider(roadWidth, 3f, 20f);
                roadBanks = GUILayout.Toggle(roadBanks, "Сугробы по бокам");
                if (GridSnap) GUILayout.Label("По сетке · 0,5 м");
                else snapRoads = GUILayout.Toggle(snapRoads, "Привязка к существующим дорогам");
                bool curved = GUILayout.Toggle(curvedRoad, "Изогнутый участок");
                if (curved != curvedRoad) { CancelTerrainAction(); curvedRoad = curved; }
                GUILayout.Label(!hasRoadStart ? "ЛКМ · начало участка"
                    : curvedRoad && !hasBend ? "ЛКМ · точка на изгибе" : "ЛКМ · конец участка");
            }
            else
            {
                if (groundTool == GroundTool.Footpath)
                {
                    GUILayout.Label($"Ширина тропинки · {pathWidth:0.0} м");
                    pathWidth = GUILayout.HorizontalSlider(pathWidth, GroundEdit.MinFootpathWidth, 4f);
                }
                else
                {
                    GUILayout.Label($"Радиус кисти · {brushRadius:0.0} м");
                    brushRadius = GUILayout.HorizontalSlider(brushRadius, 1.5f, 20f);
                }
                if (groundTool == GroundTool.PileSnow)
                {
                    GUILayout.Label(pileHeight == 0f ? "Высота · 0× (тонкий слой снега)"
                        : $"Высота · {pileHeight:0.0}× общего слоя снега");
                    pileHeight = Mathf.Round(GUILayout.HorizontalSlider(pileHeight, 0f, 3.5f) * 10f) / 10f;
                }
                if (groundTool == GroundTool.EraseRoad)
                    eraseHeight = SurfaceHeightSlider(eraseHeight);
                if (groundTool == GroundTool.LevelSurface)
                    GUILayout.Label("Высота поверхности · 0 м");
                GUILayout.Label("Зажми ЛКМ и проведи кистью");
            }
            GUILayout.Label(status ?? "⌘Z — отменить правку");
        }

        static float SurfaceHeightSlider(float height)
        {
            GUILayout.Label($"Высота поверхности · {height:0.00} м");
            return Mathf.Round(GUILayout.HorizontalSlider(height, 0f, .85f) * 100f) * .01f;
        }

        void UpdateTerrainPointer(bool overUi)
        {
            var snow = DeformableSnow.Active;
            if (!snow || !snow.CanEditTerrain)
            {
                status = "В этой сцене снежный рельеф недоступен";
                HideTerrainPreview();
                return;
            }
            if (brushing && !DesktopInput.LeftHeld)
            {
                ApplyTerrainStroke(snow);
                brushing = false;
            }

            if (overUi || Cursor.lockState == CursorLockMode.Locked || DesktopInput.RightHeld ||
                !TryTerrainPoint(out var point))
            {
                HideTerrainPreview();
                return;
            }

            point = SnapPoint(point);
            RoadJoin endJoin = null;
            if (groundTool == GroundTool.Road && snapRoads && !GridSnap && (!curvedRoad || !hasRoadStart || hasBend))
            {
                endJoin = snow.FindRoadJoin(point, out var snapped);
                if (endJoin != null) point = snapped;
            }
            DrawTerrainPreview(snow, point);
            if (groundTool == GroundTool.Road)
            {
                if (!DesktopInput.LeftPressed) return;
                if (hasRoadStart)
                {
                    if (Vector2.Distance(roadStart, point) < .75f)
                    {
                        status = "Выбери конец чуть дальше";
                        return;
                    }
                    if (curvedRoad && !hasBend)
                    {
                        roadBend = point;
                        hasBend = true;
                        status = null;
                        return;
                    }
                    if (hasBend) AddCurve(point, endJoin);
                    else AddStroke(roadStart, point, roadWidth * .5f, roadStartJoin, endJoin);
                    ApplyTerrainStroke(snow);
                    hasRoadStart = hasBend = false;
                }
                else
                {
                    roadStart = point;
                    roadStartJoin = endJoin;
                    hasRoadStart = true;
                    status = null;
                }
                return;
            }

            if (DesktopInput.LeftPressed)
            {
                pendingStroke.Clear();
                AddStroke(point, point, ActiveBrushRadius);
                lastBrushPoint = point;
                brushing = true;
                status = null;
            }
            else if (brushing && Vector2.Distance(lastBrushPoint, point) >= .55f)
            {
                // Do not draw a line across the map if the cursor re-enters after camera movement.
                var from = Vector2.Distance(lastBrushPoint, point) > brushRadius * 3f ? point : lastBrushPoint;
                AddStroke(from, point, ActiveBrushRadius);
                lastBrushPoint = point;
            }
        }

        bool TryTerrainPoint(out Vector2 point)
        {
            var ray = view.ScreenPointToRay(DesktopInput.Position);
            if (TryGround(ray, out var ground))
            {
                point = new Vector2(ground.x, ground.z);
                return true;
            }

            point = default;
            if (!new Plane(Vector3.up, Vector3.zero).Raycast(ray, out var distance)) return false;
            var hit = ray.GetPoint(distance);
            point = new Vector2(hit.x, hit.z);
            return DeformableSnow.WithinMap(point.x, point.y);
        }

        void AddStroke(Vector2 from, Vector2 to, float radius, RoadJoin startJoin = null, RoadJoin endJoin = null,
            float joinRun = 0f)
        {
            var tool = groundTool == GroundTool.PileSnow && pileHeight == 0f
                ? GroundTool.LevelSurface : groundTool;
            pendingStroke.Add(new GroundEdit
            {
                tool = tool, from = from, to = to, radius = radius, snowHeight = pileHeight,
                noSideBanks = !roadBanks, startJoin = startJoin, endJoin = endJoin, joinRun = joinRun,
                customLevel = tool is GroundTool.EraseRoad or GroundTool.LevelSurface,
                surfaceHeight = tool == GroundTool.EraseRoad ? eraseHeight : 0f
            });
        }

        Vector2 CurvePoint(Vector2 end, float t)
        {
            // The second click is on the finished centreline, halfway along the curve parameter.
            var control = 2f * roadBend - .5f * (roadStart + end);
            return Vector2.Lerp(Vector2.Lerp(roadStart, control, t), Vector2.Lerp(control, end, t), t);
        }

        void AddCurve(Vector2 end, RoadJoin endJoin = null)
        {
            float length = Vector2.Distance(roadStart, roadBend) + Vector2.Distance(roadBend, end);
            int segments = Mathf.Clamp(Mathf.CeilToInt(length / 3f), 4, 64);
            Vector2 previous = roadStart;
            for (int i = 1; i <= segments; i++)
            {
                Vector2 point = CurvePoint(end, (float)i / segments);
                AddStroke(previous, point, roadWidth * .5f, i == 1 ? roadStartJoin : null,
                    i == segments ? endJoin : null, length * .5f);
                previous = point;
            }
        }

        void ApplyTerrainStroke(DeformableSnow snow)
        {
            var undo = snow.ApplyTerrainEdits(pendingStroke);
            if (undo != null)
            {
                int start = terrainEdits.Count;
                terrainEdits.AddRange(pendingStroke);
                RememberUndo(() =>
                {
                    if (!snow || !snow.UndoTerrainEdits(undo)) return false;
                    terrainEdits.RemoveRange(start, terrainEdits.Count - start);
                    return true;
                });
                Save();
                status = null;
            }
            pendingStroke.Clear();
        }

        void ShowBrushOutline(bool erase = false)
        {
            if (!terrainPreview)
            {
                var shader = Shader.Find("Sprites/Default");
                if (!shader) return;
                terrainPreviewMaterial = new Material(shader);
                var root = new GameObject("Предпросмотр кисти");
                root.transform.SetParent(transform, false);
                terrainPreview = root.AddComponent<LineRenderer>();
                terrainPreview.sharedMaterial = terrainPreviewMaterial;
                terrainPreview.widthMultiplier = .075f;
                terrainPreview.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                terrainPreview.receiveShadows = false;
                terrainPreview.loop = true;
            }
            terrainPreview.enabled = true;
            var colour = erase ? new Color(1f, .65f, .35f) : new Color(.44f, .92f, .96f);
            terrainPreview.startColor = terrainPreview.endColor = colour;
            terrainPreview.positionCount = previewPoints.Length;
            terrainPreview.SetPositions(previewPoints);
        }

        void DrawTerrainPreview(DeformableSnow snow, Vector2 point)
        {
            bool road = groundTool == GroundTool.Road;
            float radius = road ? roadWidth * .5f : ActiveBrushRadius;
            var start = road && hasRoadStart ? roadStart : point;
            var delta = point - start;
            float heading = Mathf.Atan2(delta.y, delta.x);
            int half = previewPoints.Length / 2;
            for (int i = 0; i < previewPoints.Length; i++)
            {
                bool end = i < half;
                float angle = heading - Mathf.PI * .5f + (end ? 0f : Mathf.PI) + Mathf.PI * (i % half) / (half - 1f);
                var p = (end ? point : start) + radius * new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                if (road && hasBend)
                {
                    float t = (i % half) / (half - 1f);
                    if (!end) t = 1f - t;
                    Vector2 tangent = (CurvePoint(point, Mathf.Min(t + .015f, 1f)) -
                        CurvePoint(point, Mathf.Max(t - .015f, 0f))).normalized;
                    p = CurvePoint(point, t) + new Vector2(-tangent.y, tangent.x) * (end ? radius : -radius);
                }
                float y = snow.VisualBaseHeight(p.x, p.y) + snow.UndisturbedDepthAt(p.x, p.y) + .06f;
                previewPoints[i] = new Vector3(p.x, y, p.y);
            }
            ShowBrushOutline(groundTool is GroundTool.EraseRoad or GroundTool.ClearSnow);
        }

        void CancelTerrainAction()
        {
            hasRoadStart = hasBend = false;
            roadStartJoin = null;
            brushing = false;
            pendingStroke.Clear();
            HideTerrainPreview();
        }

        void HideTerrainPreview()
        {
            if (terrainPreview) terrainPreview.enabled = false;
        }
    }
}
