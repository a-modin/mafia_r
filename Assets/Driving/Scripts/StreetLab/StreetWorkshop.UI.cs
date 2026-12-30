using UnityEngine;

namespace Driving.Streets
{
    public sealed partial class StreetWorkshop
    {
        static readonly string[] Tools = { "Выбор", "Дорога", "Бордюр", "Тротуар", "Понижение", "Тропинка", "Снег", "Зебра" };
        static int ToolIndex(Feature kind) => (int)(kind == Feature.BootTrail ? Feature.Footpath : kind) + 1;
        static readonly string[] Modes = { "Линия", "Кисть", "Контур" };
        static readonly string[] Profiles = { "Жилая", "Центр", "Двор", "Обочина" };
        static readonly string[] RoadTypes = { "Улица", "Дворовый проезд" };
        static readonly string[] LaneOptions = { "2 полосы", "4 полосы", "6 полос" };
        static readonly string[] Snow = { "Без снега", "Свежий снег", "Накатано", "После уборки" };
        static readonly Color Ink = new(.075f,.101f,.137f), Gold = new(1,.77f,.33f), Mint = new(.29f,.9f,.81f);
        float Header => (SceneModeSwitch.ControlsBottom + 6) / Scale;
        Vector2 scroll;
        // Unity can restore empty GUIStyle instances when scripts reload in play mode.
        [System.NonSerialized] GUISkin styleSkin;
        [System.NonSerialized] GUIStyle label, title, caption, button, primaryButton, toggle, hint;

        internal void Styles(GUISkin skin)
        {
            if (styleSkin == skin && label?.fontSize == 14 && button?.fixedHeight == 28 &&
                button.normal.background == skin.button.normal.background) return;
            label = new GUIStyle(skin.label) { fontSize = 14, normal = { textColor = Color.white } };
            title = new GUIStyle(label) { fontSize = 19, fontStyle = FontStyle.Bold };
            caption = new GUIStyle(label) { fontSize = 12, fontStyle = FontStyle.Bold, normal = { textColor = Mint } };
            button = new GUIStyle(skin.button) { fontSize = 13, fixedHeight = 28 };
            primaryButton = FlatButtons.Highlight(button);
            toggle = new GUIStyle(skin.toggle) { fontSize = 14, fixedHeight = 23 };
            hint = new GUIStyle(label) { alignment = TextAnchor.MiddleCenter, wordWrap = true, fontSize = 13 };
            styleSkin = skin;
        }

        internal static void DrawHeaderBackground() =>
            Fill(new Rect(0, 0, Screen.width, SceneModeSwitch.ControlsBottom + 6), Ink);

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
            // Project returns panel coordinates. Rotate there before applying
            // the display scale, otherwise the line misses its handles on Retina.
            var rotation = Quaternion.AngleAxis(Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg, Vector3.forward);
            GUI.matrix = matrix * Matrix4x4.TRS(u, rotation, Vector3.one);
            Fill(new Rect(0, -size * .5f, d.magnitude + .6f, size), colour);
            GUI.matrix = matrix;
        }

        void Mark(Vector2 p, Color colour, int r = 5)
        {
            if (Vector3.Dot(World(p) - view.transform.position, view.transform.forward) <= 0) return;
            Vector2 a = Project(p);
            Fill(new Rect(a.x-r-2, a.y-r-2, 2*r+4, 2*r+4), Ink);
            Fill(new Rect(a.x-r, a.y-r, 2*r, 2*r), colour);
        }

        void BrushRing(Vector2 centre, float radius, Color colour)
        {
            var last = centre + Vector2.right * radius;
            for (int i = 1; i <= 24; i++)
            {
                float angle = i * Mathf.PI / 12;
                var next = centre + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                Line(last, next, colour, 1.5f);
                last = next;
            }
        }

        void BrushPreview(System.Collections.Generic.IList<Vector2> points, float width, Color colour)
        {
            if (points.Count == 0) return;
            BrushRing(points[0], width * .5f, colour);
            for (int i = 1; i < points.Count; i++)
            {
                var a = points[i-1];
                var b = points[i];
                var d = (b-a).normalized;
                var offset = new Vector2(d.y,-d.x) * (width * .5f);
                Line(a - offset, b - offset, colour, 1.5f);
                Line(a + offset, b + offset, colour, 1.5f);
            }
            if (points.Count > 1) BrushRing(points[^1], width * .5f, colour);
        }

