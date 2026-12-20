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

        static float CrateTop(PlacedObject box) =>
            box.item.position.y + box.item.crate.Height;

        static Vector3 StackPoint(PlacedObject support, Vector3 hit, bool offset)
        {
            var top = support.item.position;
            top.y = CrateTop(support);
            if (!offset) return top;
            var rotation = Quaternion.Euler(0, support.item.yaw, 0);
            var delta = Quaternion.Inverse(rotation) * (hit - top);
            // Keep the centre of mass comfortably inside the footprint.
            return top + rotation * new Vector3(Mathf.Clamp(delta.x, -.18f, .18f), 0,
                Mathf.Clamp(delta.z, -.12f, .12f));
        }

        bool StackTarget(Ray ray, bool offset, out PlacedObject support, out Vector3 point)
        {
            support = null;
            point = default;
            if (!Physics.Raycast(ray, out var hit, 1000, ~0, QueryTriggerInteraction.Ignore) ||
                !byRoot.TryGetValue(hit.transform, out support) || !support.crateBody) return false;
            while (support.above != null) support = support.above;
            point = StackPoint(support, hit.point, offset);
            return InsideMap(point);
        }

        PlacedObject FindCrateUnder(Vector3 point, PlacedObject movingBox)
        {
            foreach (var box in objects)
            {
                if (!box.crateBody || box.above != null && box.above != movingBox) continue;
                var local = box.root.transform.InverseTransformPoint(point);
                if (Mathf.Abs(local.x) > .3f || Mathf.Abs(local.z) > .2f) continue;
                // The top of the moving group cannot support its own base.
                var candidate = box;
                while (candidate != null && candidate != movingBox) candidate = candidate.below;
                if (candidate == null) return box;
            }
            return null;
        }

        void ShowCratePreview(Vector3 point, float yaw)
        {
            if (!cratePreview)
            {
                var ghost = Instantiate(cratePrefab, courtyard.parent);
                ghost.name = "Предпросмотр стопки";
                cratePreview = ghost.AddComponent<MarketCrate>();
                cratePreview.Initialize();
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
            if (next.rows != previewSource.rows || next.broken != previewSource.broken ||
                next.missing != previewSource.missing || next.seed != previewSource.seed)
            {
                cratePreview.SetLayout(next.rows, next.seed, next.broken, next.missing);
                cratePreview.ShuffleDamage();
            }
            previewSource = next;
            cratePreview.transform.SetPositionAndRotation(point, Quaternion.Euler(0, yaw, 0) * cratePrefab.transform.rotation);
            cratePreview.gameObject.SetActive(true);
            previewFrame = Time.frameCount;
        }

        void LateUpdate()
        {
            if (previewFrame != Time.frameCount) HideCratePreview();
        }

        void HideCratePreview()
        {
            if (cratePreview && cratePreview.gameObject.activeSelf) cratePreview.gameObject.SetActive(false);
        }

        // Links use stable IDs in the file. The physical bodies stay independent siblings.
        void RestoreStacks()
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
                ApplySnow(support);
            }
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
                upper.item.position.y = CrateTop(upper.below);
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
                MoveStack(above, ObjectGround(basePoint, above.item), above.item.yaw, true);
            }
        }

        // A drag previews transforms only. Committing updates every saved world pose once.
        static void MoveStack(PlacedObject box, Vector3 position, float yaw, bool commit)
        {
            var origin = box.item.position;
            float delta = Mathf.DeltaAngle(box.item.yaw, yaw);
            var turn = Quaternion.Euler(0, delta, 0);
            for (var part = box; part != null; part = part.above)
            {
                var target = position + turn * (part.item.position - origin);
                float angle = Mathf.Repeat(part.item.yaw + delta, 360);
                SetPose(part, target, angle);
                if (!commit) continue;
                part.item.position = target;
                part.item.yaw = angle;
            }
        }

        void PrintCrateBase(PlacedObject box)
        {
            if (open || box.below != null) return;
            var snow = streets ? streets.Banks : DeformableSnow.Active;
            if (snow && (!streets || snow.HasStreetSnow)) box.crateBody.PrintOnSnow(snow);
        }

        void ResetCratePhysics()
        {
            foreach (var box in objects)
            {
                if (!box.crateBody) continue;
                var rotation = Quaternion.Euler(0, box.item.yaw, 0) * box.baseRotation;
                bool scattered = box.crateBody.Loose;
                box.crateBody.ResetPose(box.item.position, rotation, open);
                PrintCrateBase(box);
                if (scattered) ApplySnow(box);
            }
        }

        void ScatterStack(PlacedObject hit, Vector3 velocity)
        {
            if (open || hit.crateBody.Loose) return;
            var snow = streets ? streets.Banks : DeformableSnow.Active;
            if (streets && snow && !snow.HasStreetSnow) snow = null;
            var box = hit;
            int level = 0;
            while (box.below != null) { box = box.below; level--; }
            for (; box != null; box = box.above, level++)
            {
                box.crateBody.Scatter(velocity, level, snow);
                ApplySnow(box);
            }
        }
    }
}
