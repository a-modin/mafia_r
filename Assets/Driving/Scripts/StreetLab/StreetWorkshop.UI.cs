using UnityEngine;

namespace Driving.Streets
{
    public sealed partial class StreetWorkshop
    {
        static readonly string[] Tools = { "Выбор", "Дорога", "Бордюр", "Дорожка", "Понижение" };
        static readonly string[] Profiles = { "Жилая", "Центр", "Двор", "Обочина" };
        static readonly string[] Snow = { "Без снега", "Свежий снег", "Накатано", "После уборки" };
        static readonly Color Ink = new(.075f,.101f,.137f), Gold = new(1,.77f,.33f), Mint = new(.29f,.9f,.81f);
        float Header => (SceneModeSwitch.ControlsBottom + 6) / Scale;
        Vector2 scroll;
        GUIStyle label, title, caption, button, toggle, hint;

        void Styles()
        {
            if (label != null) return;
            label = new GUIStyle(GUI.skin.label) { fontSize = 14, normal = { textColor = Color.white } };
            title = new GUIStyle(label) { fontSize = 19, fontStyle = FontStyle.Bold };
            caption = new GUIStyle(label) { fontSize = 12, fontStyle = FontStyle.Bold, normal = { textColor = Mint } };
            button = new GUIStyle(GUI.skin.button) { fontSize = 13, fixedHeight = 28 };
            toggle = new GUIStyle(GUI.skin.toggle) { fontSize = 14, fixedHeight = 23 };
            hint = new GUIStyle(label) { alignment = TextAnchor.MiddleCenter, wordWrap = true, fontSize = 13 };
        }

        static void Fill(Rect rect, Color colour)
        {
            var old = GUI.color;
            GUI.color = colour;
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = old;
        }

        Vector2 Project(Vector2 p)
        {
            Vector3 v = view.WorldToScreenPoint(World(p));
            return new Vector2(v.x, Screen.height - v.y) / Scale;
        }

        bool Hit(Vector2 p) => (Mouse - Project(p)).sqrMagnitude < 100;

        void Line(Vector2 a, Vector2 b, Color colour, float size = 2)
        {
            if (Vector3.Dot(World(a) - view.transform.position, view.transform.forward) <= 0 ||
                Vector3.Dot(World(b) - view.transform.position, view.transform.forward) <= 0) return;
            var u = Project(a);
            var d = Project(b) - u;
            var matrix = GUI.matrix;
            GUIUtility.RotateAroundPivot(Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg, u);
            Fill(new Rect(u.x, u.y - size * .5f, d.magnitude + .6f, size), colour);
            GUI.matrix = matrix;
        }

        void Mark(Vector2 p, Color colour, int r = 5)
        {
            if (Vector3.Dot(World(p) - view.transform.position, view.transform.forward) <= 0) return;
            Vector2 a = Project(p);
            Fill(new Rect(a.x-r-2, a.y-r-2, 2*r+4, 2*r+4), Ink);
            Fill(new Rect(a.x-r, a.y-r, 2*r, 2*r), colour);
        }

        void Overlay()
        {
            if (Event.current.type != EventType.Repaint) return;
            if (tool != 0 && clicks == 0)
            {
                if (validPointer) Mark(pointer, Gold);
                return;
            }
            var s = handle >= 0 || tool != 0 ? draft : selected;
            if (s == null) return;
            if (tool != 0) Preview();
            var colour = tool == 0 && handle < 0 ? Gold : Mint;
            int n = s.curved ? 40 : 1;
            Vector2 last = s.a, l = default, r = default;
            for (int i = 0; i <= n; i++)
            {
                float t = (float)i / n;
                var a = s.At(t);
                var dir = s.Direction(t);
                var side = new Vector2(dir.y, -dir.x);
                var left = a - side * (s.width * .5f + (s.kind == Feature.Road ? s.left.Width : 0));
                var right = a + side * (s.width * .5f + (s.kind == Feature.Road ? s.Right.Width : 0));
                if (i > 0)
                {
                    Line(last, a, colour);
                    if (tool != 0 || handle >= 0 || dirty)
                    {
                        Line(l, left, colour, 1);
                        Line(r, right, colour, 1);
                    }
                }
                last = a; l = left; r = right;
            }
            Mark(s.a, Mint);
            Mark(s.b, Gold);
            Mark(s.At(.5f), Color.white, 4);
            if (splitting && validPointer)
            {
                s.Closest(pointer, out float t);
                Mark(s.At(t), Color.red, 6);
            }
        }

