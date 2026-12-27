using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Driving.Editor
{
    public sealed class GarmentWeights : AssetPostprocessor
    {
        const string Models = "Assets/Driving/Models/";
        public override int GetPostprocessOrder() => 100;

        void OnPostprocessModel(GameObject model)
        {
            const string coat = Models + "Fsb/FsbCoat.fbx";
            const string suit = Models + "Fsb/FsbOfficer.fbx";
            bool centreOnly = assetPath is Models + "Gopnik/Gopnik.fbx" or Models + "GopnikFriend/Gopnik.fbx"
                or Models + "YoungWoman/YoungWoman.fbx";
            bool officer = assetPath is coat or suit;
            if (!centreOnly && !officer && assetPath is not (Models + "WinterWoman/WinterWoman.fbx"
                or Models + "ElderlyMan/ElderlyMan.fbx")) return;

            var skin = model.GetComponentInChildren<SkinnedMeshRenderer>();
            skin.quality = SkinQuality.Bone4;
            if (officer || centreOnly) FitJacket(skin, assetPath == coat, centreOnly);
            if (assetPath == Models + "WinterWoman/WinterWoman.fbx") FitWinterCoat(skin);
            Repair(skin);
        }

        // The front panels of the winter coat share weights with the opposite
        // knee. Let each side track the leg underneath it on longer strides.
        static void FitWinterCoat(SkinnedMeshRenderer skin)
        {
            var mesh = skin.sharedMesh;
            var points = mesh.vertices;
            var weights = mesh.boneWeights;
            var mix = new WeightMix();
            var bones = skin.bones;
            int Bone(string name) => System.Array.FindIndex(bones, b => b.name == name);
            int lt = Bone("Left_UpperLeg"), rt = Bone("Right_UpperLeg");
            int lk = Bone("Left_LowerLeg"), rk = Bone("Right_LowerLeg");
            for (int i = 0; i < points.Length; i++)
            {
                var p = skin.transform.TransformPoint(points[i]);
                float blend = Mathf.InverseLerp(.48f, .38f, p.y) * Mathf.InverseLerp(.0f, .04f, p.z)
                    * Mathf.InverseLerp(.18f, .25f, p.y);
                if (blend <= 0f) continue;
                float right = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-.092f, .092f, p.x));
                float knee = .68f * Mathf.InverseLerp(.34f, .21f, p.y);
                mix.Add(weights[i], 1f - blend);
                mix.Add(lt, blend * (1f - right) * (1f - knee));
                mix.Add(rt, blend * right * (1f - knee));
                mix.Add(lk, blend * (1f - right) * knee);
                mix.Add(rk, blend * right * knee);
                weights[i] = mix.Finish();
            }
            mesh.boneWeights = weights;
        }

        // These Tripo exports are one unit tall. Give overlapping clothing layers
        // the same torso weights, fading into the sleeve beyond the armpit.
        static void FitJacket(SkinnedMeshRenderer skin, bool coat, bool centreOnly)
        {
            var points = skin.sharedMesh.vertices.Select(skin.transform.TransformPoint).ToArray();
            var bones = skin.bones;
            int Bone(string name) => System.Array.FindIndex(bones, b => b.name == name);
            int hips = Bone("Hips"), spine = Bone("Spine"), chest = Bone("Chest"), upper = Bone("UpperChest");
            int leftArm = Bone("Left_UpperArm"), rightArm = Bone("Right_UpperArm");
            int leftShoulder = Bone("Left_Shoulder"), rightShoulder = Bone("Right_Shoulder");
            var weights = skin.sharedMesh.boneWeights;
            float Ramp(float a, float b, float v) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, v));
            var mix = new WeightMix();
            for (int i = 0; i < points.Length; i++)
            {
                var p = points[i];
                float x = Mathf.Abs(p.x), y = p.y;
                float blend = Ramp(.51f, .59f, y) * (1f - Ramp(.816f, .855f, y) * (1f - Ramp(.055f, .102f, x)))
                    * (1f - Ramp(.17f, .207f, x));
                if (centreOnly) blend *= (1f - Ramp(.067f, .117f, x)) * Ramp(.53f, .605f, y);
                if (y > .855f || blend <= 0f) continue;
                // Move outwards from torso to clavicle to arm. Keep the lapels
                // on the torso even where they meet the front of the sleeve.
                float side = x - Mathf.Max(0, p.z - .028f) * .55f;
                float armStart = coat ? .095f : .087f;
                float along = Ramp(.052f, .117f, side) * Ramp(.713f, .789f, y)
                    + Ramp(armStart, .18f, side) * Ramp(.69f, .75f, y);
                float sleeve = Mathf.Min(1f, along);
                float arm = along - sleeve;
                float shoulder = sleeve - arm;
                float torso = (1f - sleeve) * blend;
                float toSpine = Ramp(.54f, .604f, y);
                float toChest = Ramp(.604f, .665f, y);
                float toUpper = Ramp(.665f, .71f, y);
                mix.Add(hips, torso * (1f - toSpine));
                mix.Add(spine, torso * (toSpine - toChest));
                mix.Add(chest, torso * (toChest - toUpper));
                mix.Add(upper, torso * toUpper);
                mix.Add(p.x < 0f ? leftArm : rightArm, arm * blend);
                mix.Add(p.x < 0f ? leftShoulder : rightShoulder, shoulder * blend);
                mix.Add(weights[i], 1f - blend);
                weights[i] = mix.Finish();
            }
            skin.sharedMesh.boneWeights = weights;
        }

        // Merge duplicate influences and retain the strongest four. Reuse this
        // small buffer across vertices and across smoothing passes.
        internal sealed class WeightMix
        {
            readonly (int bone, float weight)[] entries = new (int, float)[8];
            int count;

            public void Add(int bone, float weight)
            {
                if (weight <= 0) return;
                int i = 0;
                while (i < count && entries[i].bone != bone) i++;
                if (i == count) entries[count++] = (bone, weight);
                else entries[i].weight += weight;
                while (i > 0 && entries[i].weight > entries[i - 1].weight)
                {
                    (entries[i], entries[i - 1]) = (entries[i - 1], entries[i]);
                    i--;
                }
            }

            public void Add(BoneWeight w, float scale)
            {
                Add(w.boneIndex0, w.weight0 * scale);
                Add(w.boneIndex1, w.weight1 * scale);
                Add(w.boneIndex2, w.weight2 * scale);
                Add(w.boneIndex3, w.weight3 * scale);
            }

            public BoneWeight Lerp(BoneWeight a, BoneWeight b, float t)
            {
                Add(a, 1f - t);
                Add(b, t);
                return Finish();
            }

            public BoneWeight Finish()
            {
                while (count < 4) entries[count++] = default;
                count = 0;
                float sum = entries[0].weight + entries[1].weight + entries[2].weight + entries[3].weight;
                return new BoneWeight {
                    boneIndex0 = entries[0].bone, weight0 = entries[0].weight / sum,
                    boneIndex1 = entries[1].bone, weight1 = entries[1].weight / sum,
                    boneIndex2 = entries[2].bone, weight2 = entries[2].weight / sum,
                    boneIndex3 = entries[3].bone, weight3 = entries[3].weight / sum
                };
            }
        }

        static float Influence(BoneWeight w, float[] mask) =>
            w.weight0 * mask[w.boneIndex0] + w.weight1 * mask[w.boneIndex1] +
            w.weight2 * mask[w.boneIndex2] + w.weight3 * mask[w.boneIndex3];

        // A joint's rotation separates adjacent vertices in proportion to their
        // difference in total influence times their distance from the joint.
        // Limit this gradient across short edges without blurring unrelated layers.
        internal static void Repair(SkinnedMeshRenderer skin)
        {
            var mesh = skin.sharedMesh;
            var p = mesh.vertices;
            var bones = skin.bones;
            var bind = mesh.bindposes;
            var weights = mesh.boneWeights;
            var up = skin.transform.InverseTransformDirection(Vector3.up);
            var right = skin.transform.InverseTransformDirection(Vector3.right);
            float unit = p.Max(q => Vector3.Dot(q, up));
            var points = new Dictionary<Vector3, int>();
            var ids = new int[p.Length];
            for (int i = 0; i < p.Length; i++)
            {
                points.TryAdd(p[i], i);
                ids[i] = points[p[i]];
            }
            var edges = new HashSet<(int, int)>();
            var t = mesh.triangles;
            for (int i = 0; i < t.Length; i++)
            {
                int a = ids[t[i]], b = ids[t[i % 3 == 2 ? i - 2 : i + 1]];
                if (a != b) edges.Add(a < b ? (a, b) : (b, a));
            }

            var joints = new List<(Vector3 pivot, float[] mask, float strength)>();
            for (int i = 0; i < bones.Length; i++)
            {
                var name = bones[i].name.Split('_')[^1];
                float strength = name switch {
                    "UpperArm" or "LowerArm" or "UpperLeg" or "LowerLeg" => 1.5f,
                    "Shoulder" or "Spine" or "Chest" or "UpperChest" => .5f,
                    "Hand" or "Foot" => 1f,
                    _ => name.EndsWith("Proximal") || name.EndsWith("Intermediate") || name.EndsWith("Distal") ? .9f : 0f
                };
                if (strength == 0) continue;
                var pivot = bind[i].inverse.MultiplyPoint3x4(Vector3.zero);
                var mask = bones.Select(b => b.IsChildOf(bones[i]) ? 1f : 0f).ToArray();
                joints.Add((pivot, mask, strength));
            }

            var mix = new WeightMix();
            for (int step = 0; step < 10; step++)
            foreach (var (a, b) in edges)
            {
                var mid = (p[a] + p[b]) * .5f;
                float y = Vector3.Dot(mid, up) / unit;
                bool hand = Mathf.Abs(Vector3.Dot(mid, right)) > unit * .22f;
                if (y > .87f || y < .15f) continue;
                float length = Mathf.Max(Vector3.Distance(p[a], p[b]), (hand ? .001f : .0025f) * unit);
                // Allow the legs to separate on a long step and preserve finger articulation.
                float limit = length * (hand ? 1.35f : y < .49f ? 3f : .89f);
                var wa = weights[a];
                var wb = weights[b];
                float worst = 0;
                foreach (var (pivot, mask, strength) in joints)
                {
                    float change = Mathf.Abs(Influence(wa, mask) - Influence(wb, mask));
                    if (change > .001f)
                        worst = Mathf.Max(worst, change * strength * Vector3.Distance(pivot, mid));
                }
                if (worst <= limit) continue;
                float amount = .45f * (1 - limit / worst);
                weights[a] = mix.Lerp(wa, wb, amount);
                weights[b] = mix.Lerp(wb, wa, amount);
            }
            for (int i = 0; i < p.Length; i++) weights[i] = weights[ids[i]];
            mesh.boneWeights = weights;
        }
    }
}
