using System.Collections.Generic;
using UnityEngine;
using Key = UnityEngine.InputSystem.Key;
using Unity.Profiling;
using ObjectTool = Driving.CourtyardObjectEditor.Tool;
using UnityEngine.SceneManagement;

namespace Driving
{
    [DefaultExecutionOrder(-1000)]
    public sealed class SceneModeSwitch : MonoBehaviour
    {
        public const string GamePath = "Assets/Driving/Scenes/DrivingPlayground.unity";
        public const string CourtyardPath = "Assets/Driving/Scenes/NewCourtyard.unity";
        public const string LoadingPath = "Assets/Driving/Scenes/Loading.unity";
        public const string StartupPath = SparringPath;
        internal const string LastSceneKey = "Driving.LastScene.v1";

        public const string TrafficPath = "Assets/Driving/Scenes/TrafficWorkshop.unity";
        public const string SoundPath = "Assets/Driving/Scenes/SoundLibrary.unity";
        public const string ViewerPath = "Assets/Driving/Scenes/ModelViewer.unity";
        public const string WorkshopPath = "Assets/Driving/Scenes/KhrushchevkaWorkshop.unity";

        public const string BenchWorkshopPath = "Assets/Driving/Scenes/BenchWorkshop.unity";

        public const string SparringPath = "Assets/Driving/Scenes/SparringArena.unity";
        public const string StreetWorkshopPath = "Assets/Driving/Scenes/StreetWorkshop.unity";
        public const string CombatPath = "Assets/Driving/Scenes/CombatSandbox.unity";

        public const string RagdollPath = "Assets/Driving/Scenes/RagdollPlayground.unity";
        public const string DamagePath = "Assets/Driving/Scenes/DamagePlayground.unity";
        public const string BusPath = "Assets/Driving/Scenes/BusPlayground.unity";

        static bool interfaceVisible = true;
        public static bool InterfaceVisible
        {
            get => interfaceVisible && !ReelsMode.Active;
            internal set => interfaceVisible = value;
        }
        public static bool IsPaused { get; private set; }
        internal static event System.Action Paused, Resumed;
        static readonly string[] Paths = { CourtyardPath, ViewerPath, WorkshopPath, BenchWorkshopPath, CombatPath, RagdollPath, DamagePath, SparringPath, TrafficPath, SoundPath };
        static readonly string[] Labels = { "Город", "Модели", "Дома", "Скамейки", "Стрельба", "Пешеходы", "Краш-тест", "Полигон", "Трафик", "Звуки" };
        readonly Dictionary<int, List<GameObject>> parkedRoots = new();
        LoadingScreen screen;
        internal bool IsLoading => screen || loadingPath != null;
        string loadingPath;
        string requestedPath;
        [System.NonSerialized] GUIStyle button, hint, fpsStyle;
        float frameSeconds;
        int frameCount;
        internal float DisplayFPS { get; private set; }
        readonly FpsGraph fpsGraph = new();
        bool showFPS;
        bool detailRequested;
        static readonly string[] CarLabels = { "Машины · Авто F11", "Машины · Макс F11", "Машины · Низк F11" };
        static readonly string[] DetailLabels = { "NPC · Авто  F9", "NPC · Макс.  F9", "NPC · Низк.  F9" };
        ProfilerRecorder triangles;
        string triangleLabel = "Треуг.  …";
        GUIStyle triangleStyle;
        const string TapeKey = "Driving.VhsStyle";
        static readonly string[] TapeLabels = { "Стоп-кадр  ›  F8", "Нет сигнала  ›  F8", "Кинескоп  ›  F8", "Перемотка  ›  F8" };
        readonly System.Random tapeRandom = new();
        VhsDropout.Style tapeStyle;
        bool ownsPause, previousAudioPause;
        float previousTimeScale;
        bool slowMotion;
        int slowPercent = 25;
        float normalSpeed, normalFixedStep;
        VhsDropout defeatTape;
        const float AfterFallSeconds = 2f, MaxFallSeconds = 6f;
        WalkingPlayer fallenHero;
        float defeatElapsed, settledElapsed, speedBeforeDefeat;
        bool defeated;

