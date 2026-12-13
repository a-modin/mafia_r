using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    // Owns only distance suspension. Population switches still own deliberate removal.
    public sealed class NearbyActors : MonoBehaviour
    {
        const float WakeDistance = 55f, SleepDistance = 75f;
        [System.Serializable] sealed class SleepingActor
        {
            public GameObject root;
            public Rigidbody[] bodies;
            public Vector3[] velocities, angularVelocities;
        }

        [SerializeField, HideInInspector] List<SleepingActor> sleeping = new();
        readonly List<GameObject> actors = new();
        readonly Plane[] planes = new Plane[6];
        static NearbyActors active;
        WorldAtmosphere world;
        float nextScan, nextRefresh;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetSession() => active = null;

        void OnEnable() { active = this; TryGetComponent(out world); }
        void Update()
        {
            if (!world || !world.follow || Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + .2f;
            if (Time.unscaledTime >= nextScan)
            {
                Scan();
                nextScan = Time.unscaledTime + 1f;
            }
            Refresh(world.follow.GetComponent<Camera>(), world.traffic ? world.traffic.driver : null);
        }

        void Scan()
        {
            actors.Clear();
            // Vehicles must keep participating in traffic, collisions and joint simulation off screen.
            foreach (var person in FindObjectsByType<WalkingPlayer>(FindObjectsSortMode.None))
                if (person.gameObject.scene == gameObject.scene && !person.GetComponentInParent<VehicleController>())
                    actors.Add(person.gameObject);
        }

        internal void Refresh(Camera view, VehicleInput player)
        {
            if (!view) return;
            GeometryUtility.CalculateFrustumPlanes(view, planes);
            Vector3 focus = player && player.vehicle ? player.vehicle.transform.position
                : player && player.walker ? player.walker.transform.position : view.transform.position;
            for (int i = sleeping.Count - 1; i >= 0; i--)
            {
                var state = sleeping[i];
                if (!state.root) { sleeping.RemoveAt(i); continue; }
                if (state.root.TryGetComponent<VehicleController>(out _) || Protected(state.root, player) || CloseOrVisible(state.root, view, focus, WakeDistance))
                {
                    Wake(state);
                    if (!state.root.TryGetComponent<VehicleController>(out _)) actors.Add(state.root);
                    sleeping.RemoveAt(i);
                }
            }
            foreach (var actor in actors)
            {
                if (!actor || !actor.activeInHierarchy || Protected(actor, player) ||
                    CloseOrVisible(actor, view, focus, SleepDistance)) continue;
                Sleep(actor);
            }
        }

        static bool Protected(GameObject actor, VehicleInput player) => player &&
            ((player.vehicle && actor == player.vehicle.gameObject) ||
             (player.walker && actor == player.walker.gameObject) ||
             (player.opponent && actor == player.opponent.gameObject) ||
             (player.TransitionVehicle && actor == player.TransitionVehicle.gameObject));

        bool CloseOrVisible(GameObject actor, Camera view, Vector3 focus, float distance)
        {
            Vector3 position = actor.transform.position;
            // Keep a margin around the view, including airborne bodies and vehicle roofs.
            return (position - focus).sqrMagnitude <= distance * distance ||
                (position - view.transform.position).sqrMagnitude <= distance * distance ||
                GeometryUtility.TestPlanesAABB(planes, new Bounds(position + Vector3.up * 2f, Vector3.one * 12f));
        }

        void Sleep(GameObject actor)
        {
            var bodies = actor.GetComponentsInChildren<Rigidbody>();
            var state = new SleepingActor {
                root = actor, bodies = bodies,
                velocities = new Vector3[bodies.Length], angularVelocities = new Vector3[bodies.Length]
            };
            for (int i = 0; i < bodies.Length; i++)
            {
                state.velocities[i] = bodies[i].linearVelocity;
                state.angularVelocities[i] = bodies[i].angularVelocity;
            }
            sleeping.Add(state);
            actor.SetActive(false);
        }

        static void Wake(SleepingActor state)
        {
            state.root.SetActive(true);
            for (int i = 0; i < state.bodies.Length; i++)
            {
                var body = state.bodies[i];
                if (!body || body.isKinematic) continue;
                body.linearVelocity = state.velocities[i];
                body.angularVelocity = state.angularVelocities[i];
            }
        }

        public static bool IsSleeping(GameObject actor)
        {
            if (!active) return false;
            foreach (var state in active.sleeping)
                if (state.root == actor) return true;
            return false;
        }

        public static void RestoreAll()
        {
            if (!active) return;
            foreach (var state in active.sleeping)
                if (state.root) Wake(state);
            active.sleeping.Clear();
            active.nextScan = 0f;
        }

        public static void Remove(GameObject actor)
        {
            if (!active) return;
            for (int i = active.sleeping.Count - 1; i >= 0; i--)
                if (active.sleeping[i].root == actor) active.sleeping.RemoveAt(i);
        }

        internal void ScanNow() => Scan();
        void OnDisable()
        {
            RestoreAll();
            if (active == this) active = null;
        }
    }
}
