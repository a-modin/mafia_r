using System;
using System.IO;
using UnityEngine;

namespace Driving
{
    public sealed partial class CourtyardObjectEditor
    {
        const string LayoutFormat = "DrivingPlayground.Layout";
        string FileName => streets ? "new-courtyard" + CityFileSuffix + ".json" : "courtyard-layout.json";
        string CurrentFormat => streets ? YardFormat : LayoutFormat;
        string LayoutKey => streets ? YardKey : SaveKey;

        [Serializable]
        sealed class BenchSettings
        {
            public int seed, missing, broken;
            public float wear, chips, rust;
            public Color tint;

            public static BenchSettings Capture(BenchMetalWear bench)
            {
                int missing = 0;
                foreach (var board in bench.Boards)
                    if (!board.enabled) missing++;
                return new BenchSettings
                {
                    seed = bench.variantSeed, missing = missing, broken = bench.BrokenBoardCount,
                    wear = bench.paintWear, chips = bench.chips, rust = bench.rust, tint = bench.woodTint
                };
            }

            public bool Matches(BenchSettings other) =>
                seed == other.seed && missing == other.missing && broken == other.broken &&
                wear == other.wear && chips == other.chips && rust == other.rust && tint == other.tint;

            public BenchSettings Variant(BenchMetalWear bench)
            {
                var copy = (BenchSettings)MemberwiseClone();
                if (missing == 0 || broken == 0)
                {
                    copy.seed = Guid.NewGuid().GetHashCode();
                    return copy;
                }
                var boards = bench.Boards;
                // Missing seat boards reduce the number of possible fractures.
                for (int attempt = 0; attempt < 64; attempt++)
                {
                    int candidate = Guid.NewGuid().GetHashCode();
                    var removed = KhrushchevkaWorkshopModel.Pick(boards.Length,
                        (float)missing / Mathf.Max(1, boards.Length), candidate ^ 0x39C581B);
                    int seats = 0;
                    for (int i = 0; i < boards.Length; i++)
                        if (!removed[i] && BenchMetalWear.IsSeatBoard(boards[i])) seats++;
                    if (seats < broken) continue;
                    copy.seed = candidate;
                    break;
                }
                return copy;
            }

            public void Apply(BenchMetalWear bench)
            {
                bench.variantSeed = seed;
                bench.paintWear = Mathf.Clamp01(wear);
                bench.chips = Mathf.Clamp01(chips);
                bench.rust = Mathf.Clamp01(rust);
                bench.woodTint = tint;
                bench.ApplyInitialBoards(missing, broken);
            }
        }

        BenchMetalWear seedBench;
        string benchSeedText;
        int benchSeedValue;

        void DrawBenchSettings(BenchMetalWear bench)
        {
            var original = BenchSettings.Capture(bench);
            var settings = BenchSettings.Capture(bench);
            settings.wear = Setting("Износ краски", settings.wear);
            settings.chips = Setting("Сколы", settings.chips);
            settings.rust = Setting("Ржавчина", settings.rust);
            GUILayout.Label($"Отсутствующие доски · {settings.missing}");
            settings.missing = Mathf.RoundToInt(GUILayout.HorizontalSlider(settings.missing, 0, bench.Boards.Length));
            int seats = 0;
            foreach (var board in bench.Boards)
                if (board.enabled && BenchMetalWear.IsSeatBoard(board)) seats++;
            GUILayout.Label($"Надломы сиденья · {settings.broken}");
            settings.broken = seats > 0 ? Mathf.RoundToInt(GUILayout.HorizontalSlider(settings.broken, 0, seats)) : 0;
            if (seedBench != bench || benchSeedValue != bench.variantSeed)
                benchSeedText = bench.variantSeed.ToString();
            seedBench = bench;
            GUILayout.Label("Seed износа и повреждений");
            GUI.SetNextControlName("Bench seed");
            benchSeedText = GUILayout.TextField(benchSeedText, 11);
            if (int.TryParse(benchSeedText, out int seed)) settings.seed = seed;
            if (GUILayout.Button("Новый вариант износа"))
            {
                settings = settings.Variant(bench);
                benchSeedText = settings.seed.ToString();
            }
            benchSeedValue = settings.seed;
            settings.tint.r = Setting("Красный оттенок краски", settings.tint.r);
            settings.tint.g = Setting("Зелёный оттенок краски", settings.tint.g);
            settings.tint.b = Setting("Синий оттенок краски", settings.tint.b);
            if (settings.Matches(original)) return;

            RememberSettings(selected);
            settings.Apply(bench);
            selected.item.bench = BenchSettings.Capture(bench);
            selected.item.damage = Mathf.RoundToInt(100f * (selected.item.bench.missing + selected.item.bench.broken)
                / Mathf.Max(1, bench.Boards.Length));
            savePending = true;
        }