        void Section(string text)
        {
            GUILayout.Space(9);
            GUILayout.Label(text, caption);
        }

        bool Button(string text, bool active = false)
        {
            var old = GUI.backgroundColor;
            if (active) GUI.backgroundColor = new Color(.25f, .81f, .74f);
            bool clicked = GUILayout.Button(text, button);
            GUI.backgroundColor = old;
            return clicked;
        }

        float Slide(string name, float value, float min, float max, int units = 10)
        {
            string amount = units == 100 ? $"{value * 100:0} см" : units == 1 ? $"{value * 100:0}%" : $"{value:0.0} м";
            GUILayout.Label($"{name}   {amount}", label);
            float next = GUILayout.HorizontalSlider(value, min, max);
            float scale = units == 1 ? 100 : units;
            return Mathf.Round(next * scale) / scale;
        }

        void Side(ref Verge s, string name)
        {
            Section(name);
            s.kerb = GUILayout.Toggle(s.kerb, "Бордюр", toggle);
            if (s.kerb)
            {
                s.height = Slide("Высота", s.height, .03f, .22f, 100);
                s.lowered = GUILayout.Toggle(s.lowered, "Понизить на всём участке", toggle);
            }
            s.grass = GUILayout.Toggle(s.grass, "Газон перед тротуаром", toggle);
            if (s.grass) s.strip = Slide("Ширина газона", s.strip, .5f, 6);
            s.pavement = GUILayout.Toggle(s.pavement, "Тротуар", toggle);
            if (s.pavement) s.walk = Slide("Ширина тротуара", s.walk, .8f, 6);
            s.edging = GUILayout.Toggle(s.edging, "Внешний бордюр", toggle);
            s.banks = GUILayout.Toggle(s.banks, s.kerb ? "Снег у основания бордюра" : "Сугробы вдоль дороги", toggle);
        }

        void Properties(Street s)
        {
            GUI.changed = false;
            if (s.kind == Feature.Road)
            {
                Section("ПРОФИЛЬ УЛИЦЫ");
                GUILayout.BeginHorizontal();
                for (int i = 0; i < Profiles.Length; i++)
                    if (Button(Profiles[i])) { s.Preset((Profile)i); GUI.changed = true; }
                GUILayout.EndHorizontal();
                s.width = Slide("Проезжая часть", s.width, 3, 20);
                s.wear = Slide("Изношенность", s.wear, 0, 1, 1);
                bool sym = GUILayout.Toggle(s.symmetric, "Симметричные стороны", toggle);
                if (!sym && s.symmetric) s.right = s.left;
                s.symmetric = sym;
                Side(ref s.left, sym ? "ОБЕ СТОРОНЫ" : "СЛЕВА ПО ХОДУ РИСОВАНИЯ");
                if (!sym) Side(ref s.right, "СПРАВА ПО ХОДУ РИСОВАНИЯ");
                GUILayout.Label($"Общая ширина   {s.width + s.left.Width + s.Right.Width:0.0} м", label);
            }
            else if (s.kind == Feature.Kerb)
            {
                s.width = Slide("Ширина", s.width, .15f, .6f, 100);
                s.height = Slide("Высота", s.height, .01f, .25f, 100);
                s.wear = Slide("Изношенность", s.wear, 0, 1, 1);
            }
            else
            {
                s.width = Slide("Ширина", s.width, .8f, 8);
                if (s.kind == Feature.Path) s.wear = Slide("Изношенность", s.wear, 0, 1, 1);
            }
            if (tool == 0 && GUI.changed) dirty = true;
        }

