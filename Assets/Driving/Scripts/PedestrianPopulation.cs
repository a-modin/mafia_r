using System.Collections.Generic;
using Driving.Streets;
using UnityEngine;

namespace Driving
{
    internal sealed class PedestrianPopulation
    {
        const int Capacity = 16;
        readonly StreetWorkshop streets;
        readonly VehicleInput driver;
        readonly BoxingOpponent.ResidentFight residents;
        readonly GameObject man, friend, woman, youngWoman, grandmother, elderlyMan;
        readonly PedestrianMap map;
        readonly List<Walker> walkers = new();
        internal int Count => walkers.Count;
        readonly Plane[] viewPlanes = new Plane[6];
        readonly Collider[] nearby = new Collider[96];
        readonly RaycastHit[] vehicleHits = new RaycastHit[24];
        readonly List<Vector2> starts = new();
        Vector2 centre;
        float cooldown;
        int nextPhase;
        bool indexed;

        internal PedestrianPopulation(StreetWorkshop streets, VehicleInput driver,
            BoxingOpponent.ResidentFight residents, GameObject man, GameObject woman, GameObject youngWoman) : this(streets.WalkingMap())
        {
            this.streets = streets;
            this.driver = driver;
            this.residents = residents;
            this.man = man;
            friend = Resources.Load<GameObject>("GopnikFriend");
            this.woman = woman;
            this.youngWoman = youngWoman;
            elderlyMan = Resources.Load<GameObject>("ElderlyMan");
            grandmother = Resources.Load<GameObject>("WalkingGrandmother");
        }

        internal PedestrianPopulation(PedestrianMap map) => this.map = map;

        internal void Register(Walker walker, WalkingPlayer actor, BoxingOpponent fighter)
        {
            walker.actor = actor;
            walker.fighter = fighter;
            actor.passer = walker;
            walkers.Add(walker);
        }

        static Vector2 Flat(Vector3 p) => new(p.x, p.z);

        internal void Clear()
        {
            foreach (var walker in walkers)
                if (walker.actor) Object.Destroy(walker.actor.gameObject);
            walkers.Clear();
        }

        internal void Update(float dt)
        {
#if UNITY_EDITOR
            using var measurePedestrians = DriveMarkers.Measure(DrivePart.Pedestrians);
#endif
            cooldown -= dt;
            var focus = Flat(driver.vehicle ? driver.vehicle.transform.position : driver.walker.transform.position);
            var camera = Camera.main;
            if (camera) GeometryUtility.CalculateFrustumPlanes(camera, viewPlanes);
            for (int i = walkers.Count - 1; i >= 0; i--)
            {
                var w = walkers[i];
                // Wake culled walkers as soon as the view approaches, even on a camera cut.
                if (cooldown > 0 && (w.Detailed || !w.actor)) continue;
                // NearbyActors measures fallen pedestrians from the pelvis, which can
                // still be in view after the disabled walking capsule leaves this area.
                if (w.actor && (w.actor.IsFallen || (w.Position - focus).sqrMagnitude < 115 * 115))
                {
                    w.SetDetail(!camera || (w.Position - focus).sqrMagnitude < 32 * 32 ||
                        GeometryUtility.TestPlanesAABB(viewPlanes, new Bounds(w.actor.transform.position, Vector3.one * 6f)));
                    continue;
                }
                if (cooldown > 0) continue;
                if (w.actor) Object.Destroy(w.actor.gameObject);
                walkers.RemoveAt(i);
            }
            if (cooldown > 0) return;
            cooldown = .3f;
            if (walkers.Count >= Capacity) return;
            if (!indexed || (centre - focus).sqrMagnitude > 25)
            {
                indexed = true;
                centre = focus;
                map.Nearby(centre, starts);
            }
            if (starts.Count == 0 || walkers.Count >= Mathf.Clamp(starts.Count / 120, 1, Capacity)) return;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                var p = starts[Random.Range(0, starts.Count)];
                if ((p - focus).sqrMagnitude < 100 || Crowded(p)) continue;
                var spawn = new Vector3(p.x, 0, p.y);
                if (streets.Ground != null && !streets.Ground.Supported(spawn, 5)) continue;
                spawn.y = streets.HeightAt(spawn) + .05f;
                if (Physics.CheckCapsule(spawn + Vector3.up * .39f, spawn + Vector3.up * 1.45f,
                    .32f, ~0, QueryTriggerInteraction.Ignore)) continue;
                float roll = Random.value;
                var prefab = roll < .2f && elderlyMan ? elderlyMan :
                    roll < .3f && friend ? friend :
                    roll < .4f ? man :
                    roll < .6f && youngWoman ? youngWoman :
                    roll < .8f || !grandmother ? woman : grandmother;
                var walker = new Walker(this, prefab == man || prefab == friend);
                if (!map.Route(p, walker.path)) continue;
                var heading = walker.path[^1] - p;
                var root = Object.Instantiate(prefab, spawn,
                    Quaternion.LookRotation(new Vector3(heading.x, 0, heading.y)), streets.transform);
                if (root.TryGetComponent<GopnikResident>(out var resident)) resident.enabled = false;
                var actor = root.GetComponent<WalkingPlayer>();
                actor.stationaryPedestrian = false;
                if (prefab == grandmother) GrandmotherOutfit.Apply(root, GrandmotherOutfit.Choose(0));
                if (prefab == grandmother || prefab == elderlyMan) walker.SetElderlyPace(actor, canSit: prefab == grandmother);
                else if (prefab == youngWoman) actor.walkSpeed = Random.Range(1.2f, 1.45f);
                else actor.walkSpeed = prefab == woman ? Random.Range(.9f, 1.1f) : Random.Range(1.15f, 1.65f);
                root.GetComponent<SnowFootprints>().StreetSnow = streets.Banks;
                if (!root.TryGetComponent<BoxingOpponent>(out var fighter)) fighter = root.AddComponent<BoxingOpponent>();
                Register(walker, actor, fighter);
                fighter.BindResident(driver, residents);
                return;
            }
        }

