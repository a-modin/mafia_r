using UnityEngine;

namespace Driving
{
    public sealed partial class CourtyardObjectEditor
    {
        const float PanelWidthMetres = 2.5f;
        // A straight run cannot exceed the diagonal of the largest city.
        static readonly int MaxPanels = Mathf.CeilToInt(2 * Streets.StreetPlan.Limit * Mathf.Sqrt(2) / PanelWidthMetres);
        GameObject fencePrefab;
        GameObject FencePrefab => fencePrefab ? fencePrefab : fencePrefab = Resources.Load<GameObject>("PO-2");
        Vector3? fenceStart;
        Vector2 fencePress;
        int previewPanels;
        bool fenceDragging;
        bool DrawingFence => tool == Tool.Place && model == Model.Fence;
        string FenceHint => !fenceStart.HasValue ? "Забор · укажи начало" :
            previewPanels == 0 ? "Укажи конец" : $"{previewPanels} шт. · {previewPanels * PanelWidthMetres:0.#} м";

        void CancelFence()
        {
            fenceStart = null;
            previewPanels = 0;
            fenceDragging = false;
        }

        static Vector3 PanelOffset(int index, int count) =>
            Vector3.right * ((index - (count - 1) * .5f) * PanelWidthMetres);

        bool FenceLine(Vector3 target, out Vector3 center, out float yaw)
        {
            Vector3 start = fenceStart.Value;
            Vector3 delta = target - start;
            delta.y = 0;
            yaw = Mathf.Atan2(-delta.z, delta.x) * Mathf.Rad2Deg;
            int count = Mathf.Max(1, Mathf.FloorToInt(delta.magnitude / PanelWidthMetres + .5f));
            var end = start + delta.normalized * (count * PanelWidthMetres);
            center = (start + end) * .5f;
            previewPanels = delta.sqrMagnitude < .01f || count > MaxPanels || !InsideMap(end) ? 0 : count;
            return previewPanels > 0;
        }

        void FencePoint(Vector3 target, Vector2 pointer)
        {
            if (!InsideMap(target)) return;
            if (!fenceStart.HasValue)
            {
                fenceStart = target;
                fencePress = pointer;
                fenceDragging = DesktopInput.LeftHeld;
                return;
            }
            if (!FenceLine(target, out var center, out var yaw))
            {
                status = "Укажи другую точку внутри карты";
                return;
            }
            PlaceObject(Model.Fence, center, null, null, previewPanels, yaw);
            ChooseTool(Tool.Select);
        }

        void UpdateFence(Vector2 pointer, bool blocked)
        {
            if (blocked)
            {
                fenceDragging = false;
                previewPanels = 0;
                return;
            }
            var ray = view.ScreenPointToRay(DesktopInput.Position);
            if (DesktopInput.LeftPressed)
            {
                ClickMap(ray, pointer);
                return;
            }
            if (!fenceStart.HasValue) return;
            bool finish = fenceDragging && DesktopInput.LeftReleased && (pointer - fencePress).sqrMagnitude >= 36;
            if (!DesktopInput.LeftHeld) fenceDragging = false;
            previewPanels = 0;
            if (!TryGround(ray, out var ground)) return;
            var target = SnapPoint(ground);
            if (finish)
            {
                FencePoint(target, pointer);
                return;
            }
            if (!FenceLine(target, out var center, out var yaw)) return;
            // A render-only preview cannot intercept raycasts or enter the city layout.
            var rotation = Quaternion.Euler(0, yaw, 0);
            var mesh = FencePrefab.GetComponent<MeshFilter>().sharedMesh;
            var draw = new RenderParams(FencePrefab.GetComponent<MeshRenderer>().sharedMaterial) { camera = view };
            for (int i=0; i<previewPanels; i++)
            {
                var position = center + rotation * PanelOffset(i, previewPanels);
                Graphics.RenderMesh(draw, mesh, 0, Matrix4x4.TRS(position, rotation, Vector3.one));
            }
        }

