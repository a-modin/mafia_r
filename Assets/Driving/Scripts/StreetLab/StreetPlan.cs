using System;
using System.Collections.Generic;
using UnityEngine;

namespace Driving.Streets
{
    internal enum Cover { Dry, Fresh, Packed, Cleared }
    internal enum Feature { Road, Kerb, Path, Ramp, Footpath, Snow, BootTrail }
    internal enum DrawMode { Line, Brush, Outline }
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
        public Vector2[] stroke;
        // Keep separate runs so a fork never draws a line from the previous tip.
        [Serializable]
        public struct Branch { public Vector2[] points; }
        public List<Branch> branches;

        public DrawMode mode;
        internal const float MinBootWidth = .2f, DefaultBootWidth = .4f;
        public bool IsTrail => kind is Feature.Footpath or Feature.BootTrail;
        public bool Area => mode != DrawMode.Line;
        public bool Outline => mode == DrawMode.Outline;
        public bool curved, symmetric = true;
        public float width, wear = .62f, height = .15f;
        // Zero keeps the exact metre width of yard roads and pre-lane plans.
        public const float LaneWidth = 3.5f;
        [SerializeField] int lanes;
        [SerializeField] float dashOffset;
        public float DashOffset => dashOffset;
        public int Lanes => lanes;
        public int TrafficLanes => lanes != 0 ? lanes : width >= 5.6f ? 2 : 1;
        public float LaneOffset(int index) => TrafficLanes == 1 ? 0 : (index + .5f) * width / TrafficLanes;

        public void SetLanes(int count)
        {
            if (count is not (0 or 2 or 4 or 6)) throw new ArgumentOutOfRangeException(nameof(count));
            lanes = count;
            width = count == 0 ? 4 : count * LaneWidth;
        }

        // A snow stroke stores a signed change in metres. Its inner disk
        // gets full strength, with at least one mesh cell of falloff.
        public float hardness, roughness;
        public float CoreRadius => hardness * Mathf.Max(0, Reach - .1f);
        public Verge left, right;
        public Crosswalk[] crossings = Array.Empty<Crosswalk>();
        public bool manualIron;
        public IronAnchor[] iron = Array.Empty<IronAnchor>();
        public Verge Right => symmetric ? left : right;
        public float Reach => Outline ? 0 : width * .5f + (!Area && kind == Feature.Road ? Mathf.Max(left.Width, Right.Width) : 0);
        public Street(Feature kind, Vector2 start, Vector2 end, Profile profile = Profile.Residential)
        {
            this.kind = kind;
            a = start;
            b = end;
            control = (a + b) * .5f;
            SetDefaults(profile);
            if (kind == Feature.Snow)
            {
                mode = DrawMode.Brush;
                width = 3;
                hardness = .35f;
                roughness = .04f;
            }
        }

        public void Preset(Profile profile)
        {
            int previous = lanes;
            SetDefaults(profile);
            if (kind == Feature.Road && !Area && profile is Profile.Residential or Profile.Centre)
                SetLanes(Mathf.Max(2, previous));
        }

        void SetDefaults(Profile profile)
        {
            symmetric = true;
            left = right = Verge.Preset(profile);
            lanes = 0;
            width = kind switch
            {
                Feature.Kerb => .2f, Feature.Path => 1.5f, Feature.Ramp => 3, Feature.Footpath => .8f,
                Feature.BootTrail => DefaultBootWidth,
                _ => profile == Profile.Yard ? 4 : profile == Profile.Shoulder ? 5 : 7
            };
        }

        public Street Copy() => (Street)MemberwiseClone();
        public Street CopyProfile()
        {
            var copy = Copy();
            copy.dashOffset = 0;
            copy.crossings = Array.Empty<Crosswalk>();
            copy.manualIron = false;
            copy.iron = Array.Empty<IronAnchor>();
            return copy;
        }

