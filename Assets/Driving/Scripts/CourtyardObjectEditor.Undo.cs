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
            UndoCurrentEdit();
        }

        void UndoCurrentEdit()
        {
            if (fenceStart.HasValue)
            {
                CancelFence();
                status = "Линия забора отменена";
            }
            else if (grabbed != null && moving)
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
            scatterStroke = null;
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
            if (tool is Tool.StartPoint or Tool.Destination) tool = Tool.Select;
            Save();
            status = "Последняя правка отменена";
            return true;
        }

        PlacedObject FindUndoObject(PlacedObject previous)
        {
            if (previous.item.original is string id && generated.TryGetValue(id, out var current)) return current;
            if (previous.root && byRoot.TryGetValue(previous.root.transform, out current)) return current;
            // Re-entering the editor rebuilds streamed copies from the same layout items.
            return objects.Find(candidate => candidate.item == previous.item ||
                previous.item.undoIdentity != null && previous.item.undoIdentity == candidate.item.undoIdentity);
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
            placed.item.undoIdentity ??= new object();
            RememberUndo(() =>
            {
                var current = FindUndoObject(placed);
                if (current == null || !current.root || !SafeToEdit(current)) return false;
                RestoreItem(current, state);
                RememberDefaults(state);
                return true;
            });
        }

        // Restoring the entire item would also reset the driver's engine, doors and lights.
        void RememberFinish(PlacedObject placed, VehicleGrime finish)
        {
            if (settingsUndoTarget == placed) return;
            int previous = finish.Percent;
            var tint = finish.Tinting;
            RememberDefaults(placed.item);
            placed.item.undoIdentity ??= new object();
            RememberUndo(() =>
            {
                var current = FindUndoObject(placed);
                if (current == null || !current.root || Locked(current) || (driver && driver.IsTransitioning) ||
                    !current.root.TryGetComponent<VehicleGrime>(out var grime)) return false;
                grime.Percent = previous;
                grime.Tinting = tint;
                current.item.CaptureGrime(current.root);
                RememberDefaults(current.item);
                return true;
            });
            if (DesktopInput.LeftHeld) settingsUndoTarget = placed;
        }

        void RememberSettings(PlacedObject placed)
        {
            // An entire slider drag is one edit.
            if (settingsUndoTarget == placed) return;
            RememberDefaults(placed.item);
            var state = placed.item.Copy();
            state.CaptureSnow(placed.root);
            state.CaptureGrime(placed.root);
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
            placed.item.undoIdentity = new object();
            RememberUndo(() =>
            {
                var current = FindUndoObject(placed);
                if (current == null || !current.root || !SafeToEdit(current)) return false;
                Remove(current);
                return true;
            });
        }

        void DeleteWithUndo(List<PlacedObject> targets)
        {
            // Remove changes both the selection and the links of neighbouring crates.
            // Record each step against the current list and replay in reverse order.
            var removedWires = DetachLampWires(targets);
            var removed = new List<(PlacedObject placed, int index, bool generated,
                PlacedObject below, PlacedObject above)>(targets.Count);
            foreach (var placed in targets)
            {
                string id = placed.item.original;
                removed.Add((placed, objects.IndexOf(placed), !string.IsNullOrEmpty(id) && generated.ContainsKey(id),
                    placed.below, placed.above));
                Remove(placed, keepForUndo: true);
            }
            RememberUndo(() =>
            {
                foreach (var entry in removed)
                    if (!entry.placed.root || byRoot.ContainsKey(entry.placed.root.transform)) return false;
                for (int i = removed.Count - 1; i >= 0; i--)
                {
                    var (placed, index, wasGenerated, below, above) = removed[i];
                    string id = placed.item.original;
                    if (!string.IsNullOrEmpty(id))
                    {
                        deleted.Remove(id);
                        if (wasGenerated) generated[id] = placed;
                    }
                    TrackLamp(placed);
                    objects.Insert(Mathf.Clamp(index, 0, objects.Count), placed);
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
                    if (placed.item.pile) MarkPile(placed.item.position);
                    if (!placed.space) ApplySnow(placed);
                }
                lampWires.AddRange(removedWires);
                QueueWorldObjects();
                return true;
            }, () =>
            {
                foreach (var entry in removed) ReleaseRemovedObject(entry.placed);
            });
        }
    }
}
