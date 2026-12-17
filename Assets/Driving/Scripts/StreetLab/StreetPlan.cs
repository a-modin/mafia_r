using System;
using System.Collections.Generic;
using UnityEngine;

namespace Driving.Streets
{
    internal enum Cover { Dry, Fresh, Packed, Cleared }
    internal enum Feature { Road, Kerb, Path, Ramp }
    internal enum Profile { Residential, Centre, Yard, Shoulder }

    [Serializable]
    internal struct Verge
    {
        public bool kerb, grass, pavement, edging, lowered, banks;
        public float height, strip, walk;
        public float Lip => kerb ? .2f : 0;
        public float Width => Lip + (grass ? strip : 0) + (pavement ? walk : 0) + (edging ? .2f : 0);
        public static Verge Preset(Profile profile) => new()
        {
            height = .15f, walk = profile == Profile.Centre ? 3 : profile == Profile.Yard ? 1.5f : 2,
            strip = profile == Profile.Yard ? 1 : 1.5f,
            kerb = profile == Profile.Residential || profile == Profile.Centre,
            grass = profile == Profile.Yard, pavement = profile != Profile.Shoulder,
            banks = true
        };
    }

    [Serializable]
    internal sealed class Street
    {
        public Feature kind;
        public Vector2 a, control, b;
        public bool curved, symmetric = true;
        public float width, wear = .62f, height = .15f;
        public Verge left, right;
        public Verge Right => symmetric ? left : right;
        public float Reach => width * .5f + (kind == Feature.Road ? Mathf.Max(left.Width, Right.Width) : 0);
        public Street(Feature kind, Vector2 start, Vector2 end, Profile profile = Profile.Residential)
        {
            this.kind = kind;
            a = start;
            b = end;
            control = (a + b) * .5f;
            Preset(profile);
        }

        public void Preset(Profile profile)
        {
            symmetric = true;
            left = right = Verge.Preset(profile);
            width = kind switch
            {
                Feature.Kerb => .2f, Feature.Path => 1.5f, Feature.Ramp => 3,
                _ => profile == Profile.Yard ? 4 : profile == Profile.Shoulder ? 5 : 7
            };
        }

        public Street Copy() => (Street)MemberwiseClone();
        public Vector2 At(float t) => curved
            ? Vector2.Lerp(Vector2.Lerp(a, control, t), Vector2.Lerp(control, b, t), t)
            : Vector2.Lerp(a, b, t);
        public Vector2 Direction(float t) => (curved ? Vector2.Lerp(control - a, b - control, t) : b - a).normalized;
        public void BendThrough(Vector2 point)
        {
            curved = true;
            control = 2 * point - (a + b) * .5f;
        }

        // De Casteljau subdivision keeps both halves on the original curve.
        public Street Split(float t)
        {
            var tail = Copy();
            tail.a = At(t);
            tail.control = Vector2.Lerp(control, b, t);
            control = Vector2.Lerp(a, control, t);
            b = tail.a;
            return tail;
        }

        public float Closest(Vector2 p, out float t)
        {
            float best = float.MaxValue;
            t = 0;
            int n = curved ? 64 : 1;
            Vector2 start = a;
            for (int i = 0; i < n; i++)
            {
                var end = At((i + 1f) / n);
                var delta = end - start;
                float u = Mathf.Clamp01(Vector2.Dot(p - start, delta) / Mathf.Max(.000001f, delta.sqrMagnitude));
                float d = (start + u * delta - p).sqrMagnitude;
                if (d < best) { best = d; t = (i + u) / n; }
                start = end;
            }
            return Mathf.Sqrt(best);
        }

        public bool Valid()
        {
            if ((uint)kind > (uint)Feature.Ramp || !(width >= .1f && width <= 20 && wear >= 0 && wear <= 1 &&
                height >= 0 && height <= .3f && (a - b).sqrMagnitude >= .25f)) return false;
            for (int i = 0; i <= 32; i++)
                if (!StreetPlan.Inside(At(i / 32f))) return false;
            return ValidSide(left) && ValidSide(right);
        }

        static bool ValidSide(Verge v) => v.height >= 0 && v.height <= .3f && v.strip >= 0 && v.strip <= 8 &&
            v.walk >= 0 && v.walk <= 8;
    }

    [Serializable]
    internal sealed class StreetPlan
    {
        public const int Limit = 60;
        public int version = 1;
        public Cover cover;
        public List<Street> items = new();
        public static bool Inside(Vector2 p) => Mathf.Abs(p.x) <= Limit - 1 && Mathf.Abs(p.y) <= Limit - 1;
        public string Save() => JsonUtility.ToJson(this);

        public static StreetPlan Read(string json)
        {
            var plan = JsonUtility.FromJson<StreetPlan>(json);
            if (plan == null || plan.version != 1 || plan.items == null || (uint)plan.cover > (uint)Cover.Cleared ||
                plan.items.Exists(s => s == null || !s.Valid()))
                throw new ArgumentException("Повреждённый или несовместимый план улиц");
            return plan;
        }

        public Vector2 Snap(Vector2 p, Street ignore = null)
        {
            float best = 1.2f;
            var hit = p;
            foreach (var s in items)
            {
                if (s == ignore) continue;
                float d = s.Closest(p, out float t);
                if (d >= best) continue;
                best = d;
                hit = Vector2.Distance(p, s.a) < 1 ? s.a : Vector2.Distance(p, s.b) < 1 ? s.b : s.At(t);
            }
            return hit;
        }

        public static StreetPlan Example()
        {
            var bend = new Street(Feature.Road, new(0, 10), new(36, 33), Profile.Yard);
            bend.BendThrough(new(24, 14));
            return new StreetPlan { items = new()
            {
                new(Feature.Road, new(0,-47), new(0,47)),
                new(Feature.Road, new(-43,-12), new(43,-12), Profile.Centre) { wear = .85f },
                bend,
                new(Feature.Road, new(-28,-12), new(-28,38), Profile.Shoulder),
                new(Feature.Path, new(-5,5), new(-17,5)),
                new(Feature.Ramp, new(-7,5), new(7,5)),
                new(Feature.Kerb, new(13,-21), new(27,-21)),
                new(Feature.Kerb, new(27,-21), new(27,-28))
            }};
        }
    }
}
