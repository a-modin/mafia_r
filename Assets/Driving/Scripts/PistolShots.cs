using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    internal sealed class PistolShots
    {
        const float Speed = 86f, Range = 150f;
        readonly PistolAim pistol;
        readonly Transform parent;
        readonly Material material;
        readonly AudioSource sound;
        readonly List<Round> rounds = new();

        sealed class Round
        {
            public LineRenderer trail;
            public Ray path;
            public float distance, linger;
        }

        internal PistolShots(Transform parent, PistolAim pistol, Material material)
        {
            this.parent = parent;
            this.pistol = pistol;
            this.material = material;
            sound = parent.gameObject.AddComponent<AudioSource>();
            GameAudio.Route(sound, SoundGroup.Combat);
            sound.clip = CombatSandbox.CreateShotSound();
            sound.playOnAwake = false;
        }

        internal void Dispose()
        {
            if (sound && sound.clip) Object.Destroy(sound.clip);
        }

        Round CreateRound()
        {
            var trail = new GameObject("Пуля").AddComponent<LineRenderer>();
            trail.transform.SetParent(parent, false);
            trail.sharedMaterial = material;
            trail.useWorldSpace = true;
            trail.positionCount = 2;
            trail.numCapVertices = 4;
            trail.startColor = new Color(1f, .43f, .08f, .15f);
            trail.endColor = new Color(1f, .95f, .65f);
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var round = new Round { trail = trail };
            rounds.Add(round);
            return round;
        }

        internal void Fire()
        {
            var round = rounds.Find(r => !r.trail.enabled) ?? CreateRound();
            var origin = pistol.Muzzle;
            round.path = new Ray(origin, pistol.Weapon.forward);
            round.distance = round.linger = 0f;
            var trail = round.trail;
            trail.enabled = true;
            trail.startWidth = .025f;
            trail.endWidth = .085f;
            trail.SetPosition(0, origin);
            trail.SetPosition(1, origin + round.path.direction * .16f);
            sound.PlayOneShot(sound.clip, .35f);

            // The extended arm can put the muzzle inside or beyond nearby cover.
            var reach = origin - pistol.Pivot;
            if (pistol.Cast(new Ray(pistol.Pivot, reach), reach.magnitude, out var hit))
            {
                trail.SetPosition(0, hit.point - reach.normalized * .12f);
                Impact(round, hit);
            }
        }

        internal void Advance(float dt)
        {
            if (dt <= 0f) return;
            foreach (var round in rounds)
            {
                var trail = round.trail;
                if (!trail.enabled) continue;
                if (round.linger > 0f)
                {
                    round.linger -= dt;
                    if (round.linger <= 0f) trail.enabled = false;
                    continue;
                }

                // Sweep the entire step, even if a frame spans a thin obstacle.
                var path = round.path;
                var ray = new Ray(path.GetPoint(round.distance), path.direction);
                float step = Mathf.Min(Range - round.distance, Speed * dt);
                bool impact = pistol.Cast(ray, step, out var hit);
                round.distance += impact ? hit.distance : step;
                trail.SetPosition(0, path.GetPoint(Mathf.Max(0f, round.distance - 1.45f)));
                trail.SetPosition(1, path.GetPoint(round.distance));
                if (impact) Impact(round, hit);
                else if (round.distance >= Range) trail.enabled = false;
            }
        }

        static void Impact(Round round, RaycastHit hit)
        {
            round.trail.SetPosition(1, hit.point);
            round.trail.endWidth = .15f;
            round.linger = .065f;
            var body = hit.rigidbody;
            if (!body || body.isKinematic) return;
            if (body.TryGetComponent<CrateImpact>(out var crate)) crate.HitByBullet();
            body.AddForceAtPosition(round.path.direction * 3f, hit.point, ForceMode.Impulse);
        }
    }
}
