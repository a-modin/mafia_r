using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    // Read both poses after WalkingPlayer has applied its boxing animation.
    [DefaultExecutionOrder(100)]
    public sealed class BoxingOpponent : MonoBehaviour
    {
        const float ContactRange = 1.35f, OpeningRange = .86f, GuardRange = .655f;
        const float PursuitDelay = .28f;
        const float EscapeDistance = 7f;
        static readonly List<BoxingOpponent> opponents = new();
        [Tooltip("A placed resident stays at their entrance until provoked and never teleports after a drive.")]
        public bool placedResident;
        VehicleInput driver;
        WalkingPlayer fighter, arenaPlayer;
        WalkingPlayer Player => driver ? driver.walker : arenaPlayer;
        float cooldown, stepDelay, pursuitDelay;
        float shufflePhase, shuffleLength;
        Vector3 shuffleStart, shuffleDirection;
        internal int DoublePercent = 30, KickPercent = FightSettings.DefaultKickPercent, BlockPercent = 30, BloodPercent = DefaultBloodPercent;
        internal bool Retaliating;
        const int DefaultBloodPercent = 55;
        bool cityGopnik, wasDriving, lastWasKick, consideredBlock;
        float blockRemaining, hesitation;
        StrikeEffects effects;
        internal BoxingBlood Blood => effects?.Blood;

        internal static BoxingOpponent Spawn(VehicleInput driver)
        {
            var hero = driver.walker.transform;
            if (!TryFindStart(hero, out var start)) return null;
            var prefab = Resources.Load<GameObject>("BoxingGrandma");
            var root = Instantiate(prefab, start, Facing(hero.position - start), driver.transform.parent);
            root.name = "Бабушка · спарринг";
            var npc = root.AddComponent<BoxingOpponent>();
            npc.Bind(driver);
            npc.fighter.SetWalking(true, start);
            if (!driver.walker.FacingOpponent) driver.walker.Opponent = npc;
            return npc;
        }

        internal bool DefeatedInArena => arenaPlayer && fighter && fighter.IsFallen;
        internal WalkingPlayer Fighter => fighter;
        internal GopnikGathering Gathering { get; set; }
        internal SparringGroup Group => arenaPlayer && arenaPlayer.Arena ? arenaPlayer.Arena.Group :
            Gathering ? Gathering.Fight : Retaliating ? residents?.Group : null;
        ResidentFight residents;

        internal void BindResident(VehicleInput owner, ResidentFight neighbours)
        {
            Bind(owner);
            placedResident = true;
            residents = neighbours;
        }

        // Shared by the two kinds of residents placed in one courtyard.
        internal sealed class ResidentFight
        {
            const float HelpRadius = 5f;
            readonly List<BoxingOpponent> members = new();
            internal SparringGroup Group { get; private set; }

            internal void Alert(BoxingOpponent struck)
            {
                bool changed = !struck.Retaliating;
                struck.Retaliating = true;
                foreach (var npc in opponents)
                {
                    if (!npc || npc.residents != this || npc.Retaliating || !npc.isActiveAndEnabled ||
                        !npc.fighter.IsWalking || npc.fighter.IsFallen || npc.fighter.ControlsLocked) continue;
                    var delta = npc.transform.position - struck.transform.position;
                    if (delta.sqrMagnitude > HelpRadius * HelpRadius || Mathf.Abs(delta.y) > 1.2f) continue;
                    // Other residents in the same crowd don't block the alert.
                    bool blocked = false;
                    foreach (var hit in Physics.RaycastAll(struck.transform.position + Vector3.up * 1.2f,
                        delta.normalized, delta.magnitude, ~0, QueryTriggerInteraction.Ignore))
                    {
                        if (hit.collider.GetComponentInParent<WalkingPlayer>()) continue;
                        blocked = true;
                        break;
                    }
                    if (blocked) continue;
                    npc.Retaliating = true;
                    changed = true;
                }
                if (!changed) return;
                members.Clear();
                members.Add(struck);
                foreach (var npc in opponents)
                    if (npc && npc != struck && npc.residents == this && npc.Fighting(struck.Player))
                        members.Add(npc);
                Group = members.Count > 1 ? new SparringGroup(struck.Player, members.ToArray()) : null;
            }

            internal void Advance(VehicleInput owner, float dt)
            {
                if (Group == null || !owner || owner.vehicle || owner.IsTransitioning ||
                    !owner.walker || owner.walker.ControlsLocked) return;
                foreach (var npc in members)
                    if (npc && npc.Fighting(owner.walker))
                    {
                        Group.Advance(dt);
                        return;
                    }
                Group = null;
                members.Clear();
            }
        }

        internal static BoxingOpponent SpawnInArena(WalkingPlayer player, BoxingOpponent prefab, bool wave = false,
            Vector3? direction = null)
        {
            var hero = player.transform;
            if (!TryFindStart(hero, out var start, wave, direction)) return null;
            var npc = Instantiate(prefab, start, Facing(hero.position - start), hero.parent);
            npc.name = "Гопник · спарринг";
            npc.GetComponent<GopnikResident>().enabled = false;
            npc.arenaPlayer = player;
            if (!player.FacingOpponent) player.Opponent = npc;
            npc.fighter = npc.GetComponent<WalkingPlayer>();
            npc.fighter.controller.minMoveDistance = 0f;
            npc.fighter.SetWalking(true, start);
            if (player.Arena) player.Arena.ArmOpponent(npc.gameObject, npc.fighter.animator);
            npc.Retaliating = true;
            npc.pursuitDelay = wave ? 0f : 1f;
            return npc;
        }

        internal void Bind(VehicleInput owner)
        {
            driver = owner;
            fighter = GetComponent<WalkingPlayer>();
            cityGopnik = TryGetComponent<GopnikResident>(out _);
            if (!opponents.Contains(this)) opponents.Add(this);
        }

        internal static BoxingOpponent Nearest(VehicleInput owner) => Nearest(owner.walker, owner);

        internal void Defeated(WalkingPlayer hero)
        {
            Retaliating = false;
            // Bystanders may be valid targets for a new fight, but never prolong this one.
            hero.Opponent = Nearest(hero, driver, fightingOnly: true);
            if (!hero.Opponent) hero.ExitGuard();
        }

        static BoxingOpponent Nearest(WalkingPlayer hero, VehicleInput owner, bool fightingOnly = false)
        {
            BoxingOpponent nearest = null;
            float best = float.PositiveInfinity;
            if (!hero) return null;
            if (hero.FacingOpponent) return hero.Opponent;
            bool foundFighter = false;
            foreach (var npc in opponents)
            {
                if (!npc || npc.driver != owner || !npc.isActiveAndEnabled || !npc.fighter ||
                    !npc.fighter.IsWalking || npc.fighter.IsFallen) continue;
                bool fighting = npc.Fighting(hero);
                if ((fightingOnly || foundFighter) && !fighting) continue;
                float distance = (npc.transform.position - hero.transform.position).sqrMagnitude;
                if (foundFighter == fighting && distance >= best) continue;
                foundFighter = fighting;
                best = distance;
                nearest = npc;
            }
            return nearest;
        }

        static Quaternion Facing(Vector3 delta) => Quaternion.LookRotation(Vector3.ProjectOnPlane(delta, Vector3.up));

        static bool TryFindStart(Transform hero, out Vector3 start, bool wave = false, Vector3? side = null)
        {
            // Approach from the side in waves, away from the falling opponent.
            var preferred = side ?? (wave ? hero.right * (Random.value < .5f ? 1f : -1f) : hero.forward);
            float radius = wave ? 4.5f : 2.8f;
            for (int i = 0; i < 16; i++)
            {
                var direction = Quaternion.AngleAxis((i % 8) * 45f, Vector3.up) * preferred;
                var point = hero.position + direction * (i < 8 ? radius : 1.65f);
                if (!Physics.Raycast(point + Vector3.up, Vector3.down, out var hit, 2f, ~0,
                        QueryTriggerInteraction.Ignore) || hit.normal.y < .75f || hit.rigidbody ||
                    Mathf.Abs(hit.point.y - hero.position.y) > .4f) continue;
                start = hit.point + Vector3.up * .04f;
                if (Physics.CheckCapsule(start + Vector3.up * .32f, start + Vector3.up * 1.4f,
                        .30f, ~0, QueryTriggerInteraction.Ignore)) continue;
                if (ClearPath(hero, start)) return true;
            }
            start = default;
            return false;
        }

        static bool ClearPath(Transform hero, Vector3 from, float height = 1.2f)
        {
            var chest = Vector3.up * height;
            return !Physics.Linecast(from + chest, hero.position + chest, out var hit, ~0,
                QueryTriggerInteraction.Ignore) || hit.transform.IsChildOf(hero);
        }

        void Update()
        {
            if (!SceneModeSwitch.IsPaused && (!arenaPlayer || Group == null)) Advance(Time.deltaTime);
        }

        internal bool CanSpar => (arenaPlayer || (driver && !driver.vehicle && !driver.IsTransitioning)) &&
            Player && Player.IsWalking && !Player.ControlsLocked && !fighter.ControlsLocked;

        internal bool Fighting(WalkingPlayer player) => Retaliating && isActiveAndEnabled &&
            Player == player && fighter && fighter.IsWalking && !fighter.IsFallen && CanSpar;

        internal static void DrawHealthBars(WalkingPlayer hero, Camera view)
        {
            if (!FightSettings.ShowHealth || !hero || !view || Event.current.type != EventType.Repaint) return;
            bool active = false;
            foreach (var npc in opponents)
            {
                if (!npc || !npc.Fighting(hero)) continue;
                active = true;
                DrivingHUD.DrawHealth(npc.fighter, view, false);
            }
            if (active) DrivingHUD.DrawHealth(hero, view, true);
        }

        void OnEnable()
        {
            if (!opponents.Contains(this)) opponents.Add(this);
            // Reattach to an ongoing fight when Unity reloads the scripts.
            if (driver && driver.walker && !driver.walker.FacingOpponent) driver.walker.Opponent = this;
        }

        WindupOutline outline;

        void OnDisable()
        {
            opponents.Remove(this);
            outline?.Dispose();
            outline = null;
        }

        const float AssistRange = 1.8f;
        float ApproachRange => Group != null ? SparringGroup.SwitchRange : AssistRange;
        const float StrikeDistance = .84f, AssistAlignment = .82f;

        // Even a stick aimed into empty space must pick a rival during a fight.
        internal static BoxingOpponent RivalInDirection(WalkingPlayer hero, Vector3 direction)
        {
            BoxingOpponent target = null;
            float best = float.NegativeInfinity, nearest = float.PositiveInfinity;
            foreach (var npc in opponents)
            {
                if (!npc || !npc.Fighting(hero)) continue;
                var offset = npc.transform.position - hero.transform.position;
                offset.y = 0f;
                float alignment = Vector3.Dot(direction, offset.normalized);
                if (alignment < best || (alignment == best && offset.sqrMagnitude >= nearest)) continue;
                best = alignment;
                nearest = offset.sqrMagnitude;
                target = npc;
            }
            return target;
        }

        // Pick once per strike. The nearest resident may not be the one in the aimed direction.
        internal static BoxingOpponent StrikeTarget(WalkingPlayer hero, out float stride, out ShotReaction practice)
        {
            practice = null;
            var target = hero.FacingOpponent ? hero.Opponent : FindInStrikeDirection(hero, out practice);
            var destination = target ? target.transform : practice ? practice.transform : null;
            // A counter can start while the block is still pushing the hero back.
            stride = destination ? Mathf.Clamp(Vector3.Distance(destination.position, hero.transform.position)
                - StrikeDistance, .32f, (target ? target.ApproachRange : AssistRange) - StrikeDistance) : 0f;
            return target;
        }

        static BoxingOpponent FindInStrikeDirection(WalkingPlayer hero, out ShotReaction practice)
        {
            practice = null;
            BoxingOpponent target = null;
            float best = float.NegativeInfinity;
            bool Closer(Transform candidate)
            {
                var offset = candidate.position - hero.transform.position;
                if (Mathf.Abs(offset.y) > .4f) return false;
                offset.y = 0f;
                float distance = offset.magnitude;
                if (distance < .001f || distance > AssistRange) return false;
                float alignment = Vector3.Dot(hero.transform.forward, offset / distance);
                float score = alignment - .06f * distance;
                if (alignment < AssistAlignment || score <= best || !ClearPath(hero.transform, candidate.position)) return false;
                best = score;
                return true;
            }
            foreach (var npc in opponents)
            {
                if (!npc || npc.Player != hero || !npc.fighter ||
                    !npc.isActiveAndEnabled || !npc.CanSpar || !npc.fighter.IsWalking || npc.fighter.IsFallen) continue;
                if (Closer(npc.transform)) target = npc;
            }
            if (hero.Arena)
                foreach (var npc in hero.Arena.PracticeTargets)
                    if (npc && !npc.Dead && npc.gameObject.activeInHierarchy && Closer(npc.transform)) practice = npc;
            return practice ? null : target;
        }

        internal Vector3 PlayerApproach(WalkingPlayer hero, float fraction, float stride)
        {
            if (!isActiveAndEnabled || Player != hero || !CanSpar || !fighter.IsWalking || fighter.IsFallen)
                return Vector3.zero;
            return Approach(hero, transform, fraction, stride, Group != null);
        }

        internal static Vector3 Approach(WalkingPlayer hero, Transform target, float fraction, float stride, bool group = false)
        {
            var offset = target.position - hero.transform.position;
            if (Mathf.Abs(offset.y) > .4f) return Vector3.zero;
            offset.y = 0f;
            float distance = offset.magnitude;
            if (distance < .001f || distance > (group ? SparringGroup.SwitchRange : AssistRange)) return Vector3.zero;
            var direction = offset / distance;
            // Start closing during the turn when a group target was explicitly selected.
            if ((!group && Vector3.Dot(hero.transform.forward, direction) < AssistAlignment) ||
                Vector3.Dot(hero.GroundVelocity, direction) < -.01f ||
                !ClearPath(hero.transform, target.position)) return Vector3.zero;
            hero.transform.rotation = Quaternion.RotateTowards(hero.transform.rotation,
                Quaternion.LookRotation(direction), 65f * fraction);
            return direction * Mathf.Clamp(distance - StrikeDistance, 0f, stride * fraction);
        }

        internal void Advance(float dt)
        {
            var player = Player;
            if (!player || (fighter && (fighter.Fleeing || (fighter.passer != null && !Retaliating)))) return;
            if (dt <= 0f) return;
            var hero = player.transform;
            if (driver && driver.vehicle && Retaliating) wasDriving = true;
            if (!Retaliating || !CanSpar || !fighter.InGuard || fighter.Staggered || player.Staggered)
                shuffleLength = 0f;
            if (!CanSpar)
            {
                blockRemaining = 0f;
                consideredBlock = false;
                if (fighter.Blocking) fighter.HoldBlock(false);
                pursuitDelay = 0f;
                if (fighter.MovementAmount > 0f) fighter.MoveWithStick(Vector2.zero, Quaternion.identity, dt);
                return;
            }
            bool pursuingOnFoot = cityGopnik && Retaliating && !wasDriving;
            if (wasDriving)
            {
                // Rejoin the player after a long drive, reusing the same character.
                if (!placedResident && Vector3.Distance(transform.position, hero.position) > 15f && TryFindStart(hero, out var start))
                {
                    fighter.SetWalking(true, start);
                    transform.rotation = Facing(hero.position - start);
                }
                wasDriving = false;
            }

            cooldown -= dt;
            stepDelay -= dt;
            hesitation -= dt;
            blockRemaining -= dt;
            if (fighter.Blocking && blockRemaining <= 0f) fighter.HoldBlock(false);
            if (player.WindupRemaining <= 0f) consideredBlock = false;
            var delta = hero.position - transform.position;
            var flat = Vector3.ProjectOnPlane(delta, Vector3.up);
            float distance = flat.magnitude;
            if (distance >= EscapeDistance && !pursuingOnFoot)
            {
                if (Retaliating)
                {
                    Retaliating = false;
                    shuffleLength = 0f;
                    cooldown = stepDelay = pursuitDelay = hesitation = blockRemaining = 0f;
                    consideredBlock = lastWasKick = false;
                    if (fighter.Blocking) fighter.HoldBlock(false);
                    fighter.MoveWithStick(Vector2.zero, Quaternion.identity, dt);
                }
                return;
            }
            if (distance < .001f) return;
            // Before retaliation, preserve the normal first-swing assist outside the arena.
            if (!Retaliating && !arenaPlayer && !player.PointerGuard && player.InGuard && player.Opponent == this)
                hero.rotation = Quaternion.RotateTowards(hero.rotation, Quaternion.LookRotation(-flat), 720f * dt);
            // Keep player targeting available for the first swing, even before the fight.
            if (!Retaliating) return;
            bool closingIn = cityGopnik && distance > ContactRange;
            if (fighter.Staggered || (player.Staggered && !closingIn) || hesitation > 0f)
            {
                // Give either boxer space to recoil before closing the distance.
                pursuitDelay = player.MovementAmount > .01f ? PursuitDelay : 0f;
                fighter.MoveWithStick(Vector2.zero, Quaternion.identity, dt);
                return;
            }
            var group = Group;
            if (group != null && group.Lead != this)
            {
                shuffleLength = 0f;
                if (!closingIn && player.Opponent == this && (player.Attacking || player.HasQueuedStrike))
                {
                    Defend(player, flat, distance);
                    fighter.MoveWithStick(Vector2.zero, Quaternion.identity, dt);
                    return;
                }
                var flank = group.Flank(this);
                if (cityGopnik) flank = FreeFlank(hero.position, flank);
                MoveToFlank(flank, flat, dt);
                return;
            }
            if (shuffleLength > 0f)
            {
                if (distance <= ContactRange)
                {
                    AdvanceShuffle(flat, dt);
                    return;
                }
                shuffleLength = 0f;
            }
            if (Defend(player, flat, distance))
            {
                fighter.MoveWithStick(Vector2.zero, Quaternion.identity, dt);
                return;
            }
            // Keep short adjustments in guard. A chase breaks guard for a new opening strike.
            float chaseRange = group != null && fighter.InGuard ? 2.4f : ContactRange;
            bool run = distance > chaseRange || fighter.IsRunning;
            float range = !run && fighter.InGuard && stepDelay <= 0f ? GuardRange : OpeningRange;
            bool blocked = distance <= range + .04f && !ClearPath(hero, transform.position);
            bool approach = distance > range + .04f || blocked;
            // React once when the player leaves reach. A feint back into range
            // resets the timer, while a sustained chase continues without pauses.
            if (!approach) pursuitDelay = PursuitDelay;
            else if (pursuingOnFoot && distance > chaseRange) pursuitDelay = 0f;
            else if (pursuitDelay > 0f)
            {
                pursuitDelay = Mathf.Max(0f, pursuitDelay - dt);
                fighter.MoveWithStick(Vector2.zero, Quaternion.identity, dt);
                return;
            }
            var heading = flat / distance;
            float travel = distance - range;
            bool detour = false;
            if (approach)
            {
                bool crowded = cityGopnik && group != null && !blocked && distance <= ContactRange;
                var next = fighter.RouteStep(hero.position, hero, dt, crowded ? range : 0f);
                if (next == Vector3.zero)
                {
                    fighter.MoveWithStick(Vector2.zero, Quaternion.identity, dt);
                    return;
                }
                heading = next.normalized;
                detour = blocked || next != flat;
                if (detour) travel = next.magnitude;
            }
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(heading),
                fighter.turnSpeed * dt);
            float alignment = Vector3.Dot(transform.forward, heading);
            // At close range keep the guard pose and finish both footfalls before striking.
            if (approach && !run && !blocked && fighter.InGuard && alignment > .95f &&
                travel <= .34f && range == GuardRange)
            {
                if (fighter.Attacking)
                {
                    fighter.MoveWithStick(Vector2.zero, Quaternion.identity, dt);
                    return;
                }
                shuffleStart = transform.position;
                shuffleDirection = heading;
                shuffleLength = travel;
                shufflePhase = 0f;
                AdvanceShuffle(flat, dt);
                return;
            }
            float speed = run ? PursuitSpeed(detour) : fighter.walkSpeed;
            float step = approach && alignment > .6f ?
                Mathf.Clamp01(travel / (speed * dt)) : 0f;
            fighter.MoveWithStick(new Vector2(heading.x, heading.z) * step, Quaternion.identity, dt,
                runHeld: run, strafe: true, sprintSpeed: run ? speed : null);
            if (approach || alignment < .98f || Mathf.Abs(delta.y) > .32f || cooldown > 0f || fighter.Attacking) return;
            if (group != null && !group.CanAttack) return;

            bool opening = !fighter.InGuard;
            // The opening lunge closes the gap. Mix in kicks once in range.
            bool kick = !opening && !lastWasKick && Random.Range(0, 100) < KickPercent;
            fighter.Strike(kick ? StrikeKind.Kick : StrikeKind.Punch, opponentAttack: true);
            if (fighter.Attacking) group?.StartAttack();
            lastWasKick = kick;
            stepDelay = opening ? fighter.WindupRemaining + .25f : 0f;
            // Sample once per strike. Recovery must not swallow the random pause.
            cooldown = Mathf.Max(opening ? 1.17f : .84f, fighter.AttackRemaining);
            if (FightSettings.PauseSpread > 0f) cooldown += Random.Range(0f, FightSettings.PauseSpread);
        }

        // Keep normal strides around tight corners. Match a sprint on open ground.
        float PursuitSpeed(bool detour) => cityGopnik && !detour && Player.IsRunning
            ? Mathf.Max(fighter.runSpeed, Player.runSpeed) : fighter.runSpeed;

        // A route to an occupied slot can never finish. Try neighbouring slots
        // on the same ring, favouring a short approach over crossing the crowd.
        static readonly Collider[] flankHits = new Collider[8];

        Vector3 FreeFlank(Vector3 centre, Vector3 preferred)
        {
            var offset = preferred - centre;
            var best = preferred;
            float bestCost = float.PositiveInfinity;
            var controller = fighter.controller;
            float radius = controller.radius + controller.skinWidth + .08f;
            for (int i = 0; i < 12; i++)
            {
                var point = centre + Quaternion.AngleAxis(i * 30f, Vector3.up) * offset;
                float cost = (point - transform.position).sqrMagnitude + .25f * (point - preferred).sqrMagnitude;
                if (cost >= bestCost) continue;
                int count = Physics.OverlapCapsuleNonAlloc(point + Vector3.up * (radius + .16f),
                    point + Vector3.up * (controller.height - radius), radius, flankHits, ~0,
                    QueryTriggerInteraction.Ignore);
                bool occupied = count == flankHits.Length;
                for (int j = 0; j < count && !occupied; j++)
                    occupied = !flankHits[j].transform.IsChildOf(transform);
                if (occupied) continue;
                if (i == 0) return preferred;
                best = point;
                bestCost = cost;
            }
            return best;
        }

        void MoveToFlank(Vector3 destination, Vector3 toHero, float dt)
        {
            var step = fighter.RouteStep(destination, null, dt);
            float chaseRange = cityGopnik ? 2.4f : 3.5f;
            bool chase = toHero.sqrMagnitude > chaseRange * chaseRange && step.sqrMagnitude > .25f;
            var heading = chase ? step : toHero;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(heading),
                fighter.turnSpeed * dt);
            if (!chase) fighter.MaintainGuard();
            var direct = Vector3.ProjectOnPlane(destination - transform.position, Vector3.up);
            float speed = chase ? PursuitSpeed(step != direct) : fighter.walkSpeed;
            var move = step.sqrMagnitude < .01f ? Vector3.zero : Vector3.ClampMagnitude(step / (speed * dt), 1f);
            fighter.MoveWithStick(new Vector2(move.x, move.z), Quaternion.identity, dt, chase, strafe: true, sprintSpeed: chase ? speed : null);
        }

        void AdvanceShuffle(Vector3 flat, float dt)
        {
            fighter.MoveWithStick(Vector2.zero, Quaternion.identity, dt);
            float duration = Mathf.Lerp(.18f, .36f, shuffleLength / .34f);
            shufflePhase = Mathf.Min(1f, shufflePhase + dt / duration);
            float moved = Vector3.Dot(transform.position - shuffleStart, shuffleDirection);
            float goal = Mathf.SmoothStep(0f, shuffleLength, shufflePhase);
            float room = Vector3.Dot(flat, shuffleDirection) - GuardRange;
            float advance = Mathf.Max(0f, Mathf.Min(goal - moved, room));
            fighter.StepIn(shuffleDirection * advance, shuffleDirection * shuffleLength, shufflePhase);
            if (shufflePhase >= 1f) shuffleLength = 0f;
        }

        bool Defend(WalkingPlayer hero, Vector3 flat, float distance)
        {
            if (fighter.Blocking) return true;
            float windup = hero.WindupRemaining;
            if (consideredBlock || windup < .09f || fighter.Attacking ||
                distance > 1.15f || Vector3.Dot(transform.forward, flat) < .7f * distance ||
                Vector3.Dot(hero.transform.forward, -flat) < .8f * distance ||
                !ClearPath(hero.transform, transform.position)) return false;

            // Roll once per incoming swing, independent of the frame rate.
            consideredBlock = true;
            if (Random.Range(0, 100) >= BlockPercent) return false;
            fighter.HoldBlock(true);
            blockRemaining = windup + .27f;
            cooldown = Mathf.Max(cooldown, blockRemaining + .10f);
            return true;
        }

        void LateUpdate()
        {
            if (!SceneModeSwitch.IsPaused) React();
            if (fighter && fighter.DrawingStrike && fighter.IsWalking && !fighter.IsFallen && CanSpar)
            {
                outline ??= new WindupOutline(fighter.animator);
                outline.Show(Camera.main);
            }
            else outline?.Hide();
        }

        internal void React()
        {
            if (!CanSpar) return;
            var hero = Player;
            bool close = InReach(hero, transform);
            // A long frame may contain both contacts. The earlier hit interrupts the
            // other swing. An exact tie goes to the player.
            var onHero = close ? Contact(fighter, hero) : null;
            var target = hero.FacingOpponent ? hero.Opponent : hero.ApproachTarget;
            var onFighter = close && (target ? target == this : !hero.PracticeTarget) ? Contact(hero, fighter) : null;
            if (onHero.HasValue && (!onFighter.HasValue || fighter.ContactAge > hero.ContactAge))
                Hit(hero, fighter, onHero.Value);
            else if (onFighter.HasValue)
                Hit(fighter, hero, onFighter.Value);
        }

        internal static bool InReach(WalkingPlayer hero, Transform target) =>
            (hero.transform.position - target.position).sqrMagnitude < ContactRange * ContactRange &&
            ClearPath(hero.transform, target.position);

        static Vector3? Contact(WalkingPlayer attacker, WalkingPlayer receiver)
        {
            bool blocked = attacker.ContactBone ? receiver.BlockingAt(attacker.ContactAge) : receiver.Blocking;
            return Contact(attacker, receiver.transform, receiver.animator, blocked);
        }

        internal static Vector3? Contact(WalkingPlayer attacker, Transform receiver, Animator rig, bool blocked)
        {
            if (!attacker.InGuard || attacker.Blocking || !rig || !rig.isHuman) return null;
            var head = rig.GetBoneTransform(HumanBodyBones.Head).position + Vector3.up * .04f;
            if (blocked) head += receiver.forward * .14f;
            var toward = Vector3.ProjectOnPlane(head - attacker.transform.position, Vector3.up).normalized;
            if (Vector3.Dot(attacker.transform.forward, toward) < .9f) return null;
            var chest = rig.GetBoneTransform(HumanBodyBones.Chest).position;
            attacker.AimStrike(head, chest + Vector3.up * .025f, blocked);
            var contact = attacker.ContactBone;
            if (!contact) return null;

            // A duck or a shorter reach can turn a high straight into a body shot.
            var axis = head - chest;
            float height = Mathf.Clamp01(Vector3.Dot(contact.position - chest, axis) / axis.sqrMagnitude);
            var target = chest + axis * height;
            float radius = Mathf.Lerp(.24f, .21f, height);
            if ((target - contact.position).sqrMagnitude > radius * radius ||
                !ClearPath(receiver, attacker.transform.position, target.y - receiver.position.y))
                return null;
            return contact.position;
        }

        void Hit(WalkingPlayer receiver, WalkingPlayer attacker, Vector3 point)
        {
            effects ??= new StrikeEffects(fighter);
            var direction = attacker.transform.forward;
            if (receiver.BlockingAt(attacker.ContactAge))
            {
                receiver.AbsorbPunch(direction);
                if (attacker == fighter)
                {
                    point = receiver.GuardPoint;
                    fighter.RecoilFromBlock(point);
                    hesitation = Mathf.Max(0f, FightSettings.BlockHesitation - attacker.ContactAge);
                    Group?.AllowCounter(hesitation);
                    cooldown = Mathf.Max(hesitation, cooldown + FightSettings.BlockHesitation);
                }
                effects.PlayBlockImpact(point);
                return;
            }
            bool headHit = HeroPunch.IsHeadHit(receiver.animator.GetBoneTransform(HumanBodyBones.Head).position, point);
            bool headKick = headHit && attacker.IsKicking;
            effects.PlayImpact(headHit, point);
            bool jab = attacker == fighter && Retaliating &&
                fighter.ContactBone == fighter.animator.GetBoneTransform(HumanBodyBones.LeftMiddleProximal) &&
                TryGetComponent<GopnikResident>(out _) && Random.Range(0, 100) < DoublePercent;
            // Alert friends before a first-hit knockdown selects the next opponent.
            if (receiver == fighter)
            {
                if (Gathering) Gathering.JoinFight(this);
                residents?.Alert(this);
            }
            receiver.TakePunch(attacker, point, jab);
            if (jab && !receiver.IsFallen)
            {
                fighter.QueueRight();
                cooldown += HeroPunch.DoubleInterval;
            }
            if (receiver == fighter && !receiver.IsFallen)
            {
                Retaliating = true;
                if (!attacker.FacingOpponent) attacker.Opponent = this;
            }
            if (receiver.IsFallen) cooldown = .65f;
            effects.EmitBlood(point, direction, headKick, BloodPercent);
        }

        void OnDestroy()
        {
            opponents.Remove(this);
            effects?.Dispose();
        }

        internal sealed class StrikeEffects
        {
            readonly WalkingPlayer fighter;
            int hitsWithoutBlood;
            AudioSource impactAudio;
            AudioClip[] headImpacts, bodyImpacts;
            AudioClip blockImpact;
            internal BoxingBlood Blood { get; private set; }

            internal StrikeEffects(WalkingPlayer fighter) => this.fighter = fighter;

            internal void EmitBlood(Vector3 point, Vector3 direction, bool headKick, int percent = DefaultBloodPercent)
            {
                if (!headKick && ++hitsWithoutBlood < 3 && Random.Range(0, 100) >= percent) return;
                hitsWithoutBlood = 0;
                if (!Blood)
                {
                    var pool = new GameObject("Спарринг · капли и пятна");
                    UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(pool, fighter.gameObject.scene);
                    Blood = pool.AddComponent<BoxingBlood>();
                    Blood.Footprints = fighter.GetComponent<SnowFootprints>();
                }
                Blood.Emit(point, direction, headKick);
            }

            void PrepareImpactAudio(Vector3 point)
            {
                if (!impactAudio) impactAudio = fighter.CreateStrikeSource("Strike impact", .35f);
                impactAudio.transform.position = point;
                if (headImpacts != null) return;
                headImpacts = Resources.LoadAll<AudioClip>("BoxingHits/Head");
                bodyImpacts = Resources.LoadAll<AudioClip>("BoxingHits/Body");
                blockImpact = Resources.Load<AudioClip>("BoxingHits/Block");
            }

            internal void PlayBlockImpact(Vector3 point)
            {
                PrepareImpactAudio(point);
                if (!blockImpact) return;
                impactAudio.pitch = 1f;
                impactAudio.PlayOneShotOutside(blockImpact);
            }

            internal void PlayImpact(bool headHit, Vector3 point)
            {
                PrepareImpactAudio(point);
                var clips = headHit ? headImpacts : bodyImpacts;
                if (clips.Length == 0) return;
                impactAudio.pitch = headHit ? 1f : .88f;
                impactAudio.PlayOneShotOutside(clips[Random.Range(0, clips.Length)], headHit ? .4f : 1f);
            }

            internal void Dispose()
            {
                if (!Blood) return;
                if (Application.isPlaying) Destroy(Blood.gameObject);
                else DestroyImmediate(Blood.gameObject);
            }
        }
    }
}