        public static string LastScenePath
        {
            get
            {
                if (CityDriveBenchmark.Active) return CourtyardPath;
                var path = PlayerPrefs.GetString(LastSceneKey, StartupPath);
                if (System.Array.IndexOf(Paths, path) < 0) return StartupPath;
#if UNITY_EDITOR
                if (!Application.isPlaying)
                {
                    bool enabled = System.Array.Exists(UnityEditor.EditorBuildSettings.scenes,
                        scene => scene.enabled && scene.path == path);
                    return enabled && UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEditor.SceneAsset>(path)
                        ? path : StartupPath;
                }
#endif
                return Application.CanStreamedLevelBeLoaded(path) ? path : StartupPath;
            }
        }

        internal static void RememberScene(string path)
        {
            if (CityDriveBenchmark.Active || System.Array.IndexOf(Paths, path) < 0 ||
                PlayerPrefs.GetString(LastSceneKey) == path) return;
            PlayerPrefs.SetString(LastSceneKey, path);
            PlayerPrefs.Save();
        }

        static void OnActiveSceneChanged(Scene previous, Scene next) => RememberScene(next.path);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            var activePath = SceneManager.GetActiveScene().path;
            if (activePath != LoadingPath && activePath != GamePath && System.Array.IndexOf(Paths, activePath) < 0) return;
            var controls = new GameObject("Переключение режима");
            DontDestroyOnLoad(controls);
            var switcher = controls.AddComponent<SceneModeSwitch>();
            if (activePath == LoadingPath)
            {
                var camera = new GameObject("Фон загрузки").AddComponent<Camera>();
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = LoadingScreen.Background;
                camera.cullingMask = 0;
                camera.gameObject.AddComponent<AudioListener>();
                switcher.Load(LastScenePath, LoadSceneMode.Single, true);
            }
        }

        void OnEnable()
        {
            // Unity restores null strings as empty strings on script reload in Play Mode.
            if (loadingPath == string.Empty) loadingPath = null;
            if (requestedPath == string.Empty) requestedPath = null;
            SceneManager.sceneLoaded += OnSceneLoaded;
            if (!Application.isBatchMode) SceneManager.activeSceneChanged += OnActiveSceneChanged;
            triangles = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            tapeStyle = (VhsDropout.Style)Mathf.Clamp(PlayerPrefs.GetInt(TapeKey, 0), 0, TapeLabels.Length - 1);
        }

        void NextDropout()
        {
            tapeStyle = (VhsDropout.Style)(((int)tapeStyle + 1) % TapeLabels.Length);
            PlayerPrefs.SetInt(TapeKey, (int)tapeStyle);
            PlayDropout();
        }

        internal void BeginDefeat(WalkingPlayer hero)
        {
            if (defeated || loadingPath != null) return;
            defeated = true;
            fallenHero = hero;
            defeatElapsed = settledElapsed = 0f;
            speedBeforeDefeat = IsPaused ? previousTimeScale : Time.timeScale;
            if (IsPaused) previousTimeScale *= .5f;
            else Time.timeScale *= .5f;
            defeatTape = StartTape(VhsDropout.Style.Freeze, true);
        }

        internal void CancelDefeat()
        {
            if (!defeated) return;
            defeated = false;
            fallenHero = null;
            if (IsPaused) previousTimeScale = speedBeforeDefeat;
            else Time.timeScale = speedBeforeDefeat;
            if (defeatTape) defeatTape.enabled = false;
            defeatTape = null;
        }

        internal void PlayDropout()
        {
            if (!defeated) StartTape(tapeStyle, false);
        }

        VhsDropout StartTape(VhsDropout.Style style, bool defeat)
        {
            var camera = Camera.main;
            if (!camera || loadingPath != null) return null;
            if (!camera.TryGetComponent<VhsDropout>(out var tape))
                tape = camera.gameObject.AddComponent<VhsDropout>();
            tape.Play(tapeRandom.Next(1024), preview: IsPaused, style: style, defeat: defeat);
            return tape;
        }

        internal CityMap Map { get; } = new();

        void OnDisable()
        {
            ReelsMode.Set(false);
            Map.Dispose(this);
            ViewMenu.Close();
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.activeSceneChanged -= OnActiveSceneChanged;
            fpsGraph.Dispose();
            triangles.Dispose();
            CancelDefeat();
            SetSlowMotion(false, slowPercent);
            SetPaused(false);
        }

