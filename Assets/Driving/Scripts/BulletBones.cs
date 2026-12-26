using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.HumanBodyBones;

namespace Driving
{
    // Only query the segment already inside the visible skin. The shapes follow
    // the current animation without adding colliders to walking or ragdoll physics.
    internal sealed class BulletBones
    {
        readonly List<(float start, float end)> spans = new(12);
        Animator bound;
        Transform[] joints;
        Vector3 origin, direction;
        float length;

        internal static float TissueCost(float length) => .05f + length / .32f;

        internal float Trace(Animator rig, Vector3 entry, Vector3 exit, float energy, out float travel)
        {
            var chord = exit - entry;
            length = chord.magnitude;
            travel = 0f;
            if (length < .00001f || energy <= 0f) return 0f;
            direction = chord / length;
            origin = entry;
            spans.Clear();
            if (rig && bound != rig)
            {
                bound = rig;
                WalkerRagdoll.TryBindSkeleton(rig, out joints);
            }
            if (rig && joints != null) Skeleton();

            // Game units. Spread the original soft-tissue cost over the path.
            // Overlapping representations of one joint only count once.
            float tissue = TissueCost(length) / length;
            const float hard = 14f;
            spans.Sort((a,b) => a.start.CompareTo(b.start));
            foreach (var span in spans)
            {
                if (span.end <= travel) continue;
                if (span.start > travel && !Advance(span.start, tissue, ref energy, ref travel)) return 0f;
                if (!Advance(span.end, tissue + hard, ref energy, ref travel)) return 0f;
            }
            Advance(length, tissue, ref energy, ref travel);
            return energy;
        }

        static bool Advance(float end, float resistance, ref float energy, ref float travel)
        {
            float cost = (end - travel) * resistance;
            if (cost >= energy)
            {
                travel += energy / resistance;
                energy = 0f;
                return false;
            }
            travel = end;
            energy -= cost;
            return true;
        }

        Vector3 At(HumanBodyBones bone) => joints[(int)bone].position;

        void Skeleton()
        {
            var hips = At(Hips);
            var spine = At(Spine);
            var head = At(Head);
            var shoulders = (At(LeftUpperArm) + At(RightUpperArm)) * .5f;
            var up = (shoulders - spine).normalized;
            var right = (At(RightUpperArm) - At(LeftUpperArm)).normalized;
            var forward = Vector3.Cross(right, up).normalized;
            float scale = Vector3.Distance(At(LeftUpperLeg), At(LeftLowerLeg)) / .45f;
            foreach (bool left in Sides)
            {
                var hip = At(left ? LeftUpperLeg : RightUpperLeg);
                var knee = At(left ? LeftLowerLeg : RightLowerLeg);
                var foot = At(left ? LeftFoot : RightFoot);
                var shoulder = At(left ? LeftUpperArm : RightUpperArm);
                var elbow = At(left ? LeftLowerArm : RightLowerArm);
                var wrist = At(left ? LeftHand : RightHand);
                Bone(hip, knee, .025f * scale);
                Bone(knee, foot, .018f * scale);
                Bone(shoulder, elbow, .017f * scale);
                Bone(elbow, wrist, .013f * scale);
                Bone(hip, hips, .031f * scale);
                Bone(hip, spine, .022f * scale);
                Bone(shoulders, shoulder, .012f * scale);

                // Sparse rib arcs leave gaps between ribs and the abdomen clear.
                var side = (left ? -right : right) * scale;
                for (int i = 0; i < 5; i++)
                {
                    var centre = Vector3.Lerp(spine, shoulders, .41f + .12f * i);
                    var edge = centre + side * (.137f - .004f * i);
                    Bone(centre - forward * (.06f * scale), edge, .006f * scale);
                    Bone(edge, centre + forward * (.084f * scale), .006f * scale);
                }
            }
            var back = shoulders - forward * (.055f * scale);
            Bone(hips, spine, .026f * scale);
            Bone(spine, back, .024f * scale);
            Bone(back, head, .018f * scale);
            Bone(shoulders + forward * (.084f * scale),
                Vector3.Lerp(spine, shoulders, .52f) + forward * (.084f * scale), .01f * scale);

            // Hollow shell so the entire head never counts as solid bone.
            var neck = bound.isHuman ? bound.GetBoneTransform(Neck) : null;
            var axis = neck ? (head - neck.position).normalized : up;
            var centreHead = head + axis * (.077f * scale);
            if (!Sphere(centreHead, .091f * scale, out float a, out float b)) return;
            if (Sphere(centreHead, .079f * scale, out float innerA, out float innerB))
            {
                Add(a, innerA);
                Add(innerB, b);
            }
            else Add(a, b);
        }

        static readonly bool[] Sides = { true, false };

        void Add(float a, float b)
        {
            a = Mathf.Max(0f, a);
            b = Mathf.Min(length, b);
            if (b > a) spans.Add((a, b));
        }

        bool Sphere(Vector3 centre, float radius, out float a, out float b)
        {
            var delta = centre - origin;
            float t = Vector3.Dot(delta, direction);
            float half = Mathf.Sqrt(Mathf.Max(0f, radius * radius - (delta - t * direction).sqrMagnitude));
            a = t - half;
            b = t + half;
            return half > 0;
        }

        // A capsule is a finite cylinder plus its two round ends.
        void Bone(Vector3 a, Vector3 b, float radius)
        {
            if (Sphere(a, radius, out float lo, out float hi)) Add(lo, hi);
            if (Sphere(b, radius, out lo, out hi)) Add(lo, hi);
            var axis = b - a;
            float size = axis.magnitude;
            if (size < .00001f) return;
            axis /= size;
            float start = Vector3.Dot(origin - a, axis);
            float slope = Vector3.Dot(direction, axis);
            lo = 0f;
            hi = length;
            if (Mathf.Abs(slope) < 1e-6f)
            {
                if (start < 0 || start > size) return;
            }
            else
            {
                float t0 = -start / slope, t1 = (size - start) / slope;
                lo = Mathf.Max(lo, Mathf.Min(t0,t1));
                hi = Mathf.Min(hi, Mathf.Max(t0,t1));
                if (lo >= hi) return;
            }
            var offset = origin - a - start * axis;
            var tangent = direction - slope * axis;
            float speed2 = tangent.sqrMagnitude;
            if (speed2 < 1e-10f)
            {
                if (offset.sqrMagnitude < radius * radius) Add(lo, hi);
                return;
            }
            float t = -Vector3.Dot(offset, tangent) / speed2;
            float square = radius * radius - (offset + tangent * t).sqrMagnitude;
            if (square <= 0f) return;
            float half = Mathf.Sqrt(square / speed2);
            Add(Mathf.Max(lo, t - half), Mathf.Min(hi, t + half));
        }
    }
}
