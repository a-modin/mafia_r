using System.IO;
using System.Collections.Generic;
using UnityEngine;
using Key = UnityEngine.InputSystem.Key;

namespace Driving
{
    public sealed partial class TopDownCamera
    {
        CameraTake take, recording;
        bool playerOpen, playingTake;
        CameraTake pendingDelete;
        float trimStart, trimEnd;
        CameraTake preview;
        float takeTime;
        float smoothing = .5f;
        string takeError;
        readonly List<CameraTake> takes = new();
        Vector2 takeScroll;
        string TakeFolder => Path.Combine(Application.persistentDataPath, "CameraTakes", gameObject.scene.name);

        void LoadTake()
        {
            if (take != null) return;
            try
            {
                if (Directory.Exists(TakeFolder))
                {
                    var files = Directory.GetFiles(TakeFolder, "*.json");
                    System.Array.Sort(files, System.StringComparer.Ordinal);
                    for (int i = files.Length - 1; i >= 0; i--) LoadFile(files[i]);
                }
                string legacy = Path.Combine(Application.persistentDataPath, gameObject.scene.name + "-camera.json");
                if (File.Exists(legacy)) LoadFile(legacy);
            }
            catch (System.Exception e) { TakeError("Ошибка чтения списка", e); }
            take = takes.Count > 0 ? takes[0] : new CameraTake();
        }

        void LoadFile(string path)
        {
            try { takes.Add(CameraTake.Read(path)); }
            catch (System.Exception e) { TakeError("Пропущен повреждённый дубль", e); }
        }

        void TakeError(string message, System.Exception error)
        {
            takeError = message;
            Debug.LogWarning(message + " " + error.Message);
        }

        void StopTake()
        {
            playerOpen = playingTake = false;
            pendingDelete = null;
            preview = null;
            if (recording == null) return;
            var finished = recording;
            recording = null;
            if (finished.Duration <= 0) return;
            SaveTake(finished);
        }

        void SaveTake(CameraTake finished)
        {
            takeError = null;
            take = finished;
            takes.Insert(0, take);
            takeScroll = Vector2.zero;
            try { take.Save(TakeFolder); }
            catch (System.Exception e) { TakeError("Дубль только в памяти", e); }
        }

        void ToggleRecord()
        {
            if (playerOpen) return;
            if (recording != null) { StopTake(); return; }
            takeError = null;
            recording = new CameraTake();
            takeTime = 0;
            recording.Add(0, transform.position, transform.rotation);
        }

        void OpenPlayer(CameraTake clip)
        {
            ReleaseCursor();
            take = clip;
            preview = clip;
            trimStart = takeTime = 0;
            trimEnd = clip.Duration;
            playerOpen = true;
            playingTake = true;
            ShowFrame();
            if (TryGetComponent<CourtyardObjectEditor>(out var editor))
                editor.PrepareOfficerShot(transform.position);
        }

        void TogglePlayback()
        {
            if (recording != null || take.Duration <= 0 || pendingDelete != null) return;
            if (!playerOpen) { OpenPlayer(take); return; }
            if (!playingTake && (takeTime < trimStart || takeTime >= trimEnd)) takeTime = trimStart;
            playingTake = !playingTake;
            ShowFrame();
        }

        void SetRange(float start, float end)
        {
            playingTake = false;
            trimStart = start;
            trimEnd = end;
            preview = start == 0 && end == take.Duration ? take : take.Trim(start, end);
            ShowFrame();
        }

        void ShowFrame()
        {
            bool inside = takeTime >= trimStart && takeTime <= trimEnd;
            var pose = inside ? preview.Evaluate(takeTime - trimStart, smoothing) : take.Evaluate(takeTime, smoothing);
            transform.SetPositionAndRotation(pose.position, pose.rotation);
        }

