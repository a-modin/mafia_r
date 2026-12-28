using System;
using UnityEngine;
using Key = UnityEngine.InputSystem.Key;

namespace Driving.Streets
{
    public sealed partial class StreetWorkshop
    {
        bool editingCrosswalks, draggingCrosswalk;
        int crossingIndex = -1;
        float crossingWidth = 4f;

        internal void BeginCrosswalks()
        {
            SetTool(0);
            selected = null;
            editingCrosswalks = true;
        }

        // Pick the closest centreline inside the carriageway, excluding pavement and verges.
        internal Street CrossingTarget(Vector2 point, out Crosswalk crossing)
        {
            Street target = null;
            crossing = default;
            float best = float.MaxValue;
            foreach (var road in plan.items)
            {
                if (road.kind != Feature.Road || road.Area) continue;
                float distance = road.Closest(point, out float t);
                if (distance > road.width * .5f || distance >= best || road.Direction(t) == Vector2.zero) continue;
                if (Mathf.Abs(Vector2.Dot(point - road.At(t), road.Direction(t))) > .2f) continue;
                target = road;
                best = distance;
                crossing = new Crosswalk(t, crossingWidth);
            }
            return target;
        }

        bool FindCrosswalk(Vector2 point, out Street street, out int index)
        {
            foreach (var road in plan.items)
            {
                if (road.crossings == null) continue;
                for (int i = 0; i < road.crossings.Length; i++)
                {
                    if (!new Crosswalk.Layout(road, road.crossings[i]).Contains(point)) continue;
                    street = road;
                    index = i;
                    return true;
                }
            }
            street = null;
            index = -1;
            return false;
        }

        bool FitsCrosswalk(Street road, Crosswalk crossing, bool moving)
        {
            Vector2 centre = road.At(crossing.t);
            if ((centre - road.a).magnitude < crossing.width * .5f ||
                (centre - road.b).magnitude < crossing.width * .5f) return false;
            for (int i = 0; i < (road.crossings?.Length ?? 0); i++)
            {
                if (moving && selected == road && i == crossingIndex) continue;
                var other = road.crossings[i];
                if (Vector2.Distance(centre, road.At(other.t)) < .5f * (crossing.width + other.width) + .25f) return false;
            }
            return true;
        }

        internal bool PlaceCrosswalk(Vector2 point, bool moving = false)
        {
            if (moving && crossingIndex < 0) return false;
            var road = CrossingTarget(point, out var crossing);
            if (road == null || !FitsCrosswalk(road, crossing, moving)) return false;
            if (moving) RemoveCrosswalk();
            noticeUntil = 0;
            selected = road;
            crossingIndex = road.crossings?.Length ?? 0;
            Array.Resize(ref road.crossings, crossingIndex + 1);
            road.crossings[crossingIndex] = crossing;
            Commit();
            return true;
        }

        void RemoveCrosswalk()
        {
            var items = selected.crossings;
            Array.Copy(items, crossingIndex + 1, items, crossingIndex, items.Length - crossingIndex - 1);
            Array.Resize(ref selected.crossings, items.Length - 1);
            crossingIndex = -1;
            selected = null;
            draggingCrosswalk = false;
        }

        internal void DeleteCrosswalk()
        {
            if (crossingIndex < 0) return;
            RemoveCrosswalk();
            Commit();
        }

        void UpdateCrosswalks()
        {
            if (DesktopInput.Pressed(Key.Delete) || DesktopInput.Pressed(Key.Backspace))
            {
                DeleteCrosswalk();
                return;
            }
            if (validPointer && DesktopInput.LeftPressed)
            {
                if (FindCrosswalk(pointer, out var road, out int index))
                {
                    selected = road;
                    crossingIndex = index;
                    crossingWidth = road.crossings[index].width;
                    draggingCrosswalk = true;
                    handleStart = Mouse;
                }
                else if (!PlaceCrosswalk(pointer)) Message("Выбери свободное место на проезжей части, дальше от края участка");
                return;
            }
            if (!draggingCrosswalk || DesktopInput.LeftHeld) return;
            draggingCrosswalk = false;
            if (validPointer && (Mouse - handleStart).sqrMagnitude > 9 && !PlaceCrosswalk(pointer, true))
                Message("Для перехода здесь не хватает места");
        }

        void CrosswalkControls()
        {
            Section("ПЕШЕХОДНЫЙ ПЕРЕХОД");
            float next = Slide("Ширина перехода", crossingWidth, Crosswalk.MinWidth, Crosswalk.MaxWidth);
            if (crossingIndex < 0) crossingWidth = next;
            else
            {
                if (next != crossingWidth)
                {
                    var c = new Crosswalk(selected.crossings[crossingIndex].t, next);
                    if (FitsCrosswalk(selected, c, true))
                    {
                        crossingWidth = next;
                        selected.crossings[crossingIndex] = c;
                        dirty = true;
                    }
                    else Message("Недостаточно места для такой ширины");
                }
                GUILayout.Label($"Дорога № {plan.items.IndexOf(selected) + 1}   ·   {selected.width:0.#} м", label);
                if (Button("Удалить переход")) DeleteCrosswalk();
            }
            if (Button("Готово", true)) SetTool(0);
        }

        void CrosswalkOverlay()
        {
            void Outline(Crosswalk.Layout layout, Color colour, bool bars)
            {
                var a = layout.along * layout.halfWidth;
                var b = layout.across * (layout.bars * layout.pitch * .5f);
                var p = layout.centre;
                Line(p-a-b, p-a+b, colour);
                Line(p+a-b, p+a+b, colour);
                Line(p-a-b, p+a-b, colour);
                Line(p-a+b, p+a+b, colour);
                if (!bars) return;
                for (int i = 0; i < layout.bars; i++)
                {
                    var q = p + layout.across * layout.Offset(i);
                    var axis = (Project(q + a) - Project(q - a)).normalized;
                    float pixels = Mathf.Abs(Vector2.Dot(Vector2.Perpendicular(axis),
                        Project(q + layout.across * layout.pitch * .5f) - Project(q)));
                    Line(q-a, q+a, new Color(1,1,1,.65f), Mathf.Max(1, pixels));
                }
            }

            foreach (var road in plan.items)
            {
                if (road.crossings == null) continue;
                for (int i = 0; i < road.crossings.Length; i++)
                    Outline(new Crosswalk.Layout(road, road.crossings[i]), selected == road && crossingIndex == i ? Gold : Mint, false);
            }
            if (!validPointer || (!draggingCrosswalk && FindCrosswalk(pointer, out _, out _))) return;
            var target = CrossingTarget(pointer, out var c);
            if (target == null) return;
            Outline(new Crosswalk.Layout(target, c), FitsCrosswalk(target, c, draggingCrosswalk) ? Mint : Color.red, true);
        }
    }
}