        static float Setting(string label, float amount)
        {
            GUILayout.Label($"{label} · {Mathf.RoundToInt(amount * 100f)}%");
            return GUILayout.HorizontalSlider(amount, 0, 1);
        }

        static bool EditingSeedField() => GUI.GetNameOfFocusedControl() is "House seed" or "Bench seed";

        Vector3 pasteAnchor;
        float pasteSpacing, pasteRowSpacing;
        int lastPasteFrame = -1;
        bool textFieldActive;

        void HandleClipboardKeys()
        {
            var evt = Event.current;
            if (EditingSeedField()) return;
            bool shortcut = evt.type == EventType.KeyDown && (evt.command || evt.control);
            bool copying = shortcut && evt.keyCode == KeyCode.C || evt.commandName == "Copy";
            bool pasting = shortcut && evt.keyCode == KeyCode.V || evt.commandName == "Paste";
            if ((!copying || selected == null || !selected.root) && (!pasting || clipboard == null)) return;
            if (evt.type == EventType.ValidateCommand) { evt.Use(); return; }
            if (!shortcut && evt.type != EventType.ExecuteCommand) return;
            if (copying) CopySelected();
            else if (pasting) PasteOnce();
            evt.Use();
        }

        void CopySelected()
        {
            if (!SafeToEdit(selected))
            {
                status = "Выйди из машины, чтобы скопировать её";
                return;
            }
            var item = selected.item;
            clipboard = new Item
            {
                model = item.model, damage = item.damage, crate = item.crate, pile = item.pile, kiosk = item.kiosk, garage = item.garage,
                boothOpening = item.boothOpening,
                fenceCount = item.fenceCount, fenceWear = item.fenceWear, fenceSnow = item.fenceSnow, fenceWire = item.fenceWire,
                fenceReversed = item.fenceReversed,
                dentSeed = item.dentSeed, dentCount = item.dentCount,
                lindenHeight = item.lindenHeight, shellWear = item.shellWear, sandboxSeed = item.sandboxSeed,
                signal = item.signal, signalSettings = item.signalSettings, signalSnowDepth = item.signalSnowDepth,
                grandmotherOutfit = item.grandmotherOutfit, noCollisions = item.noCollisions,
                Angles = selected.space ? (selected.space.rotation * item.Rotation).eulerAngles : item.Angles,
                source = string.IsNullOrEmpty(item.source) ? item.original : item.source
            };
            clipboard.CaptureSnow(selected.root);
            clipboard.CaptureGrime(selected.root);
            clipboard.CaptureVehicleSetup(selected.root, weather && weather.VehicleLightsOn);
            if (selected.root.TryGetComponent<KhrushchevkaWorkshop>(out var house))
                clipboard.house = house.CaptureSettings();
            if (selected.root.TryGetComponent<BenchMetalWear>(out var bench))
                clipboard.bench = BenchSettings.Capture(bench);
            if ((Model)item.model == Model.StreetLamp && weather)
                clipboard.lamp = weather.CaptureStreetLampSettings(selected.root);
            if (selected.root.TryGetComponent<VehiclePaint>(out var paint))
            {
                clipboard.hasPaint = true;
                clipboard.paintIndex = paint.colourIndex;
                clipboard.brushGuard = paint.BrushGuardInstalled;
            }
            pasteAnchor = selected.root.transform.position;
            var bounds = MeasureLocalBounds(selected);
            var worldBounds = new Bounds(pasteAnchor, Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                worldBounds.Encapsulate(selected.root.transform.TransformPoint(BoundsCorner(bounds, i)));
            }
            pasteSpacing = Mathf.Max(1f, worldBounds.size.x + .6f) * (pasteAnchor.x > 0 ? -1f : 1f);
            pasteRowSpacing = Mathf.Max(1f, worldBounds.size.z + .6f) * (pasteAnchor.z > 0 ? -1f : 1f);
            status = "Скопировано. Нажми ⌘V, чтобы поставить копию";
        }