        bool Crowded(Vector2 p)
        {
            foreach (var w in walkers)
                if ((p - w.Position).sqrMagnitude < 25) return true;
            return false;
        }

        internal sealed class Walker
        {
            readonly PedestrianPopulation population;
            internal readonly List<Vector2> path = new();
            internal WalkingPlayer actor;
            internal bool Detailed { get; private set; } = true;
            AnimatorCullingMode originalCulling;
            SkinnedMeshRenderer[] alwaysUpdated;

            // Only ordinary walkers far from both player and view can skip bone updates.
            internal void SetDetail(bool nearby)
            {
                bool detailed = nearby || actor.IsFallen || actor.Fleeing || actor.InGuard ||
                    Visit != null || (fighter && fighter.Retaliating);
                if (detailed == Detailed) return;
                Detailed = detailed;
                if (actor.TryGetComponent<SnowFootprints>(out var feet)) feet.ResetStride();
                var rig = actor.animator;
                if (!rig) return;
                if (!detailed)
                {
                    originalCulling = rig.cullingMode;
                    alwaysUpdated ??= System.Array.FindAll(actor.GetComponentsInChildren<SkinnedMeshRenderer>(true),
                        skin => skin.updateWhenOffscreen);
                }
                rig.cullingMode = detailed ? originalCulling : AnimatorCullingMode.CullCompletely;
                if (alwaysUpdated != null)
                    foreach (var skin in alwaysUpdated) if (skin) skin.updateWhenOffscreen = detailed;
            }
            internal BoxingOpponent fighter;
            internal Vector2 Position => Flat(actor.transform.position);
            float blocked, wait, passing;
            Vector2 progressOrigin;
            Vector2 passDirection, lastHeading;
            Vector2 Heading => path.Count == 0 ? Vector2.zero : (path[^1] - Position).normalized;

            readonly bool isMan;
            float untilRest, benchScan;
            bool canUseBench;
            internal BenchVisit Visit { get; private set; }

            internal bool TryVisitBench()
            {
                if (!canUseBench || Visit != null || !population.map.Contains(Position)) return false;
                Visit = BenchVisit.Find(actor, population.streets, population.nearby);
                return Visit != null;
            }

            internal void LeaveBench()
            {
                if (Visit == null) return;
                Visit.Cancel();
                Visit = null;
                benchScan = Random.Range(24f, 42f);
                untilRest = Random.Range(10f, 20f);
                blocked = passing = 0;
            }

            internal bool Elderly { get; private set; }