        void UpdateTake(GamepadControls.Frame pad)
        {
            if (pendingDelete != null) return;
            if (DesktopInput.Pressed(Key.K)) { ToggleRecord(); return; }
            if (DesktopInput.Pressed(Key.L)) { TogglePlayback(); return; }
            if (playerOpen)
            {
                if (playingTake)
                {
                    takeTime = Mathf.Min(trimEnd, takeTime + Time.unscaledDeltaTime);
                    if (takeTime >= trimEnd) playingTake = false;
                }
                ShowFrame();
                return;
            }
            UpdateFreeCamera(pad);
            if (recording == null) return;
            takeTime += Time.unscaledDeltaTime;
            recording.Add(takeTime, transform.position, transform.rotation);
        }

        void DrawTake()
        {
            bool original = GUI.enabled;
            if (pendingDelete != null) { DrawDeleteConfirmation(); return; }
            if (playerOpen) { DrawPlayer(); return; }
            bool busy = recording != null;
            GUI.enabled = original && !busy;
            if (GUI.Button(new Rect(15,43,100,30), "Запись")) ToggleRecord();
            GUI.enabled = original && busy;
            if (GUI.Button(new Rect(120,43,85,30), "Стоп")) StopTake();
            GUI.enabled = original;
            if (GUI.Button(new Rect(210,43,115,30), "Выйти · F")) SetFreeMode(false);

            string status = recording != null ? $"Идёт запись   {takeTime:F1} с" :
                takeError ?? $"Анимации камеры   ·   {takes.Count}";
            GUI.Label(new Rect(15,76,310,22), status);
            GUI.Box(new Rect(15,100,310,110), GUIContent.none);
            if (takes.Count == 0)
            {
                GUI.Label(new Rect(25,112,290,24),"Нажми «Запись» и перемещай камеру.");
                GUI.Label(new Rect(25,137,290,24),"«Стоп» сохранит новый дубль.");
            }
            takeScroll = GUI.BeginScrollView(new Rect(17,102,306,106),takeScroll,
                new Rect(0,0,284,takes.Count * 35));
            int first = Mathf.Max(0, Mathf.FloorToInt(takeScroll.y / 35));
            for (int i = first; i < Mathf.Min(first + 4,takes.Count); i++)
            {
                var clip = takes[i];
                float y = i * 35;
                GUI.Label(new Rect(4,y+5,178,25), $"Дубль {takes.Count-i} · {clip.Duration:F1} с");
                GUI.enabled = original && recording == null;
                if (TakeIcon(new Rect(184,y+3,47,29), false)) OpenPlayer(clip);
                if (TakeIcon(new Rect(237,y+3,47,29), true)) pendingDelete = clip;
                GUI.enabled = original;
            }
            GUI.EndScrollView();
            DrawSmoothing();
            GUI.Label(new Rect(15,294,310,22),"WASD — полёт · Q/E — высота · ПКМ — обзор");
            GUI.Label(new Rect(15,316,310,22),"Shift — ускорение · H — скрыть меню");
        }

        static Texture2D playIcon, trashIcon;

        static bool TakeIcon(Rect rect, bool delete)
        {
            ref Texture2D icon = ref (delete ? ref trashIcon : ref playIcon);
            if (!icon)
            {
                icon = new Texture2D(64, 64, TextureFormat.RGBA32, true)
                {
                    hideFlags = HideFlags.HideAndDontSave,
                    wrapMode = TextureWrapMode.Clamp
                };
                for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++)
                {
                    float dx = Mathf.Abs(x - 31.5f);
                    bool ink = delete
                        ? (y >= 53 && y < 59 && dx < 9) || (y >= 45 && y < 53 && dx < 26) ||
                          (y >= 4 && y < 41 && dx < 20 && (y < 10 || dx >= 14 || (dx >= 3 && dx < 8)))
                        : x >= 13 && x < 58 && Mathf.Abs(y - 31.5f) < (58 - x) * .6f;
                    icon.SetPixel(x,y,ink ? Color.white : Color.clear);
                }
                icon.Apply(true,true);
            }
            bool clicked = GUI.Button(rect, GUIContent.none);
            var tint = delete ? new Color(1f,.55f,.5f) : Color.white;
            if (!GUI.enabled) tint.a = .35f;
            GUI.DrawTexture(new Rect(rect.center.x-10,rect.center.y-10,20,20), icon,
                ScaleMode.ScaleToFit,true,0,tint,0,0);
            return clicked;
        }

