using System.Collections.Generic;
using UnityEngine;
using Key = UnityEngine.InputSystem.Key;

namespace Driving
{
    public sealed partial class CourtyardObjectEditor
    {
        readonly List<PlacedObject> selection = new();
        bool selecting;
        Vector2 selectionStart, selectionEnd;
        Ray selectionRay;
        bool addSelection, toggleSelection;
        static bool ToggleKey => DesktopInput.Held(Key.LeftCtrl) || DesktopInput.Held(Key.RightCtrl)
            || DesktopInput.Held(Key.LeftCommand) || DesktopInput.Held(Key.RightCommand);
        internal static bool FrameSelectionPressed => DesktopInput.Pressed(Key.Z) && !ToggleKey &&
            !OffsetCrate && !DesktopInput.Held(Key.LeftAlt) && !DesktopInput.Held(Key.RightAlt);

        void FrameSelection()
        {
            var corners = new List<Vector3>(selection.Count * 8);
            foreach (var placed in selection)
            {
                if (!placed.root || placed.hidden || !placed.root.activeInHierarchy) continue;
                var bounds = MeasureLocalBounds(placed);
                placed.localPickBounds = bounds;
                for (int i = 0; i < 8; i++)
                    corners.Add(placed.root.transform.TransformPoint(BoundsCorner(bounds, i)));
            }
            if (corners.Count == 0) return;

            // Leave room on both sides so the pivot stays at the screen centre.
            float side = Mathf.Max(PanelRect.xMax, Screen.width - SceneListRect.xMin);
            var usable = new Vector2(Mathf.Max(.2f, 1 - 2 * side / view.pixelWidth),
                Mathf.Max(.2f, 1 - 2 * PanelRect.y / view.pixelHeight));
            cameraMode.FrameViewport(view, corners, usable * .92f);
        }

        bool HasBox => (selectionEnd - selectionStart).sqrMagnitude >= 16;
        Rect SelectionBox => new(Vector2.Min(selectionStart, selectionEnd),
            Vector2.Max(selectionStart, selectionEnd) - Vector2.Min(selectionStart, selectionEnd));

        void SyncSelection()
        {
            // Single-object controls must never silently edit just one member of a group.
            selected = selection.Count == 1 ? selection[0] : null;
            if (!showAll) listScroll.y = 0;
        }

        void SelectOne(PlacedObject placed, bool add = false, bool toggle = false)
        {
            if (!add && !toggle) selection.Clear();
            if (placed != null) IncludeObject(placed, toggle);
            SyncSelection();
        }

        void IncludeObject(PlacedObject placed, bool toggle)
        {
            if (!selection.Contains(placed)) selection.Add(placed);
            else if (toggle) selection.Remove(placed);
        }

        void BeginSelection(Ray ray, Vector2 pointer, bool add, bool toggle)
        {
            clearFieldFocus = true;
            status = null;
            selecting = true;
            selectionStart = selectionEnd = pointer;
            selectionRay = ray;
            addSelection = add;
            toggleSelection = toggle;
        }

        void FinishSelection(Vector2 pointer)
        {
            selecting = false;
            selectionEnd = pointer;
            if (!HasBox)
            {
                SelectOne(Pick(selectionRay), addSelection, toggleSelection);
                return;
            }
            var box = SelectionBox;
            if (!addSelection && !toggleSelection) selection.Clear();
            foreach (var placed in objects)
                if (TryScreenBounds(placed, out var rect) && box.Overlaps(rect))
                    IncludeObject(placed, toggleSelection);
            SyncSelection();
        }

        void DrawSelection()
        {
            if (Event.current.type != EventType.Repaint) return;
            if (selecting && HasBox)
            {
                var box = SelectionBox;
                GUI.DrawTexture(box, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0,
                    new Color(1,.79f,.18f,.12f), 0, 0);
                DrawFrame(box, FlatButtons.Selected, 1);
            }
            if (tool == Tool.Rotate && selected != null && SafeToEdit(selected)) return;
            foreach (var placed in selection)
                if (TryScreenBounds(placed, out var rect)) DrawFrame(rect, FlatButtons.Selected, 2);
            if (hovered != null && !selection.Contains(hovered) && TryScreenBounds(hovered, out var hover))
                DrawFrame(hover, new Color(1,.91f,.65f), 2);
        }

        static void DrawFrame(Rect rect, Color color, float width)
        {
            var old = GUI.color;
            GUI.color = color;
            GUI.DrawTexture(new Rect(rect.x,rect.y,rect.width,width), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(rect.x,rect.yMax-width,rect.width,width), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(rect.x,rect.y,width,rect.height), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(rect.xMax-width,rect.y,width,rect.height), Texture2D.whiteTexture);
            GUI.color = old;
        }
    }
}
