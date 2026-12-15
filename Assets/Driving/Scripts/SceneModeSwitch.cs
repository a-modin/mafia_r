using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Driving
{
    [DefaultExecutionOrder(-1000)]
    public sealed class SceneModeSwitch : MonoBehaviour
    {
        public const string GamePath = "Assets/Driving/Scenes/DrivingPlayground.unity";
        public const string ViewerPath = "Assets/Driving/Scenes/ModelViewer.unity";
        public const string WorkshopPath = "Assets/Driving/Scenes/KhrushchevkaWorkshop.unity";

        public const string BenchWorkshopPath = "Assets/Driving/Scenes/BenchWorkshop.unity";

        public const string SparringPath = "Assets/Driving/Scenes/SparringArena.unity";
        public const string CombatPath = "Assets/Driving/Scenes/CombatSandbox.unity";

        public const string RagdollPath = "Assets/Driving/Scenes/RagdollPlayground.unity";
        public const string DamagePath = "Assets/Driving/Scenes/DamagePlayground.unity";

        public static bool InterfaceVisible { get; private set; } = true;
        public static bool IsPaused { get; private set; }
        static readonly string[] Paths = { GamePath, ViewerPath, WorkshopPath, BenchWorkshopPath, CombatPath, RagdollPath, DamagePath, SparringPath };
        static readonly string[] Labels = { "Игра", "Модели", "Хрущёвки", "Скамейки", "Стрельба", "Полигон", "Краш-тест", "Спарринг" };
        readonly Dictionary<int, List<GameObject>> parkedRoots = new();
        string loadingPath;
        string requestedPath;
        GUIStyle button, hint, fpsStyle;
        float frameSeconds;
        int frameCount;
        internal float DisplayFPS { get; private set; }
        bool showFPS = true;
        bool ownsPause, previousAudioPause;
        float previousTimeScale;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (System.Array.IndexOf(Paths, SceneManager.GetActiveScene().path) < 0) return;
            var controls = new GameObject("Переключение режима");
            DontDestroyOnLoad(controls);
            controls.AddComponent<SceneModeSwitch>();
        }

        void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;
        void OnDisable()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SetPaused(false);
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
        }

        internal static Rect ToolbarArea
        {
            get
            {
                float width = Mathf.Min(Screen.width - 8f, Paths.Length * 100 + (Paths.Length - 1) * 4);
                return new Rect((Screen.width - width) / 2, 12, width, 57);
            }
        }

        static Rect FpsRect => new Rect(Mathf.Max(0,Screen.width-150), Mathf.Max(0,Screen.height-54), 138,42);
        static Rect ShowFpsRect => new Rect(12,12,80,28);
        static Rect ToggleRect => new Rect((Screen.width - 160f) / 2f, 72f, 160f, 28f);

        internal bool PointerOverControls(Vector2 pixel)
        {
            if (showFPS && FpsRect.Contains(pixel)) return true;
            if (!InterfaceVisible) return false;
            var buttons = ToggleRect;
            buttons.xMin -= 155f;
            buttons.xMax += 155f;
            return ToolbarArea.Contains(pixel) || buttons.Contains(pixel) || (!showFPS && ShowFpsRect.Contains(pixel));
        }

        void OnGUI()
        {
            if (showFPS)
            {
                fpsStyle ??=new GUIStyle(GUI.skin.label) { fontSize=28,fontStyle=FontStyle.Bold,alignment=TextAnchor.MiddleCenter };
                var fpsRect=FpsRect;
                GUI.Box(fpsRect,GUIContent.none);
                if (GUI.Button(fpsRect, DisplayFPS > 0 ? $"{DisplayFPS:0} FPS" : "FPS …", fpsStyle)) showFPS = false;
            }
            if (!InterfaceVisible) return;
            if (!showFPS && GUI.Button(ShowFpsRect,"FPS")) showFPS = true;
            var toggleRect = ToggleRect;
            if (loadingPath == null && GUI.Button(new Rect(toggleRect.x - 155, 72, 150, 28), IsPaused ? "Продолжить · P" : "Пауза · P"))
                SetPaused(!IsPaused);
            if (GUI.Button(toggleRect, "Скрыть интерфейс · H"))
            {
                InterfaceVisible = false;
                return;
            }
            bool onPlayground = SceneManager.GetActiveScene().path == RagdollPath;
            if (loadingPath == null && GUI.Button(new Rect(toggleRect.xMax + 5, 72, 150, 28), onPlayground ? "Сбросить всех · F5" : "Начать заново · F5"))
                RestartGame();
            button ??= new GUIStyle(GUI.skin.button) { fontSize = 15, fontStyle = FontStyle.Bold };
            hint ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 11 };
            var toolbar = ToolbarArea;
            float width = (toolbar.width - (Paths.Length - 1) * 4) / Paths.Length;
            string current = SceneManager.GetActiveScene().path;
            bool enabled = GUI.enabled;

            for (int i = 0; i < Paths.Length; i++)
            {
                GUI.enabled = enabled && loadingPath == null && Paths[i] != current;
                var rect = new Rect(toolbar.x + i * (width + 4), toolbar.y, width, 36);
                if (GUI.Button(rect, loadingPath == Paths[i] ? "Загрузка…" : Labels[i], button))
                    requestedPath = Paths[i];
            }
            GUI.enabled = enabled;
            var camera=Camera.main;
            if (camera && (current==WorkshopPath || current==BenchWorkshopPath))
            {
                var inspect=SceneMeshView.For(camera);
                int choice=GUI.Toolbar(new Rect(toolbar.x,106,toolbar.width,27),(int)inspect.Current,MeshModes);
                if (choice!=(int)inspect.Current) inspect.SetMode((SceneMeshView.Mode)choice);
            }
            GUI.Label(new Rect(toolbar.x, 49, toolbar.width, 20), "F2 / Select — следующий режим", hint);
        }

        internal static readonly string[] MeshModes={"Обычный","Сетка","Серый + сетка"};

        void Update()
        {
            frameSeconds+=Time.unscaledDeltaTime; frameCount++;
            if(frameSeconds>=.5f)
            {
                DisplayFPS=frameCount/frameSeconds;
                frameSeconds=0; frameCount=0;
            }
            if(Input.GetKeyDown(KeyCode.H)) InterfaceVisible=!InterfaceVisible;
            var pad = Gamepad.current;
            string destination = requestedPath;
            requestedPath = null;
            if (loadingPath != null) return;
            if (Input.GetKeyDown(KeyCode.P)) SetPaused(!IsPaused);
            if (Input.GetKeyDown(KeyCode.F5)) { RestartGame(); return; }
            if (destination == null && (Input.GetKeyDown(KeyCode.F2) ||
                (pad != null && pad.selectButton.wasPressedThisFrame)))
            {
                int current = System.Array.IndexOf(Paths, SceneManager.GetActiveScene().path);
                destination = Paths[(current + 1) % Paths.Length];
            }

            if (destination != null) SwitchTo(destination);
        }

        internal void RestartGame()
        {
            SetPaused(false);
            requestedPath = null;
            var active = SceneManager.GetActiveScene().path;
            if (active == RagdollPath || active == SparringPath)
            {
                // Load a fresh round while the other modes retain their suspended scenes.
                loadingPath = active;
                SceneManager.LoadSceneAsync(active, LoadSceneMode.Additive);
                return;
            }
            parkedRoots.Clear();
            InterfaceVisible = true;
            loadingPath = SceneManager.GetActiveScene().path == DamagePath ? DamagePath : GamePath;
            SceneManager.LoadSceneAsync(loadingPath, LoadSceneMode.Single);
        }

        internal void SwitchTo(string destination)
        {
            if (loadingPath != null || destination == SceneManager.GetActiveScene().path) return;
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
            loadingPath = destination;
            SetPaused(false);
            SceneManager.LoadSceneAsync(destination, LoadSceneMode.Additive);
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.path != loadingPath) return;
            var previous = SceneManager.GetActiveScene();
            if (mode == LoadSceneMode.Additive && previous.path == scene.path &&
                (scene.path == RagdollPath || scene.path == SparringPath))
            {
                Suspend(previous);
                SceneManager.SetActiveScene(scene);
                SceneManager.UnloadSceneAsync(previous);
            }
            else if (mode == LoadSceneMode.Additive) Activate(scene);
            loadingPath = null;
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
