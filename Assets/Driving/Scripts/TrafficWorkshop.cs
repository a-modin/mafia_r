using System.Globalization;
using UnityEngine;

namespace Driving
{
    public sealed class TrafficWorkshop : MonoBehaviour
    {
        static readonly string[] Tabs = { "Районы", "Водители", "Типы персонажей" };
        static readonly string[] Looks = { "Парень", "Девушка", "Дедушка", "Бабушка", "ФСБ · пиджак", "ФСБ · пальто" };
        static readonly string[] Help =
        {
            "Укажи вес каждой машины. Ноль исключает её из потока. Все варианты W140 делят одну долю.",
            "В каждой строке задаются шансы водителей одной машины. Патрулями управляют только милиционеры.",
            "Выбери один или несколько вариантов одежды и внешности. У отмеченных моделей равные шансы."
        };
        internal static bool Editing { get; private set; }
        TrafficProfile draft;
        int tab;
        Vector2 scroll;
        bool dirty;
        string field, buffer;
        GUIStyle heading, column, cell;

        void Awake()
        {
            var camera = gameObject.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(.055f, .065f, .08f);
            camera.cullingMask = 0;
            gameObject.AddComponent<AudioListener>();
        }

        void OnEnable()
        {
            if (!dirty) Reload();
        }

        void OnDisable() => Editing = false;
        void OnDestroy() { if (draft) Destroy(draft); }

        void Reload()
        {
            if (!draft) draft = Instantiate(TrafficProfile.City);
            else JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(TrafficProfile.City), draft);
            foreach (var (id, _) in CourtyardObjectEditor.TrafficEntries()) draft.Ensure(id);
            field = null;
            dirty = false;
        }

