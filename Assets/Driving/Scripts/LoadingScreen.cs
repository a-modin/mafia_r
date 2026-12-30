using UnityEngine;
using UnityEngine.SceneManagement;

namespace Driving
{
    internal sealed class LoadingScreen : MonoBehaviour
    {
        internal const string PlayStartKey = "Driving.PlayStart";
        internal static readonly Color Background = new Color32(17, 22, 28, 255);
        static readonly Color Gold = new Color32(255, 196, 92, 255);
        static readonly Color Muted = new Color32(178, 191, 203, 255);
        static readonly Color Track = new Color32(53, 63, 74, 255);
        AsyncOperation operation;
        string title, stage, path;
        double start, editorSeconds, activatedAt;
        int progress, sceneWeight;
        bool restoring;
        float speed;
        GUIStyle heading, percent, caption, elapsed;

        double Seconds => editorSeconds + Time.realtimeSinceStartupAsDouble - start;

        internal void Begin(string destination, string name, LoadSceneMode mode, bool startup)
        {
            path = destination;
            title = name;
            stage = "Загрузка сцены";
            start = Time.realtimeSinceStartupAsDouble;
            if (startup)
            {
#if UNITY_EDITOR
                double now = UnityEditor.EditorApplication.timeSinceStartup;
                editorSeconds = System.Math.Max(0, now - UnityEditor.SessionState.GetFloat(PlayStartKey, (float)now));
#else
                start = 0;
#endif
            }
            sceneWeight = path == SceneModeSwitch.CourtyardPath ? 10 : 90;
            operation = SceneManager.LoadSceneAsync(path, mode);
        }

        internal bool OpenEditor { get; private set; }
        bool unloading;

        internal void ReplaceCity(Scene previous)
        {
            OpenEditor = true;
            unloading = true;
            stage = "Выгрузка города";
            title = "Город";
            start = Time.realtimeSinceStartupAsDouble;
            StartCoroutine(ReleaseCity(previous));
        }

        System.Collections.IEnumerator ReleaseCity(Scene previous)
        {
            yield return SceneManager.UnloadSceneAsync(previous, UnloadSceneOptions.UnloadAllEmbeddedSceneObjects);
            stage = "Освобождение памяти";
            yield return Resources.UnloadUnusedAssets();
            unloading = false;
            Begin(SceneModeSwitch.CourtyardPath, title, LoadSceneMode.Additive, false);
        }

        internal void Activated()
        {
            activatedAt = Seconds;
            progress = sceneWeight;
            stage = "Подготовка сцены";
            operation = null;
        }

        internal void BeginCity()
        {
            restoring = true;
            speed = Time.timeScale;
            Time.timeScale = 0;
            stage = "Улицы и покрытие";
        }

        internal void Streets(float fraction) => progress = sceneWeight + Mathf.FloorToInt(65 * fraction);

        internal void Objects(int done, int total)
        {
            progress = 75 + 20 * done / Mathf.Max(1, total);
            stage = $"Объекты города   {done} / {total}";
        }

        internal void Traffic(int done, int total)
        {
            progress = 95 + 4 * done / Mathf.Max(1, total);
            stage = $"Подготовка машин   {done} / {total}";
        }

        internal void EndCity()
        {
            if (!restoring) return;
            Time.timeScale = speed;
            restoring = false;
        }

        void OnDisable() => EndCity();

        void LateUpdate()
        {
            if (unloading) return;
            if (operation != null)
            {
                progress = Mathf.Min(sceneWeight, Mathf.RoundToInt(sceneWeight * operation.progress / .9f));
                if (operation.progress >= .9f) stage = "Подготовка сцены";
                return;
            }
            if (restoring) return;
            if (progress < 100)
            {
                progress = 100;
                stage = "Готово";
                return;
            }
            double total = Seconds;
            Debug.Log($"[Loading] {path}  Всего {total:F2} с · до загрузки {editorSeconds:F2} с · " +
                      $"сцена {activatedAt - editorSeconds:F2} с · подготовка и первый кадр {total - activatedAt:F2} с");
            enabled = false;
            Destroy(this);
        }

        void OnGUI()
        {
            GUI.depth = -10000;
            var evt = Event.current;
            if (evt.isKey || evt.isMouse || evt.type == EventType.ScrollWheel) evt.Use();
            if (evt.type != EventType.Repaint) return;
            heading ??= Style(32, TextAnchor.MiddleLeft, Color.white, true);
            percent ??= Style(32, TextAnchor.MiddleRight, Gold, true);
            caption ??= Style(18, TextAnchor.MiddleLeft, Muted, false);
            elapsed ??= Style(18, TextAnchor.MiddleRight, Muted, false);
            Fill(new Rect(0, 0, Screen.width, Screen.height), Background);
            var matrix = GUI.matrix;
            float scale = Mathf.Min(Screen.width / 700f, Screen.height / 320f, Mathf.Max(1, Screen.height / 1080f));
            GUI.matrix = Matrix4x4.TRS(new Vector3(Screen.width * .5f, Screen.height * .5f, 0),
                Quaternion.identity, new Vector3(scale, scale, 1));
            GUI.Label(new Rect(-280, -66, 420, 50), title, heading);
            GUI.Label(new Rect(140, -66, 140, 50), $"{progress}%", percent);
            Fill(new Rect(-280, 0, 560, 6), Track);
            if (progress > 0) Fill(new Rect(-280, 0, 5.6f * progress, 6), Gold);
            GUI.Label(new Rect(-280, 18, 380, 36), stage, caption);
            GUI.Label(new Rect(100, 18, 180, 36), $"{Seconds:F1} с", elapsed);
            GUI.matrix = matrix;
        }

        static GUIStyle Style(int size, TextAnchor alignment, Color color, bool bold) =>
            new(GUI.skin.label) { fontSize = size, alignment = alignment, normal = { textColor = color },
                fontStyle = bold ? FontStyle.Bold : FontStyle.Normal, padding = new RectOffset() };

        static void Fill(Rect area, Color color) =>
            GUI.DrawTexture(area, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, color, 0, 0);
    }
}