        void OutlinePreview(System.Collections.Generic.IList<Vector2> points, bool drawing)
        {
            if (points.Count > 0)
            {
                for (int i = 1; i < points.Count; i++) Line(points[i-1], points[i], Gold);
                if (drawing && validPointer)
                {
                    Line(points[^1], pointer, Mint);
                    if (points.Count > 1) Line(pointer, points[0], Mint, 1);
                }
                else if (points.Count > 2) Line(points[^1], points[0], Gold);
                for (int i = 1; i < points.Count; i++) Mark(points[i], Gold, 4);
                Mark(points[0], Mint, drawing && points.Count >= 3 && Hit(points[0]) ? 8 : 5);
            }
            if (drawing && validPointer) Mark(pointer, Mint, 3);
        }

        void Overlay()
        {
            if (Event.current.type != EventType.Repaint) return;
            if (editingCrosswalks) { CrosswalkOverlay(); return; }
            if (editingIron)
            {
                for (int i = 0; i < ground.Iron.Count; i++)
                {
                    var part = ground.Iron[i];
                    if (part.road != selected) continue;
                    Mark(part.centre, i == ironIndex ? Color.white : part.anchor.grate ? Mint : Gold);
                }
                if (validPointer && (ironMode != 0 || draggingIron))
                {
                    var preview = IronPreview();
                    BrushRing(preview.centre, .37f, IronAllowed(preview) ? Color.white : Color.red);
                }
                return;
            }
            if (Outlining) { OutlinePreview(brush, true); return; }
            if (Painting)
            {
                if (brush.Count > 0) BrushPreview(brush, trailStart?.width ?? draft.width, Mint);
                else if (validPointer) BrushRing(pointer, draft.width * .5f, Gold);
                if (validPointer && draft.kind == Feature.Snow && draft.CoreRadius > .01f)
                    BrushRing(pointer, draft.CoreRadius, draft.height > 0 ? Mint : new Color(1,.42f,.32f));
                return;
            }
            if (ConnectingWalk && (!courtyard || !courtyard.GridSnap) && snapping)
                foreach (var door in entrances) Mark(door, Mint, 6);
            if (tool != 0 && clicks == 0)
            {
                if (validPointer) Mark(pointer, Gold);
                return;
            }
            var s = handle >= 0 || tool != 0 ? draft : selected;
            if (s == null) return;
            if (s.Outline) { OutlinePreview(s.stroke, false); return; }
            if (s.mode == DrawMode.Brush || s.IsTrail)
            {
                foreach (var run in s.Runs()) BrushPreview(run.stroke, s.width, Gold);
                return;
            }
            if (tool != 0) Preview();
            var colour = tool == 0 && handle < 0 ? Gold : Mint;
            int n = s.curved ? 40 : 1;
            Vector2 last = s.a, lastSide = default, l = default, r = default;
            var guide = new Color(colour.r, colour.g, colour.b, .55f);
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
                    for (int j = 1; j <= s.Lanes / 2; j++)
                    {
                        float offset = j * Street.LaneWidth;
                        Line(last - lastSide * offset, a - side * offset, guide, 1);
                        Line(last + lastSide * offset, a + side * offset, guide, 1);
                    }
                    if (tool != 0 || handle >= 0 || dirty)
                    {
                        Line(l, left, colour, 1);
                        Line(r, right, colour, 1);
                    }
                }
                last = a; lastSide = side; l = left; r = right;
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

