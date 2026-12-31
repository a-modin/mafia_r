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

        internal string InitialBoards { get; private set; }

        internal static string BoardRecipe(int seed, int missing, int broken, float ground = 0) =>
            missing == 0 && broken == 0 ? "intact" : $"{seed}|{missing}|{broken}|{ground:R}";

        internal bool ApplyInitialBoards(int missing, int broken)
        {
            randomizeOnPlay = false;
            var recipe = BoardRecipe(variantSeed, missing, broken, BreakGroundHeight);
            if (InitialBoards == recipe) { Apply(); return true; }
            bool restored = false;
            if (missing == 0 && broken == 0)
            {
                if (breaks) breaks.ClearVariants();
                foreach (var board in Boards) board.enabled = true;
                BrokenBoardCount = 0;
            }
            else
            {
                if (!breaks) breaks = gameObject.AddComponent<BenchBreaks>();
                string path = CityBake.PathFor("bench1", recipe);
                restored = CityBake.Read(path, reader =>
                    BrokenBoardCount = breaks.Restore(reader, Boards, variantSeed));
                if (!restored)
                {
                    breaks.ClearVariants();
                    SelectMissing(missing);
                    BrokenBoardCount = breaks.UpdateBreaks(Boards, broken, variantSeed, BreakGroundHeight);
                    CityBake.Write(path, writer => breaks.Save(writer, Boards));
                }
            }
            shadowDirty = true;
            InitialBoards = recipe;
            Apply();
            if (snow) snow.RefreshBoards(Boards);
            return restored;
        }

        internal void SetSnowDepth(float metres)
        {
            if (!snow && metres > 0f) snow = gameObject.AddComponent<BenchSnow>();
            if (snow) snow.UpdateCover(Boards, metres);
        }

        internal void SetBrokenBoards(int count)
        {
            shadowDirty = true;
            InitialBoards = null;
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
            int removed = SelectMissing(count);
            SetBrokenBoards(BrokenBoardCount);
            return removed;
        }

        int SelectMissing(int count)
        {
            var planks = Boards;
            if (planks.Length == 0) return 0;
            count = Mathf.Clamp(count, 0, planks.Length);
            var missing = KhrushchevkaWorkshopModel.Pick(planks.Length, (float)count / planks.Length,
                variantSeed ^ 0x39C581B);
            for (int i = 0; i < planks.Length; i++)
                planks[i].enabled = !missing[i];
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

        // Keep individual slats for picking, paint and fracture. Their opaque
        // shadow pass has no vertex displacement or alpha test, so every light
        // can draw the exact same triangles in one submission per bench.
        Mesh boardShadow;
        Material shadowMaterial;
        MeshRenderer[] shadowBoards;
        bool shadowDirty = true;

        void LateUpdate()
        {
            if (!Application.IsPlaying(gameObject) || gameObject.scene.path != SceneModeSwitch.CourtyardPath) return;
            if (shadowDirty) RebuildBoardShadow();
            if (shadowBoards == null) return;
            var parameters = new RenderParams(shadowMaterial)
            {
                shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly,
                layer = gameObject.layer
            };
            Graphics.RenderMesh(parameters, boardShadow, 0, transform.localToWorldMatrix);
        }

        internal Mesh RebuildBoardShadow()
        {
            RestoreBoardShadows();
            shadowDirty = false;
            var slats = Boards;
            if (slats.Length < 2) return null;
            var toBench = transform.worldToLocalMatrix;
            int count = 0;
            foreach (var board in slats)
            {
                if (!board.enabled || !board.gameObject.activeInHierarchy) continue;
                var material = board.sharedMaterial;
                if (board.forceRenderingOff || board.gameObject.layer != gameObject.layer ||
                    board.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.On ||
                    !material || material.shader.name != WoodShader ||
                    !board.TryGetComponent<MeshFilter>(out var filter) || !filter.sharedMesh ||
                    !filter.sharedMesh.isReadable || filter.sharedMesh.subMeshCount != 1 ||
                    (toBench * board.localToWorldMatrix).determinant <= 0) return null;
                shadowMaterial = material;
                count++;
            }
            if (count < 2) return null;
            var parts = new CombineInstance[count];
            var sources = new MeshRenderer[count];
            int i = 0;
            foreach (var board in slats)
            {
                if (!board.enabled || !board.gameObject.activeInHierarchy) continue;
                sources[i] = board;
                parts[i++] = new CombineInstance
                {
                    mesh = board.GetComponent<MeshFilter>().sharedMesh,
                    transform = toBench * board.localToWorldMatrix
                };
            }
            if (!boardShadow) boardShadow = new Mesh { name = "Bench board shadows" };
            boardShadow.Clear();
            boardShadow.CombineMeshes(parts);
            shadowBoards = sources;
            foreach (var board in sources) board.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return boardShadow;
        }

        void RestoreBoardShadows()
        {
            if (shadowBoards == null) return;
            foreach (var board in shadowBoards)
                if (board) board.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            shadowBoards = null;
        }

        void OnDisable()
        {
            RestoreBoardShadows();
            shadowDirty = true;
        }

        void OnDestroy()
        {
            if (!boardShadow) return;
            if (Application.isPlaying) Destroy(boardShadow);
            else DestroyImmediate(boardShadow);
        }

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
            shadowDirty = true;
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
