using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Driving
{
    public sealed class SceneModeSwitch : MonoBehaviour
    {
        public const string GamePath = "Assets/Driving/Scenes/DrivingPlayground.unity";
        public const string ViewerPath = "Assets/Driving/Scenes/ModelViewer.unity";
        public const string WorkshopPath = "Assets/Driving/Scenes/KhrushchevkaWorkshop.unity";

        public const string BenchWorkshopPath = "Assets/Driving/Scenes/BenchWorkshop.unity";

        public static bool InterfaceVisible { get; private set; } = true;
        static readonly string[] Paths = { GamePath, ViewerPath, WorkshopPath, BenchWorkshopPath };
        static readonly string[] Labels = { "Игра", "Модели", "Хрущёвки", "Скамейки" };
        readonly Dictionary<int, List<GameObject>> parkedRoots = new();
        string loadingPath;
        string requestedPath;
        GUIStyle button, hint;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (System.Array.IndexOf(Paths, SceneManager.GetActiveScene().path) < 0) return;
            var controls = new GameObject("Переключение режима");
            DontDestroyOnLoad(controls);
            controls.AddComponent<SceneModeSwitch>();
        }

        void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;
        void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;

        internal static Rect ToolbarArea
        {
            get
            {
                float width = Paths.Length * Mathf.Min(100, Screen.width * .14f) + (Paths.Length - 1) * 4;
                return new Rect((Screen.width - width) / 2, 12, width, 57);
            }
        }

        void OnGUI()
        {
            if (!InterfaceVisible) return;
            var toggleRect = new Rect((Screen.width - 160f) / 2f, 72f, 160f, 28f);
            if (GUI.Button(toggleRect, "Скрыть интерфейс · H"))
            {
                InterfaceVisible = false;
                return;
            }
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
            if(Input.GetKeyDown(KeyCode.H)) InterfaceVisible=!InterfaceVisible;
            var pad = Gamepad.current;
            string destination = requestedPath;
            requestedPath = null;
            if (loadingPath != null) return;
            if (destination == null && (Input.GetKeyDown(KeyCode.F2) ||
                (pad != null && pad.selectButton.wasPressedThisFrame)))
            {
                int current = System.Array.IndexOf(Paths, SceneManager.GetActiveScene().path);
                destination = Paths[(current + 1) % Paths.Length];
            }

            if (destination != null) SwitchTo(destination);
        }

        internal void SwitchTo(string destination)
        {
            if (loadingPath != null || destination == SceneManager.GetActiveScene().path) return;
            var next = SceneManager.GetSceneByPath(destination);
            if (next.isLoaded)
            {
                Activate(next);
                return;
            }

            if (!Application.CanStreamedLevelBeLoaded(destination))
            {
                Debug.LogError("Scene missing from build settings: " + destination);
                return;
            }
            loadingPath = destination;
            SceneManager.LoadSceneAsync(destination, LoadSceneMode.Additive);
        }

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            if (scene.path != loadingPath) return;
            Activate(scene);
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