        void PasteOnce()
        {
            if (lastPasteFrame == Time.frameCount) return;
            lastPasteFrame = Time.frameCount;
            EndGrab(cancel: false);
            Vector3 point = SnapPoint(pasteAnchor + Vector3.right * pasteSpacing);
            if (!InsideMap(point))
            {
                point = SnapPoint(pasteAnchor + Vector3.forward * pasteRowSpacing);
                if (!InsideMap(point)) { status = "Нет места для копии у края карты"; return; }
                pasteSpacing = -pasteSpacing;
            }
            if (!PasteAt(point)) return;
            pasteAnchor = point;
            RememberPlacement(selected);
            status = "Копия выделена";
            Save();
        }

        bool PasteAt(Vector3 position)
        {
            if (clipboard == null || !CanSpawn(clipboard))
            {
                status = "Модель недоступна для вставки";
                return false;
            }
            var item = JsonUtility.FromJson<Item>(JsonUtility.ToJson(clipboard));
            item.copyId = Guid.NewGuid().ToString("N");
            item.position = ObjectGround(position, item);
            var pasted = Spawn(item, variant: true);
            if (pasted == null) return false;
            SelectOne(pasted);
            return true;
        }

        string DefaultPath => Path.Combine(Application.persistentDataPath, FileName);

        DateTime nextCityBackup;

        void StoreLayout(string json)
        {
            string key = LayoutKey;
            if (key == LiveYardKey) CheckCityBackup();
            if (streets && library != null) library.Write(cityId, json);
            else PlayerPrefs.SetString(key, json);
        }

        // Use the last committed city even while paused or midway through a drag.
        void CheckCityBackup()
        {
            var now = DateTime.Now;
            if (now < nextCityBackup || YardKey != LiveYardKey) return;
            if (library == null || cityReadFailed) return;
            try
            {
                var saved = library.Read(cityId);
                if (string.IsNullOrEmpty(saved))
                {
                    nextCityBackup = now.AddSeconds(1);
                    return;
                }
                var folder = Path.Combine(Application.persistentDataPath, "CityBackups");
                BackupYard(cityId == CityLibrary.Original ? folder : Path.Combine(folder, cityId), saved, now);
                nextCityBackup = FiveMinuteSlot(now).AddMinutes(5);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                nextCityBackup = now.AddSeconds(30);
                Debug.LogWarning("Не удалось создать копию города: " + e.Message);
            }
        }

        static DateTime FiveMinuteSlot(DateTime now) =>
            new(now.Year, now.Month, now.Day, now.Hour, now.Minute / 5 * 5, 0);