        bool Button(string text, bool active = false) => GUILayout.Button(text, active ? primaryButton : button);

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
            if (s.kind == Feature.Snow)
            {
                GUILayout.BeginHorizontal();
                if (Button("Насыпать", s.height > 0) && s.height < 0) { s.height = -s.height; GUI.changed = true; }
                if (Button("Убрать", s.height < 0) && s.height > 0) { s.height = -s.height; GUI.changed = true; }
                GUILayout.EndHorizontal();
                s.width = Slide("Диаметр кисти", s.width, .5f, 16);
                s.height = Mathf.Sign(s.height) * Slide("Высота за мазок", Mathf.Abs(s.height), .01f, .8f, 100);
                s.hardness = Slide("Жёсткость", s.hardness, 0, 1, 1);
                s.roughness = Slide("Рельефность  ±", s.roughness, 0, .15f, 100);
                if (plan.cover == Cover.Dry) GUILayout.Label("Выбери покрытие со снегом", label);
            }
            else if (s.Area)
            {
                if (!s.Outline) s.width = Slide("Диаметр кисти", s.width, .5f, s.kind == Feature.Road ? 20 : 8);
                if (tool == 0)
                {
                    if (s.kind == Feature.Path) s.height = Slide("Высота основания", s.height, 0, .3f, 100);
                    s.wear = Slide("Изношенность", s.wear, 0, 1, 1);
                }
                else GUILayout.Label("Покрытие по соседнему участку", label);
            }
            else if (s.kind == Feature.Road)
            {
                Section("ПРОФИЛЬ ДОРОГИ");
                GUILayout.BeginHorizontal();
                for (int i = 0; i < Profiles.Length; i++)
                    if (Button(Profiles[i])) { s.Preset((Profile)i); GUI.changed = true; }
                GUILayout.EndHorizontal();
                int type = s.Lanes == 0 ? 1 : 0;
                int next = GUILayout.SelectionGrid(type, RoadTypes, 2, button);
                if (next != type) s.SetLanes(next == 0 ? 2 : 0);
                if (s.Lanes > 0)
                {
                    int count = 2 * (1 + GUILayout.SelectionGrid(s.Lanes / 2 - 1, LaneOptions, 3, button));
                    if (count != s.Lanes) s.SetLanes(count);
                    GUILayout.Label($"{s.width:0.#} м   ·   по {s.Lanes / 2} в каждую сторону", label);
                }
                else s.width = Slide("Ширина проезда", s.width, 3, 20);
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
            else if (s.IsTrail)
            {
                if (s.kind == Feature.BootTrail)
                    bootWidth = s.width = Slide("Ширина тропинки", s.width, Street.MinBootWidth, 4, 100);
                else
                    s.width = Slide("Ширина тропинки", s.width, GroundEdit.MinFootpathWidth, 4);
            }
            else
            {
                s.width = Slide("Ширина", s.width, .8f, 8);
                if (s.kind == Feature.Path) s.wear = Slide("Изношенность", s.wear, 0, 1, 1);
            }
            if (tool == 0 && GUI.changed) dirty = true;
        }

        internal void DrawToolbar()
        {
            var bar = new SceneModeSwitch.CityToolbar(car ? 1 : 5, car ? 0 : 7);
            if (car)
            {
                if (bar.Button("К редактированию")) StopDrive();
            }
            else
            {
                if (bar.Button("Объекты")) courtyard.ExitRoads(true);
                if (bar.Button("Ландшафт", true)) SetTool(0);
                bar.ObjectTools(courtyard, null);
                bar.GridTools(courtyard);
                bar.Lighting(courtyard);
                if (bar.Button("Города"))
                {
                    courtyard.ExitRoads(true);
                    courtyard.ShowCities();
                }
                if (bar.Button("Открыть")) Load();
                if (bar.Button("Сохранить")) Save();
            }
        }