        PlacedObject SpawnFence(Item item)
        {
            if (!FencePrefab) return null;
            item.fenceCount = Mathf.Clamp(item.fenceCount, 1, MaxPanels);
            var root = new GameObject(ModelNames[item.model]);
            root.transform.SetParent(courtyard, false);
            root.transform.SetPositionAndRotation(item.position, item.Rotation);
            for (int i=0; i<item.fenceCount; i++)
            {
                var panel = Instantiate(FencePrefab, root.transform, false);
                panel.transform.localPosition = PanelOffset(i, item.fenceCount);
            }
            var placed = Track(root, item);
            ApplySettings(placed);
            return placed;
        }

        float FenceDepth(Item item) => item.fenceSnow < 0 ?
            Mathf.Clamp01(snowAmount) * BenchSnow.MaxDepth : Mathf.Min(item.fenceSnow, BenchSnow.MaxDepth);

        void ApplyFenceSnow(PlacedObject placed)
        {
            float depth = FenceDepth(placed.item);
            foreach (Transform panel in placed.root.transform)
            {
                if (!panel.TryGetComponent<CourtyardPropSnow>(out var cover))
                {
                    if (depth <= 0) continue;
                    cover = panel.gameObject.AddComponent<CourtyardPropSnow>();
                    cover.ManagedByEditor = true;
                }
                if (!Mathf.Approximately(cover.VisibleDepth, depth)) cover.SetDepth(depth);
            }
            placed.localPickBounds = null;
        }

        void ApplyFence(PlacedObject placed)
        {
            // Flip each slab about its own centre without reversing the line or moving the joints.
            var facing = placed.item.fenceReversed ? Quaternion.Euler(0, 180, 0) : Quaternion.identity;
            foreach (Transform panel in placed.root.transform)
            {
                if (panel.localRotation != facing) panel.localRotation = facing;
                var section = panel.GetComponent<PO2Fence>();
                section.SetWear(placed.item.fenceWear);
                section.wire.SetActive(placed.item.fenceWire);
            }
            ApplyFenceSnow(placed);
        }

        internal void SetSelectedFence(float wear, float snow, bool wire)
        {
            if (selected == null || (Model)selected.item.model != Model.Fence) return;
            var item = selected.item;
            if (item.fenceWear == wear && item.fenceSnow == snow && item.fenceWire == wire) return;
            RememberSettings(selected);
            item.fenceWear = Mathf.Clamp01(wear);
            item.fenceSnow = snow < 0 ? -1 : Mathf.Min(snow, BenchSnow.MaxDepth);
            item.fenceWire = wire;
            ApplyFence(selected);
            savePending = true;
        }

        internal void FlipSelectedFence()
        {
            if (selected == null || (Model)selected.item.model != Model.Fence) return;
            RememberSettings(selected);
            selected.item.fenceReversed = !selected.item.fenceReversed;
            ApplyFence(selected);
            savePending = true;
        }

        void DrawFenceSettings()
        {
            var item = selected.item;
            GUILayout.Label($"Весь забор · {item.fenceCount} шт. · {item.fenceCount * PanelWidthMetres:0.#} м");
            if (GUILayout.Button("Развернуть забор на 180°")) FlipSelectedFence();
            GUILayout.Label($"Износ · {item.fenceWear:P0}");
            float wear = GUILayout.HorizontalSlider(item.fenceWear, 0, 1);
            bool wire = GUILayout.Toggle(item.fenceWire, "Колючая проволока");
            bool follow = GUILayout.Toggle(item.fenceSnow < 0, "Снег как во дворе");
            float depth = FenceDepth(item);
            GUILayout.Label($"Снег · {depth * 100:0.0} см");
            float next = GUILayout.HorizontalSlider(depth, 0, BenchSnow.MaxDepth);
            SetSelectedFence(wear, follow && Mathf.Approximately(depth, next) ? -1 : next, wire);
        }
    }
}
