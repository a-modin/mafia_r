using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Driving
{
    public sealed partial class CourtyardObjectEditor
    {
        PlacedObject dragSupport;
        MarketCrate cratePreview;
        Material cratePreviewMaterial;
        CrateSettings previewSource;
        int previewFrame;
        static bool OffsetCrate => DesktopInput.Held(Key.LeftShift) || DesktopInput.Held(Key.RightShift);

        static Vector3 StackPoint(PlacedObject support, Vector3 hit, bool offset)
        {
            var top = support.item.position;
            top += support.item.Rotation * Vector3.up * support.item.crate.Height;
            if (!offset) return top;
            var rotation = support.item.Rotation;
            var delta = Quaternion.Inverse(rotation) * (hit - top);
            // Keep the centre of mass comfortably inside the footprint.
            float scale = support.item.crate.pallet ? 2f : 1f;
            return top + rotation * new Vector3(Mathf.Clamp(delta.x, -.18f * scale, .18f * scale), 0,
                Mathf.Clamp(delta.z, -.12f * scale, .12f * scale));
        }

        bool StackTarget(Ray ray, bool offset, out PlacedObject support, out Vector3 point)
        {
            support = null;
            point = default;
            if (!Physics.Raycast(ray, out var hit, 1000, ~0, QueryTriggerInteraction.Ignore) ||
                !byRoot.TryGetValue(hit.transform, out support) || support.item.falling || !support.crateBody) return false;
            while (support.above != null) support = support.above;
            point = StackPoint(support, hit.point, offset);
            return InsideMap(point);
        }

        PlacedObject FindCrateUnder(Vector3 point, PlacedObject movingBox)
        {
            foreach (var box in objects)
            {
                if (!box.crateBody || box.item.falling || !box.root.activeInHierarchy || box.above != null && box.above != movingBox) continue;
                var local = box.root.transform.InverseTransformPoint(point);
                float scale = box.item.crate.pallet ? 2f : 1f;
                if (Mathf.Abs(local.x) > .3f * scale || Mathf.Abs(local.z) > .2f * scale) continue;
                // The top of the moving group cannot support its own base.
                var candidate = box;
                while (candidate != null && candidate != movingBox) candidate = candidate.below;
                if (candidate == null) return box;
            }
            return null;
        }

        void ShowCratePreview(Vector3 point, Quaternion rotation)
        {
            if (!cratePreview)
            {
                var ghost = Instantiate(cratePrefab, courtyard.parent);
                ghost.name = "Предпросмотр стопки";
                cratePreview = ghost.AddComponent<MarketCrate>();
                cratePreview.Initialize();
                cratePreview.PreparePallet();
                ghost.GetComponent<CourtyardPropSnow>().ManagedByEditor = true;
                cratePreviewMaterial = new Material(Shader.Find("Sprites/Default"))
                    { color = new Color(.36f, .92f, 1f, .32f) };
                foreach (var renderer in ghost.GetComponentsInChildren<MeshRenderer>(true))
                {
                    renderer.sharedMaterial = cratePreviewMaterial;
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                }
            }
            var next = placementDefaults.TryGetValue((Model.Crate, null), out var prior)
                ? prior.crate : CrateSettings.Default;
            if (next.pallet != previewSource.pallet || next.rows != previewSource.rows || next.broken != previewSource.broken ||
                next.missing != previewSource.missing || next.seed != previewSource.seed)
            {
                cratePreview.SetLayout(next.rows, next.seed, next.broken, next.missing, next.pallet);
                cratePreview.ShuffleDamage();
            }
            previewSource = next;
            cratePreview.transform.SetPositionAndRotation(point, rotation * cratePrefab.transform.rotation);
            cratePreview.gameObject.SetActive(true);
            previewFrame = Time.frameCount;
        }

        void LateUpdate()
        {
            UpdateLampWires();
            if (previewFrame != Time.frameCount) HideCratePreview();
        }

        void HideCratePreview()
        {
            if (cratePreview && cratePreview.gameObject.activeSelf) cratePreview.gameObject.SetActive(false);
        }

        // Links use stable IDs in the file. The physical bodies stay independent siblings.
        void RestoreStacks(bool linksOnly = false)
        {
            var crates = new Dictionary<string, PlacedObject>();
            foreach (var box in objects)
                if (box.crateBody) crates[box.item.copyId] = box;
            foreach (var box in crates.Values)
            {
                var id = box.item.stackOn;
                if (string.IsNullOrEmpty(id)) continue;
                if (!crates.TryGetValue(id, out var support) || support.above != null)
                {
                    box.item.stackOn = null;
                    continue;
                }
                var bottom = support;
                while (bottom.below != null) bottom = bottom.below;
                if (bottom == box) { box.item.stackOn = null; continue; }
                support.above = box;
                box.below = support;
                if (!linksOnly) ApplySnow(support);
            }
            if (linksOnly) return;
            foreach (var box in crates.Values)
                if (box.below == null)
                {
                    ReflowStack(box);
                    PrintCrateBase(box);
                }
        }

        static void ReflowStack(PlacedObject box)
        {
            for (var upper = box.above; upper != null; upper = upper.above)
            {
                var lower = upper.below.item;
                var normal = lower.Rotation * Vector3.up;
                upper.item.position += normal * (lower.crate.Height - Vector3.Dot(upper.item.position - lower.position, normal));
                upper.root.transform.position = upper.item.position;
            }
        }

        void AttachCrate(PlacedObject box, PlacedObject support)
        {
            var old = box.below;
            if (old != null)
            {
                old.above = null;
                ApplySnow(old);
            }
            box.below = support;
            box.item.stackOn = support?.item.copyId;
            if (support == null) return;
            support.above = box;
            ReflowStack(support);
            ApplySnow(support);
        }

        void RemoveFromStack(PlacedObject box)
        {
            var above = box.above;
            var below = box.below;
            AttachCrate(box, null);
            if (above == null) return;
            AttachCrate(above, below);
            if (below == null)
            {
                var basePoint = above.item.position;
                basePoint.y = box.item.position.y;
                MoveStack(above, ObjectGround(basePoint, above.item), above.item.Angles, true);
            }
        }

        // A drag previews transforms only. Committing updates every saved world pose once.
        void MoveStack(PlacedObject box, Vector3 position, Vector3 angles, bool commit)
        {
            var origin = box.item.position;
            var turn = angles == box.item.Angles ? Quaternion.identity : Quaternion.Euler(angles) * Quaternion.Inverse(box.item.Rotation);
            for (var part = box; part != null; part = part.above)
            {
                var target = position + turn * (part.item.position - origin);
                var angle = part == box ? angles : turn == Quaternion.identity ? part.item.Angles : (turn * part.item.Rotation).eulerAngles;
                SetPose(part, target, angle);
                if (!commit) continue;
                if (part.item.pile)
                {
                    MarkPile(part.item.position);
                    MarkPile(target);
                }
                part.item.position = target;
                part.item.Angles = angle;
            }
        }

        void PrintCrateBase(PlacedObject box)
        {
            if (open || box.item.falling || box.below != null) return;
            var snow = streets ? streets.Banks : DeformableSnow.Active;
            if (snow && (!streets || snow.HasStreetSnow)) box.crateBody.PrintOnSnow(snow);
        }

#if UNITY_EDITOR
        void RebindCrates()
        {
            RestoreStacks(linksOnly: true);
            foreach (var box in objects)
            {
                if (!box.crateBody) continue;
                box.crateBody.Rebind(() => ReleaseStack(box));
                if (!open && !box.crateBody.Loose &&
                    (box.root.transform.position - box.item.position).sqrMagnitude > .01f)
                    ReleaseStack(box);
            }
        }
#endif

        void ResetCratePhysics()
        {
            foreach (var box in objects)
            {
                if (!box.crateBody || box.item.falling) continue;
                var rotation = box.item.Rotation * box.baseRotation;
                bool scattered = box.crateBody.Loose;
                box.crateBody.ResetPose(box.item.position, rotation, open || box.item.noCollisions);
                PrintCrateBase(box);
                if (scattered) ApplySnow(box);
            }
        }

        void ReleaseStack(PlacedObject hit)
        {
            if (open || hit.crateBody.Loose) return;
            var snow = streets ? streets.Banks : DeformableSnow.Active;
            if (streets && snow && !snow.HasStreetSnow) snow = null;
            var box = hit;
            while (box.below != null) box = box.below;
            for (; box != null; box = box.above)
            {
                if (box.item.noCollisions) continue;
                box.crateBody.Release(snow);
                ApplySnow(box);
            }
        }
    }
}
