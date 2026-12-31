using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    // Keep nearby and visible actors. Only the old city suspends living pedestrians.
    public sealed class NearbyActors : MonoBehaviour
    {
        const float WakeDistance = 55f;
        internal const float SleepDistance = 75f;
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
        VehicleInput driver;
        DeformableSnow snow;
        float nextScan, nextRefresh;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetSession() => active = null;

        void OnEnable() { active = this; TryGetComponent(out world); }
        void Update()
        {
            if (!world || !world.follow || Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + .2f;
            bool city = gameObject.scene.path == SceneModeSwitch.CourtyardPath;
            if ((world.follow.FreeMode && !city) || SceneModeSwitch.IsPaused) return;
            var view = world.follow.GetComponent<Camera>();
            if (!view || !view.isActiveAndEnabled) return;
            if (!driver) driver = world.traffic ? world.traffic.driver : FindFirstObjectByType<VehicleInput>();
            if (!driver || (!driver.vehicle && !driver.walker)) return;
            bool scan = Time.unscaledTime >= nextScan;
            if (scan)
            {
                if (!world.follow.FreeMode) Scan();
                nextScan = Time.unscaledTime + 1f;
            }
            if (world.follow.FreeMode) GeometryUtility.CalculateFrustumPlanes(view, planes);
            else Refresh(view, driver);
            if (!scan) return;
#if UNITY_EDITOR
            using var measureCleanup = DriveMarkers.Measure(DrivePart.NearbyCleanup);
#endif
            var focus = driver.vehicle ? driver.vehicle.transform.position : driver.walker.transform.position;
            TireMarks.TrimTracks(gameObject.scene, focus, planes);
            var eye = view.transform.position;
            foreach (var blood in FindObjectsByType<BoxingBlood>(FindObjectsSortMode.None))
                if (blood.gameObject.scene == gameObject.scene)
                    blood.TrimGroundStains(focus, eye, planes);
            if (!snow) snow = FindFirstObjectByType<DeformableSnow>();
            if (snow && snow.gameObject.scene == gameObject.scene)
                snow.TrimTracks(focus, planes, forgetMelt: city);
        }

        internal static bool Keep(Bounds bounds, Vector3 focus, Plane[] planes) =>
            bounds.SqrDistance(focus) <= SleepDistance * SleepDistance ||
            GeometryUtility.TestPlanesAABB(planes, bounds);

        void Scan()
        {
#if UNITY_EDITOR
            using var measureScan = DriveMarkers.Measure(DrivePart.NearbyScan);
#endif
            actors.Clear();
            bool fallenOnly = gameObject.scene.path == SceneModeSwitch.CourtyardPath;
            // Vehicles must keep participating in traffic, collisions and joint simulation off screen.
            foreach (var person in FindObjectsByType<WalkingPlayer>(FindObjectsSortMode.None))
                if ((!fallenOnly || person.IsDead || person.IsFallen) && person.gameObject.scene == gameObject.scene &&
                    !person.GetComponentInParent<VehicleController>())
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
                if (RemoveFallen(state.root, view, focus, player))
                {
                    sleeping.RemoveAt(i);
                    continue;
                }
                if (state.root.TryGetComponent<VehicleController>(out _) || Protected(state.root, player) || CloseOrVisible(state.root, view, focus, WakeDistance))
                {
                    Wake(state);
                    if (!state.root.TryGetComponent<VehicleController>(out _)) actors.Add(state.root);
                    sleeping.RemoveAt(i);
                }
            }
            foreach (var actor in actors)
            {
                if (!actor || !actor.activeInHierarchy) continue;
                if (RemoveFallen(actor, view, focus, player) || Protected(actor, player) ||
                    CloseOrVisible(actor, view, focus, SleepDistance)) continue;
                if (gameObject.scene.path != SceneModeSwitch.CourtyardPath) Sleep(actor);
            }
        }

        bool RemoveFallen(GameObject actor, Camera view, Vector3 focus, VehicleInput player)
        {
            if (!actor.TryGetComponent<WalkingPlayer>(out var walker) || (!walker.IsDead && !walker.IsFallen) ||
                (player && player.walker == walker)) return false;
            if (CloseOrVisible(actor, view, focus, SleepDistance)) return false;
            if (player && player.opponent && player.opponent.gameObject == actor) player.opponent = null;
            if (view.TryGetComponent<CourtyardObjectEditor>(out var editor) && editor.RetireFallenResident(walker))
                return true;
            if (Application.isPlaying) Destroy(actor);
            else DestroyImmediate(actor);
            return true;
        }

        static bool Protected(GameObject actor, VehicleInput player) => player &&
            ((player.vehicle && actor == player.vehicle.gameObject) ||
             (player.walker && actor == player.walker.gameObject) ||
             (player.opponent && actor == player.opponent.gameObject) ||
             (player.TransitionVehicle && actor == player.TransitionVehicle.gameObject));

        bool CloseOrVisible(GameObject actor, Camera view, Vector3 focus, float distance)
        {
            // A collision can throw the body far from the walker's disabled capsule.
            Vector3 position = actor.TryGetComponent<WalkingPlayer>(out var walker) && walker.IsFallen
                ? walker.CurrentRagdoll.Pelvis.position : actor.transform.position;
            return CloseOrVisible(position, focus, view.transform.position, planes, distance);
        }

        internal static bool CloseOrVisible(Vector3 position, Vector3 focus, Vector3 eye, Plane[] planes,
            float distance = SleepDistance)
        {
            // Keep a margin around the view, including airborne bodies and vehicle roofs.
            return (position - focus).sqrMagnitude <= distance * distance ||
                (position - eye).sqrMagnitude <= distance * distance ||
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
