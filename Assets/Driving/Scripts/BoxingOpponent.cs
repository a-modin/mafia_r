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
        static readonly List<BoxingOpponent> opponents = new();
        [Tooltip("A placed resident stays at their entrance until provoked and never teleports after a drive.")]
        public bool placedResident;
        VehicleInput driver;
        WalkingPlayer fighter, arenaPlayer;
        WalkingPlayer Player => driver ? driver.walker : arenaPlayer;
        float cooldown, stepDelay, pursuitDelay;
        internal int KickPercent = 25, BlockPercent = 30, BloodPercent = 55;
        internal bool Retaliating;
        int hitsWithoutBlood;
        bool wasDriving, lastWasKick, consideredBlock;
        float blockRemaining;
        internal BoxingBlood Blood { get; private set; }
        AudioSource impactAudio;
        AudioClip[] headImpacts, bodyImpacts;
        AudioClip blockImpact;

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
            driver.walker.Opponent = npc;
            return npc;
        }

        internal static BoxingOpponent SpawnInArena(WalkingPlayer player, BoxingOpponent prefab)
        {
            var hero = player.transform;
            if (!TryFindStart(hero, out var start)) return null;
            var npc = Instantiate(prefab, start, Facing(hero.position - start), hero.parent);
            npc.name = "Гопник · спарринг";
            npc.GetComponent<GopnikResident>().enabled = false;
            npc.arenaPlayer = player;
            npc.fighter = npc.GetComponent<WalkingPlayer>();
            npc.fighter.controller.minMoveDistance = 0f;
            npc.fighter.SetWalking(true, start);
            npc.Retaliating = true;
            npc.pursuitDelay = 1f;
            return npc;
        }

        internal void Bind(VehicleInput owner)
        {
            driver = owner;
            fighter = GetComponent<WalkingPlayer>();
            if (!opponents.Contains(this)) opponents.Add(this);
        }

        internal static BoxingOpponent Nearest(VehicleInput owner)
        {
            BoxingOpponent nearest = null;
            float best = float.PositiveInfinity;
            if (!owner.walker) return null;
            foreach (var npc in opponents)
            {
                if (!npc || npc.driver != owner) continue;
                float distance = (npc.transform.position - owner.walker.transform.position).sqrMagnitude;
                if (distance >= best) continue;
                best = distance;
                nearest = npc;
            }
            return nearest;
        }

        static Quaternion Facing(Vector3 delta) => Quaternion.LookRotation(Vector3.ProjectOnPlane(delta, Vector3.up));

        static bool TryFindStart(Transform hero, out Vector3 start)
        {
            // Prefer the player's field of view. Check the ground before placing the capsule.
            for (int i = 0; i < 16; i++)
            {
                var direction = Quaternion.AngleAxis((i % 8) * 45f, Vector3.up) * hero.forward;
                var point = hero.position + direction * (i < 8 ? 2.8f : 1.65f);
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
            if (!SceneModeSwitch.IsPaused) Advance(Time.deltaTime);
        }

        internal bool CanSpar => (arenaPlayer || (driver && !driver.vehicle && !driver.IsTransitioning)) &&
            Player && Player.IsWalking && !Player.ControlsLocked && !fighter.ControlsLocked;

        void OnEnable()
        {
            if (!opponents.Contains(this)) opponents.Add(this);
            // Reattach to an ongoing fight when Unity reloads the scripts.
            if (driver && driver.walker) driver.walker.Opponent = this;
        }

        void OnDisable() => opponents.Remove(this);

        internal void Advance(float dt)
        {
            var player = Player;
            if (!player) return;
            if (dt <= 0f) return;
            var hero = player.transform;
            if (driver && driver.vehicle && Retaliating) wasDriving = true;
            if (!CanSpar)
            {
                blockRemaining = 0f;
                consideredBlock = false;
                if (fighter.Blocking) fighter.HoldBlock(false);
                pursuitDelay = 0f;
                if (fighter.MovementAmount > 0f) fighter.MoveWithStick(Vector2.zero, Quaternion.identity, dt);
                return;
            }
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
            blockRemaining -= dt;
            if (fighter.Blocking && blockRemaining <= 0f) fighter.HoldBlock(false);
            if (player.WindupRemaining <= 0f) consideredBlock = false;
            var delta = hero.position - transform.position;
            var flat = Vector3.ProjectOnPlane(delta, Vector3.up);
            float distance = flat.magnitude;
            if (distance < .001f) return;
            // Facing continues during recoil, a block and the delay before pursuit.
            if (!arenaPlayer && player.InGuard && player.Opponent == this)
                hero.rotation = Quaternion.RotateTowards(hero.rotation, Quaternion.LookRotation(-flat), 720f * dt);
            // Keep player targeting available for the first swing, even before the fight.
            if (!Retaliating) return;
            if (fighter.Staggered || player.Staggered)
            {
                // Give either boxer space to recoil before closing the distance.
                pursuitDelay = player.MovementAmount > .01f ? PursuitDelay : 0f;
                fighter.MoveWithStick(Vector2.zero, Quaternion.identity, dt);
                return;
            }
            if (Defend(player, flat, distance))
            {
                fighter.MoveWithStick(Vector2.zero, Quaternion.identity, dt);
                return;
            }
            // Keep short adjustments in guard. A chase breaks guard for a new opening strike.
            bool run = distance > ContactRange || fighter.IsRunning;
            float range = !run && fighter.InGuard && stepDelay <= 0f ? GuardRange : OpeningRange;
            bool blocked = distance <= range + .04f && !ClearPath(hero, transform.position);
            bool approach = distance > range + .04f || blocked;
            // React once when the player leaves reach. A feint back into range
            // resets the timer, while a sustained chase continues without pauses.
            if (!approach) pursuitDelay = PursuitDelay;
            else if (pursuitDelay > 0f)
            {
                pursuitDelay = Mathf.Max(0f, pursuitDelay - dt);
                fighter.MoveWithStick(Vector2.zero, Quaternion.identity, dt);
                return;
            }
            var heading = flat / distance;
            float travel = distance - range;
            if (approach)
            {
                var next = fighter.RouteStep(hero.position, hero, dt);
                if (next == Vector3.zero)
                {
                    fighter.MoveWithStick(Vector2.zero, Quaternion.identity, dt);
                    return;
                }
                heading = next.normalized;
                if (blocked || next != flat) travel = next.magnitude;
            }
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(heading),
                fighter.turnSpeed * dt);
            float alignment = Vector3.Dot(transform.forward, heading);
            float speed = run ? fighter.runSpeed : fighter.walkSpeed;
            float step = approach && alignment > .6f ?
                Mathf.Clamp01(travel / (speed * dt)) : 0f;
            fighter.MoveWithStick(new Vector2(heading.x, heading.z) * step, Quaternion.identity, dt,
                runHeld: run, strafe: true);
            if (approach || alignment < .98f || Mathf.Abs(delta.y) > .32f || cooldown > 0f) return;

            bool opening = !fighter.InGuard;
            // The opening lunge closes the gap. Mix in kicks once in range.
            bool kick = !opening && !lastWasKick && Random.Range(0, 100) < KickPercent;
            fighter.Strike(kick ? StrikeKind.Kick : StrikeKind.Punch);
            lastWasKick = kick;
            stepDelay = opening ? .68f : 0f;
            cooldown = opening ? 1.17f : .84f;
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
        }

        internal void React()
        {
            if (!CanSpar) return;
            var hero = Player;
            bool close = (hero.transform.position - transform.position).sqrMagnitude < ContactRange * ContactRange &&
                         ClearPath(hero.transform, transform.position);
            // A long frame may contain both contacts. The earlier hit interrupts the
            // other swing. An exact tie goes to the player.
            var onHero = close ? Contact(fighter, hero) : null;
            var onFighter = close ? Contact(hero, fighter) : null;
            if (onHero.HasValue && (!onFighter.HasValue || fighter.ContactAge > hero.ContactAge))
                Hit(hero, fighter, onHero.Value);
            else if (onFighter.HasValue)
                Hit(fighter, hero, onFighter.Value);
        }

        static Vector3? Contact(WalkingPlayer attacker, WalkingPlayer receiver)
        {
            var rig = receiver.animator;
            if (!attacker.InGuard || attacker.Blocking || !rig || !rig.isHuman) return null;
            var head = rig.GetBoneTransform(HumanBodyBones.Head).position + Vector3.up * .04f;
            if (receiver.Blocking) head += receiver.transform.forward * .14f;
            var toward = Vector3.ProjectOnPlane(head - attacker.transform.position, Vector3.up).normalized;
            if (Vector3.Dot(attacker.transform.forward, toward) < .9f) return null;
            var chest = rig.GetBoneTransform(HumanBodyBones.Chest).position;
            attacker.AimStrike(head, chest + Vector3.up * .025f, receiver.Blocking);
            var contact = attacker.ContactBone;
            if (!contact) return null;

            // A duck or a shorter reach can turn a high straight into a body shot.
            var axis = head - chest;
            float height = Mathf.Clamp01(Vector3.Dot(contact.position - chest, axis) / axis.sqrMagnitude);
            var target = chest + axis * height;
            float radius = Mathf.Lerp(.24f, .21f, height);
            if ((target - contact.position).sqrMagnitude > radius * radius ||
                !ClearPath(receiver.transform, attacker.transform.position, target.y - receiver.transform.position.y))
                return null;
            return contact.position;
        }

        void Hit(WalkingPlayer receiver, WalkingPlayer attacker, Vector3 point)
        {
            var direction = attacker.transform.forward;
            if (receiver.Blocking)
            {
                PlayBlockImpact(point);
                receiver.AbsorbPunch(direction);
                return;
            }
            PlayImpact(receiver, point);
            receiver.TakePunch(attacker, point);
            if (receiver == fighter) Retaliating = true;
            if (receiver.IsFallen) cooldown = .65f;
            if (++hitsWithoutBlood < 3 && Random.Range(0, 100) >= BloodPercent) return;
            hitsWithoutBlood = 0;
            if (!Blood)
            {
                var pool = new GameObject("Спарринг · капли и пятна");
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(pool, gameObject.scene);
                Blood = pool.AddComponent<BoxingBlood>();
            }
            Blood.Emit(point, direction);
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

        void PlayBlockImpact(Vector3 point)
        {
            PrepareImpactAudio(point);
            if (!blockImpact) return;
            impactAudio.pitch = 1f;
            impactAudio.PlayOneShot(blockImpact);
        }

        void PlayImpact(WalkingPlayer receiver, Vector3 point)
        {
            PrepareImpactAudio(point);
            var head = receiver.animator.GetBoneTransform(HumanBodyBones.Head).position;
            bool headHit = HeroPunch.IsHeadHit(head, point);
            var clips = headHit ? headImpacts : bodyImpacts;
            if (clips.Length == 0) return;
            impactAudio.pitch = headHit ? 1f : .88f;
            impactAudio.PlayOneShot(clips[Random.Range(0, clips.Length)], headHit ? .4f : 1f);
        }

        void OnDestroy()
        {
            opponents.Remove(this);
            if (!Blood) return;
            if (Application.isPlaying) Destroy(Blood.gameObject);
            else DestroyImmediate(Blood.gameObject);
        }
    }
}