        internal void SetSlowMotion(bool enabled, int percent)
        {
            slowPercent = Mathf.Clamp(percent, 5, 100);
            if (!enabled && !slowMotion) return;
            if (!slowMotion)
            {
                normalSpeed = defeated ? speedBeforeDefeat : ownsPause ? previousTimeScale : Time.timeScale;
                normalFixedStep = Time.fixedDeltaTime;
            }
            slowMotion = enabled;
            float factor = enabled ? slowPercent / 100f : 1f;
            // Keep the physics update frequency stable in real time.
            Time.fixedDeltaTime = normalFixedStep * factor;
            float speed = normalSpeed * factor;
            if (defeated)
            {
                speedBeforeDefeat = speed;
                speed *= .5f;
            }
            if (ownsPause) previousTimeScale = speed;
            else Time.timeScale = speed;
        }

        public void SetPaused(bool paused)
        {
            if (paused == ownsPause || (paused && IsPaused)) return;
            if (paused)
            {
                previousTimeScale = Time.timeScale;
                previousAudioPause = AudioListener.pause;
                Time.timeScale = 0f;
                AudioListener.pause = true;
            }
            else
            {
                Time.timeScale = previousTimeScale;
                AudioListener.pause = previousAudioPause;
            }
            ownsPause = IsPaused = paused;
            if (paused) Paused?.Invoke();
            else Resumed?.Invoke();
        }

        internal static Rect ToolbarArea
        {
            get
            {
                float width = Mathf.Min(Screen.width - 8f, Paths.Length * 100 + (Paths.Length - 1) * 4);
                return new Rect((Screen.width - width) / 2, 12, width, 57);
            }
        }

        static Rect FpsRect => new Rect(Mathf.Max(0,Screen.width-150), Mathf.Max(0,Screen.height - FpsGraph.BottomSpace - 166), 138,158);
        static Rect ShowFpsRect => ToolbarArea.x >= 96 ? new Rect(12,12,80,28) : new Rect(12,48,80,22);
        internal static float ControlsBottom => Mathf.Max(ToggleRect.yMax, SlowRect.yMax);
        internal bool ShowFPS => showFPS;
        static bool StackSpeed => Screen.width < 780;
        static Rect ToggleRect => new Rect((Screen.width - 160f) / 2f + (StackSpeed ? 0 : 150), 72f, 160f, 28f);
        internal static Rect SlowRect => new Rect(Screen.width * .5f - (StackSpeed ? 147.5f : 385f),
            StackSpeed ? 104f : 72f, 295f, 28f);

        void DrawSlowMotion()
        {
            var area = SlowRect;
            if (GUI.Button(new Rect(area.x, area.y, 126, 28), "Слоу-мо · T", FlatButtons.Style(slowMotion)))
                SetSlowMotion(!slowMotion, slowPercent);
            GUI.Box(new Rect(area.x + 130, area.y, 165, 28), GUIContent.none);
            float value = GUI.HorizontalSlider(new Rect(area.x + 138, area.y + 6, 106, 18), slowPercent, 5, 100);
            int next = Mathf.RoundToInt(value / 5f) * 5;
            if (next != slowPercent) SetSlowMotion(true, next);
            GUI.Label(new Rect(area.x + 250, area.y + 3, 45, 22), $"{slowPercent}%");
        }

        internal static bool OverTimeControls(Vector2 pixel)
        {
            var buttons = ToggleRect;
            buttons.xMin -= 155f;
            buttons.xMax += 155f;
            return SlowRect.Contains(pixel) || buttons.Contains(pixel);
        }

        internal bool PointerOverControls(Vector2 pixel)
        {
            if (ReelsMode.Active) return false;
            if (showFPS && FpsRect.Contains(pixel)) return true;
            if (!InterfaceVisible) return false;
            return ToolbarArea.Contains(pixel) || OverTimeControls(pixel) || (!showFPS && ShowFpsRect.Contains(pixel));
        }

        internal struct CityToolbar
        {
            readonly Rect area;
            readonly float step, iconWidth;
            float x;

            internal CityToolbar(int count, int icons)
            {
                area = ToolbarArea;
                area.height = 46;
                iconWidth = Mathf.Min(44, area.width / 20);
                step = (area.width - 8 - icons * iconWidth) / count;
                x = area.x + 6;
                var color = GUI.color;
                GUI.color = new Color(.09f, .12f, .16f, .96f);
                GUI.DrawTexture(area, Texture2D.whiteTexture);
                GUI.color = color;
            }

            // CityTools contains seven antialiased 24 px masks in this order.
            enum Icon { Select, Move, Rotate, Grid, Snap, Sun, Moon }
            static Texture2D icons;

