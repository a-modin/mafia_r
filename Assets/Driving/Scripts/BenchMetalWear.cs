using System.Linq;
using UnityEngine;

namespace Driving
{
    [ExecuteAlways]
    public sealed class BenchMetalWear : MonoBehaviour
    {
        [Range(0f, 1f)] public float paintWear = 0.2f;
        [Range(0f, 1f)] public float chips = 0.1f;
        [Range(0f, 1f)] public float rust = 0.08f;
        public int variantSeed;
        public bool randomizeOnPlay;
        public Color woodTint = Color.white;

        MeshRenderer[] boards;
        BenchSnow snow;
        BenchBreaks breaks;
        internal float BreakGroundHeight { get; set; }
        internal WalkingPlayer visitor;
        internal int BrokenBoardCount { get; private set; }

        internal void SetSnowDepth(float metres)
        {
            if (!snow && metres > 0f) snow = gameObject.AddComponent<BenchSnow>();
            if (snow) snow.UpdateCover(Boards, metres);
        }

        internal void SetBrokenBoards(int count)
        {
            if (!breaks && count > 0) breaks = gameObject.AddComponent<BenchBreaks>();
            BrokenBoardCount = breaks ? breaks.UpdateBreaks(Boards, count, variantSeed, BreakGroundHeight) : 0;
            if (breaks) Apply();
            if (snow) snow.RefreshBoards(Boards);
        }


        internal static bool IsSeatBoard(MeshRenderer board) =>
            board.name.StartsWith("Seat_Board_", System.StringComparison.Ordinal);

        internal MeshRenderer[] Boards => boards ??= GetComponentsInChildren<MeshRenderer>(true)
            .Where(r => IsSeatBoard(r) ||
                        r.name.StartsWith("Back_Board_", System.StringComparison.Ordinal))
            .OrderBy(r => r.name, System.StringComparer.Ordinal)
            .ToArray();

        internal int SetMissingBoards(int count)
        {
            var planks = Boards;
            if (planks.Length == 0) return 0;
            count = Mathf.Clamp(count, 0, planks.Length);
            var missing = KhrushchevkaWorkshopModel.Pick(planks.Length, (float)count / planks.Length,
                variantSeed ^ 0x39C581B);
            for (int i = 0; i < planks.Length; i++)
                planks[i].enabled = !missing[i];
            SetBrokenBoards(BrokenBoardCount);
            return count;
        }

        static readonly int WearId = Shader.PropertyToID("_Wear");
        static readonly int ChipsId = Shader.PropertyToID("_Chips");
        static readonly int RustId = Shader.PropertyToID("_Rust");
        static readonly int SeedId = Shader.PropertyToID("_VariantSeed");
        static readonly int TintId = Shader.PropertyToID("_Color");
        static readonly int CenterId = Shader.PropertyToID("_MeshCenter");
        static readonly int ExtentId = Shader.PropertyToID("_MeshExtent");
        static readonly int FractureId = Shader.PropertyToID("_HasFracture");
        static readonly int OffsetId = Shader.PropertyToID("_BoardOffset");
        const string IronShader = "Driving/Bench Painted Iron";
        const string WoodShader = "Driving/Bench Painted Wood";

        void Awake()
        {
            if (Application.isPlaying && randomizeOnPlay)
                variantSeed = Random.Range(0, 100000);
            Apply();
        }

        void OnEnable() => Apply();
        void OnValidate() => Apply();
        void OnTransformChildrenChanged()
        {
            boards = null;
            Apply();
        }

        [ContextMenu("Randomize metal wear pattern")]
        public void RandomizePattern()
        {
            variantSeed = Random.Range(0, 100000);
            Apply();
        }

        [ContextMenu("Apply metal wear")]
        public void Apply()
        {
            var block = new MaterialPropertyBlock();
            int part = 0;
            foreach (var renderer in GetComponentsInChildren<MeshRenderer>(true))
            {
                var material = renderer.sharedMaterial;
                if (material == null || material.shader == null)
                    continue;
                bool iron = material.shader.name == IronShader;
                bool wood = material.shader.name == WoodShader;
                if (!iron && !wood) continue;

                renderer.GetPropertyBlock(block);
                block.SetFloat(WearId, paintWear);
                block.SetFloat(ChipsId, chips);
                block.SetFloat(SeedId, variantSeed);
                block.SetFloat(OffsetId, part++);
                BenchBreaks.Fracture fracture = default;
                bool hasFracture = wood && breaks && breaks.TryGetFracture(renderer, out fracture);
                if (renderer.TryGetComponent(out MeshFilter filter) && filter.sharedMesh)
                {
                    var bounds = hasFracture ? fracture.restBounds : filter.sharedMesh.bounds;
                    block.SetVector(CenterId, bounds.center);
                    block.SetVector(ExtentId, bounds.extents);
                }
                if (iron) block.SetFloat(RustId, rust);
                if (wood)
                {
                    block.SetColor(TintId, woodTint);
                    block.SetFloat(FractureId, hasFracture ? 1f : 0f);
                }
                renderer.SetPropertyBlock(block);
            }
        }
    }
}
