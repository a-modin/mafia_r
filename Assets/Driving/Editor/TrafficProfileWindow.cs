using UnityEditor;
using UnityEngine;

namespace Driving
{
    internal sealed class TrafficProfileWindow : EditorWindow
    {
        static readonly string[] Tabs = { "Районы", "Водители", "Типы персонажей" };
        static readonly string[] Outfits = { "Парень", "Девушка", "Дедушка", "Бабушка", "ФСБ · пиджак", "ФСБ · пальто" };
        int tab;
        Vector2 scroll;

        [MenuItem("Driving/Редактор трафика")]
        static void Open() => GetWindow<TrafficProfileWindow>("Редактор трафика");

        void OnEnable() => Undo.undoRedoPerformed += Repaint;
        void OnDisable() => Undo.undoRedoPerformed -= Repaint;

        static void Label(string text, float width = 190) =>
            GUILayout.Label(text, EditorStyles.boldLabel, GUILayout.Width(width));

        static float Cell(float weight, float total)
        {
            float value = EditorGUILayout.FloatField(weight, GUILayout.Width(50));
            GUILayout.Label(total > 0 ? (weight / total).ToString("P1") : "—", GUILayout.Width(60));
            return float.IsFinite(value) ? Mathf.Clamp(value, 0, 1000000) : 0;
        }

        void OnGUI()
        {
            var profile = TrafficProfile.City;
            if (!profile)
            {
                EditorGUILayout.HelpBox("Не найден Resources/CityTraffic.asset", MessageType.Error);
                return;
            }
            int next = GUILayout.Toolbar(tab, Tabs);
            if (next != tab)
            {
                tab = next;
                scroll = Vector2.zero;
                GUI.FocusControl(null);
            }
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Весь город", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(tab switch
            {
                0 => "Вес задаёт частоту новых машин. Ноль исключает модель. Варианты W140 делят один вес.",
                1 => "Веса внутри строки определяют шансы водителей. Без подходящего водителя машина не появится.",
                _ => "Выбери модели с готовой одеждой. Внутри типа у них равные шансы. Милиционер закреплён за патрулями."
            }, MessageType.Info);
            Undo.RecordObject(profile, "Настройки трафика");
            EditorGUI.BeginChangeCheck();
            foreach (var (id, _) in CourtyardObjectEditor.TrafficEntries())
            {
                if (profile.Find(id) == null) GUI.changed = true;
                profile.Ensure(id);
            }
            scroll = EditorGUILayout.BeginScrollView(scroll);
            if (tab == 2) DrawTypes(profile);
            else DrawWeights(profile);
            EditorGUILayout.EndScrollView();
            if (EditorGUI.EndChangeCheck())
            {
                EditorUtility.SetDirty(profile);
                Repaint();
            }
            if (GUILayout.Button("Сохранить настройки")) profile.Save();
        }

        void DrawWeights(TrafficProfile profile)
        {
            float total = 0;
            foreach (var (id, _) in CourtyardObjectEditor.TrafficEntries()) total += profile.Weight(id);
            if (total <= 0) EditorGUILayout.HelpBox("Новые машины не появятся.", MessageType.Warning);
            using (new EditorGUILayout.HorizontalScope())
            {
                Label("Автомобиль");
                if (tab == 0) Label("Вес и доля", 118);
                else
                {
                    foreach (var type in profile.types) Label(type.title, 114);
                    Label("Милиционер", 110);
                }
            }
            foreach (var (id, label) in CourtyardObjectEditor.TrafficEntries())
            {
                var row = profile.Find(id);
                float sum = profile.DriverTotal(row);
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label(label, GUILayout.Width(190));
                    if (tab == 0) row.frequency = Cell(row.frequency, !row.Patrol && sum == 0 ? 0 : total);
                    else if (row.Patrol)
                    {
                        foreach (var type in profile.types) GUILayout.Label("—", GUILayout.Width(114));
                        GUILayout.Label("100 %", GUILayout.Width(110));
                    }
                    else
                    {
                        for (int i = 0; i < profile.types.Count; i++)
                        {
                            bool empty = profile.types[i].outfits == 0;
                            using (new EditorGUI.DisabledScope(empty))
                                row.drivers[i] = Cell(row.drivers[i], empty ? 0 : sum);
                        }
                        GUILayout.Label("—", GUILayout.Width(110));
                    }
                    if (!row.Patrol && sum <= 0) GUILayout.Label("Нет водителей");
                }
            }
        }

        static void DrawTypes(TrafficProfile profile)
        {
            for (int i = 0; i < profile.types.Count; i++)
            {
                var type = profile.types[i];
                using var line = new EditorGUILayout.HorizontalScope();
                type.title = EditorGUILayout.TextField(type.title, GUILayout.Width(160));
                int mask = EditorGUILayout.MaskField((int)type.outfits, Outfits, GUILayout.Width(220));
                type.outfits = (TrafficProfile.Outfit)(mask & ((1 << Outfits.Length) - 1));
                if (type.outfits == 0) GUILayout.Label("Нет моделей");
                using var disabled = new EditorGUI.DisabledScope(profile.types.Count == 1);
                if (GUILayout.Button("Удалить", GUILayout.Width(80)))
                {
                    profile.types.RemoveAt(i);
                    foreach (var row in profile.rows)
                        if (row.drivers.Count > i) row.drivers.RemoveAt(i);
                    GUI.changed = true;
                    break;
                }
            }
            if (GUILayout.Button("Добавить тип", GUILayout.Width(160)))
            {
                profile.types.Add(new TrafficProfile.DriverType { title = "Новый тип" });
                foreach (var row in profile.rows) row.drivers.Add(0);
                GUI.changed = true;
            }
        }
    }
}