            internal void ObjectTools(CourtyardObjectEditor editor, ObjectTool? active)
            {
                if (IconButton(Icon.Select, "Выделить", active == ObjectTool.Select)) Activate(editor, ObjectTool.Select);
                if (IconButton(Icon.Move, "Переместить", active == ObjectTool.Move)) Activate(editor, ObjectTool.Move);
                if (IconButton(Icon.Rotate, "Вращать", active == ObjectTool.Rotate)) Activate(editor, ObjectTool.Rotate);
            }

            static void Activate(CourtyardObjectEditor editor, ObjectTool tool)
            {
                if (Streets.StreetWorkshop.ActiveYard) editor.ExitRoads(true);
                editor.ChooseTool(tool);
            }

            internal void GridTools(CourtyardObjectEditor editor)
            {
                if (IconButton(Icon.Grid, "Сетка", editor.GridVisible)) editor.GridVisible = !editor.GridVisible;
                if (IconButton(Icon.Snap, "Привязка", editor.GridSnap)) editor.GridSnap = !editor.GridSnap;
            }

            internal void Lighting(CourtyardObjectEditor editor)
            {
                if (IconButton(Icon.Sun, "День", !editor.EditorNight)) editor.SetEditorNight(false);
                if (IconButton(Icon.Moon, "Ночь", editor.EditorNight)) editor.SetEditorNight(true);
            }

            bool IconButton(Icon icon, string hint, bool active)
            {
                var rect = new Rect(x, area.y + 6, iconWidth - 4, 34);
                x += iconWidth;
                bool hover = rect.Contains(Event.current.mousePosition);
                bool hit = GUI.Button(rect, GUIContent.none, FlatButtons.Style(active));
                if (Event.current.type != EventType.Repaint) return hit;
                if (!icons) icons = Resources.Load<Texture2D>("CityTools");
                var old = GUI.color;
                GUI.color = active || (hover && GUIUtility.hotControl != 0) ? FlatButtons.Ink :
                    hover ? Color.white : new Color(.87f, .91f, .96f);
                float size = Mathf.Min(24, Mathf.Floor(rect.width - 2));
                var target = new Rect(Mathf.Round(rect.center.x - size / 2), Mathf.Round(rect.center.y - size / 2), size, size);
                GUI.DrawTextureWithTexCoords(target, icons, new Rect((int)icon / 7f, 0, 1f / 7, 1));
                GUI.color = old;
                if (hover) GUI.Label(new Rect(rect.center.x - 55, rect.yMax, 110, 20), hint, GUI.skin.box);
                return hit;
            }

            internal bool Button(string label, bool primary = false)
            {
                var rect = new Rect(x, area.y + 6, step - 4, 34);
                x += step;
                return TextButton(rect, label, primary);
            }

            internal static bool TextButton(Rect rect, string label, bool primary)
            {
                return GUI.Button(rect, label, FlatButtons.Style(primary));
            }
        }

        internal static CourtyardObjectEditor PlacementEditor =>
            Camera.main && Camera.main.TryGetComponent(out CourtyardObjectEditor editor) && editor.MenuOpen ? editor : null;

        static readonly CityViewMenu ViewMenu = new();
        internal static bool ChoosingView => ViewMenu.Blocking || CourtyardObjectEditor.CityDialog;

        void OnGUI()
        {
            if (screen || ReelsMode.Active) return;
            DrawContent();
            if (InterfaceVisible)
            {
                GUI.depth = -1100;
                fpsGraph.Draw();
            }
        }

        void DrawContent()
        {
            if (Map.Open) { Map.Draw(); return; }
            if (CourtyardObjectEditor.CityDialog)
            {
                CourtyardObjectEditor.CityDialog.DrawCities();
                return;
            }
            if (ChoosingView)
            {
                GUI.depth = -1000;
                var evt = Event.current;
                if (evt.isMouse || evt.type == EventType.ScrollWheel || evt.isKey) evt.Use();
            }
            if (!ChoosingView && loadingPath == null) Map.Draw();
            DrawInterface();
            if (ChoosingView) ViewMenu.Draw();
        }

