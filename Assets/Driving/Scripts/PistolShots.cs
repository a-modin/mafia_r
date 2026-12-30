using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    internal sealed class PistolShots
    {
        const float Speed = 86f, Range = 150f;
        const float TrailLength = 5f, FadeDuration = .2f;
        readonly PistolAim pistol;
        readonly Transform parent;
        readonly Material material;
        readonly AudioSource sound, reload;
        readonly AudioClip remove, insert;
        internal readonly PistolAmmo Ammo;
        readonly Transform listener;
        readonly AudioLowPassFilter lowPass;
        readonly AudioReverbFilter reverb;
        readonly PistolCasings casings;
        readonly PistolFlash flash;
        readonly ParticleSystem smoke;
        readonly BulletMarks marks;
        readonly BulletBones bones = new();
        readonly List<Round> rounds = new();
        internal BoxingBlood Blood { get; private set; }
        internal ShotReaction LastHit { get; private set; }
        internal float LastHitTime { get; private set; }

        sealed class Round
        {
            public readonly HashSet<Transform> panes = new();
            public readonly HashSet<Component> struckPeople = new();
            public readonly List<Vector3> bends = new(20);
            public LineRenderer trail;
            public Vector3 position, velocity;
            public double nextImpactAt;
            public float distance, linger;
            public int seed;
            public Passage passage;
            public ExitFlight flight;

            public float ImpactDelay()
            {
                double now = AudioSettings.dspTime;
                float delay = Mathf.Max(0f, (float)(nextImpactAt - now));
                nextImpactAt = now + delay + .035;
                return delay;
            }

            public void MoveTo(Vector3 point)
            {
                distance += Vector3.Distance(position, point);
                position = point;
            }

            // Trim by distance along the actual path. Never join the muzzle
            // directly to a point on the far side of a bend.
            public void DrawTrail()
            {
                float remaining = TrailLength;
                var end = position;
                for (int i = bends.Count - 1; i >= 0; i--)
                {
                    float span = Vector3.Distance(end, bends[i]);
                    if (span >= remaining)
                    {
                        bends[i] = Vector3.MoveTowards(end, bends[i], remaining);
                        if (i > 0) bends.RemoveRange(0, i);
                        break;
                    }
                    remaining -= span;
                    end = bends[i];
                }
                int count = bends.Count;
                if (count > 1 && bends[^1] == position) count--;
                trail.positionCount = count + 1;
                for (int i = 0; i < count; i++) trail.SetPosition(i, bends[i]);
                trail.SetPosition(count, position);
            }
        }

        // Entry and exit are sampled from one pose. A slow-motion frame may
        // finish anywhere between them.
        struct Passage
        {
            public BulletTrace.Contact contact;
            public ShotReaction patient;
            public float duration, elapsed, exitSpeed, fraction;
            public Vector3 end;
        }

        internal struct ExitFlight
        {
            public Vector3 direction;
            public float age;
            float yaw, rotationRate;

            // These are visual/gameplay parameters for the stylised muzzle
            // speed. Soft-tissue simulant studies support variability with
            // path length, not one universal deflection angle or yaw state.
            internal static ExitFlight Sample(Vector3 incoming, Vector3 normal, float depth, System.Random random)
            {
                float path = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.05f, .27f, depth));
                float azimuth = (float)random.NextDouble() * 360f;
                var side = Vector3.Cross(incoming, Mathf.Abs(incoming.y) < .95f ? Vector3.up : Vector3.right).normalized;
                side = Quaternion.AngleAxis(azimuth, incoming) * side;
                float angle = Mathf.Lerp(.15f, 7f, path) * Mathf.Sqrt((float)random.NextDouble());
                var outgoing = incoming + side * Mathf.Tan(angle * Mathf.Deg2Rad);
                // At a grazing exit the sampled direction must still point out.
                float outward = Vector3.Dot(outgoing, normal);
                if (outward < .001f) outgoing += normal * (.001f - outward);
                bool tumbling = random.NextDouble() < .55f * path;
                return new ExitFlight {
                    direction = outgoing.normalized,
                    yaw = path * Mathf.Lerp(.12f, 1.1f, (float)random.NextDouble()),
                    rotationRate = tumbling ? Mathf.Lerp(35f, 95f, (float)random.NextDouble()) : 0f
                };
            }

            // Orientation affects the area exposed to air, independently of
            // the direction of travel. Stable rounds have a damped wobble.
            internal float Broadside(float t)
            {
                float angle = rotationRate > 0f ? yaw + rotationRate * t :
                    yaw * Mathf.Exp(-4f * t) * Mathf.Cos(32f * t);
                float sine = Mathf.Sin(angle);
                return sine * sine;
            }
        }

        internal PistolShots(Transform parent, PistolAim pistol, Material material, AudioClip shot, Transform listener,
            int spareMagazines, AudioClip magazineSound, AudioClip releaseSound)
        {
            this.parent = parent;
            casings = new PistolCasings(parent, pistol);
            this.pistol = pistol;
            marks = new BulletMarks(pistol.Trace);
            marks.PrepareImpacts();
            flash = new PistolFlash(pistol.Weapon.Find("Muzzle"));
            this.material = material;
            this.listener = listener;
            Ammo = new PistolAmmo(spareMagazines);
            pistol.BindReload(Ammo, parent);
            smoke = CreateSmoke(parent);
            var handling = new GameObject("Перезарядка ТТ");
            handling.transform.SetParent(parent, false);
            reload = handling.AddComponent<AudioSource>();
            reload.playOnAwake = false;
            reload.spatialBlend = 1f;
            reload.dopplerLevel = 0f;
            reload.minDistance = 6f;
            const float handlingRange = 55f;
            reload.maxDistance = handlingRange;
            reload.rolloffMode = AudioRolloffMode.Custom;
            // Distances are normalized to maxDistance. Keep the mechanism faint at full zoom-out.
            reload.SetCustomCurve(AudioSourceCurveType.CustomRolloff, new AnimationCurve(
                new Keyframe(0f, 1f), new Keyframe(reload.minDistance / handlingRange, 1f),
                new Keyframe(23f / handlingRange, .35f, -1.5f, -1.5f),
                new Keyframe(45f / handlingRange, .05f, -.4f, -.4f), new Keyframe(1f, 0f)));
            GameAudio.Route(reload, SoundGroup.Combat);
            // The original recording contains two actions separated by silence.
            AudioClip Segment(string name, float start, float end)
            {
                int offset = Mathf.RoundToInt(start * magazineSound.frequency);
                int count = Mathf.RoundToInt(end * magazineSound.frequency) - offset;
                var data = new float[count * magazineSound.channels];
                magazineSound.GetData(data, offset);
                var clip = AudioClip.Create(name, count, magazineSound.channels, magazineSound.frequency, false);
                clip.SetData(data, 0);
                return clip;
            }
            remove = Segment("TT remove", 0f, .32f);
            insert = Segment("TT insert", .45f, magazineSound.length);
            Ammo.Removed += () => reload.PlayOneShotOutside(remove, .8f);
            Ammo.MagazineSound += () => reload.PlayOneShotOutside(insert, .8f);
            Ammo.ReleaseSound += () => reload.PlayOneShotOutside(releaseSound, .55f);

            var emitter = new GameObject("Выстрел ТТ");
            emitter.transform.SetParent(parent, false);
            sound = emitter.AddComponent<AudioSource>();
            GameAudio.Route(sound, SoundGroup.Combat);
            sound.clip = shot;
            sound.playOnAwake = false;
            sound.spatialBlend = 1f;
            sound.dopplerLevel = 0f;
            // Keep about a third of the direct sound at the widest normal zoom (45 m).
            sound.rolloffMode = AudioRolloffMode.Linear;
            sound.minDistance = 6f;
            sound.maxDistance = 65f;

            lowPass = emitter.AddComponent<AudioLowPassFilter>();
            lowPass.lowpassResonanceQ = .707f;
            reverb = emitter.AddComponent<AudioReverbFilter>();
            reverb.reverbPreset = AudioReverbPreset.User;
            reverb.dryLevel = 0f;
            reverb.roomHF = -1000f;
            reverb.reflectionsLevel = -600f;
            reverb.reflectionsDelay = .035f;
            reverb.reverbLevel = -350f;
            reverb.reverbDelay = .025f;
            reverb.decayTime = .55f;
            reverb.decayHFRatio = .55f;
        }

        void UpdateShotTone()
        {
            float distance = Vector3.Distance(listener.position, sound.transform.position);
            float far = Mathf.InverseLerp(sound.minDistance, 45f, distance);
            // Logarithmic sweep from 20 kHz to 2.5 kHz, with more audible reflections.
            lowPass.cutoffFrequency = 20000f * Mathf.Pow(.125f, far);
            reverb.room = Mathf.Lerp(-3500f, -900f, far);
        }

        internal void Dispose()
        {
            Object.Destroy(remove);
            Object.Destroy(insert);
            if (Blood) Object.Destroy(Blood.gameObject);
            pistol.Trace.Dispose();
            marks.Dispose();
            flash.Dispose();
            casings.Dispose();
            pistol.Reload.Dispose();
        }

        static ParticleSystem CreateSmoke(Transform parent)
        {
            var mist = new GameObject("Дымок ТТ").AddComponent<ParticleSystem>();
            mist.transform.SetParent(parent, false);
            mist.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = mist.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 24;
            main.startLifetime = new ParticleSystem.MinMaxCurve(.86f, 1.06f);
            main.startSize = new ParticleSystem.MinMaxCurve(.18f, .26f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, 2f * Mathf.PI);
            main.startColor = new Color(.8f, .82f, .85f);
            main.gravityModifier = -.018f;
            var emission = mist.emission;
            emission.enabled = false;
            var size = mist.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, .28f, 1, 1.7f));
            var fade = mist.colorOverLifetime;
            fade.enabled = true;
            var opacity = new Gradient();
            opacity.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(.055f, .12f),
                        new GradientAlphaKey(.032f, .48f), new GradientAlphaKey(0, 1) });
            fade.color = opacity;
            var renderer = mist.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = Resources.Load<Material>("ColdBreath");
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            mist.Play();
            return mist;
        }

        Round CreateRound()
        {
            var trail = new GameObject("Пуля").AddComponent<LineRenderer>();
            trail.transform.SetParent(parent, false);
            trail.sharedMaterial = material;
            trail.useWorldSpace = true;
            trail.positionCount = 2;
            trail.numCapVertices = 4;
            trail.startWidth = .012f;
            trail.endWidth = .021f;
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var round = new Round { trail = trail };
            rounds.Add(round);
            return round;
        }

        static void SetOpacity(LineRenderer trail, float opacity)
        {
            trail.startColor = new Color(.78f, .84f, .9f, .025f * opacity);
            trail.endColor = new Color(.91f, .95f, 1f, .28f * opacity);
        }

        internal void InterruptReload()
        {
            Ammo.Interrupt();
            pistol.Reload.Cancel();
            if (reload) reload.Stop();
        }

        internal void Fire()
        {
            if (!pistol.ReadyToAim || !Ammo.TryFire()) return;
            pistol.AlignCloseShot();
            var round = rounds.Find(r => !r.trail.enabled) ?? CreateRound();
            var origin = pistol.Muzzle;
            round.panes.Clear();
            round.struckPeople.Clear();
            round.position = origin;
            var direction = pistol.ShotDirection;
            round.velocity = direction * Speed;
            round.passage = default;
            round.flight = default;
            round.bends.Clear();
            round.bends.Add(origin);
            // Isolate this round from random draws by blood, audio and sparks.
            round.seed = Random.Range(0, int.MaxValue);
            flash.Ignite();
            // The puff stays in the air as the pistol recoils or the player turns.
            for (int i = 0; i < 4; i++)
            {
                var puff = new ParticleSystem.EmitParams
                {
                    position = origin + direction * (.012f + i * .018f),
                    velocity = direction * (.07f + .085f * i) + Vector3.up * (.15f - .023f * i)
                };
                smoke.Emit(puff, 1);
            }
            pistol.Recoil();
            casings.Eject();
            round.distance = round.linger = 0f;
            var trail = round.trail;
            trail.positionCount = 2;
            trail.enabled = true;
            SetOpacity(trail, 1f);
            trail.SetPosition(0, origin);
            trail.SetPosition(1, origin + direction * .16f);
            sound.transform.position = origin;
            UpdateShotTone();
            round.nextImpactAt = AudioSettings.dspTime + .105;
            sound.PlayOneShotOutside(sound.clip, .35f);

            // The extended arm can put the muzzle inside or beyond nearby cover.
            var reach = origin - pistol.Pivot;
            var arm = new Ray(pistol.Pivot, reach);
            foreach (var hit in pistol.Trace.Sweep(arm, reach.magnitude, pistol.Shooter))
            {
                if (round.panes.Contains(hit.Target)) continue;
                if (hit.skin)
                {
                    round.position = hit.hit.point;
                    round.bends[0] = round.position;
                    round.velocity = arm.direction * round.velocity.magnitude;
                    Enter(round, hit);
                }
                else if (!HitObject(round, hit, arm.direction)) continue;
                trail.SetPosition(0, round.position - arm.direction * .12f);
                trail.SetPosition(1, round.position);
                break;
            }
        }

        internal void Advance(float dt)
        {
            if (dt <= 0f) return;
            if (sound.isPlaying) UpdateShotTone();
            if (Ammo.Reloading || reload.isPlaying) reload.transform.position = pistol.Weapon.position;
            Ammo.Advance(dt);
            pistol.AdvanceRecoil(dt, !Ammo.Chambered);
            pistol.Reload.PullSlide();
            marks.Update(dt, Blood);
            flash.Advance(dt);
            casings.Advance(dt);
            foreach (var round in rounds)
            {
                var trail = round.trail;
                if (!trail.enabled) continue;
                if (round.linger > 0f)
                {
                    round.linger -= dt;
                    SetOpacity(trail, Mathf.SmoothStep(0f, 1f, round.linger / FadeDuration));
                    if (round.linger <= 0f) trail.enabled = false;
                    continue;
                }

                Travel(round, dt);
                round.DrawTrail();
            }
        }

        void Travel(Round round, float seconds)
        {
            while (seconds > 0f && round.linger == 0f)
            {
                if (round.passage.duration > 0f)
                {
                    seconds -= CrossBody(round, seconds);
                    continue;
                }

                if (round.distance >= Range - .0001f)
                {
                    round.linger = FadeDuration;
                    break;
                }
                bool afterExit = round.flight.direction != Vector3.zero;
                float step = afterExit ? Mathf.Min(seconds, 1f / 120f) : seconds;
                Vector3 v = round.velocity;
                Vector3 acceleration = Vector3.zero;
                if (afterExit)
                {
                    float broadside = round.flight.Broadside(round.flight.age + .5f * step);
                    float drag = Mathf.Lerp(.0015f, .006f, broadside);
                    acceleration = Physics.gravity - v * (drag * v.magnitude);
                }
                var delta = (v + .5f * step * acceleration) * step;
                float span = delta.magnitude;
                // A frame split into 120 Hz steps can leave a sub-micron
                // remainder. Unity normalizes such a displacement to zero.
                if (span < 1e-6f) break;
                float length = Mathf.Min(Range - round.distance, span);
                var ray = new Ray(round.position, delta / span);
                BulletTrace.Contact first = default;
                bool found = false;
                foreach (var hit in pistol.Trace.Sweep(ray, length, pistol.Shooter, reusePose: true))
                {
                    if (round.panes.Contains(hit.Target)) continue;
                    first = hit;
                    found = true;
                    break;
                }
                if (found) length = first.hit.distance;
                pistol.Trace.NotifyNearMisses(ray, length, first.person);
                float used = step * Mathf.Clamp01(length / span);
                round.MoveTo(found ? first.hit.point : ray.GetPoint(length));
                round.velocity += acceleration * used;
                seconds -= used;
                if (afterExit)
                {
                    round.flight.age += used;
                    if ((round.position - round.bends[^1]).sqrMagnitude >= .25f && !found)
                        round.bends.Add(round.position);
                }
                if (found)
                {
                    if (first.skin) Enter(round, first);
                    else HitObject(round, first, ray.direction);
                }
                if (round.distance >= Range - .0001f) round.linger = FadeDuration;
            }
        }

        // Baseline for an unobstructed passage through soft tissue.
        internal static float ResidualEnergy(float energy, float depth) =>
            Mathf.Max(0f, energy - BulletBones.TissueCost(depth));

        void Wound(BulletTrace.Contact contact, ShotReaction patient, Vector3 direction, float energy, bool exiting)
        {
            if (!FightSettings.ShowBlood) return;
            if (!Blood)
            {
                var pool = new GameObject("Капли от выстрелов");
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(pool, parent.gameObject.scene);
                Blood = pool.AddComponent<BoxingBlood>();
            }
            var face = exiting ? contact.exit : contact.hit;
            marks.Place(face, direction, out _, 0f, null, contact.skin, patient);
            Blood.EmitShot(face.point, face.normal, direction, energy, exiting);
        }

        void Enter(Round round, BulletTrace.Contact contact)
        {
            float depth = contact.exit.distance - contact.hit.distance;
            float fraction = depth > 0f ? Mathf.Clamp01(depth / .065f) : 1f;
            float speed = round.velocity.magnitude;
            float energy = speed * speed / (Speed * Speed);
            // The same shot can cross clothing, an arm and the torso of one actor.
            bool first = round.struckPeople.Add(contact.person);
            if (first)
                marks.BodyHit(contact.hit.point, round.ImpactDelay());
            float travel = 0f;
            var rig = contact.skin.GetComponentInParent<Animator>();
            float remaining = depth > 0f ? bones.Trace(rig,
                contact.hit.point, contact.exit.point, energy, out travel) : 0f;
            LastHit = ShotReaction.Hit(contact.person, rig, pistol.Shooter.GetComponent<WalkingPlayer>(),
                contact.hit.point, round.velocity.normalized, first);
            LastHitTime = Time.time;
            Wound(contact, LastHit, round.velocity.normalized, energy * fraction, false);
            if (travel <= 0f)
            {
                round.linger = FadeDuration;
                return;
            }

            float exitSpeed = Speed * Mathf.Sqrt(remaining);
            round.passage = new Passage {
                contact = contact, patient = LastHit, fraction = fraction, exitSpeed = exitSpeed,
                end = Vector3.MoveTowards(contact.hit.point, contact.exit.point, travel),
                duration = 2f * travel / (speed + exitSpeed)
            };
        }

        float CrossBody(Round round, float seconds)
        {
            ref var passage = ref round.passage;
            var contact = passage.contact;
            float left = passage.duration - passage.elapsed;
            if (seconds < left)
            {
                // Constant deceleration along the chord. Evaluate from entry
                // time so subdividing a frame cannot change the exit speed.
                passage.elapsed += seconds;
                float t = passage.elapsed / passage.duration;
                float speed = round.velocity.magnitude;
                float progress = t * (2f * speed + t * (passage.exitSpeed - speed)) / (speed + passage.exitSpeed);
                round.MoveTo(Vector3.Lerp(contact.hit.point, passage.end, progress));
                return seconds;
            }

            if (passage.exitSpeed <= 0f)
            {
                round.MoveTo(passage.end);
                round.velocity = Vector3.zero;
                round.linger = FadeDuration;
                passage = default;
                return left;
            }
            round.MoveTo(contact.exit.point);
            round.bends.Add(round.position);
            var random = new System.Random(round.seed);
            round.flight = ExitFlight.Sample((contact.exit.point - contact.hit.point).normalized,
                contact.exit.normal, contact.exit.distance - contact.hit.distance, random);
            round.seed = random.Next();
            round.velocity = round.flight.direction * passage.exitSpeed;
            if (contact.skin && contact.skin.gameObject.activeInHierarchy)
                Wound(contact, passage.patient, round.flight.direction, round.velocity.sqrMagnitude / (Speed * Speed) * passage.fraction, true);
            passage = default;
            return left;
        }

        bool HitObject(Round round, BulletTrace.Contact contact, Vector3 direction)
        {
            if (contact.headwear)
            {
                round.panes.Add(contact.Target);
                contact.headwear.Drop(direction);
                return false;
            }
            var kind = BulletSurface.Kind.Solid;
            var point = contact.TryPunctureTyre() ? contact.hit.point :
                marks.Place(contact.hit, direction, out kind, round.ImpactDelay(), contact.part);
            if (kind == BulletSurface.Kind.Glass)
            {
                round.panes.Add(contact.Target);
                round.velocity *= Mathf.Sqrt(.88f);
                return false;
            }
            round.position = point;
            round.linger = FadeDuration;
            var body = contact.body;
            if (body && !body.isKinematic)
            {
                if (body.TryGetComponent<CrateImpact>(out var crate)) crate.HitByBullet();
                body.AddForceAtPosition(round.velocity * (3f / Speed), point, ForceMode.Impulse);
            }
            return true;
        }
    }
}