        void Controls()
        {
            GUILayout.Label("Мастерская улиц", title);
            GUILayout.BeginHorizontal();
            if (Button("Отмена")) History(undo, redo);
            if (Button("Повтор")) History(redo, undo);
            if (Button("Сохранить")) Save();
            if (Button("Загрузить")) Load();
            GUILayout.EndHorizontal();
            Section("ПОКРЫТИЕ");
            int cover = GUILayout.SelectionGrid((int)plan.cover, Snow, 2, button);
            if (cover != (int)plan.cover) { plan.cover = (Cover)cover; Commit(); }
            Section("ИНСТРУМЕНТЫ");
            int choice = GUILayout.SelectionGrid(tool, Tools, 3, button);
            if (choice != tool) SetTool(choice);
            if (tool != 0)
            {
                bool curve = GUILayout.Toggle(curved, "Изогнутый участок", toggle);
                if (curved != curve) { clicks = 0; curved = curve; }
            }
            GUILayout.BeginHorizontal();
            snapping = GUILayout.Toggle(snapping, "Привязка", toggle);
            grid = GUILayout.Toggle(grid, "Шаг 0,5 м", toggle);
            GUILayout.EndHorizontal();
            scroll = GUILayout.BeginScrollView(scroll);
            if (Current != null)
            {
                var s = Current;
                Section(Tools[(int)s.kind + 1].ToUpperInvariant() + (tool == 0 ? $"   /   № {plan.items.IndexOf(s) + 1}" : "   /   НОВЫЙ УЧАСТОК"));
                if (tool == 0)
                {
                    if (s.kind == Feature.Road)
                    {
                        GUILayout.BeginHorizontal();
                        if (Button("Заезд на ВАЗ-2107", true)) StartDrive(s);
                        reverse = GUILayout.Toggle(reverse, "С конца", toggle);
                        GUILayout.EndHorizontal();
                    }
                    GUILayout.BeginHorizontal();
                    if (Button(splitting ? "Отменить разрез" : "Разделить", splitting)) splitting = !splitting;
                    if (s.curved && Button("Выпрямить")) { s.curved = false; Commit(); }
                    if (Button("Удалить")) Remove();
                    GUILayout.EndHorizontal();
                }
                if (Current != null) Properties(s);
            }
            else GUILayout.Label("Выбери участок или инструмент.", label);
            Section($"ПЛАН   /   {plan.items.Count} ОБЪЕКТОВ");
            GUILayout.BeginHorizontal();
            if (Button("Пустой план")) Replace(new StreetPlan());
            if (Button("Пример")) Replace(StreetPlan.Example());
            if (Button("Обзор")) { focus = default; pitch = 90; yaw = 0; zoom = 155; }
            GUILayout.EndHorizontal();
            if (Button("Очистить следы машины")) ground.ClearTracks();
            for (int i = 0; i < plan.items.Count; i++)
            {
                var item = plan.items[i];
                if (!Button($"{i+1}   {Tools[(int)item.kind+1]}   ·   {item.width:0.##} м", item == selected)) continue;
                selected = item;
                focus = item.At(.5f);
                SetTool(0);
            }
            GUILayout.EndScrollView();
        }

        string Instruction()
        {
            if (Time.unscaledTime < noticeUntil) return notice;
            if (splitting) return "ЛКМ по участку для разреза   ·   Esc для отмены";
            if (tool == 0) return "Тяни концы или белую точку изгиба   ·   Бирюзовая точка — начало";
            if (clicks == 0 && draft.kind == Feature.Ramp) return "Проведи линию поперёк бордюра или через всю улицу";
            return "ЛКМ  ·  " + (clicks == 0 ? "Начало" : clicks == 1 && curved ? "Точка на изгибе" : "Конец") +
                "     Shift  ·  Без привязки     Esc  ·  Отмена";
        }

        void OnGUI()
        {
            if (plan == null || !SceneModeSwitch.InterfaceVisible) return;
            Styles();
            var old = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(Scale, Scale, 1));
            if (car)
            {
                Fill(new Rect(12,Header,Width-24,46), Ink);
                GUI.Label(new Rect(26,Header+6,125,32), $"{car.SpeedKph:0} км/ч", title);
                GUI.Label(new Rect(150,Header+6,Width-350,32), "WASD  ·  Пробел — ручник  ·  R — заново  ·  Esc — выход", hint);
                if (GUI.Button(new Rect(Width-188,Header+9,162,28), "К редактированию", button)) StopDrive();
            }
            else
            {
                Overlay();
                Fill(new Rect(0,Header,Panel,Height-Header), Ink);
                GUILayout.BeginArea(new Rect(12,Header+8,Panel-24,Height-Header-16));
                Controls();
                GUILayout.EndArea();
                float available = Width - Panel - (modes && modes.ShowFPS ? 150 / Scale : 0);
                Fill(new Rect(Panel+12,Height-71,available-24,59),Ink);
                GUI.Label(new Rect(Panel+18,Height-69,available-36,28), Instruction(), hint);
                GUI.Label(new Rect(Panel+18,Height-41,available-36,27),
                    "WASD / СКМ — сдвиг    ·    ПКМ — поворот    ·    Колесо — масштаб", hint);
            }
            GUI.matrix = old;
        }
    }
}
