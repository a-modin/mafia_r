using UnityEngine;
using UnityEngine.SceneManagement;

namespace Driving
{
    [DefaultExecutionOrder(220)]
    public sealed class StreetLitter : MonoBehaviour
    {
        [SerializeField] Transform[] domeBenchItems, sandboxBenchItems;
        Transform[] anchors;
        Vector3[] offsets;
        Quaternion[] restingRotations;
        float nextSettle;

        internal static void EnsureInScene(Scene scene)
        {
            foreach (var root in scene.GetRootGameObjects())
                if (root.TryGetComponent<StreetLitter>(out _)) return;
            var litter = Instantiate(Resources.Load<GameObject>("Street litter"));
            SceneManager.MoveGameObjectToScene(litter, scene);
        }

        void Start()
        {
            int count = transform.childCount;
            anchors = new Transform[count];
            offsets = new Vector3[count];
            restingRotations = new Quaternion[count];
            for (int i = 0; i < count; i++)
                restingRotations[i] = transform.GetChild(i).rotation;

            foreach (var root in gameObject.scene.GetRootGameObjects())
            {
                if (root.name != CourtyardHouseLayout.PlaygroundName) continue;
                Bind(domeBenchItems, root.transform.Find("Bench by climbing dome"), new Vector3(-3.25f, 0, -4.5f));
                Bind(sandboxBenchItems, root.transform.Find("Bench by sandbox"), new Vector3(-1.7f, 0, 3.2f));
                break;
            }
        }

        void Bind(Transform[] items, Transform bench, Vector3 originalBenchPosition)
        {
            if (!bench) return;
            var originalCentre = CourtyardHouseLayout.PlaygroundCenter + originalBenchPosition;
            var inverseYaw = Quaternion.Euler(0, -90, 0);
            foreach (var item in items)
            {
                int i = item.GetSiblingIndex();
                anchors[i] = bench;
                offsets[i] = inverseYaw * (item.position - originalCentre);
                restingRotations[i] = inverseYaw * item.rotation;
            }
        }

        void LateUpdate()
        {
            var snow = DeformableSnow.Active;
            if (!snow || Time.unscaledTime < nextSettle) return;
            nextSettle = Time.unscaledTime + .25f;

            const float radius = .06f;
            for (int i = 0; i < restingRotations.Length; i++)
            {
                var item = transform.GetChild(i);
                var bench = anchors[i];
                var p = bench ? bench.TransformPoint(offsets[i]) : item.position;
                var rotation = bench ? bench.rotation * restingRotations[i] : restingRotations[i];
                var centre = new Vector2(p.x, p.z);
                float left = snow.SnowSurfaceY(centre - Vector2.right * radius);
                float right = snow.SnowSurfaceY(centre + Vector2.right * radius);
                float back = snow.SnowSurfaceY(centre - Vector2.up * radius);
                float front = snow.SnowSurfaceY(centre + Vector2.up * radius);
                var normal = new Vector3(left - right, 2 * radius, back - front).normalized;
                p.y = snow.SnowSurfaceY(centre) - .003f;
                item.SetPositionAndRotation(p, Quaternion.FromToRotation(Vector3.up, normal) * rotation);
            }
        }
    }
}
