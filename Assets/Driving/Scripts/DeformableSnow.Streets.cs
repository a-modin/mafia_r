using Driving.Streets;
using UnityEngine;

namespace Driving
{
    public sealed partial class DeformableSnow
    {
        // The workshop already owns the terrain and tyre mask. Reuse the courtyard
        // plough, impact particles and displaced volume without creating another map.
        StreetGround streets;
        internal StreetGround StreetGround => streets;
        [SerializeField, HideInInspector] StreetWorkshop streetOwner;
        Material streetPowder;
        readonly SnowSamples<Vector2> bankHeights = new(CutStep);
        const int BankRadius = (int)(StreetPlan.Limit / CutStep);
        internal bool IsStreetGround => streets != null;
        internal bool OnKerbApproach(WheelHit hit) => streets != null && streets.OnKerbApproach(hit);
        internal bool HasStreetSnow => streets != null && streets.HasSnow;
        internal bool StreetContact(WheelHit hit) => HasStreetSnow && hit.collider &&
            hit.collider.transform.parent == streetOwner.transform;

        internal float StreetStainHeight(Vector3 contact)
        {
            // The driving mesh is the packed base. Match the rendered layer,
            // including local boot and tyre depressions.
            var layer = streets.BankProfile(new Vector2(contact.x, contact.z));
            return layer.y > 0 ? StreetSurfaceY(contact.x, contact.z, layer.x, layer.y) : contact.y;
        }

        internal float StampStreetTyre(Vector3 from, Vector3 to, float travel = 0, float skid = 0, bool onRim = false)
        {
            var start = new Vector2(from.x, from.z);
            var end = new Vector2(to.x, to.z);
            float next = streets.StampTyre(start, end, travel, skid, onRim);
            if (VehicleSurfaceY(end) > to.y + .02f || VehicleSurfaceY(start) > from.y + .02f)
                PressGroove(from, to, waist: 1.5f, radius: onRim ? .055f : .105f, floorAboveGround: .01f,
                    minLayer: .045f, contactClearance: .004f, tyre: true);
            return next;
        }

        internal static DeformableSnow CreateStreetBanks(StreetWorkshop owner, StreetGround ground, Material powder, Material clods)
        {
            var root = new GameObject("Сугробы");
            root.SetActive(false);
            root.transform.SetParent(owner.transform, false);
            var snow = root.AddComponent<DeformableSnow>();
            snow.streetOwner = owner;
            snow.streets = ground;
            snow.streetPowder = powder;
            snow.snowClodMaterial = clods;
            root.SetActive(true);
            return snow;
        }

        internal void ScorchPaving(VehicleHeat heat) => streets?.ScorchPaving(heat);

        internal void ResetStreetBanks()
        {
            ClearPloughedSnow();
            bankHeights.Clear();
            streets.ClearTracks();
        }

        // Cache top elevation and loose depth separately. The compacted
        // support underneath the bank must survive repeated passes.
        Vector2 BankProfile(Vector2Int key)
        {
            if (Mathf.Abs(key.x) > BankRadius || Mathf.Abs(key.y) > BankRadius) return Vector2.zero;
            if (!bankHeights.TryGetValue(key, out var height))
            {
                height = streets.BankProfile((Vector2)key * CutStep);
                bankHeights[key] = height;
            }
            return height;
        }

        void SpreadStreetSnow(Vector2 front, Vector2 forward, Vector2 side, float width, float volume)
        {
            // A soft windrow rolls ahead of the bumper and spills around both
            // corners. Limit the rise so repeated sweeps never build a wall.
            int count = Mathf.Max(3, Mathf.CeilToInt(2 * width / CutStep));
            for (int i = 0; i < count; i++)
            {
                float t = (i + .5f) / count * 2 - 1;
                var centre = front + side * (width * t);
                float part = volume / count;
                float rest = Deposit(centre, part * .48f, .16f);
                rest += Deposit(centre + forward * CutStep, part * .32f, .12f);
                var corner = front + side * (Mathf.Sign(t) * (width + CutStep)) - forward * Mathf.Abs(t);
                Deposit(corner, rest + part * .20f, .14f);
            }

            float Deposit(Vector2 point, float amount, float limit)
            {
                var key = Vector2Int.RoundToInt(point / CutStep);
                if (BankProfile(key).y <= 0) return amount;
                offsets.TryGetValue(key, out float old);
                float added = Mathf.Min(amount, Mathf.Max(0, limit - old));
                if (added > 0) WriteBankCut(key, old + added);
                return amount - added;
            }
        }

        void WriteBankCut(Vector2Int key, float offset)
        {
            if (BankProfile(key).y <= 0) return;
            offsets[key] = offset;
            Vector2 centre = (Vector2)key * CutStep;
            streets.Disturb(centre - Vector2.one * CutStep, centre + Vector2.one * CutStep, .16f);
        }

        // The distant shader needs the signed change, independent of the base
        // mesh. Groove samples already sit on the texture lattice.
        internal void StreetDisplacementRow(int firstX, int z, System.Span<float> row)
        {
            walkingGrooves.ReadRow(firstX, z, row);
            if (offsets.Count == 0)
            {
                for (int x = 0; x < row.Length; x++) row[x] = -row[x];
                return;
            }
            // Ten successive groove samples normally share the same four
            // plough heights. Keep the interpolation identical to BankShift.
            float v = z * GrooveStep / CutStep;
            int j = Mathf.FloorToInt(v), previous = int.MinValue;
            Vector4 corners = default;
            for (int x = 0; x < row.Length; x++)
            {
                float u = (firstX + x) * GrooveStep / CutStep;
                int i = Mathf.FloorToInt(u);
                if (i != previous)
                {
                    offsets.Corners(i,j,out corners.x,out corners.y,out corners.z,out corners.w);
                    previous = i;
                }
                row[x] = InterpolateSurface(corners, u-i, v-j) - row[x];
            }
        }

        float BankShift(float x, float z)
        {
            if (offsets.Count == 0) return 0;
            float u = x / CutStep, v = z / CutStep;
            int i = Mathf.FloorToInt(u), j = Mathf.FloorToInt(v);
            offsets.Corners(i,j,out float a,out float b,out float c,out float d);
            return InterpolateSurface(new Vector4(a,b,c,d), u-i, v-j);
        }

        internal float StreetSurfaceY(float x, float z, float top, float loose)
        {
            float surface = top + BankShift(x, z);
            return Mathf.Max(top - loose, surface - GrooveSink(surface,x,z));
        }
    }
}