        void Controls()
        {
            if (!courtyard)
            {
                GUILayout.Label("Мастерская улиц", title);
                GUILayout.BeginHorizontal();
                if (Button("Отмена")) UndoStroke();
                if (Button("Повтор")) RedoStroke();
                if (Button("Сохранить")) Save();
                if (Button("Загрузить")) Load();
                GUILayout.EndHorizontal();
            }
            Section("ПОКРЫТИЕ");
            int cover = GUILayout.SelectionGrid((int)plan.cover, Snow, 2, button);
            if (cover != (int)plan.cover) { plan.cover = (Cover)cover; Commit(); }
            if (plan.cover != Cover.Dry)
            {
                GUI.changed = false;
                plan.groundSnowCm = Mathf.RoundToInt(100 * Slide("Снег вне дорог", plan.groundSnowCm * .01f,
                    StreetPlan.MinSnowCm * .01f, StreetPlan.MaxSnowCm * .01f, 100));
                plan.snowReliefCm = Mathf.RoundToInt(100 * Slide("Неровность  ±", plan.snowReliefCm * .01f,
                    0, StreetPlan.MaxReliefCm * .01f, 100));
                if (GUI.changed) dirty = true;
            }
            Section("ИНСТРУМЕНТЫ");
            int active = editingCrosswalks ? Tools.Length - 1 : tool == 0 ? 0 : ToolIndex(draft.kind);
            int choice = GUILayout.SelectionGrid(active, Tools, 3, button);
            if (choice != active)
            {
                if (choice == Tools.Length - 1) BeginCrosswalks();
                else SetTool(choice);
            }
            if (tool != 0 && (draft.kind == Feature.Road || draft.kind == Feature.Path))
            {
                GUILayout.Space(4);
                var mode = (DrawMode)GUILayout.SelectionGrid((int)draft.mode, Modes, 3, button);
                if (mode != draft.mode) BeginPaving(draft.kind, mode);
            }
            if (Outlining)
            {
                GUILayout.BeginHorizontal();
                GUI.enabled = brush.Count >= 3;
                if (Button("Замкнуть", brush.Count >= 3)) FinishStroke();
                GUI.enabled = brush.Count > 0;
                if (Button("Убрать точку")) brush.RemoveAt(brush.Count - 1);
                GUI.enabled = true;
                if (!courtyard) grid = GUILayout.Toggle(grid, "0,5 м", toggle);
                GUILayout.EndHorizontal();
            }
            if (tool != 0 && !Painting && !Outlining)
            {
                bool curve = GUILayout.Toggle(curved, "Изогнутый участок", toggle);
                if (curved != curve) { clicks = 0; curved = curve; }
            }
            if (!editingCrosswalks && !editingIron && !Painting && !Outlining)
            {
                GUILayout.BeginHorizontal();
                if (courtyard && courtyard.GridSnap) GUILayout.Label("По сетке · 0,5 м");
                else snapping = GUILayout.Toggle(snapping, "К дорогам", toggle);
                if (!courtyard) grid = GUILayout.Toggle(grid, "Шаг 0,5 м", toggle);
                GUILayout.EndHorizontal();
            }
            scroll = GUILayout.BeginScrollView(scroll);
            if (editingCrosswalks) CrosswalkControls();
            else if (editingIron) IronControls();
            else if (Current != null)
            {
                var s = Current;
                Section(Tools[ToolIndex(s.kind)].ToUpperInvariant() + (tool == 0 ? $"   /   № {plan.items.IndexOf(s) + 1}" : "   /   НОВЫЙ УЧАСТОК"));
                if (tool == 0)
                {
                    if (s.kind == Feature.Road && !s.Area)
                    {
                        GUILayout.BeginHorizontal();
                        if (Button("Люки и решётки", true))
                        {
                            SetTool(0);
                            editingIron = true;
                        }
                        GUILayout.EndHorizontal();
                        GUILayout.BeginHorizontal();
                        if (Button("Заезд 2107", true)) StartDrive(s);
                        if (samaraPrefab && Button("Заезд 2109", true)) StartDrive(s, true);
                        reverse = GUILayout.Toggle(reverse, "С конца", toggle);
                        GUILayout.EndHorizontal();
                    }
                    GUILayout.BeginHorizontal();
                    if (!s.Area && !s.IsTrail && Button(splitting ? "Отменить разрез" : "Разделить", splitting)) splitting = !splitting;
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
            if (Button("Обзор"))
            {
                if (courtyard) view.transform.SetPositionAndRotation(Vector3.up * 155, Quaternion.Euler(90, 0, 0));
                else { focus = default; pitch = 90; yaw = 0; zoom = 155; }
            }
            GUILayout.EndHorizontal();
            if (Button("Очистить следы")) Banks.ResetStreetBanks();
            for (int i = 0; i < plan.items.Count; i++)
            {
                var item = plan.items[i];
                string measurement = item.kind == Feature.Snow ? $"{item.height * 100:+0;-0} см · Ø {item.width:0.#} м" :
                    item.Outline ? $"Контур · {item.stroke.Length} т." :
                    item.Lanes > 0 ? $"{LaneOptions[item.Lanes / 2 - 1]} · {item.width:0.#} м" :
                    (item.Area ? "Кисть · " : "") + $"{item.width:0.##} м";
                string name = item.kind == Feature.Road && !item.Area
                    ? RoadTypes[item.Lanes == 0 ? 1 : 0] : Tools[ToolIndex(item.kind)];
                if (!Button($"{i+1}   {name}   ·   {measurement}", item == selected)) continue;
                SetTool(0);
                selected = item;
                focus = item.At(.5f);
                if (courtyard)
                {
                    var camera = view.transform;
                    float distance = camera.position.y / Mathf.Max(.1f, -camera.forward.y);
                    if (camera.forward.y > -.1f) camera.rotation = Quaternion.Euler(55, camera.eulerAngles.y, 0);
                    camera.position = World(focus) - camera.forward * Mathf.Clamp(distance, 5, 155);
                }
            }
            GUILayout.EndScrollView();
        }

        string Instruction()
        {
            if (Time.unscaledTime < noticeUntil) return notice;
            if (editingCrosswalks) return "Клик по дороге — поставить зебру  ·  Тяни для переноса  ·  Delete — удалить  ·  Esc — выйти";
            if (editingIron) return ironMode == 0
                ? "Тяни метку мышью  ·  Delete — удалить  ·  Esc — выйти"
                : ironMode == 1 ? "ЛКМ на тротуаре выбранной дороги — поставить люк  ·  Минимальная ширина 1,1 м"
                : "ЛКМ на выбранной дороге — поставить  ·  Красное кольцо — место занято или вне дороги";
            if (Current?.kind == Feature.Snow)
            {
                if (plan.cover == Cover.Dry) return "Мазки скрыты  ·  Выбери покрытие со снегом";
                if (tool == 0) return "Измени параметры слева  ·  Delete — удалить мазок";
                return "ЛКМ — рисовать  ·  Отпусти для применения  ·  Повторные мазки складываются  ·  Esc — отмена";
            }
            if (Outlining) return "ЛКМ — точка  ·  Первая точка или Enter — замкнуть  ·  Backspace — убрать точку  ·  Esc — отмена";
            if (tool == 0 && selected?.Outline == true) return "Перетащи вершину контура  ·  Delete — удалить площадку";
            if (tool == 0 && selected?.Area == true) return "Измени ширину мазка слева  ·  Delete — удалить мазок";
            if (Painting && draft.IsTrail) return "Зажми ЛКМ и рисуй  ·  Начни на тропинке, чтобы продолжить её  ·  Esc — отмена";
            if (Painting) return "Зажми ЛКМ и рисуй от руки  ·  Отпусти для завершения  ·  Esc — отмена";
            if (splitting) return "ЛКМ по участку для разреза   ·   Esc для отмены";
            if (tool == 0 && selected?.IsTrail == true) return "Тропинка  ·  Измени ширину слева  ·  Delete — удалить всю тропинку";
            if (ConnectingWalk && (!courtyard || !courtyard.GridSnap) && snapping && (!curved || clicks != 1))
                return "Кликни на тротуаре и у подъезда  ·  Бирюзовые точки — входы  ·  Shift — без привязки";
            if (tool == 0) return "Тяни концы или белую точку изгиба   ·   Бирюзовая точка — начало";
            if (clicks == 0 && draft.kind == Feature.Ramp) return "Проведи линию поперёк бордюра или через всю улицу";
            return "ЛКМ  ·  " + (clicks == 0 ? "Начало" : clicks == 1 && curved ? "Точка на изгибе" : "Конец") +
                "     Shift  ·  Без привязки     Esc  ·  Отмена";
        }

        void OnGUI()
        {
            if (plan == null || !SceneModeSwitch.InterfaceVisible) return;
            using var flatButtons = FlatButtons.Use();
            Styles(GUI.skin);
            var old = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(Scale, Scale, 1));
            if (car)
            {
                Fill(new Rect(12,Header,Width-24,46), Ink);
                GUI.Label(new Rect(26,Header+6,125,32), $"{car.SpeedKph:0} км/ч", title);
                GUI.Label(new Rect(150,Header+6,Width-350,32), GamepadControls.Connected
                    ? "Левый стик — руль  ·  R2 / L2 — газ и тормоз  ·  × — ручник  ·  Options — заново  ·  △ — выход"
                    : "WASD  ·  Пробел — ручник  ·  R — заново  ·  Esc — выход", hint);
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
                    GamepadControls.Connected
                        ? "Левый стик — сдвиг  ·  Правый — поворот  ·  R2 / L2 — высота  ·  × — быстрее"
                        : courtyard ? "WASD — полёт  ·  Q/E — высота  ·  ПКМ — обзор  ·  Shift — быстрее"
                        : "WASD / СКМ — сдвиг    ·    ПКМ — поворот    ·    Колесо — масштаб", hint);
            }
            GUI.matrix = old;
        }
    }
}
