using System.Collections.Generic;
using UnityEngine;
using Key = UnityEngine.InputSystem.Key;

namespace Driving.Streets
{
    public sealed partial class StreetWorkshop
    {
        bool editingIron, draggingIron;
        int ironIndex = -1, ironMode;
        static readonly string[] IronModes = { "Правка", "+ Люк", "+ Решётка" };

        void IronControls()
        {
            Section("ЛЮКИ И РЕШЁТКИ");
            GUILayout.Label(selected.manualIron ? "Ручная расстановка на участке" : "Автоматическая расстановка", label);
            int mode = GUILayout.SelectionGrid(ironMode, IronModes, 3, button);
            if (mode != ironMode) { ironIndex = -1; ironMode = mode; }
            GUILayout.Label("Жёлтый — люк, бирюзовый — решётка", label);
            if (ironIndex >= 0 && !ground.Iron[ironIndex].anchor.grate)
            {
                var anchor = ground.Iron[ironIndex].anchor;
                if (Button(anchor.open ? "Закрыть люк" : "Сдвинуть крышку на 15 см"))
                {
                    anchor.open = !anchor.open;
                    if (!anchor.open || ground.RoomForLid(ground.Iron[ironIndex])) ChangeIron(anchor);
                    else Message("Недостаточно места на тротуаре");
                }
            }
            if (ironIndex >= 0 && Button("Удалить выбранное")) ChangeIron(null);
            if (selected.manualIron && Button("Вернуть авторасстановку"))
            {
                selected.manualIron = false;
                selected.iron = System.Array.Empty<IronAnchor>();
                ironIndex = -1;
                Commit();
            }
            if (Button("Готово", true)) SetTool(0);
        }

        StreetIron IronPreview() => StreetIron.AtPointer(selected, pointer,
            ironMode == 2 || (ironIndex >= 0 && ground.Iron[ironIndex].anchor.grate));

        bool IronAllowed(StreetIron part) => ground.FitsIron(part, ironIndex) &&
            (part.anchor.grate
                ? Vector2.Distance(pointer, selected.At(part.anchor.t)) <= selected.width * .5f + .5f
                : Vector2.Distance(pointer, part.centre) <= .5f *
                    (part.anchor.side < 0 ? selected.left.walk : selected.Right.walk));

        void UpdateIron()
        {
            if (ironIndex >= 0 && (DesktopInput.Pressed(Key.Delete) || DesktopInput.Pressed(Key.Backspace)))
            {
                ChangeIron(null);
                return;
            }
            if (validPointer && DesktopInput.LeftPressed)
            {
                if (ironMode != 0)
                {
                    var part = IronPreview();
                    if (IronAllowed(part)) ChangeIron(part.anchor);
                    else Message("Выбери свободное место на участке");
                    return;
                }
                ironIndex = -1;
                float best = 14*14;
                for (int i = 0; i < ground.Iron.Count; i++)
                {
                    var part = ground.Iron[i];
                    if (part.road != selected) continue;
                    float d = (Project(part.centre) - Mouse).sqrMagnitude;
                    if (d >= best) continue;
                    best = d;
                    ironIndex = i;
                }
                draggingIron = ironIndex >= 0;
                handleStart = Mouse;
            }
            if (!draggingIron || DesktopInput.LeftHeld) return;
            draggingIron = false;
            if (!validPointer || (Mouse-handleStart).sqrMagnitude < 4) return;
            var moved = IronPreview();
            var anchor = moved.anchor;
            anchor.open = ground.Iron[ironIndex].anchor.open;
            if (IronAllowed(moved) && (!anchor.open || ground.RoomForLid(moved))) ChangeIron(anchor);
            else Message("Выбери свободное место на участке");
        }

        // The first edit takes a snapshot only of this road's automatic layout.
        void ChangeIron(IronAnchor? replacement)
        {
            var anchors = new List<IronAnchor>();
            for (int i = 0; i < ground.Iron.Count; i++)
                if (i != ironIndex && ground.Iron[i].road == selected)
                    anchors.Add(ground.Iron[i].anchor);
            if (replacement.HasValue) anchors.Add(replacement.Value);
            selected.iron = anchors.ToArray();
            selected.manualIron = true;
            draggingIron = false;
            ironIndex = -1;
            Commit();
        }
    }
}