            internal void SetElderlyPace(WalkingPlayer pedestrian, bool canSit)
            {
                // BenchRestPose requires the grandmother skeleton and coat blend shape.
                canUseBench = canSit;
                Elderly = true;
                pedestrian.walkSpeed = Random.Range(.52f, .72f);
                untilRest = Random.Range(8f, 18f);
                benchScan = Random.Range(2f, 6f);
            }

            Walker overtaking;
            Vector2 along, lane;
            float elapsed;
            float deferredTime;
            int phase;
            internal float Pace => overtaking != null ? 1.65f : actor.walkSpeed;

            internal Walker(PedestrianPopulation owner, bool isMan)
            {
                population = owner;
                this.isMan = isMan;
                phase = owner.nextPhase;
                owner.nextPhase = (owner.nextPhase + 1) % 3;
            }

            internal static bool PassingLane(PedestrianMap map, Vector2 start, Vector2 slower,
                Vector2 forward, out Vector2 lane)
            {
                var left = new Vector2(-forward.y, forward.x);
                lane = slower - forward * Vector2.Dot(slower - start, forward) + left * .85f;
                return map.Clear(start, lane) && map.Clear(lane, lane + forward * 6f);
            }

            bool Occupied(Vector2 start, Vector2 forward, Walker slower, float distance)
            {
                foreach (var other in population.walkers)
                {
                    if (other == this || other == slower || !other.actor) continue;
                    var delta = other.Position - start;
                    float ahead = Vector2.Dot(delta, forward);
                    if (ahead < -.6f || ahead > distance) continue;
                    if ((delta - forward * ahead).sqrMagnitude < .75f * .75f) return true;
                }
                return false;
            }

            bool Overtake(Walker slower, Vector2 p, ref Vector2 direction, float dt)
            {
                if (!isMan) return false;
                var map = population.map;
                if (overtaking == null)
                {
                    if (slower == null || slower.isMan || slower.fighter.Retaliating ||
                        Vector2.Dot(direction, slower.Heading) < .9f ||
                        Vector2.Dot(path[0] - p, direction) < 6f ||
                        !PassingLane(map, p, slower.Position, direction, out lane) ||
                        Occupied(lane, direction, slower, 11f)) return false;
                    overtaking = slower;
                    along = direction;
                    elapsed = 0;
                    passing = 0;
                }

                // Keep a fixed lateral target until the trailing walker has room to follow.
                // Heading points back at the original lane during this manoeuvre.
                elapsed += dt;
                var offset = lane - p;
                var shift = offset - along * Vector2.Dot(offset, along);
                var step = (along * .85f + shift).normalized;
                if (!overtaking.actor || elapsed > 8f ||
                    Vector2.Dot(p - overtaking.Position, along) >= 1.15f ||
                    Vector2.Dot(path[0] - p, along) < .6f ||
                    !map.Clear(p, p + step * .7f) || Occupied(p + shift, along, overtaking, 2.5f))
                {
                    overtaking = null;
                    return false;
                }
                direction = step;
                lastHeading = along;
                return true;
            }

            WalkingRoute detour;
            float nextProbe;
            int rejoin = -1;

            void BeginDetour(int index, VehicleController car = null)
            {
                rejoin = index;
                detour ??= new WalkingRoute(population.streets, population.map);
                detour.AvoidVehicle(car);
                overtaking = null;
                passing = blocked = 0;
                progressOrigin = Position;
            }

            void ProbeCar(Vector2 p, float dt)
            {
                nextProbe -= dt;
                if (nextProbe > 0) return;
                nextProbe = .16f;
                var car = VehicleAhead(actor.controller, Heading, population.vehicleHits);
                if (!car) return;
                int index = RejoinPoint(path, p, Heading, Flat(car.transform.position), population.map);
                if (index >= 0) BeginDetour(index, car);
            }

            // Measure net travel so a pair shuffling in place also recovers.
            bool Stuck(Vector2 p, float dt, float timeout)
            {
                if ((p - progressOrigin).sqrMagnitude >= .4f * .4f)
                {
                    progressOrigin = p;
                    blocked = 0;
                }
                blocked += dt;
                return blocked >= timeout;
            }