        void DrawDeleteConfirmation()
        {
            int number = takes.Count - takes.IndexOf(pendingDelete);
            GUI.Label(new Rect(15,89,310,26), $"Удалить дубль {number} безвозвратно?");
            if (GUI.Button(new Rect(15,122,150,30), "Отмена")) { pendingDelete = null; return; }
            if (!GUI.Button(new Rect(175,122,150,30), "Удалить")) return;
            var clip = pendingDelete;
            StopTake();
            try
            {
                clip.DeleteFile();
                takes.Remove(clip);
                if (take == clip) take = takes.Count > 0 ? takes[0] : new CameraTake();
                takeError = null;
                takeScroll = Vector2.zero;
            }
            catch (System.Exception e) { TakeError("Не удалось удалить дубль", e); }
        }

        void DrawSmoothing()
        {
            GUI.Label(new Rect(15,216,310,22), $"Сглаживание   {smoothing:P0}");
            smoothing = GUI.HorizontalSlider(new Rect(15,241,310,18), smoothing,0,1);
        }

        void DrawPlayer()
        {
            bool original = GUI.enabled;
            int number = takes.Count - takes.IndexOf(take);
            if (GUI.Button(new Rect(15,42,92,27), "К списку")) { StopTake(); return; }
            GUI.Label(new Rect(115,45,210,23), $"Дубль {number}   {takeTime:F2} / {take.Duration:F2} с");
            var timeline = new Rect(15,79,310,18);
            float next = GUI.HorizontalSlider(timeline, takeTime, 0, take.Duration);
            if (next != takeTime)
            {
                playingTake = false;
                takeTime = next;
                ShowFrame();
            }
            GUI.DrawTexture(new Rect(15 + 310 * trimStart / take.Duration, 95,
                310 * (trimEnd - trimStart) / take.Duration, 3), Texture2D.whiteTexture,
                ScaleMode.StretchToFill, true, 0, new Color(.3f,.8f,.9f), 0, 0);

            if (GUI.Button(new Rect(15,104,152,28), playingTake ? "Пауза" : "Воспроизвести")) TogglePlayback();
            if (GUI.Button(new Rect(173,104,152,28), "Стоп"))
            {
                playingTake = false;
                takeTime = trimStart;
                ShowFrame();
            }

            GUI.Label(new Rect(15,136,310,23), $"Обрезка   {trimStart:F2} – {trimEnd:F2} с   ·   {trimEnd-trimStart:F2} с");
            GUI.enabled = original && takeTime < trimEnd;
            if (GUI.Button(new Rect(15,161,100,27), "Отсюда")) SetRange(takeTime, trimEnd);
            GUI.enabled = original && takeTime > trimStart;
            if (GUI.Button(new Rect(120,161,100,27), "Досюда")) SetRange(trimStart, takeTime);
            GUI.enabled = original && preview != take;
            if (GUI.Button(new Rect(225,161,100,27), "Сброс")) SetRange(0, take.Duration);
            GUI.enabled = original;
            GUI.Label(new Rect(15,190,310,23),"Передвинь ползунок и задай границы.");
            DrawSmoothing();
            GUI.enabled = original && preview != take;
            if (GUI.Button(new Rect(15,298,198,30), "Сохранить фрагмент"))
            {
                var clip = preview;
                StopTake();
                SaveTake(clip);
                GUI.enabled = original;
                return;
            }
            GUI.enabled = original;
            if (TakeIcon(new Rect(219,298,106,30), true))
            {
                playingTake = false;
                pendingDelete = take;
            }
        }
    }
}
