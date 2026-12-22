using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    public sealed partial class MarketCrate : MonoBehaviour
    {
        const float RowPitch = .075f;
        // Two slots per height, spread over all four walls. Break from the start,
        // remove from the end so changing one count leaves the other set in place.
        static readonly int[] DefaultOrder = { 6, 12, 0, 16, 2, 5, 13, 18, 4, 19, 1, 3, 7, 8, 9, 10, 11, 14, 15, 17 };
        readonly List<int> order = new(20);
        static readonly System.Random random = new();
        internal int LayoutSeed { get; private set; }
        readonly MeshFilter[] rails = new MeshFilter[20];
        readonly Mesh[] intact = new Mesh[20], fragments = new Mesh[20];
        readonly List<(Transform nail, int slot)> nails = new();
        readonly List<(Transform post, Vector3 scale)> posts = new();
        Material wood, iron;
        public int Rows { get; private set; } = 4;
        public float Wear { get; private set; } = .5f;
        public int Broken { get; private set; }
        public int Missing { get; private set; }
        public int DamageLimit => IsPallet ? PalletDamageLimit : Rows * 2;
        internal static float HeightForRows(int rows) => .25f + RowPitch * (rows - 3);

        internal static Vector3 BoxSize(float height) => new(.605f, height, .405f);

        internal void FitCollider(BoxCollider box)
        {
            float height = IsPallet ? PalletHeight : HeightForRows(Rows);
            box.size = IsPallet ? new Vector3(1.2f, height, .8f) : BoxSize(height);
            box.center = Vector3.up * (height * .5f);
        }

        public void Initialize(int layoutSeed = 0)
        {
            LayoutSeed = layoutSeed;
            wood = new Material(Resources.Load<Shader>("MarketCrate/CrateWood"))
            {
                name = "Дерево ящика",
                mainTexture = Resources.Load<Texture2D>("MarketCrate/PineWood")
            };
            wood.SetTexture("_AgedTex", Resources.Load<Texture2D>("MarketCrate/WeatheredPine"));
            iron = new Material(Shader.Find("Standard")) { name = "Гвозди ящика" };

            foreach (var part in GetComponentsInChildren<MeshRenderer>(true))
            {
                bool nail = part.name.StartsWith("Гвоздь");
                bool rail = part.name.StartsWith("Продольная доска") || part.name.StartsWith("Торцевая доска");
                if (part.name.StartsWith("Угловая стойка"))
                    posts.Add((part.transform, part.transform.localScale));
                part.sharedMaterial = nail ? iron : wood;
                Register(part, nail, rail);
                if ((!rail && !nail) || part.transform.localPosition.y < .19f) continue;

                for (int row = 1; row <= 2; row++)
                {
                    var copy = Instantiate(part, part.transform.parent);
                    copy.name = part.name + " extra " + row;
                    copy.transform.localPosition += Vector3.up * (RowPitch * row);
                    Register(copy, nail, rail);
                }
            }
            SetRows(Rows);
            SetWear(Wear);
            if (!TryGetComponent<CourtyardPropSnow>(out _)) gameObject.AddComponent<CourtyardPropSnow>();
        }

#if UNITY_EDITOR
        // Unity does not restore readonly collections on a Play Mode reload.
        void OnEnable()
        {
            if (!wood || order.Count != 0) return;
            foreach (var part in GetComponentsInChildren<MeshRenderer>(true))
            {
                if (pallet && part.transform.IsChildOf(pallet.transform)) continue;
                if (part.name.StartsWith("Угловая стойка"))
                {
                    var scale = part.transform.localScale;
                    scale.z /= 1 + RowPitch * (Rows - 3) / .25f;
                    posts.Add((part.transform, scale));
                }
                bool rail = part.name.StartsWith("Продольная доска") || part.name.StartsWith("Торцевая доска");
                if (rail || part.name.StartsWith("Гвоздь")) Register(part, !rail, rail);
            }
            ArrangeSlots();
        }
#endif

        void Register(MeshRenderer part, bool nail, bool rail)
        {
            Vector3 center = part.transform.localPosition;
            bool side = rail && Mathf.Abs(center.x) > .2f;
            int row = Mathf.RoundToInt((center.y - .065f) / RowPitch);
            int face = side ? (center.x > 0 ? 2 : 3) : (center.z < 0 ? 0 : 1);
            int index = face * 5 + row;
            if (nail)
            {
                nails.Add((part.transform, index));
                return;
            }
            if (rail)
            {
                rails[index] = part.GetComponent<MeshFilter>();
                intact[index] = rails[index].sharedMesh;
            }
            MapWood(part, rail ? index : -1);
        }

        // Each rail samples a different strip, with a fixed pattern on both faces.
        static void MapWood(MeshRenderer part, int index = -1)
        {
            Vector3 center = part.transform.localPosition;
            var block = new MaterialPropertyBlock();
            block.SetVector("_Center", new Vector4(center.x, center.y, center.z, part.transform.localScale.z));
            if (index >= 0)
            {
                block.SetVector("_Rail", new Vector4(index >= 10 ? .19f : .30f, .06f + (index * 7 % 20) * .046f,
                    index % 2 == 0 ? 1 : -1, index == 1 ? 1 : index == 6 ? -.85f : 0));
            }
            part.SetPropertyBlock(block);
        }

        public void SetRows(int rows) => SetLayout(rows, LayoutSeed, Broken, Missing, IsPallet);

        internal void SetLayout(int rows, int seed, int broken, int missing, bool palletMode = false)
        {
            ShowPallet(palletMode);
            LayoutSeed = seed;
            Rows = Mathf.Clamp(rows, 3, 5);
            ArrangeSlots();
            float extra = RowPitch * (Rows - 3);
            foreach (var (post, scale) in posts)
            {
                // In the Blender export, local Z runs along the post.
                post.localScale = new Vector3(scale.x, scale.y, scale.z * (1f + extra / .25f));
                var center = post.localPosition;
                center.y = (.25f + extra) * .5f;
                post.localPosition = center;
                MapWood(post.GetComponent<MeshRenderer>());
            }
            SetDamage(broken, missing);
        }

        void ArrangeSlots()
        {
            order.Clear();
            if (IsPallet) order.AddRange(PalletOrder);
            else foreach (int slot in DefaultOrder)
                if (slot % 5 < Rows) order.Add(slot);
            if (LayoutSeed == 0) return;
            var shuffle = new System.Random(LayoutSeed);
            for (int i = order.Count - 1; i > 0; i--)
            {
                int j = shuffle.Next(i + 1);
                (order[i], order[j]) = (order[j], order[i]);
            }
        }

        public void ShuffleDamage()
        {
            if (Broken + Missing == 0) return;
            // Even a single damaged board must move on every click.
            int DamageMask()
            {
                int mask = 0;
                for (int i = 0; i < DamageLimit; i++)
                    if (i < Broken || i >= DamageLimit - Missing) mask |= 1 << order[i];
                return mask;
            }
            int previous = DamageMask();
            do
            {
                LayoutSeed = random.Next(1, int.MaxValue);
                ArrangeSlots();
            } while (DamageMask() == previous);
            SetDamage(Broken, Missing);
        }

        public void SetDamage(int broken, int missing)
        {
            Broken = Mathf.Clamp(broken, 0, DamageLimit);
            Missing = Mathf.Clamp(missing, 0, DamageLimit - Broken);
            RefreshDamage(0, 0);
        }

        internal void DamageFromImpact()
        {
            // The editor reserves half the rails. Use the other half for additional
            // impact damage, keeping every existing gap and fracture in place.
            int target = Mathf.RoundToInt(DamageLimit * .6f);
            int extraBroken = Mathf.Max(0, target - Broken);
            int extraMissing = Mathf.Max(0, target - Missing);
            RefreshDamage(extraBroken, extraMissing);
            Broken += extraBroken;
            Missing += extraMissing;
        }

        void RefreshDamage(int extraBroken, int extraMissing)
        {
            for (int i = 0; i < (IsPallet ? boards.Length : rails.Length); i++)
            {
                int rank = order.IndexOf(i);
                bool visible = rank >= 0 && rank < order.Count - extraMissing &&
                    (rank >= DamageLimit || rank < DamageLimit - Missing);

                bool split = visible && (rank < Broken || rank >= DamageLimit && rank < DamageLimit + extraBroken);
                if (IsPallet)
                {
                    UpdatePalletBoard(i, visible, split);
                    continue;
                }
                var rail = rails[i];
                rail.gameObject.SetActive(visible);
                if (split && !fragments[i]) fragments[i] = BreakRail(intact[i], i, i < 10 ? 0 : 1);
                rail.sharedMesh = split ? fragments[i] : intact[i];
            }
            if (!IsPallet) UpdateCrateNails();
            if (TryGetComponent<CourtyardPropSnow>(out var snow)) snow.SurfaceChanged();
        }

        void UpdateCrateNails()
        {
            foreach (var (nail, slot) in nails)
            {
                var rail = rails[slot];
                bool attached = rail.sharedMesh == intact[slot] ||
                    Mathf.Sign(nail.localPosition.x) == Mathf.Sign(rail.sharedMesh.bounds.center.x);
                nail.gameObject.SetActive(rail.gameObject.activeSelf && attached);
            }
        }

        // Keep the fixed end and its bevel. The other end has closely spaced loops
        // across the grain, which form a solid, splintered edge near the midpoint.
        static Mesh BreakRail(Mesh original, int slot, int axis)
        {
            Mesh mesh = Instantiate(original);
            var extents = mesh.bounds.extents;
            float half = extents[axis];
            float direction = slot % 2 == 0 ? 1f : -1f;
            var vertices = mesh.vertices;
            var uv = mesh.uv;
            for (int i = 0; i < vertices.Length; i++)
            {
                float x = vertices[i][axis] * direction;
                float y = vertices[i].z / extents.z;
                float grain = Mathf.PerlinNoise(slot + .37f, Mathf.Round(y * 10) * .68f + 12);
                float tip = (grain - .5f) * .34f + y * .065f;
                float along = Mathf.InverseLerp(-half, half, x);
                float cut = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.6f, .98f, x / half));
                vertices[i][axis] = direction * half * (along - 1 + tip * cut);
                uv[i].x = .5f + (uv[i].x - .5f) * .5f - direction * .225f;
            }
            mesh.vertices = vertices;
            mesh.uv = uv;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        public void SetWear(float wear)
        {
            Wear = Mathf.Clamp01(wear);
            wood.SetFloat("_Wear", Wear);
            float rust = Mathf.SmoothStep(0f, 1f, Wear);
            iron.color = Color.Lerp(new Color(.72f, .72f, .73f), new Color(.22f, .105f, .055f), rust);
            iron.SetFloat("_Metallic", Mathf.Lerp(.65f, .1f, rust));
            iron.SetFloat("_Glossiness", Mathf.Lerp(.5f, .08f, rust));
        }

        static void Release(Object asset)
        {
            if (!asset) return;
            if (Application.isPlaying) Destroy(asset);
            else DestroyImmediate(asset);
        }

        void OnDestroy()
        {
            foreach (var mesh in fragments) Release(mesh);
            if (brokenBoards != null) foreach (var mesh in brokenBoards) Release(mesh);
            Release(wood);
            Release(iron);
        }
    }
}