            bool FollowDetour(Vector2 p, float dt)
            {
                var goal = path[rejoin];
                if ((goal - p).sqrMagnitude < .09f && population.map.Contains(p))
                {
                    path.RemoveRange(rejoin, path.Count - rejoin);
                    rejoin = -1;
                    blocked = 0;
                    return false;
                }

                var step = detour.Next(actor.controller, new Vector3(goal.x, 0, goal.y), null, dt);
                actor.MoveWithStick(Vector2.ClampMagnitude(Flat(step) / (dt * Pace), 1f), Quaternion.identity, dt);
                if (Stuck(p, dt, 2f))
                {
                    // Both sides may be closed. Try the other direction after a pause.
                    rejoin = -1;
                    blocked = 0;
                    path.Clear();
                    lastHeading = -lastHeading;
                    wait = Random.Range(.25f, .6f);
                }
                return true;
            }

            internal static VehicleController VehicleAhead(CharacterController body, Vector2 heading, RaycastHit[] hits)
            {
                var bounds = body.bounds;
                var forward = new Vector3(heading.x, 0, heading.y);
                // Start behind the feet so a cast also detects a bumper already touching the NPC.
                var centre = bounds.center - forward * .45f;
                var axis = Vector3.up * Mathf.Max(0, bounds.extents.y - bounds.extents.x - .2f);
                int count = Physics.CapsuleCastNonAlloc(centre - axis, centre + axis, bounds.extents.x + .08f,
                    forward, hits, 2.45f, ~0, QueryTriggerInteraction.Ignore);
                VehicleController nearest = null;
                float distance = float.PositiveInfinity;
                for (int i = 0; i < count; i++)
                {
                    var hit = hits[i];
                    if (hit.distance >= distance || !hit.rigidbody || hit.collider is WheelCollider ||
                        Vector3.Dot(hit.rigidbody.worldCenterOfMass - bounds.center, forward) <= 0 ||
                        !hit.rigidbody.TryGetComponent<VehicleController>(out var car) || car.SpeedKph > 2f) continue;
                    nearest = car;
                    distance = hit.distance;
                }
                return nearest;
            }

            internal static int RejoinPoint(List<Vector2> path, Vector2 p, Vector2 heading,
                Vector2 centre, PedestrianMap map)
            {
                // Clear the far bumper before resuming the original sequence of waypoints.
                float beyond = Vector2.Dot(centre - p, heading) + 3.2f;
                for (int i = path.Count - 1; i >= 0; i--)
                    if (Vector2.Dot(path[i] - p, heading) >= beyond) return i;
                // The destination itself can be under the parked car.
                var extension = p + heading * beyond;
                if (!map.Clear(p, extension)) return -1;
                path[0] = extension;
                return 0;
            }

            internal void InterruptRoute()
            {
                CancelDeferredStep();
                LeaveBench();
                overtaking = null;
                wait = passing = blocked = 0;
                rejoin = -1;
                path.Clear();
            }

            internal void CancelDeferredStep() => deferredTime = 0f;

