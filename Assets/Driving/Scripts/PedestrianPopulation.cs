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
        readonly GameObject man, woman;
        readonly PedestrianMap map;
        readonly List<Walker> walkers = new();
        readonly Plane[] viewPlanes = new Plane[6];
        readonly RaycastHit[] vehicleHits = new RaycastHit[24];
        readonly List<Vector2> starts = new();
        Vector2 centre;
        float cooldown;
        bool indexed;

        internal PedestrianPopulation(StreetWorkshop streets, VehicleInput driver,
            BoxingOpponent.ResidentFight residents, GameObject man, GameObject woman)
        {
            this.streets = streets;
            this.driver = driver;
            this.residents = residents;
            this.man = man;
            this.woman = woman;
            map = streets.WalkingMap();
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
            cooldown -= dt;
            if (cooldown > 0) return;
            cooldown = .3f;
            var focus = Flat(driver.vehicle ? driver.vehicle.transform.position : driver.walker.transform.position);
            if (!indexed || (centre - focus).sqrMagnitude > 25)
            {
                indexed = true;
                centre = focus;
                map.Nearby(centre, starts);
            }
            var camera = Camera.main;
            if (camera) GeometryUtility.CalculateFrustumPlanes(camera, viewPlanes);
            for (int i = walkers.Count - 1; i >= 0; i--)
            {
                var w = walkers[i];
                if (w.actor && (w.Position - focus).sqrMagnitude < 115 * 115)
                {
                    w.detailedSnow = !camera || (w.Position - focus).sqrMagnitude < 32 * 32 ||
                        GeometryUtility.TestPlanesAABB(viewPlanes, new Bounds(w.actor.transform.position, Vector3.one * 4f));
                    continue;
                }
                if (w.actor) Object.Destroy(w.actor.gameObject);
                walkers.RemoveAt(i);
            }
            if (starts.Count == 0 || walkers.Count >= Mathf.Clamp(starts.Count / 120, 1, Capacity)) return;
            for (int attempt = 0; attempt < 8; attempt++)
            {
                var p = starts[Random.Range(0, starts.Count)];
                if ((p - focus).sqrMagnitude < 100 || Crowded(p)) continue;
                var spawn = new Vector3(p.x, 0, p.y);
                spawn.y = streets.HeightAt(spawn) + .05f;
                if (Physics.CheckCapsule(spawn + Vector3.up * .39f, spawn + Vector3.up * 1.45f,
                    .32f, ~0, QueryTriggerInteraction.Ignore)) continue;
                var prefab = Random.value < .5f ? man : woman;
                var walker = new Walker(this, prefab == man);
                if (!map.Route(p, walker.path)) continue;
                var heading = walker.path[^1] - p;
                var root = Object.Instantiate(prefab, spawn,
                    Quaternion.LookRotation(new Vector3(heading.x, 0, heading.y)), streets.transform);
                if (root.TryGetComponent<GopnikResident>(out var resident)) resident.enabled = false;
                var actor = walker.actor = root.GetComponent<WalkingPlayer>();
                actor.passer = walker;
                actor.stationaryPedestrian = false;
                actor.walkSpeed = prefab == woman ? Random.Range(.9f, 1.1f) : Random.Range(1.15f, 1.65f);
                root.GetComponent<SnowFootprints>().StreetSnow = streets.Banks;
                if (!root.TryGetComponent<BoxingOpponent>(out var fighter)) fighter = root.AddComponent<BoxingOpponent>();
                walker.fighter = fighter;
                fighter.BindResident(driver, residents);
                walkers.Add(walker);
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
            internal bool detailedSnow = true;
            internal BoxingOpponent fighter;
            internal Vector2 Position => Flat(actor.transform.position);
            float blocked, wait, passing;
            Vector2 passDirection, lastHeading;
            Vector2 Heading => path.Count == 0 ? Vector2.zero : (path[^1] - Position).normalized;

            readonly bool isMan;
            Walker overtaking;
            Vector2 along, lane;
            float elapsed;
            internal float Pace => overtaking != null ? 1.65f : actor.walkSpeed;

            internal Walker(PedestrianPopulation owner, bool isMan)
            {
                population = owner;
                this.isMan = isMan;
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
            float nextProbe, stalled;
            int rejoin = -1;

            bool AroundCar(Vector2 p, float dt)
            {
                if (rejoin < 0)
                {
                    nextProbe -= dt;
                    if (nextProbe > 0) return false;
                    nextProbe = .16f;
                    var car = VehicleAhead(actor.controller, Heading, population.vehicleHits);
                    if (!car) return false;
                    rejoin = RejoinPoint(path, p, Heading, Flat(car.transform.position), population.map);
                    if (rejoin < 0) return false;
                    detour ??= new WalkingRoute(population.streets, population.map);
                    detour.AvoidVehicle(car);
                    overtaking = null;
                    passing = blocked = stalled = 0;
                }

                var goal = path[rejoin];
                if ((goal - p).sqrMagnitude < .09f && population.map.Contains(p))
                {
                    path.RemoveRange(rejoin, path.Count - rejoin);
                    rejoin = -1;
                    return false;
                }

                var step = detour.Next(actor.controller, new Vector3(goal.x, 0, goal.y), null, dt);
                actor.MoveWithStick(Vector2.ClampMagnitude(Flat(step) / (dt * Pace), 1f), Quaternion.identity, dt);
                stalled = actor.GroundVelocity.sqrMagnitude < .01f ? stalled + dt : 0;
                if (stalled > 2f && population.map.Contains(p))
                {
                    // A wall or another parked car may close both sides.
                    rejoin = -1;
                    path.Clear();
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

            internal void Tick(float dt)
            {
                if (fighter.Retaliating)
                {
                    overtaking = null;
                    rejoin = -1;
                    path.Clear();
                    return;
                }
                var p = Position;
                var map = population.map;
                if (wait > 0)
                {
                    wait -= dt;
                    actor.MoveWithStick(Vector2.zero, Quaternion.identity, dt);
                    return;
                }
                if (rejoin >= 0 && AroundCar(p, dt)) return;
                while (path.Count > 0 && (path[^1] - p).sqrMagnitude < .09f) path.RemoveAt(path.Count - 1);
                if (path.Count == 0 && !map.Route(p, path, lastHeading))
                {
                    wait = 1;
                    actor.MoveWithStick(Vector2.zero, Quaternion.identity, dt);
                    return;
                }
                // Look ahead through gentle bends without cutting across a road.
                while (path.Count > 1 && (path[^2] - p).sqrMagnitude < 2.25f && map.Clear(p, path[^2]))
                    path.RemoveAt(path.Count - 1);
                var direction = Heading;
                lastHeading = direction;
                if (AroundCar(p, dt)) return;
                Walker nearest = null;
                bool inCrowd = false;
                float closest = 2.2f;
                foreach (var other in population.walkers)
                {
                    if (other == this || !other.actor) continue;
                    var delta = other.Position - p;
                    if (delta.sqrMagnitude < 1.5f * 1.5f) inCrowd = true;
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
                    blocked = 0;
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
                blocked = Vector2.Dot(Flat(actor.GroundVelocity), Heading) < .15f ? blocked + dt : 0;
                if (blocked < .8f) return;
                blocked = 0;
                passing = 0;
                // Waiting for a slower neighbour or yielding is not a failed trip.
                // Only abandon the route at a persistent non-pedestrian obstacle.
                if (!inCrowd && nearest == null) path.Clear();
                wait = Random.Range(.15f, .45f);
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
