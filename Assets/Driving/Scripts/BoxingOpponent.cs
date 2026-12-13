using UnityEngine;

namespace Driving
{
    // Read both poses after WalkingPlayer has applied its boxing animation.
    [DefaultExecutionOrder(100)]
    public sealed class BoxingOpponent : MonoBehaviour
    {
        const float ContactRange = 1.35f, OpeningRange = .86f, GuardRange = .655f;
        const float PursuitDelay = .28f;
        VehicleInput driver;
        WalkingPlayer fighter;
        float cooldown, stepDelay, pursuitDelay, side;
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
            npc.driver = driver;
            npc.fighter = root.GetComponent<WalkingPlayer>();
            npc.fighter.SetWalking(true, start);
            driver.walker.Opponent = npc;
            return npc;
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

        internal bool CanSpar => driver && !driver.vehicle && !driver.IsTransitioning && driver.walker &&
            driver.walker.IsWalking && !driver.walker.ControlsLocked && !fighter.ControlsLocked;

        void OnEnable()
        {
            // Reattach to an ongoing fight when Unity reloads the scripts.
            if (driver && driver.walker) driver.walker.Opponent = this;
        }

        internal void Advance(float dt)
        {
            if (!driver || !driver.walker) return;
            if (dt <= 0f) return;
            var hero = driver.walker.transform;
            if (driver.vehicle && Retaliating) wasDriving = true;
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
                if (Vector3.Distance(transform.position, hero.position) > 15f && TryFindStart(hero, out var start))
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
            if (driver.walker.WindupRemaining <= 0f) consideredBlock = false;
            var delta = hero.position - transform.position;
            var flat = Vector3.ProjectOnPlane(delta, Vector3.up);
            float distance = flat.magnitude;
            if (distance < .001f) return;
            // Facing continues during recoil, a block and the delay before pursuit.
            if (driver.walker.InGuard)
                hero.rotation = Quaternion.RotateTowards(hero.rotation, Quaternion.LookRotation(-flat), 720f * dt);
            // Keep player targeting available for the first swing, even before the fight.
            if (!Retaliating) return;
            if (fighter.Staggered || driver.walker.Staggered)
            {
                // Give either boxer space to recoil before closing the distance.
                pursuitDelay = driver.walker.MovementAmount > .01f ? PursuitDelay : 0f;
                fighter.MoveWithStick(Vector2.zero, Quaternion.identity, dt);
                return;
            }
            if (Defend(driver.walker, flat, distance))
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
            if (approach) heading = Steer(heading, distance, hero);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(heading),
                fighter.turnSpeed * dt);
            float alignment = Vector3.Dot(transform.forward, heading);
            float speed = run ? fighter.runSpeed : fighter.walkSpeed;
            float step = approach && alignment > .6f ?
                (blocked ? 1f : Mathf.Clamp01((distance - range) / (speed * dt))) : 0f;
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

        Vector3 Steer(Vector3 heading, float distance, Transform hero)
        {
            // Keep the chosen side while walking around a car or another pedestrian.
            if (!Physics.SphereCast(transform.position + Vector3.up * .83f, .24f, heading, out var hit,
                    Mathf.Min(distance, .68f), ~0, QueryTriggerInteraction.Ignore) || hit.transform.IsChildOf(hero))
            {
                side = 0f;
                return heading;
            }
            var tangent = Vector3.Cross(Vector3.up, hit.normal).normalized;
            if (tangent == Vector3.zero) return heading;
            if (side == 0f) side = Mathf.Sign(Vector3.Dot(heading, tangent));
            return tangent * side;
        }

        void LateUpdate()
        {
            if (!SceneModeSwitch.IsPaused) React();
        }

        internal void React()
        {
            if (!CanSpar) return;
            var hero = driver.walker;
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
                PlayBlockImpact();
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

        void PrepareImpactAudio()
        {
            if (impactAudio) return;
            impactAudio = gameObject.AddComponent<AudioSource>();
            impactAudio.playOnAwake = false;
            headImpacts = Resources.LoadAll<AudioClip>("BoxingHits/Head");
            bodyImpacts = Resources.LoadAll<AudioClip>("BoxingHits/Body");
            blockImpact = Resources.Load<AudioClip>("BoxingHits/Block");
        }

        void PlayBlockImpact()
        {
            PrepareImpactAudio();
            if (!blockImpact) return;
            impactAudio.pitch = 1f;
            impactAudio.PlayOneShot(blockImpact);
        }

        void PlayImpact(WalkingPlayer receiver, Vector3 point)
        {
            PrepareImpactAudio();
            var head = receiver.animator.GetBoneTransform(HumanBodyBones.Head).position;
            bool headHit = HeroPunch.IsHeadHit(head, point);
            var clips = headHit ? headImpacts : bodyImpacts;
            if (clips.Length == 0) return;
            impactAudio.pitch = headHit ? 1f : .88f;
            impactAudio.PlayOneShot(clips[Random.Range(0, clips.Length)]);
        }

        void OnDestroy()
        {
            if (!Blood) return;
            if (Application.isPlaying) Destroy(Blood.gameObject);
            else DestroyImmediate(Blood.gameObject);
        }
    }
}
