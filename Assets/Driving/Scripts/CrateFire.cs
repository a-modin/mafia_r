using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Driving
{
    // One scheduler per scene. Cold crates do not poll for nearby fires.
    internal sealed partial class CrateFire : MonoBehaviour
    {
        const float Interval = .25f;
        static readonly Dictionary<int, CrateFire> scenes = new();
        readonly HashSet<Component> sources = new();
        readonly List<CrateImpact> active = new();
        Collider[] hits = new Collider[32];
        float elapsed;
        GroundAsh ash;
        bool deposit;
        readonly HashSet<Vector3Int> ashCells = new();

        internal static void Source(Component source, bool on)
        {
            if (!Application.isPlaying) return;
            var scene = source.gameObject.scene;
            if (!scenes.TryGetValue(scene.handle, out var fire) || !fire)
            {
                if (!on) return;
                var root = new GameObject("Огонь на ящиках");
                SceneManager.MoveGameObjectToScene(root, scene);
                scenes[scene.handle] = fire = root.AddComponent<CrateFire>();
            }
            if (!on) fire.sources.Remove(source);
            else
            {
                fire.sources.Add(source);
                fire.enabled = true;
            }
        }

        void OnDestroy()
        {
            scenes.Remove(gameObject.scene.handle);
            foreach (var box in active) if (box) box.Queued = false;
        }

        void LateUpdate()
        {
            elapsed += Time.deltaTime;
            if (elapsed < Interval) return;
            elapsed %= Interval;
            Tick();
            ShowFires(Camera.main);
            enabled = sources.Count != 0 || active.Count != 0;
        }

        internal void Tick()
        {
            foreach (var source in sources)
            {
                if (source is VehicleDamage car && car && car.FireBounds && car.FireBounds.enabled)
                {
                    float level = Mathf.Clamp01(car.BurningPercent / 70f);
                    if (level > 0) Warm(car.FireBounds.bounds, car.FireBounds, .65f + level, .24f + level * .38f);
                }
                else if (source is Burnable person && person && person.IsBurning)
                    Warm(new Bounds(person.Position,person.size), null, .95f, .8f);
            }

            // Collect heat first so a newly lit crate cannot ignite a whole row in one tick.
            deposit = !deposit;
            if (deposit) ashCells.Clear();
            int count = active.Count;
            for (int i = 0; i < count; i++)
            {
                var box = active[i];
                if (box && (box.Burning && box.CanBurn || box.Smouldering && box.Flame > 0))
                {
                    var bounds = box.FireBounds;
                    Warm(bounds, box.Remains ? null : box.Shape, .62f, .42f * box.Flame);
                    // One sample per stack cell every half second, including off-camera fires.
                    if (deposit && ashCells.Add(Vector3Int.FloorToInt(bounds.center / 1.5f)))
                    {
                        if (!ash) ash = gameObject.AddComponent<GroundAsh>();
                        ash.DepositAt(bounds.center, .85f * box.Flame);
                    }
                }
            }
            for (int i = active.Count - 1; i >= 0; i--)
            {
                var box = active[i];
                if (box && box.Smouldering)
                {
                    box.Cool(Interval);
                    if (box.Smouldering) continue;
                }
                else if (box && box.CanBurn)
                {
                    if (box.Burning)
                    {
                        box.Burn(Interval);
                        if (box.isActiveAndEnabled || box.Smouldering) continue;
                    }
                    else
                    {
                        box.Heat += Interval * (box.Incoming > 0 ? box.Incoming : -.4f);
                        box.Incoming = 0;
                        if (box.Heat >= 1) box.Ignite();
                        if (box.Burning || box.Heat > 0) continue;
                    }
                }
                if (box)
                {
                    box.Heat = box.Incoming = 0;
                    box.Queued = false;
                }
                active[i] = active[^1];
                active.RemoveAt(active.Count-1);
            }
        }

        void Warm(Bounds bounds, BoxCollider shape, float reach, float rate)
        {
            int count;
            do
            {
                count = Physics.OverlapBoxNonAlloc(bounds.center, bounds.extents + Vector3.one * reach,
                    hits, Quaternion.identity, CrateImpact.CrateMask, QueryTriggerInteraction.Ignore);
                if (count < hits.Length) break;
                System.Array.Resize(ref hits, hits.Length * 2);
            } while (true);

            for (int i = 0; i < count; i++)
            {
                var col = hits[i];
                if (!col.TryGetComponent<CrateImpact>(out var box) || box.Burning || !box.CanBurn ||
                    box.gameObject.scene != gameObject.scene) continue;
                var centre = col.bounds.center;
                var point = col.ClosestPoint(shape ? shape.ClosestPoint(centre) : bounds.ClosestPoint(centre));
                var from = shape ? shape.ClosestPoint(point) : bounds.ClosestPoint(point);
                float gap = Vector3.Distance(from,point);
                if (gap >= reach) continue;
                if (!box.Queued)
                {
                    box.Queued = true;
                    active.Add(box);
                }
                box.Incoming = Mathf.Max(box.Incoming, rate * (1 - gap / reach));
            }
        }
    }
}