        internal static void BackupYard(string directory, string saved, DateTime now)
        {
            Directory.CreateDirectory(directory);
            // Keep the original prefix so older ten-minute snapshots rotate out normally.
            WriteSnapshot("city-", FiveMinuteSlot(now));
            WriteSnapshot("hourly-", new DateTime(now.Year, now.Month, now.Day, now.Hour, 0, 0));

            void WriteSnapshot(string prefix, DateTime slot)
            {
                const string format = "yyyyMMdd-HHmm";
                var culture = System.Globalization.CultureInfo.InvariantCulture;
                string path = Path.Combine(directory, prefix + slot.ToString(format, culture) + ".json");
                if (!File.Exists(path))
                {
                    File.WriteAllText(path + ".tmp", saved);
                    File.Move(path + ".tmp", path);
                }

                var files = Directory.GetFiles(directory, prefix + "????????-????.json");
                Array.Sort(files, StringComparer.Ordinal);
                int kept = 0;
                for (int i = files.Length - 1; i >= 0; i--)
                {
                    var stamp = Path.GetFileNameWithoutExtension(files[i]).Substring(prefix.Length);
                    if (!DateTime.TryParseExact(stamp, format, culture, System.Globalization.DateTimeStyles.None, out _))
                        continue;
                    if (++kept > 10) File.Delete(files[i]);
                }
            }
        }

        void ExportLayout()
        {
            var path = DefaultPath;
#if UNITY_EDITOR
            path = UnityEditor.EditorUtility.SaveFilePanel("Сохранить расстановку", Application.persistentDataPath, FileName, "json");
#endif
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                EndGrab(cancel: false);
                WriteLayout(path);
                status = "Сохранено · " + Path.GetFileName(path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException)
            {
                status = "Не удалось сохранить файл";
                Debug.LogWarning(e.Message);
            }
        }

        void WriteLayout(string path) => File.WriteAllText(path, JsonUtility.ToJson(CaptureLayout(), true));

        Layout ReadLayout(string path)
        {
            var json = File.ReadAllText(path);
            if (streets) return ReadYard(json) ?? throw new InvalidDataException("Пустой файл двора");
            var layout = JsonUtility.FromJson<Layout>(json);
            if (layout == null || layout.format != CurrentFormat || layout.version != 2 || layout.items == null ||
                layout.items.Exists(item => item == null || item.model < 0 || item.model >= ModelNames.Length))
                throw new InvalidDataException("Unsupported playground layout.");
            return layout;
        }

        void ImportLayout()
        {
            var path = DefaultPath;
#if UNITY_EDITOR
            path = UnityEditor.EditorUtility.OpenFilePanel("Открыть расстановку и перезапустить сцену", Application.persistentDataPath, "json");
#endif
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                var layout = ReadLayout(path);
                // A portable JSON layout can arrive without its local mesh files.
                foreach (var item in layout.items)
                {
                    if ((Model)item.model is not (Model.Linden or Model.Rowan)) continue;
                    bool rowan = (Model)item.model == Model.Rowan;
                    if (!File.Exists(DeciduousTree.FileFor(item.lindenSeed, rowan)))
                    {
                        var levels = DeciduousTree.Bake(item.lindenSeed, rowan);
                        if (levels == null) throw new IOException("Не удалось сохранить дерево");
                        DeciduousTree.Release(levels);
                    }
                }
                var scenes = FindFirstObjectByType<SceneModeSwitch>();
                if (!scenes) { status = "Сцена недоступна для перезапуска"; return; }
                EndGrab(cancel: false);
                WriteLayout(Path.Combine(Application.persistentDataPath, streets ? "new-courtyard-before-import" + CityFileSuffix + ".json" : "courtyard-layout-before-import.json"));
                savePending = false;
                StoreLayout(JsonUtility.ToJson(layout));
                PlayerPrefs.Save();
                scenes.RestartGame();
            }
            catch (Exception e) when (e is IOException || e is InvalidDataException || e is UnauthorizedAccessException || e is ArgumentException)
            {
                status = "Не удалось открыть файл расстановки";
                Debug.LogWarning(e.Message);
            }
        }
    }
}