        void DrawInterface()
        {
            using var flatButtons = FlatButtons.Use();
            var camera = Camera.main;
            string current = SceneManager.GetActiveScene().path;
            // The street camera renders only to the right of its panel. Clear the
            // full toolbar before drawing translucent buttons over that viewport.
            if (InterfaceVisible && camera && camera.rect.xMin > 0 &&
                (current == CourtyardPath || current == StreetWorkshopPath))
                Streets.StreetWorkshop.DrawHeaderBackground();
            if (showFPS)
            {
                fpsStyle ??=new GUIStyle(GUI.skin.label) { fontSize=28,fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleCenter };
                var fpsRect=FpsRect;
                GUI.Box(fpsRect,GUIContent.none);
                triangleStyle ??= new GUIStyle(GUI.skin.label) { fontSize=14, alignment=TextAnchor.MiddleCenter };
                if (GUI.Button(new Rect(fpsRect.x, fpsRect.y, 138, 39),
                    DisplayFPS > 0 ? $"{DisplayFPS:0} FPS" : "FPS …", fpsStyle)) showFPS = false;
                GUI.Label(new Rect(fpsRect.x, fpsRect.y + 37, 138, 22), triangleLabel, triangleStyle);
                if (GUI.Button(new Rect(fpsRect.x + 4, fpsRect.y + 62, 130, 28),
                    DetailLabels[(int)CharacterMeshes.Mode])) detailRequested = true;
                if (GUI.Button(new Rect(fpsRect.x + 4, fpsRect.y + 94, 130, 28),
                    WorldAtmosphere.LimitHeadlightShadows ? "Тени фар · Эко F10" : "Тени фар · Стд F10"))
                    ToggleHeadlightShadows();
                if (GUI.Button(new Rect(fpsRect.x + 4, fpsRect.y + 126, 130, 28),
                    CarLabels[(int)VehicleLod.Mode])) ToggleCars();
            }
            if (!InterfaceVisible) return;
            if (!showFPS && GUI.Button(ShowFpsRect,"FPS")) showFPS = true;
            if (loadingPath == null) DrawSlowMotion();
            var toggleRect = ToggleRect;
            if (loadingPath == null && GUI.Button(new Rect(toggleRect.x - 155, 72, 150, 28), IsPaused ? "Продолжить · P" : "Пауза · P"))
                SetPaused(!IsPaused);
            if (loadingPath == null && GUI.Button(new Rect(toggleRect.x + 78, 72, 82, 28),
                "Reels · F12"))
            {
                ReelsMode.Set(true);
                return;
            }
            if (GUI.Button(new Rect(toggleRect.x, 72, 74, 28), "Скрыть H"))
            {
                InterfaceVisible = false;
                return;
            }
            bool onPlayground = current == RagdollPath;
            if (loadingPath == null && GUI.Button(new Rect(toggleRect.xMax + 5, 72, 150, 28), onPlayground ? "Сбросить всех · F5" : "Начать заново · F5"))
                RestartGame();
            var roads = Streets.StreetWorkshop.ActiveYard;
            var placement = PlacementEditor;
            if (roads || placement)
            {
                bool wasEnabled = GUI.enabled;
                GUI.enabled = wasEnabled && !IsPaused && loadingPath == null;
                if (roads) roads.DrawToolbar();
                else placement.DrawToolbar();
                GUI.enabled = wasEnabled;
                return;
            }
            button ??= new GUIStyle(GUI.skin.button) { fontSize = 15, fontStyle = FontStyle.Bold };
            hint ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 11 };
            var toolbar = ToolbarArea;
            float width = (toolbar.width - (Paths.Length - 1) * 4) / Paths.Length;
            button.fontSize = Mathf.Clamp(Mathf.FloorToInt((width - 10) / 5.6f), 10, 15);
            bool enabled = GUI.enabled;

