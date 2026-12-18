using UnityEngine;

namespace Driving
{
    // One attack turn includes the entire swing, any follow-up and its recovery.
    internal sealed class SparringGroup
    {
        readonly WalkingPlayer hero;
        readonly BoxingOpponent[] rivals;
        readonly Vector3 forward;
        int turn;
        bool committed;
        float turnAge, rest, time;

        internal SparringGroup(WalkingPlayer player, BoxingOpponent[] members)
        {
            hero = player;
            rivals = members;
            forward = Vector3.ProjectOnPlane(members[0].transform.position - hero.transform.position, Vector3.up).normalized;
            committed = members[0].Fighter.Attacking;
        }

        internal BoxingOpponent Lead => rivals[turn];
        internal bool CanAttack => !committed && rest <= 0f;
        internal void StartAttack() => committed = true;
        internal void AllowCounter(float hesitation) => rest = Mathf.Max(.55f, hesitation);

        internal void Advance(float dt)
        {
            time += dt;
            rest = Mathf.Max(0f, rest - dt);
            turnAge += dt;
            bool active = Lead && Lead.Fighting(hero);
            // A fighter stuck behind a car should not stall everyone else.
            if (!active || (rest <= 0f && !Lead.Fighter.Attacking && (committed || turnAge > 3f)))
            {
                for (int i = 1; i <= rivals.Length; i++)
                {
                    int next = (turn + i) % rivals.Length;
                    if (!rivals[next] || !rivals[next].Fighting(hero)) continue;
                    if (next != turn)
                    {
                        rest = Mathf.Max(rest, .28f + Random.Range(0f, FightSettings.PauseSpread));
                        turn = next;
                    }
                    committed = false;
                    turnAge = 0f;
                    break;
                }
            }
            // Input may have queued a punch this frame, before LateUpdate starts its clip.
            if (Lead && Lead.Fighting(hero) && (!hero.FacingOpponent ||
                (!hero.Attacking && !hero.HasQueuedStrike && !hero.Blocking)))
                hero.Opponent = Lead;
        }

        // Keep the open side behind the player, even when the hero turns to a new attacker.
        internal Vector3 Flank(BoxingOpponent rival)
        {
            int slot = System.Array.IndexOf(rivals, rival);
            float angle = rivals.Length > 3 ? slot * (360f / rivals.Length) :
                slot == 1 ? -78f : slot == 2 ? 78f : 0f;
            float phase = time * 1.3f + slot * 2.1f;
            var direction = Quaternion.AngleAxis(angle + 12f * Mathf.Sin(phase), Vector3.up) * forward;
            return hero.transform.position + direction * (1.60f + .12f * Mathf.Cos(phase));
        }

        internal const float SwitchRange = 3f;

        // Prefer the body under the cursor over an opponent on the same bearing.
        internal BoxingOpponent PickTarget(Camera view, Vector2 pixel, Vector3 direction)
        {
            BoxingOpponent best = null;
            float bestScore = .84f;
            foreach (var rival in rivals)
            {
                if (!rival || !rival.Fighting(hero)) continue;
                var offset = Vector3.ProjectOnPlane(rival.transform.position - hero.transform.position, Vector3.up);
                if (offset.sqrMagnitude > SwitchRange * SwitchRange) continue;
                var bounds = rival.Fighter.controller.bounds;
                Vector2 bottom = view.WorldToScreenPoint(bounds.center - Vector3.up * bounds.extents.y);
                Vector2 top = view.WorldToScreenPoint(bounds.center + Vector3.up * bounds.extents.y);
                var axis = top - bottom;
                float t = Mathf.Clamp01(Vector2.Dot(pixel - bottom, axis) / Mathf.Max(1f, axis.sqrMagnitude));
                float radius = Vector2.Distance(view.WorldToScreenPoint(bounds.center),
                    view.WorldToScreenPoint(bounds.center + view.transform.right * .42f));
                float miss = Vector2.Distance(pixel, bottom + axis * t) / Mathf.Max(1f, radius);
                float dot = Vector3.Dot(offset.normalized, direction);
                float score = miss <= 1f ? 2f - miss : dot;
                if (score <= bestScore) continue;
                bestScore = score;
                best = rival;
            }
            return best;
        }
    }
}