            internal void Tick(float dt, bool nearBody = false)
            {
                if (fighter.Retaliating)
                {
                    InterruptRoute();
                    return;
                }
                // The impact query still runs every physics step. Stagger distant walkers
                // and sweep the accumulated stride through the normal controller (up to
                // 10 cm at city walking speeds). Never defer a close interaction.
                phase = (phase + 1) % 3;
                bool canDefer = deferredTime + 2f * dt <= .06f;
                dt += deferredTime;
                if (!Detailed && phase != 0 && canDefer && !nearBody &&
                    rejoin < 0 && overtaking == null && passing <= 0f && Visit == null &&
                    !actor.InGuard && actor.controller.isGrounded)
                {
                    deferredTime = dt;
                    return;
                }
                deferredTime = 0f;
#if UNITY_EDITOR
                using var measureWalkerTick = DriveMainTrace.Measure(MainPart.WalkerTick);
#endif
                var p = Position;
                var map = population.map;
                if (canUseBench && rejoin < 0 && wait <= 0 && passing <= 0)
                {
                    benchScan -= dt;
                    if (Visit == null && benchScan <= 0)
                    {
                        benchScan = Random.Range(2f, 4f);
                        if (Random.value < .45f) TryVisitBench();
                    }
                    if (Visit != null)
                    {
                        if (Visit.Tick(dt)) return;
                        LeaveBench();
                        // Replan if the return leg was interrupted before reaching the pavement.
                        if (!map.Contains(p)) path.Clear();
                    }
                }
                // Pause only on the pavement, never halfway through avoiding someone.
                if (Elderly && wait <= 0 && rejoin < 0 && passing <= 0 && actor.MovementAmount > .5f)
                {
                    untilRest -= dt;
                    if (untilRest <= 0 && map.Contains(p))
                    {
                        untilRest = Random.Range(12f, 26f);
                        wait = Random.Range(2f, 4.5f);
                        progressOrigin = p;
                        blocked = 0;
                    }
                }
                if (wait > 0)
                {
                    wait -= dt;
                    actor.MoveWithStick(Vector2.zero, Quaternion.identity, dt);
                    return;
                }
                if (rejoin >= 0 && FollowDetour(p, dt)) return;
                while (path.Count > 0 && (path[^1] - p).sqrMagnitude < .09f) path.RemoveAt(path.Count - 1);
                if (path.Count == 0 && !map.Route(p, path, lastHeading))
                {
                    if (!map.Contains(p) && map.NearestPavement(p, out var pavement))
                    {
                        path.Add(pavement);
                        BeginDetour(0);
                        FollowDetour(p, dt);
                        return;
                    }
                    wait = 1;
                    actor.MoveWithStick(Vector2.zero, Quaternion.identity, dt);
                    return;
                }
                // Look ahead through gentle bends without cutting across a road.
                while (path.Count > 1 && (path[^2] - p).sqrMagnitude < 2.25f && map.Clear(p, path[^2]))
                    path.RemoveAt(path.Count - 1);
                var direction = Heading;
                lastHeading = direction;
                ProbeCar(p, dt);
                // A short yield to a slower neighbour shouldn't start a search.
                if (rejoin < 0 && Stuck(p, dt, 1.5f))
                {
                    int index = path.Count-1;
                    while (index > 0 && (path[index]-p).sqrMagnitude < 9f) index--;
                    BeginDetour(index);
                }
                if (rejoin >= 0 && FollowDetour(p, dt)) return;
                Walker nearest = null;
                float closest = 2.2f;
                foreach (var other in population.walkers)
                {
                    if (other == this || !other.actor) continue;
                    var delta = other.Position - p;
                    float ahead = Vector2.Dot(direction, delta);
                    if (ahead <= 0 || ahead >= closest || (delta - direction * ahead).sqrMagnitude >= .74f * .74f) continue;
                    closest = ahead;
                    nearest = other;
                }

                // Steer once for the closest conflict. A second walker behind
                // the first must not reverse the chosen side in the same tick.
                passing -= dt;
                if (Overtake(nearest, p, ref direction, dt))
                {
                    actor.MoveWithStick(direction, Quaternion.identity, dt);
                    return;
                }
                if (passing > 0 && map.Clear(p, p + passDirection * .1f))
                    direction = passDirection;
                else if (nearest != null)
                {
                    var delta = nearest.Position - p;
                    if (Vector2.Dot(direction, nearest.Heading) > .5f)
                        direction *= Mathf.InverseLerp(.75f, 1.45f, closest);
                    else
                    {
                        var pass = Avoid(map, p, direction, delta);
                        if (pass != Vector2.zero && pass != direction)
                        {
                            passing = .43f / actor.walkSpeed;
                            passDirection = pass;
                        }
                        direction = pass;
                    }
                }
                actor.MoveWithStick(direction, Quaternion.identity, dt);
            }

            internal static Vector2 Avoid(PedestrianMap map, Vector2 p, Vector2 forward, Vector2 delta)
            {
                var right = new Vector2(forward.y, -forward.x);
                float lateral = Vector2.Dot(right, delta);
                if (Mathf.Abs(lateral) >= .78f) return forward;
                // Both approaching walkers favour their own right.
                if (lateral > .18f) right = -right;
                foreach (int side in Sides)
                {
                    // When already touching, separate laterally before advancing.
                    float advance = Mathf.InverseLerp(.6f, 1.1f, delta.magnitude) * .55f;
                    var pass = (forward * advance + right * side).normalized;
                    if (map.Clear(p, p + pass * .35f)) return pass;
                }
                return delta.sqrMagnitude < .85f ? Vector2.zero : forward;
            }

            static readonly int[] Sides = { 1, -1 };
        }
    }
}