        void Save()
        {
            var profile = TrafficProfile.City;
#if UNITY_EDITOR
            UnityEditor.Undo.RecordObject(profile, "Настройки трафика");
#endif
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(draft), profile);
            profile.Save();
            field = null;
            dirty = false;
        }

        void OnGUI()
        {
            if (!SceneModeSwitch.InterfaceVisible || !draft) { Editing = false; return; }
            using var buttons = FlatButtons.Use();
            heading ??= new GUIStyle(GUI.skin.label) { fontSize = 21, fontStyle = FontStyle.Bold };
            column ??= new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            cell ??= new GUIStyle(GUI.skin.textField) { alignment = TextAnchor.MiddleCenter, fontSize = 14 };
            float width = Mathf.Min(Screen.width - 24, 1100);
            float top = SceneModeSwitch.ControlsBottom + 14;
            float height = Mathf.Max(170, Screen.height - top - 12);
            GUI.BeginGroup(new Rect((Screen.width - width) / 2, top, width, height));
            GUI.Label(new Rect(0, 0, width - 260, 32), "Трафик  /  Весь город", heading);
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && dirty;
            if (GUI.Button(new Rect(width - 258, 0, 110, 30), "Отменить")) Reload();
            if (GUI.Button(new Rect(width - 142, 0, 142, 30), dirty ? "Сохранить" : "Сохранено", FlatButtons.Style(dirty)) && dirty)
                Save();
            GUI.enabled = enabled;
            int next = GUI.Toolbar(new Rect(0, 40, width, 31), tab, Tabs);
            if (next != tab)
            {
                tab = next;
                scroll = Vector2.zero;
                field = null;
                GUI.FocusControl(null);
            }
            GUI.Label(new Rect(0, 76, width, 40), Help[tab]);
            int rows = 0;
            float total = 0;
            foreach (var (id, _) in CourtyardObjectEditor.TrafficEntries())
            {
                rows++;
                total += draft.Weight(id);
            }
            float content = tab switch { 0 => 520, 1 => 310 + draft.types.Count * 114, _ => 946 };
            var view = new Rect(0, 110, width, height - 110);
            var body = new Rect(0, 0, Mathf.Max(content, width - 20), 36 + (tab == 2 ? draft.types.Count + 1 : rows) * 34);
            scroll = GUI.BeginScrollView(view, scroll, body);
            if (tab == 2) DrawTypes();
            else DrawCars(total, body.width);
            GUI.EndScrollView();
            GUI.EndGroup();
            Editing = GUI.GetNameOfFocusedControl().StartsWith("traffic/");
        }

        float Weight(string key, float x, float y, float weight, float sum)
        {
            string name = "traffic/" + key;
            bool focused = GUI.GetNameOfFocusedControl() == name;
            string text = focused && field == key ? buffer : weight.ToString("G7", CultureInfo.InvariantCulture);
            GUI.SetNextControlName(name);
            string input = GUI.TextField(new Rect(x, y, 52, 26), text, 10, cell);
            if (input != text)
            {
                field = key;
                buffer = input;
                if (input.Length == 0) weight = 0;
                else if (float.TryParse(input.Replace(',', '.'), NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out float value)) weight = Mathf.Min(value, 1000000);
                else buffer = text;
                dirty = true;
            }
            GUI.Label(new Rect(x + 55, y + 3, 58, 24), sum > 0 ? (weight / sum).ToString("P1") : "—");
            return weight;
        }

        void DrawCars(float total, float width)
        {
            GUI.Label(new Rect(0, 0, 190, 28), "Автомобиль", column);
            if (tab == 0)
                GUI.Label(new Rect(200, 0, 310, 28), total > 0 ? "Вес и доля" : "Нет машин для выезда", column);
            else
            {
                for (int i = 0; i < draft.types.Count; i++)
                    GUI.Label(new Rect(200 + i * 114, 0, 112, 28), draft.types[i].title, column);
                GUI.Label(new Rect(200 + draft.types.Count * 114, 0, 110, 28), "Милиционер", column);
            }
            float y = 34;
            foreach (var (id, label) in CourtyardObjectEditor.TrafficEntries())
            {
                var row = draft.Find(id);
                float sum = draft.DriverTotal(row);
                GUI.Label(new Rect(0, y + 3, 195, 25), label);
                if (tab == 0)
                {
                    bool eligible = row.Patrol || sum > 0;
                    row.frequency = Weight(id, 200, y, row.frequency, eligible ? total : 0);
                    if (!eligible) GUI.Label(new Rect(320, y, 180, 26), "Нет водителей");
                    else if (total > 0)
                    {
                        var bar = new Rect(320, y + 10, width - 335, 6);
                        GUI.DrawTexture(bar, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, new Color(.17f, .18f, .20f), 0, 3);
                        bar.width *= Mathf.Clamp01(row.frequency / total);
                        if (bar.width > 0) GUI.DrawTexture(bar, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, FlatButtons.Selected, 0, 3);
                    }
                }
                else
                {
                    for (int i = 0; i < draft.types.Count; i++)
                    {
                        float x = 200 + i * 114;
                        if (row.Patrol || draft.types[i].outfits == 0) GUI.Label(new Rect(x, y + 3, 110, 24), "—");
                        else row.drivers[i] = Weight(id + "/" + i, x, y, row.drivers[i], sum);
                    }
                    GUI.Label(new Rect(200 + draft.types.Count * 114, y + 3, 110, 24),
                        row.Patrol ? "100 %" : sum > 0 ? "—" : "Нет водителей");
                }
                y += 34;
            }
        }

        void DrawTypes()
        {
            GUI.Label(new Rect(0, 0, 160, 28), "Тип водителя", column);
            for (int j = 0; j < Looks.Length; j++)
                GUI.Label(new Rect(170 + 113 * j, 0, 112, 28), Looks[j], column);
            float y = 34;
            for (int i = 0; i < draft.types.Count; i++, y += 34)
            {
                var type = draft.types[i];
                GUI.SetNextControlName("traffic/type/" + i);
                string title = GUI.TextField(new Rect(0, y, 155, 26), type.title, 24, cell);
                if (type.title != title) { type.title = title; dirty = true; }
                for (int j = 0; j < Looks.Length; j++)
                {
                    var bit = (TrafficProfile.Outfit)(1 << j);
                    bool selected = (type.outfits & bit) != 0;
                    if (GUI.Toggle(new Rect(175 + j * 113, y + 3, 90, 22), selected, "") == selected) continue;
                    type.outfits ^= bit;
                    dirty = true;
                }
                if (draft.types.Count > 1 && GUI.Button(new Rect(850, y, 90, 26), "Удалить"))
                {
                    draft.types.RemoveAt(i);
                    foreach (var row in draft.rows)
                        if (i < row.drivers.Count) row.drivers.RemoveAt(i);
                    dirty = true;
                    return;
                }
            }
            if (GUI.Button(new Rect(0, y, 155, 28), "Добавить тип"))
            {
                draft.types.Add(new TrafficProfile.DriverType { title = "Новый тип" });
                foreach (var row in draft.rows) row.drivers.Add(0);
                dirty = true;
            }
        }
    }
}
