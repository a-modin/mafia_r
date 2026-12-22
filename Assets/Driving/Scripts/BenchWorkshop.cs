using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Driving
{
    public sealed class BenchWorkshop : MonoBehaviour
    {
        public BenchMetalWear bench;
        public BenchMetalWear defaults;
        public Camera previewCamera;
        readonly OrbitCamera orbit = new();
        bool initialized, dragging;
        Vector2 scroll;
        string seedText;
        int seedValue;
        int removalSeed;
        internal const float DefaultSnowDepth = .05f;
        internal float SnowDepth { get; private set; } = DefaultSnowDepth;
        internal int DetailLevel { get; private set; }
        MeshFilter[] castingFilters;
        Mesh[] originalCastings;
        internal int TriangleCount => (castingFilters?.Sum(f => (int)f.sharedMesh.GetIndexCount(0) / 3) ?? 0) +
            bench.Boards.Where(r => r.enabled).Sum(r => (int)r.GetComponent<MeshFilter>().sharedMesh.GetIndexCount(0) / 3);

        internal void SetSnowDepth(float metres)
        {
            if (!bench) return;
            SnowDepth = Mathf.Clamp(metres, 0, BenchSnow.MaxDepth);
            bench.SetSnowDepth(SnowDepth);
        }

        internal void SetDetailLevel(int level)
        {
            if (!bench) return;
            if (castingFilters == null)
            {
                castingFilters = BenchDetail.Castings(bench.gameObject);
                originalCastings = castingFilters.Select(f => f.sharedMesh).ToArray();
            }
            level = Mathf.Clamp(level, 0, BenchDetail.Minimum);
            var reduced = BenchDetail.Variant(level);
            if (level != 0 && !reduced) return;
            DetailLevel = level;
            for (int i = 0; i < castingFilters.Length; i++)
            {
                var selected = level == 0 ? originalCastings[i] : reduced;
                castingFilters[i].sharedMesh = selected;
            }
            bench.Apply();
        }

        internal void SetBrokenBoards(int count)
        {
            if (bench) bench.SetBrokenBoards(count);
        }

        internal int MissingBoardCount { get; private set; }
        const float Scale = 2f;
        internal static Rect ControlsArea => new(16, 106, Mathf.Min(420, Screen.width - 32), Mathf.Max(1, Screen.height - 122));

        void LateUpdate()
        {
            if (SceneManager.GetActiveScene() != gameObject.scene || !previewCamera || !bench) return;
            if (!initialized)
            {
                var pivot = bench.transform.TransformPoint(0, .55f, 0);
                orbit.SetTarget(pivot, Vector3.Distance(previewCamera.transform.position, pivot));
                var angles = previewCamera.transform.eulerAngles;
                orbit.SetAngles(angles.y, Mathf.DeltaAngle(0, angles.x));
                initialized = true;
            }
            var pointer = new Vector2(DesktopInput.Position.x, Screen.height - DesktopInput.Position.y);
            bool overView = !SceneModeSwitch.InterfaceVisible ||
                (!ControlsArea.Contains(pointer) && !SceneModeSwitch.ToolbarArea.Contains(pointer) &&
                 !new Rect(0, 70, Screen.width, 65).Contains(pointer));
            if (!DesktopInput.LeftHeld && !DesktopInput.RightHeld) dragging = false;
            if (overView && (DesktopInput.LeftPressed || DesktopInput.RightPressed)) dragging = true;
            orbit.ReadInput(previewCamera, dragging, overView, .04f);
        }

        void OnEnable()
        {
            if (bench) bench.BreakGroundHeight = -.015f;
            SetDetailLevel(DetailLevel);
            SetMissingBoards(MissingBoardCount);
            SetSnowDepth(SnowDepth);
        }

        internal void SetMissingBoards(int count)
        {
            if (!bench) return;
            MissingBoardCount = bench.SetMissingBoards(count);
            removalSeed = bench.variantSeed;
        }

        void OnDisable() => dragging = false;

        public void ResetSettings()
        {
            if (!bench || !defaults) return;
            bench.paintWear = defaults.paintWear;
            bench.chips = defaults.chips;
            bench.rust = defaults.rust;
            bench.variantSeed = defaults.variantSeed;
            bench.randomizeOnPlay = defaults.randomizeOnPlay;
            bench.woodTint = defaults.woodTint;
            seedText = null;
            bench.Apply();
            SetMissingBoards(0);
            SetBrokenBoards(0);
            SetSnowDepth(DefaultSnowDepth);
            SetDetailLevel(0);
        }

        void OnGUI()
        {
            if (!SceneModeSwitch.InterfaceVisible || SceneManager.GetActiveScene() != gameObject.scene || !bench) return;
            using var flatButtons = FlatButtons.Use();
            int boardCount = bench.Boards.Length;
            var matrix = GUI.matrix;
            var area = ControlsArea;
            GUI.matrix = matrix * Matrix4x4.TRS(area.position, Quaternion.identity, new Vector3(Scale, Scale, 1));
            GUILayout.BeginArea(new Rect(0, 0, area.width / Scale, area.height / Scale), GUI.skin.box);
            scroll = GUILayout.BeginScrollView(scroll);
            GUILayout.Label("Мастерская скамеек");
            GUILayout.Label("Дворовая скамейка");
            float previousWear = bench.paintWear, previousChips = bench.chips, previousRust = bench.rust;
            int previousSeed = bench.variantSeed;
            Color previousTint = bench.woodTint;
            bench.paintWear = Slider("Износ краски", bench.paintWear);
            bench.chips = Slider("Сколы", bench.chips);
            bench.rust = Slider("Ржавчина", bench.rust);
            GUILayout.Label($"Отсутствующие доски · {MissingBoardCount} из {boardCount}");
            int missing = Mathf.RoundToInt(GUILayout.HorizontalSlider(MissingBoardCount, 0, boardCount));
            int visibleSeatCount = bench.Boards.Count(board => board.enabled && BenchMetalWear.IsSeatBoard(board));
            GUILayout.Label($"Надломы сиденья · {bench.BrokenBoardCount} из {visibleSeatCount}");
            bool previousGUIState = GUI.enabled;
            GUI.enabled = previousGUIState && visibleSeatCount > 0;
            int broken = Mathf.RoundToInt(GUILayout.HorizontalSlider(bench.BrokenBoardCount, 0,
                Mathf.Max(1, visibleSeatCount)));
            GUI.enabled = previousGUIState;
            GUILayout.Label($"Снег · {SnowDepth * 100f:0.#} см");
            float snowDepth = GUILayout.HorizontalSlider(SnowDepth, 0, BenchSnow.MaxDepth);
            GUILayout.Label($"Полигональность · {TriangleCount:N0} треуг.");
            int detail = BenchDetail.Minimum - Mathf.RoundToInt(GUILayout.HorizontalSlider(
                BenchDetail.Minimum - DetailLevel, 0, BenchDetail.Minimum));
            GUILayout.Label("Seed износа и повреждений");
            if (seedValue != bench.variantSeed) seedText = bench.variantSeed.ToString();
            seedText = GUILayout.TextField(seedText ?? bench.variantSeed.ToString(), 11);
            if (int.TryParse(seedText, out int seed)) bench.variantSeed = seed;
            seedValue = bench.variantSeed;
            bench.randomizeOnPlay = GUILayout.Toggle(bench.randomizeOnPlay, "Случайный Seed при запуске");
            if (GUILayout.Button("Новый вариант"))
            {
                bench.RandomizePattern();
                seedText = bench.variantSeed.ToString();
            }
            GUILayout.Space(6);
            GUILayout.Label("Оттенок краски на досках");
            var tint = bench.woodTint;
            tint.r = Slider("Красный", tint.r);
            tint.g = Slider("Зелёный", tint.g);
            tint.b = Slider("Синий", tint.b);
            bench.woodTint = tint;
            if (previousWear != bench.paintWear || previousChips != bench.chips ||
                previousRust != bench.rust || previousSeed != bench.variantSeed || previousTint != bench.woodTint)
                bench.Apply();
            if (missing != MissingBoardCount || removalSeed != bench.variantSeed)
                SetMissingBoards(missing);
            if (broken != bench.BrokenBoardCount)
                SetBrokenBoards(broken);
            if (snowDepth != SnowDepth)
                SetSnowDepth(snowDepth);
            if (detail != DetailLevel)
                SetDetailLevel(detail);
            if (GUILayout.Button("Сбросить настройки")) ResetSettings();
            GUILayout.Space(6);
            GUILayout.Label("Мышь / стик · вращение");
            GUILayout.Label("Колёсико · приближение");
            GUILayout.EndScrollView();
            GUILayout.EndArea();
            GUI.matrix = matrix;
        }

        static float Slider(string label, float value)
        {
            GUILayout.Label($"{label} · {Mathf.RoundToInt(value * 100)}%");
            return GUILayout.HorizontalSlider(value, 0, 1);
        }
    }
}
