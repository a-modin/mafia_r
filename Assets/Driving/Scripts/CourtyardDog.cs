using Driving.Streets;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Driving
{
    internal sealed class CourtyardDog : MonoBehaviour
    {
        const float Radius = 6f;
        const float WalkSpeed = .57225f; // 0.4578 metres per 0.8 second cycle
        const float RunClipSpeed = 1.953f;
        const float RunSpeed = 3.2f;
        const float MaxSink = .46f; // Keep the head above unusually high drifts.
        readonly Vector3[] previousPads = new Vector3[4];
        bool sampledPads, calmWalk;
        const float AlertRadius = 3f, SafeRadius = 5.5f;
        [SerializeField] CourtyardObjectEditor editor;
        TopDownCamera follow;
        [SerializeField] StreetWorkshop streets;
        SparringArena arena;
        [SerializeField] AnimationClip walk, run, sniff;
        readonly Collider[] obstacles = new Collider[8];
        readonly bool[] lifted = new bool[4];
        Transform[] paws;
        WalkingPlayer threat;
        Vector3 lastThreatPosition;
        float calmIn;
        readonly System.Collections.Generic.Dictionary<WalkingPlayer, Vector3> familiar = new();
        AnimationMixerPlayable mixer;
        float sniffIn, sniffLeft, sniffWeight, runWeight;
        readonly System.Random random = new();
        PlayableGraph graph;
        Vector3 home;
        Quaternion startRotation;
        float heading, target, yawRate, speed, changeIn, scanIn;

        internal void Initialize(CourtyardObjectEditor owner, StreetWorkshop ground)
        {
            editor = owner;
            follow = owner ? owner.GetComponent<TopDownCamera>() : null;
            streets = ground;
        }

        internal void Initialize(SparringArena owner) => arena = owner;

        void Start() => CharacterMeshes.RegisterNpc(gameObject);

        void StartWalking()
        {
            home = transform.position;
            startRotation = transform.rotation;
            calmWalk = editor && editor.BesideTaxi(home);
            transform.position = Ground(home);
            heading = target = startRotation.eulerAngles.y;
            yawRate = speed = scanIn = 0;
            changeIn = 2;
            threat = null;
            familiar.Clear();
            sniffLeft = sniffWeight = runWeight = 0;
            ScheduleSniff();
            paws ??= System.Array.FindAll(GetComponentInChildren<SkinnedMeshRenderer>().bones,
                bone => bone.name.Contains("Paw"));
            sampledPads = false;
            System.Array.Clear(lifted, 0, lifted.Length);
            var animator = GetComponent<Animator>();
            animator.applyRootMotion = false;
            graph = PlayableGraph.Create("Courtyard dog");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            mixer = AnimationMixerPlayable.Create(graph, 3);
            mixer.ConnectInput(0, AnimationClipPlayable.Create(graph, walk), 0, 1);
            mixer.ConnectInput(1, AnimationClipPlayable.Create(graph, run), 0);
            mixer.ConnectInput(2, AnimationClipPlayable.Create(graph, sniff), 0);
            AnimationPlayableOutput.Create(graph, "Dog", animator).SetSourcePlayable(mixer);
            graph.Play();
        }

        void StopWalking()
        {
            if (!graph.IsValid()) return;
            graph.Destroy();
            transform.SetPositionAndRotation(home, startRotation);
            GetComponent<Animator>().Rebind();
        }

        void OnDisable() => StopWalking();

        void LateUpdate()
        {
            if (!arena && (!editor || !editor.isActiveAndEnabled || editor.EditingYard))
            {
                StopWalking();
                return;
            }
            if (SceneModeSwitch.IsPaused) return;
            if (!arena && !follow) follow = editor.GetComponent<TopDownCamera>();
            AdvanceInView(Time.deltaTime, arena ? null : follow);
        }

        internal void AdvanceInView(float dt, TopDownCamera camera)
        {
            if (camera && !camera.SphereReachesView(transform.position, 5f))
            {
                // Keep the manual graph and current pose. Don't join paw samples
                // across an interval where the snow may have changed.
                sampledPads = false;
                return;
            }
            Advance(dt);
        }

        static Vector3 Direction(float degrees) => Quaternion.Euler(0, degrees, 0) * Vector3.forward;

        Vector3 Ground(Vector3 point)
        {
            if (arena)
            {
                point.y = arena.GroundHeight(point);
                return point;
            }
            point.y = streets.HeightAt(point);
            var snow = streets.Banks;
            if (snow && snow.HasStreetSnow)
                point.y = Mathf.Max(point.y, snow.VehicleSurfaceY(new Vector2(point.x, point.z)) - MaxSink);
            return point;
        }

        static float FlatDistanceSquared(Vector3 delta) => delta.x * delta.x + delta.z * delta.z;
        static float Bearing(Vector3 delta) => Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg;

        bool Free(Vector3 point)
        {
            // Outside the normal walking area, allow a detour back after an escape.
            float limit = threat || FlatDistanceSquared(transform.position - home) > Radius * Radius
                ? Radius * 2 : Radius;
            if (FlatDistanceSquared(point - home) > limit * limit) return false;
            int count = Physics.OverlapBoxNonAlloc(point + Vector3.up * .39f, new Vector3(.43f, .32f, .43f),
                obstacles, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
            // The approaching controller may already overlap us. Let the dog get clear.
            for (int i = 0; i < count; i++)
                if (!threat || !obstacles[i].transform.IsChildOf(threat.transform)) return false;
            return count < obstacles.Length;
        }

        bool ClearAhead(float angle, int steps = 3)
        {
            var step = Direction(angle) * .55f;
            var point = transform.position;
            for (int i = 0; i < steps; i++)
            {
                var next = Ground(point + step);
                if (Mathf.Abs(next.y - point.y) > .16f || !Free(next)) return false;
                point = next;
            }
            return true;
        }

        void ChooseHeading()
        {
            float side = random.Next(2) == 0 ? -1 : 1;
            float offset = 35 + (float)random.NextDouble() * 45;
            for (int i = 0; i < 10; i++)
            {
                float candidate = heading + side * Mathf.Min(180, offset + (i / 2) * 32);
                if (ClearAhead(candidate))
                {
                    target = candidate;
                    changeIn = 3 + (float)random.NextDouble() * 4;
                    return;
                }
                side = -side;
            }
            // In a narrow gap, turn back without snapping to the opposite direction.
            target = heading + side * 160;
            changeIn = 2;
        }

        void ScheduleSniff() => sniffIn = calmWalk
            ? 3f + (float)random.NextDouble() * 3f
            : 7f + (float)random.NextDouble() * 7f;

        WalkingPlayer ClosestPerson()
        {
            WalkingPlayer closest = null;
            float best = SafeRadius * SafeRadius;
            var people = WalkingPlayer.ActiveWalkers;
            var eyes = transform.position + Vector3.up * .5f;
            for (int i = 0; i < people.Count; i++)
            {
                var person = people[i];
                if (!person || !person.IsWalking || person.IsFallen || person.IsDead) continue;
                // A stationary bystander shouldn't restart the chase on every scan.
                if (familiar.TryGetValue(person, out var position))
                {
                    if (FlatDistanceSquared(person.transform.position - position) < .75f * .75f) continue;
                    familiar.Remove(person);
                }
                var delta = person.transform.position - transform.position;
                float distance = FlatDistanceSquared(delta);
                if (Mathf.Abs(delta.y) > 1.4f || distance >= best ||
                    (person != threat && distance > AlertRadius * AlertRadius)) continue;
                if (Physics.Linecast(eyes, person.transform.position + Vector3.up, out var hit,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                    !hit.transform.IsChildOf(person.transform)) continue;
                best = distance;
                closest = person;
            }
            return closest;
        }

        void SteerToward(float preferred)
        {
            // Try the direct route first, then progressively wider detours.
            for (int steps = 3; steps >= 1; steps -= 2)
            {
                if (ClearAhead(preferred, steps)) { target = preferred; return; }
                for (int angle = 30; angle <= (threat ? 90 : 180); angle += 30)
                {
                    if (ClearAhead(preferred + angle, steps)) { target = preferred + angle; return; }
                    if (ClearAhead(preferred - angle, steps)) { target = preferred - angle; return; }
                }
            }
            target = preferred;
        }

        void Scan()
        {
            bool fleeing = threat;
            var closest = calmWalk ? null : ClosestPerson();
            if (closest && (closest != threat ||
                FlatDistanceSquared(closest.transform.position - lastThreatPosition) >= .75f * .75f))
            {
                lastThreatPosition = closest.transform.position;
                calmIn = 3;
            }
            else if (closest && calmIn <= 0)
            {
                familiar[closest] = closest.transform.position;
                closest = null;
            }
            threat = closest;
            if (threat)
            {
                if (!fleeing)
                {
                    sniffLeft = 0;
                    ScheduleSniff();
                }
                var away = transform.position - threat.transform.position;
                SteerToward(FlatDistanceSquared(away) < .001f ? heading : Bearing(away));
                return;
            }
            if (fleeing) changeIn = 0;
            if (sniffLeft > 0) return;
            if (sniffIn <= 0)
            {
                sniffLeft = 2.6f + (float)random.NextDouble();
                ScheduleSniff();
                target = heading;
                yawRate = 0;
            }
            else if (FlatDistanceSquared(home - transform.position) > Radius * Radius)
            {
                SteerToward(Bearing(home - transform.position));
                changeIn = 3;
            }
            else if (changeIn <= 0 || (Mathf.Abs(Mathf.DeltaAngle(heading, target)) < 25 && !ClearAhead(target)))
                ChooseHeading();
        }

        void Animate(float dt, bool moving)
        {
            sniffWeight = Mathf.MoveTowards(sniffWeight, sniffLeft > 0 ? 1 : 0, dt * (threat ? 5 : 2));
            runWeight = Mathf.MoveTowards(runWeight, threat ? 1 : 0, dt * 5);
            mixer.SetInputWeight(0, (1 - sniffWeight) * (1 - runWeight));
            mixer.SetInputWeight(1, (1 - sniffWeight) * runWeight);
            mixer.SetInputWeight(2, sniffWeight);
            float stride = speed / Mathf.Lerp(WalkSpeed, RunClipSpeed, runWeight);
            if (!moving) stride = Mathf.Abs(yawRate) > 10 ? .55f : 0;
            mixer.GetInput(0).SetSpeed(stride);
            mixer.GetInput(1).SetSpeed(stride);
            graph.Evaluate(dt);

            if (arena) return;
            var snow = streets.Banks;
            bool press = moving && snow && snow.HasStreetSnow && !WorldAtmosphere.SnowTracksOff;
            var forward = transform.forward;
            if (press)
            {
                // In deep powder the lower chest also pushes a path between the legs.
                var belly = transform.position + Vector3.up * .25f;
                snow.PressLegPath(belly - forward * .22f, belly + forward * .24f, 1f, .135f);
            }

            // The paw bone sits 32 mm above its pad. Arm on lift, stamp once
            // at touchdown, including diagonal pairs in the running trot.
            for (int i = 0; i < paws.Length; i++)
            {
                var paw = paws[i].position;
                var contact = paw + forward * .026f;
                if (press)
                {
                    var pad = contact - Vector3.up * .032f;
                    var from = sampledPads ? previousPads[i] : pad;
                    snow.PressLegPath(from, pad, 1f, .06f, contactClearance: .005f);
                    previousPads[i] = pad;
                }
                float height = paw.y - transform.position.y;
                if (height > .047f) lifted[i] = true;
                if (height > .036f || !lifted[i]) continue;
                lifted[i] = false;
                if (moving) streets.StampPaw(contact, forward);
            }
            sampledPads = press;
        }

        internal void Advance(float dt)
        {
            if (dt <= 0) return;
            if (!graph.IsValid()) StartWalking();
            // The range's snow slider can change the floor height in a single frame.
            if (arena) transform.position = Ground(transform.position);
            scanIn -= dt;
            if (threat) calmIn -= dt;
            if (sniffLeft > 0) sniffLeft -= dt;
            else if (!threat)
            {
                changeIn -= dt;
                sniffIn -= dt;
            }
            if (scanIn <= 0)
            {
                scanIn = .15f;
                Scan();
            }
            heading = Mathf.SmoothDampAngle(heading, target, ref yawRate,
                threat ? .14f : .38f, threat ? 380 : 85, dt);
            float turn = Mathf.Abs(Mathf.DeltaAngle(heading, target));
            float walkPace = calmWalk ? WalkSpeed * .65f : WalkSpeed;
            float pace = threat ? RunSpeed * Mathf.InverseLerp(85, 15, turn)
                : walkPace * Mathf.Lerp(1, .27f, Mathf.InverseLerp(20, 125, turn));
            speed = Mathf.MoveTowards(speed, sniffLeft > 0 ? 0 : pace, dt * (threat ? 11 : 2.4f));
            var forward = Direction(heading);
            if (threat && Vector3.Dot(forward, transform.position - threat.transform.position) < -.001f)
                speed = 0;
            var next = Ground(transform.position + forward * (speed * dt));
            bool moving = speed > .001f;
            if (!Free(next) || Mathf.Abs(next.y - transform.position.y) > .12f)
            {
                next = transform.position;
                moving = false;
                if (turn < 25) changeIn = 0;
            }
            transform.SetPositionAndRotation(next, Quaternion.Euler(0, heading, 0));
            Animate(dt, moving);
        }
    }
}
