using System;
using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    public sealed partial class CourtyardObjectEditor
    {
        const int UndoLimit = 32;
        readonly LinkedList<(Func<bool> revert, Action discard)> undoHistory = new();
        PlacedObject settingsUndoTarget;

        void RememberUndo(Func<bool> revert, Action discard = null)
        {
            undoHistory.AddLast((revert, discard));
            if (undoHistory.Count <= UndoLimit) return;
            undoHistory.First.Value.discard?.Invoke();
            undoHistory.RemoveFirst();
        }

        void HandleUndoKey()
        {
            var evt = Event.current;
            if (EditingSeedField()) return;
            bool shortcut = evt.type == EventType.KeyDown && evt.keyCode == KeyCode.Z &&
                (evt.command || evt.control) && !evt.shift && !evt.alt;
            bool command = evt.commandName == "Undo";
            if (evt.type == EventType.ValidateCommand && command)
            {
                evt.Use();
                return;
            }
            if (!shortcut && !(evt.type == EventType.ExecuteCommand && command)) return;
            evt.Use();

            if (grabbed != null && moving)
            {
                EndGrab(cancel: true);
                status = "Перемещение отменено";
            }
            else if (brushing || hasRoadStart)
            {
                CancelTerrainAction();
                status = "Незавершённая правка отменена";
            }
            else
            {
                EndGrab(cancel: true);
                UndoLastEdit();
            }
        }

        bool UndoLastEdit()
        {
            settingsUndoTarget = null;
            var last = undoHistory.Last;
            if (last == null)
            {
                status = "Нет правок для отмены";
                return false;
            }
            if (!last.Value.revert())
            {
                status = "Сейчас эту правку нельзя отменить";
                return false;
            }
            undoHistory.RemoveLast();
            if (tool == Tool.StartPoint) tool = Tool.Select;
            Save();
            status = "Последняя правка отменена";
            return true;
        }

        PlacedObject FindUndoObject(PlacedObject previous)
        {
            if (previous.item.original is string id && generated.TryGetValue(id, out var current)) return current;
            return previous.root && byRoot.TryGetValue(previous.root.transform, out current) ? current : null;
        }

        void RememberObjectState(PlacedObject placed, Vector3? previousPosition = null)
        {
            var state = placed.item.Copy();
            if (previousPosition.HasValue)
                state.position = placed.space ? placed.space.InverseTransformPoint(previousPosition.Value) : previousPosition.Value;
            RememberObjectState(placed, state);
        }

        void RememberObjectState(PlacedObject placed, Item state)
        {
            RememberUndo(() =>
            {
                var current = FindUndoObject(placed);
                if (current == null || !current.root || !SafeToEdit(current)) return false;
                RestoreItem(current, state);
                RememberDefaults(state);
                return true;
            });
        }

        void RememberSettings(PlacedObject placed)
        {
            // An entire slider drag is one edit.
            if (settingsUndoTarget == placed) return;
            RememberDefaults(placed.item);
            var state = placed.item.Copy();
            state.CaptureSnow(placed.root);
            if (!state.hasHeadlightSetting) state.CaptureVehicleSetup(placed.root, weather && weather.VehicleLightsOn);
            if (placed.root.TryGetComponent<VehiclePaint>(out var paint))
            {
                state.hasPaint = true;
                state.paintIndex = paint.colourIndex;
            }
            if (placed.root.TryGetComponent<BenchMetalWear>(out var bench))
                state.bench = BenchSettings.Capture(bench);
            if ((Model)placed.item.model == Model.StreetLamp && weather)
                state.lamp = weather.CaptureStreetLampSettings(placed.root);
            RememberObjectState(placed, state);
            if (DesktopInput.LeftHeld) settingsUndoTarget = placed;
        }

        void RememberPlacement(PlacedObject placed)
        {
            RememberUndo(() =>
            {
                if (!placed.root || !SafeToEdit(placed)) return false;
                Remove(placed);
                if (selected == placed) selected = null;
                return true;
            });
        }

        void DeleteWithUndo(PlacedObject placed)
        {
            string id = placed.item.original;
            bool wasGenerated = !string.IsNullOrEmpty(id) && generated.ContainsKey(id);
            var below = placed.below;
            var above = placed.above;
            Remove(placed, keepForUndo: true);
            RememberUndo(() =>
            {
                if (!placed.root) return false;
                if (!string.IsNullOrEmpty(id))
                {
                    deleted.Remove(id);
                    if (wasGenerated) generated[id] = placed;
                }
                objects.Add(placed);
                byRoot.Add(placed.root.transform, placed);
                if (placed.root.TryGetComponent<KhrushchevkaWorkshop>(out var house))
                {
                    house.RemovedFromLayout = false;
                    house.snowAmount = snowAmount;
                }
                placed.root.SetActive(true);
                if (placed.crateBody)
                {
                    if (above != null) AttachCrate(above, placed);
                    AttachCrate(placed, below);
                    placed.crateBody.ResetPose(placed.item.position, placed.root.transform.rotation, open);
                }
                if (!placed.space) ApplySnow(placed);
                QueueWorldObjects();
                return true;
            }, () => ReleaseRemovedObject(placed));
        }
    }
}
