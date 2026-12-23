using UnityEngine;

namespace Driving
{
    internal sealed partial class CrateFire
    {
        // A solver owns several 3D textures. Bound GPU work even for a whole burning yard.
        const int MaxGroups = 4;
        readonly Plane[] planes = new Plane[6];
        readonly Burnable[] volumes = new Burnable[MaxGroups];
        readonly Group[] groups = new Group[MaxGroups];

        struct Group
        {
            public Bounds bounds;
            public float distance, flame, embers, visibility;
        }

        // The visibility and effect budgets never participate in ignition.
        internal void ShowFires(Camera camera)
        {
            int used = 0;
            if (camera)
            {
                GeometryUtility.CalculateFrustumPlanes(camera, planes);
                var eye = camera.transform.position;
                foreach (var box in active)
                {
                    if (!box || (!box.Smouldering && !(box.Burning && box.CanBurn))) continue;
                    var bounds = box.FireBounds;
                    var visible = bounds;
                    visible.Expand(1.5f);
                    if (!GeometryUtility.TestPlanesAABB(planes, visible)) continue;
                    float distance = bounds.SqrDistance(eye);
                    int index = 0, farthest = 0;
                    for (; index < used; index++)
                    {
                        if (groups[index].distance > groups[farthest].distance) farthest = index;
                        var combined = groups[index].bounds;
                        combined.Encapsulate(bounds);
                        if (combined.size.x > 2.3f || combined.size.z > 2.3f || combined.size.y > 2) continue;
                        groups[index].bounds = combined;
                        groups[index].flame = Mathf.Max(groups[index].flame, box.Flame);
                        groups[index].embers = Mathf.Max(groups[index].embers, box.Embers);
                        groups[index].visibility = Mathf.Max(groups[index].visibility, box.Visibility);
                        groups[index].distance = Mathf.Min(groups[index].distance, distance);
                        break;
                    }
                    if (index < used) continue;
                    if (used == MaxGroups)
                    {
                        if (distance >= groups[farthest].distance) continue;
                        index = farthest;
                    }
                    else used++;
                    groups[index] = new Group
                    {
                        bounds = bounds, distance = distance, flame = box.Flame,
                        embers = box.Embers, visibility = box.Visibility
                    };
                }
            }

            // Match by position so a change of list order does not move an existing plume.
            int assigned = 0;
            for (int i = 0; i < used; i++)
            {
                var bounds = groups[i].bounds;
                var top = bounds.center + Vector3.up * bounds.extents.y;
                float best = float.PositiveInfinity;
                int slot = -1;
                for (int j = 0; j < MaxGroups; j++)
                {
                    if ((assigned & (1 << j)) != 0) continue;
                    var current = volumes[j];
                    float cost = current && current.IsBurning ? (current.transform.position - top).sqrMagnitude : 4f;
                    if (cost >= best) continue;
                    best = cost;
                    slot = j;
                }
                assigned |= 1 << slot;
                var volume = volumes[slot];
                if (!volume)
                {
                    var anchor = new GameObject("Огонь на ящиках");
                    anchor.transform.SetParent(transform, false);
                    volumes[slot] = volume = anchor.AddComponent<Burnable>();
                    volume.ashHandledByStack = true;
                    volume.smoke = .65f;
                }
                if (best > 4f) volume.Extinguish();
                volume.transform.position = top;
                volume.size = new Vector3(bounds.size.x, .38f, bounds.size.z);
                volume.SetStackFire(groups[i].flame, groups[i].embers, groups[i].visibility, Interval);
            }
            for (int i = 0; i < volumes.Length; i++)
                if ((assigned & (1 << i)) == 0 && volumes[i] && volumes[i].IsBurning)
                    volumes[i].Extinguish();
        }
    }
}
