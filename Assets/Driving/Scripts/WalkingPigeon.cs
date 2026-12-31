using Driving.Streets;
using UnityEngine;

namespace Driving
{
    [RequireComponent(typeof(Animator))]
    internal sealed class WalkingPigeon : MonoBehaviour
    {
        internal const float Stride = .144f;
        const float Radius = 2f;
        CourtyardObjectEditor editor;
        StreetWorkshop streets;
        SparringArena arena;
        AnimationClip walk;
        Vector3 home;
        Quaternion facing;
        bool walking;
        float pendingTime;
        float phase, heading, target, nextTurn;

        internal void Initialize(CourtyardObjectEditor yard, StreetWorkshop street)
        {
            editor = yard;
            streets = street;
        }

        internal void Initialize(SparringArena polygon) => arena = polygon;

        void Start() => CharacterMeshes.RegisterNpc(gameObject);

        void Awake()
        {
            walk = System.Array.Find(Resources.LoadAll<AnimationClip>("CityPigeon"), c => c.name == "Walk");
        }

        void OnDisable()
        {
            pendingTime = 0;
            if (!walking) return;
            transform.SetPositionAndRotation(home, facing);
            walk.SampleAnimation(gameObject, 0);
            walking = false;
        }

        Vector3 Ground(Vector3 p)
        {
            if (arena) p.y = arena.GroundHeight(p);
            else
            {
                p.y = streets.HeightAt(p);
                var snow = streets.Banks;
                if (snow && snow.HasStreetSnow)
                    p.y = Mathf.Max(p.y, snow.VehicleSurfaceY(new Vector2(p.x, p.z)));
            }
            return p;
        }

        void LateUpdate()
        {
            if (!arena && (!editor || !editor.isActiveAndEnabled || editor.EditingYard))
            {
                OnDisable();
                return;
            }
            if (!walking)
            {
                home = transform.position;
                facing = transform.rotation;
                heading = target = facing.eulerAngles.y;
                phase = 0;
                nextTurn = 5;
                walking = true;
            }
            float dt = Time.deltaTime;
            if (dt <= 0) return;
            // Keep the walk and its home radius active behind the camera.
            // No renderer can show the bones there, so sample the clip again
            // only when the bird approaches the frame (with room for shadows).
            var view = editor ? editor.ViewController : null;
            bool animate = !view || !view.OverheadView || view.SphereReachesView(transform.position, 6f);
            if (!animate && pendingTime + dt < .08f)
            {
                pendingTime += dt;
                return;
            }
            dt += pendingTime;
            pendingTime = 0;
            var here = Ground(transform.position);
            var towardHome = home - here;
            towardHome.y = 0;
            nextTurn -= dt;
            if (nextTurn <= 0)
            {
                target = towardHome.sqrMagnitude > Radius * Radius
                    ? Mathf.Atan2(towardHome.x, towardHome.z) * Mathf.Rad2Deg
                    : heading + Random.Range(-95f, 95f);
                nextTurn = Random.Range(3f, 6f);
            }
            heading = Mathf.MoveTowardsAngle(heading, target, 145 * dt);
            var rotation = Quaternion.Euler(0, heading, 0);
            var forward = rotation * Vector3.forward;
            var ahead = Ground(here + forward * .19f);
            if (Mathf.Abs(ahead.y - here.y) > .09f ||
                Physics.CheckSphere(ahead + Vector3.up * .13f, .08f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                target = heading + 100;
                nextTurn = 1;
                transform.SetPositionAndRotation(here, rotation);
                return;
            }
            phase = Mathf.Repeat(phase + dt / walk.length, 1);
            transform.SetPositionAndRotation(Ground(here + forward * (Stride * dt / walk.length)), rotation);
            if (animate) walk.SampleAnimation(gameObject, phase * walk.length);
        }
    }
}