        public Vector2 At(float t)
        {
            if ((Area || IsTrail) && stroke is { Length: > 0 })
            {
                float u = Mathf.Clamp01(t) * (Outline ? stroke.Length : stroke.Length - 1);
                int i = (int)u;
                return Vector2.Lerp(stroke[i % stroke.Length], stroke[(i+1) % stroke.Length], u-i);
            }
            return curved ? Vector2.Lerp(Vector2.Lerp(a, control, t), Vector2.Lerp(control, b, t), t)
                : Vector2.Lerp(a, b, t);
        }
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
            if (lanes > 0) tail.dashOffset += new StreetTraffic.Road(this).DistanceAt(t);
            if (manualIron && t > 0 && t < 1)
            {
                var first = new List<IronAnchor>();
                var second = new List<IronAnchor>();
                foreach (var a in iron)
                    if (a.t < t) first.Add(new IronAnchor(a.grate, a.t / t, a.side, a.open));
                    else second.Add(new IronAnchor(a.grate, (a.t - t) / (1 - t), a.side, a.open));
                iron = first.ToArray();
                tail.iron = second.ToArray();
            }
            if (crossings is { Length: > 0 } && t > 0 && t < 1)
            {
                var before = new List<Crosswalk>();
                var after = new List<Crosswalk>();
                foreach (var c in crossings)
                    if (c.t < t) before.Add(new Crosswalk(c.t / t, c.width));
                    else after.Add(new Crosswalk((c.t - t) / (1 - t), c.width));
                crossings = before.ToArray();
                tail.crossings = after.ToArray();
            }
            tail.a = At(t);
            tail.control = Vector2.Lerp(control, b, t);
            control = Vector2.Lerp(a, control, t);
            b = tail.a;
            return tail;
        }

        public void ExtendTrail(Vector2[] points)
        {
            if (points.Length < 2) return;
            kind = Feature.BootTrail;
            float best = Reach * Reach;
            int tip = -1;
            bool prepend = false;
            // Run zero is the main line. A stroke from its interior starts a fork.
            for (int i = 0; i <= (branches?.Count ?? 0); i++)
            {
                var line = i == 0 ? stroke : branches[i - 1].points;
                float start = (points[0] - line[0]).sqrMagnitude;
                float end = (points[0] - line[^1]).sqrMagnitude;
                float distance = Mathf.Min(start, end);
                if (distance > best || (tip >= 0 && distance == best)) continue;
                best = distance;
                tip = i;
                prepend = start < end;
            }
            if (tip < 0)
            {
                branches ??= new();
                branches.Add(new Branch { points = points });
                return;
            }

            // Snap the first sample to the existing tip and keep that joint only once.
            var original = tip == 0 ? stroke : branches[tip - 1].points;
            var joined = new List<Vector2>(original.Length + points.Length - 1);
            joined.AddRange(original);
            if (prepend) joined.Reverse();
            for (int i = 1; i < points.Length; i++)
                if (points[i] != joined[^1]) joined.Add(points[i]);
            if (prepend) joined.Reverse();

            if (tip == 0)
            {
                stroke = joined.ToArray();
                a = stroke[0];
                b = stroke[^1];
            }
            else branches[tip - 1] = new Branch { points = joined.ToArray() };
        }

        public IEnumerable<Street> Runs()
        {
            if (branches == null || branches.Count == 0) { yield return this; yield break; }
            yield return Run(stroke);
            foreach (var branch in branches) yield return Run(branch.points);
        }

        Street Run(Vector2[] points)
        {
            var run = Copy();
            run.branches = null;
            run.stroke = points;
            run.a = points[0];
            run.b = points[^1];
            return run;
        }

        public float Closest(Vector2 p, out float t)
        {
            if (branches == null || branches.Count == 0) return ClosestRun(p, out t);
            float best = float.MaxValue;
            t = 0;
            foreach (var run in Runs())
            {
                float distance = run.ClosestRun(p, out float at);
                if (distance < best) { best = distance; t = at; }
            }
            return best;
        }

        float ClosestRun(Vector2 p, out float t)
        {
            float best = float.MaxValue;
            t = 0;
            if (Outline && Contains(p)) return 0;
            int n = Outline ? stroke.Length : Area || IsTrail ? Mathf.Max(1, stroke.Length - 1) : curved ? 64 : 1;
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

        // Even/odd crossing works for concave courtyards as well as rectangles.
        public bool Contains(Vector2 p)
        {
            if (!Outline) return false;
            bool inside = false;
            Vector2 prev = stroke[^1];
            foreach (var v in stroke)
            {
                if ((prev.y > p.y) != (v.y > p.y) &&
                    p.x < prev.x + (p.y - prev.y) * (v.x - prev.x) / (v.y - prev.y))
                    inside = !inside;
                prev = v;
            }
            return inside;
        }

        static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        bool SimpleOutline()
        {
            if (stroke.Length < 3) return false;
            float area = 0;
            for (int i = 0; i < stroke.Length; i++)
            {
                var p = stroke[i];
                var q = stroke[(i + 1) % stroke.Length];
                if ((q - p).sqrMagnitude < .01f) return false;
                area += Cross(p, q);
                for (int j = i + 2; j < stroke.Length; j++)
                {
                    if (i == 0 && j == stroke.Length - 1) continue;
                    var r = stroke[j];
                    var s = stroke[(j + 1) % stroke.Length];
                    if (Mathf.Max(p.x,q.x) < Mathf.Min(r.x,s.x) || Mathf.Max(r.x,s.x) < Mathf.Min(p.x,q.x) ||
                        Mathf.Max(p.y,q.y) < Mathf.Min(r.y,s.y) || Mathf.Max(r.y,s.y) < Mathf.Min(p.y,q.y)) continue;
                    if (Cross(q-p,r-p) * Cross(q-p,s-p) <= 0 && Cross(s-r,p-r) * Cross(s-r,q-r) <= 0)
                        return false;
                }
            }
            return Mathf.Abs(area) >= .2f;
        }

        public bool Valid()
        {
            if (lanes != 0 && (kind != Feature.Road || Area || lanes is not (2 or 4 or 6) ||
                width != lanes * LaneWidth)) return false;
            if (branches is { Count: > 0 } && (kind != Feature.BootTrail ||
                !branches.TrueForAll(branch => branch.points is { Length: > 0 } &&
                    Array.TrueForAll(branch.points, StreetPlan.Inside)))) return false;
            if (crossings is { Length: > 0 } && (kind != Feature.Road || Area ||
                !Array.TrueForAll(crossings, c => c.Valid))) return false;
            if (manualIron && (kind != Feature.Road || Area || iron == null ||
                !Array.TrueForAll(iron, a => a.Valid))) return false;
            if (kind == Feature.Snow)
                return mode == DrawMode.Brush && !curved && stroke is { Length: > 0 } &&
                    a == stroke[0] && b == stroke[^1] && Array.TrueForAll(stroke, StreetPlan.Inside) &&
                    width >= .5f && width <= 16 && Mathf.Abs(height) >= .01f && Mathf.Abs(height) <= .8f &&
                    hardness >= 0 && hardness <= 1 && roughness >= 0 && roughness <= .15f;
            if (Area)
                return (kind == Feature.Road || kind == Feature.Path) && !curved &&
                    stroke is { Length: > 0 } && a == stroke[0] && b == stroke[^1] &&
                    Array.TrueForAll(stroke, StreetPlan.Inside) && wear >= 0 && wear <= 1 &&
                    height >= 0 && height <= .3f && width >= .5f && width <= 20 &&
                    (mode == DrawMode.Brush || (Outline && SimpleOutline()));
            if (IsTrail)
                return stroke is { Length: > 0 } && a == stroke[0] && b == stroke[^1] &&
                    width >= (kind == Feature.BootTrail ? MinBootWidth : GroundEdit.MinFootpathWidth) && width <= 4 && Array.TrueForAll(stroke, StreetPlan.Inside);
            if ((uint)kind > (uint)Feature.Ramp || !(width >= .1f && (lanes != 0 || width <= 20) && wear >= 0 && wear <= 1 &&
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
        public const int Limit = 500;
        public const int MinSnowCm = 10, MaxSnowCm = 60, MaxReliefCm = 8;
        const int DefaultSnowCm = 45, DefaultReliefCm = 4;
        public int version = 1;
        public Cover cover;
        public int groundSnowCm = DefaultSnowCm, snowReliefCm = DefaultReliefCm;
        public List<Street> items = new();
        public static bool Inside(Vector2 p) => Mathf.Abs(p.x) <= Limit - 1 && Mathf.Abs(p.y) <= Limit - 1;
        public Street TrailAt(Vector2 point)
        {
            Street target = null;
            float best = float.MaxValue;
            foreach (var item in items)
            {
                if (!item.IsTrail) continue;
                float distance = item.Closest(point, out _);
                if (distance > item.Reach || distance >= best) continue;
                target = item;
                best = distance;
            }
            return target;
        }

        public string Save() => JsonUtility.ToJson(this);

        public static StreetPlan Read(string json)
        {
            var plan = JsonUtility.FromJson<StreetPlan>(json);
            if (plan == null) throw new ArgumentException("Пустой план улиц");
            plan.Validate();
            return plan;
        }

        internal void Validate()
        {
            // Older plans, including embedded courtyard plans, have no snow settings.
            if (groundSnowCm == 0 && snowReliefCm == 0)
            {
                groundSnowCm = DefaultSnowCm;
                snowReliefCm = DefaultReliefCm;
            }
            if (version != 1 || items == null || (uint)cover > (uint)Cover.Cleared ||
                groundSnowCm < MinSnowCm || groundSnowCm > MaxSnowCm ||
                snowReliefCm < 0 || snowReliefCm > MaxReliefCm ||
                items.Exists(s => s == null || !s.Valid()))
                throw new ArgumentException("Повреждённый или несовместимый план улиц");
        }

        // Copy settings once, so the extension can be edited independently.
        // Sample along long sides too, since an outline may straddle a full street.
        internal void MatchPaving(Street area)
        {
            float radius = area.Reach + .25f;
            Vector2 prev = area.Outline ? area.b : area.a;
            foreach (var point in area.stroke)
            {
                int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(prev, point) * 2));
                for (int k = 0; k <= steps; k++)
                {
                    Vector2 p = Vector2.Lerp(prev, point, (float)k / steps);
                    foreach (var s in items)
                    {
                        if (s.kind != area.kind && (s.Area || s.kind != Feature.Road)) continue;
                        float distance = s.Closest(p, out float t);
                        float height = s.Area ? s.height : 0;
                        if (s.kind == area.kind)
                        {
                            if (distance > (s.Outline ? 0 : s.width * .5f) + radius) continue;
                        }
                        else
                        {
                            var dir = s.Direction(t);
                            var side = Vector2.Dot(p - s.At(t), new Vector2(dir.y,-dir.x)) < 0 ? s.left : s.Right;
                            if (!side.pavement) continue;
                            float offset = distance - s.width * .5f - side.Lip - (side.grass ? side.strip : 0);
                            if (offset < -radius || offset > side.walk + radius) continue;
                            if (side.kerb) height = side.lowered ? Mathf.Min(.015f, side.height) : side.height;
                        }
                        area.wear = s.wear;
                        area.height = height;
                        return;
                    }
                }
                prev = point;
            }
        }

        public Vector2 Snap(Vector2 p, Street ignore = null)
        {
            float best = 1.2f;
            var hit = p;
            foreach (var s in items)
            {
                if (s == ignore || s.Area || s.IsTrail) continue;
                float d = s.Closest(p, out float t);
                if (d >= best) continue;
                best = d;
                hit = Vector2.Distance(p, s.a) < 1 ? s.a : Vector2.Distance(p, s.b) < 1 ? s.b : s.At(t);
            }
            return hit;
        }

        // Snap a paved spur to the middle of the walk, not the road axis.
        internal Vector2 SnapWalk(Vector2 p, Street ignore = null)
        {
            float best = float.MaxValue;
            Vector2 hit = default;
            foreach (var road in items)
            {
                if (road.Area || road.kind != Feature.Road) continue;
                road.Closest(p, out float t);
                var axis = road.Direction(t);
                var normal = new Vector2(axis.y, -axis.x);
                var centre = road.At(t);
                bool left = Vector2.Dot(p - centre, normal) < 0;
                var verge = left ? road.left : road.Right;
                if (!verge.pavement) continue;
                float offset = road.width * .5f + verge.Lip + (verge.grass ? verge.strip : 0) + verge.walk * .5f;
                var anchor = centre + normal * (left ? -offset : offset);
                float distance = Vector2.Distance(p, anchor);
                if (distance > verge.walk * .5f + .45f || distance >= best) continue;
                best = distance;
                hit = anchor;
            }
            return best < float.MaxValue ? hit : Snap(p, ignore);
        }

        public static StreetPlan Example()
        {
            var avenue = new Street(Feature.Road, new(0,-47), new(0,47));
            avenue.SetLanes(2);
            var cross = new Street(Feature.Road, new(-43,-12), new(43,-12), Profile.Centre) { wear = .85f };
            cross.SetLanes(2);
            var bend = new Street(Feature.Road, new(0, 10), new(36, 33), Profile.Yard);
            bend.BendThrough(new(24, 14));
            return new StreetPlan { items = new()
            {
                avenue, cross,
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