            for (int i = 0; i < Paths.Length; i++)
            {
                GUI.enabled = enabled && loadingPath == null;
                var rect = new Rect(toolbar.x + i * (width + 4), toolbar.y, width, 36);
                if (GUI.Toggle(rect, Paths[i] == current, loadingPath == Paths[i] ? "Загрузка…" : Labels[i], button) && Paths[i] != current)
                    requestedPath = Paths[i];
            }
            GUI.enabled = enabled;
            if (camera && (current==WorkshopPath || current==BenchWorkshopPath))
            {
                var inspect=SceneMeshView.For(camera);
                int choice=GUI.Toolbar(new Rect(toolbar.x,ControlsBottom + 6,toolbar.width,27),(int)inspect.Current,MeshModes);
                if (choice!=(int)inspect.Current) inspect.SetMode((SceneMeshView.Mode)choice);
            }
            float hintWidth = Mathf.Clamp(toolbar.width - 258, 0, 206);
            float left = toolbar.center.x - (hintWidth + 258) / 2;
            GUI.Label(new Rect(left, 49, hintWidth, 20), hintWidth < 190 ? "F2 / Select" : "F2 / Select — следующий режим", hint);
            GUI.enabled = enabled && loadingPath == null;
            if (GUI.Button(new Rect(left + hintWidth + 6, 49, 92, 20), "VHS · F7")) PlayDropout();
            if (GUI.Button(new Rect(left + hintWidth + 102, 49, 156, 20), TapeLabels[(int)tapeStyle]))
                NextDropout();
            GUI.enabled = enabled;
        }

        internal static readonly string[] MeshModes={"Обычный","Сетка","Серый + сетка"};

        void ToggleDetail()
        {
            CharacterMeshes.SetMode((CharacterMeshes.Detail)(((int)CharacterMeshes.Mode + 1) % DetailLabels.Length));
            ResetMeasurement();
        }

        void ToggleHeadlightShadows()
        {
            WorldAtmosphere.SetHeadlightLimit(!WorldAtmosphere.LimitHeadlightShadows);
            ResetMeasurement();
        }

        void ToggleCars()
        {
            VehicleLod.Mode = (VehicleLod.Detail)(((int)VehicleLod.Mode + 1) % CarLabels.Length);
            ResetMeasurement();
        }

        void ResetMeasurement()
        {
            frameSeconds = 0;
            frameCount = 0;
            DisplayFPS = 0;
            triangleLabel = "Треуг.  …";
        }

        // Release pause after camera input so Escape only closes the map.
        void LateUpdate()
        {
            if (Map.Open && DesktopInput.Pressed(Key.Escape)) Map.Close(this);
            if (ReelsMode.Active && Application.isFocused && Cursor.visible) Cursor.visible = false;
        }

        void Update()
        {
            if (screen) return;
            // Switch before skinning, even when the request came from OnGUI.
            if (detailRequested || DesktopInput.Pressed(Key.F9))
            {
                detailRequested = false;
                ToggleDetail();
            }
            if (DesktopInput.Pressed(Key.F11)) ToggleCars();
            if (DesktopInput.Pressed(Key.F10)) ToggleHeadlightShadows();
            fpsGraph.Tick(Time.unscaledDeltaTime);
            frameSeconds+=Time.unscaledDeltaTime; frameCount++;
            if(frameSeconds>=.5f)
            {
                DisplayFPS=frameCount/frameSeconds;
                triangleLabel = triangles.Valid && triangles.Count > 0
                    ? $"Треуг.  {triangles.LastValue:#,0}".Replace(',', ' ') : "Треуг.  —";
                frameSeconds=0; frameCount=0;
            }
            if (CourtyardObjectEditor.CityDialog) return;
            if (!ReelsMode.Active && !ChoosingView && Map.Tick(this, loadingPath == null && !defeated &&
                SceneManager.GetActiveScene().path == CourtyardPath)) return;
            if (loadingPath == null) ViewMenu.Update();
            if (ChoosingView) return;
            bool typing = TrafficWorkshop.Editing;
            if (loadingPath == null && DesktopInput.Pressed(Key.F12)) ReelsMode.Set(!ReelsMode.Active);
            else if (!typing && !ReelsMode.Active && DesktopInput.Pressed(Key.H)) InterfaceVisible = !InterfaceVisible;
            var pad = GamepadControls.Active;
            string destination = requestedPath;
            requestedPath = null;
            if (loadingPath != null) return;
            if (!typing && DesktopInput.Pressed(Key.P)) SetPaused(!IsPaused);
            if (!typing && DesktopInput.Pressed(Key.T)) SetSlowMotion(!slowMotion, slowPercent);
            if (DesktopInput.Pressed(Key.F5)) { RestartGame(); return; }
            if (DesktopInput.Pressed(Key.F8)) NextDropout();
            else if (DesktopInput.Pressed(Key.F7)) PlayDropout();
            if (destination == null && (DesktopInput.Pressed(Key.F2) ||
                (pad != null && pad.selectButton.wasPressedThisFrame)))
            {
                int current = System.Array.IndexOf(Paths, SceneManager.GetActiveScene().path);
                destination = Paths[(current + 1) % Paths.Length];
            }

            if (destination != null) SwitchTo(destination);
            if (!defeated || IsPaused) return;

            float dt = Time.unscaledDeltaTime;
            defeatElapsed += dt;
            if (defeatTape) defeatTape.Advance(dt);

            // A body caught against moving traffic may never completely settle.
            var body = fallenHero ? fallenHero.CurrentRagdoll : null;
            if (defeatElapsed < MaxFallSeconds && body != null && !body.IsSettled())
                settledElapsed = 0f;
            else
                settledElapsed += dt;
            if (settledElapsed >= AfterFallSeconds) ReloadActiveScene();
        }

        static bool RestartInPlace(string path) =>
            path == TrafficPath || path == SoundPath || path == RagdollPath || path == SparringPath || path == CourtyardPath || path == StreetWorkshopPath || path == BusPath;

        Scene transition;

        internal void ChangeCity()
        {
            CancelDefeat();
            SetPaused(false);
            requestedPath = null;
            loadingPath = CourtyardPath;
            screen = gameObject.AddComponent<LoadingScreen>();
            var previous = SceneManager.GetActiveScene();
            // Unity cannot unload the only loaded scene. A temporary scene also
            // keeps parked tabs untouched while the old city's assets are released.
            transition = SceneManager.CreateScene("City transition");
            SceneManager.SetActiveScene(transition);
            screen.ReplaceCity(previous);
        }

        void ReloadActiveScene()
        {
            Load(SceneManager.GetActiveScene().path, LoadSceneMode.Additive);
        }

        internal void RestartGame()
        {
            if (IsLoading) return;
            CancelDefeat();
            SetPaused(false);
            requestedPath = null;
            var active = SceneManager.GetActiveScene().path;
            if (RestartInPlace(active))
            {
                // Reload only this tab while the other modes retain their suspended scenes.
                ReloadActiveScene();
                return;
            }
            parkedRoots.Clear();
            InterfaceVisible = true;
            Load(active == DamagePath ? DamagePath : GamePath, LoadSceneMode.Single);
        }

        internal void SwitchTo(string destination)
        {
            if (IsLoading || destination == SceneManager.GetActiveScene().path) return;
            CancelDefeat();
            var next = SceneManager.GetSceneByPath(destination);
            if (next.isLoaded)
            {
                SetPaused(false);
                Activate(next);
                return;
            }

            if (!Application.CanStreamedLevelBeLoaded(destination))
            {
                Debug.LogError("Scene missing from build settings: " + destination);
                return;
            }
            SetPaused(false);
            Load(destination, LoadSceneMode.Additive);
        }

        void Load(string path, LoadSceneMode mode, bool startup = false)
        {
            loadingPath = path;
            int index = System.Array.IndexOf(Paths, path);
            string title = index >= 0 ? Labels[index] : path == GamePath ? "Двор" : "Улицы";
            screen = gameObject.AddComponent<LoadingScreen>();
            screen.Begin(path, title, mode, startup);
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (CharacterMeshes.Low)
                foreach (var root in scene.GetRootGameObjects()) CharacterMeshes.OnSpawn(root);
            if (scene.path != loadingPath) return;
            CancelDefeat();
            var previous = SceneManager.GetActiveScene();
            if (transition.IsValid() && previous == transition)
            {
                SceneManager.SetActiveScene(scene);
                SceneManager.UnloadSceneAsync(transition);
                transition = default;
            }
            else if (mode == LoadSceneMode.Additive && previous.path == scene.path)
            {
                Suspend(previous);
                SceneManager.SetActiveScene(scene);
                SceneManager.UnloadSceneAsync(previous);
            }
            else if (mode == LoadSceneMode.Additive) Activate(scene);
            loadingPath = null;
            if (screen) screen.Activated();
        }

        void Activate(Scene next)
        {
            var current = SceneManager.GetActiveScene();
            parkedRoots[current.handle] = Suspend(current);
            SceneManager.SetActiveScene(next);
            if (!parkedRoots.Remove(next.handle, out var resume)) return;
            foreach (var root in resume)
                if (root) root.SetActive(true);
        }

        static List<GameObject> Suspend(Scene scene)
        {
            var roots = new List<GameObject>();
            foreach (var root in scene.GetRootGameObjects())
            {
                if (!root.activeSelf) continue;
                roots.Add(root);
                root.SetActive(false);
            }
            return roots;
        }
    }
}
