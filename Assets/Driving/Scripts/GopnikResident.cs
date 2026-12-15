using System.Collections;
using UnityEngine;

namespace Driving
{
    [RequireComponent(typeof(WalkingPlayer), typeof(BoxingOpponent))]
    public sealed class GopnikResident : MonoBehaviour
    {
        IEnumerator Start()
        {
            // Houses and the saved player spawn are restored by the courtyard layout in Start.
            yield return null;
            yield return null;
            VehicleInput driver = null;
            foreach (var candidate in FindObjectsByType<VehicleInput>(FindObjectsSortMode.None))
                if (candidate.gameObject.scene == gameObject.scene && candidate.walker) { driver = candidate; break; }
            if (!driver) yield break;
            GetComponent<BoxingOpponent>().Bind(driver);
            PlaceAtEntrance(driver.walker.transform.position);
        }

        internal bool PlaceAtEntrance(Vector3 playerStart)
        {
            EntranceDoor nearest = null;
            float best = float.PositiveInfinity;
            foreach (var door in FindObjectsByType<EntranceDoor>(FindObjectsSortMode.None))
            {
                if (door.gameObject.scene != gameObject.scene) continue;
                float distance = (door.transform.position - playerStart).sqrMagnitude;
                if (distance >= best) continue;
                best = distance;
                nearest = door;
            }
            if (!nearest) return false;
            var facade = nearest.transform.parent;
            foreach (float side in new[] { 1.35f, -1.35f, 2.1f, -2.1f })
            {
                var point = nearest.transform.position + facade.right * side - facade.forward * 1.5f;
                if (!Physics.Raycast(point + Vector3.up * 2f, Vector3.down, out var floor, 4f,
                        ~0, QueryTriggerInteraction.Ignore) || floor.normal.y < .75f || floor.rigidbody) continue;
                point = floor.point + Vector3.up * .04f;
                var obstacles = Physics.OverlapCapsule(point + Vector3.up * .32f,
                    point + Vector3.up * 1.45f, .30f, ~0, QueryTriggerInteraction.Ignore);
                if (System.Array.Exists(obstacles, c => !c.transform.IsChildOf(transform))) continue;
                var walker = GetComponent<WalkingPlayer>();
                walker.SetWalking(true, point);
                // Consume the spawn clearance now. An idle resident stops applying
                // gravity as soon as the capsule reports contact within its skin.
                walker.controller.Move(Vector3.down * .15f);
                transform.rotation = Quaternion.LookRotation(-facade.forward, Vector3.up);
                return true;
            }
            return false;
        }
    }
}
