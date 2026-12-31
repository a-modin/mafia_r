using UnityEngine;

namespace Driving
{
    public sealed partial class CourtyardObjectEditor
    {
        const string CatalogViewKey = "Driving.CityCatalog.List";
        internal const string GazoprovodSource = "gazoprovod-9k1";
        internal const string SchoolSource = "school-4";
        const int SchoolPreview = -28;
        static Texture2D catalog, schoolPreview, ninePreview, boothPreview, openBoothPreview;
        static Texture2D grandmotherPreview, youngWomanPreview, elderlyManPreview, friendPreview, dogPreview, blackDogPreview, pigeonPreview;
        static Texture2D fsbOfficerPreview, fsbCoatPreview;
        static Texture2D garagePreview, hockeyRinkPreview, trafficLightPreview;
        const int TyrePreview = -20, BmwPreview = -22, RowanPreview = -24, ZazPreview = -25, Lc80Preview = -26, ZjPreview = -27, Audi80Preview = -32;
        static Texture2D shellPreview, fencePreview;
        static Texture2D lilacPreview;
        static Texture2D sprucePreview, largeSprucePreview, newYearPreview, lindenPreview, rowanPreview;
        static Texture2D volgaPreview, taxiPreview, bmwPreview, zazPreview, lc80Preview, zjPreview, audi80Preview;
        [System.NonSerialized] GUIStyle tileCaption;
        bool listView;

        // Indices refer to the 5 × 4 thumbnail atlas, top row first.
        static readonly (Model type, string source, string caption, int image)[] CatalogItems =
        {
            (Model.House, null, "Хрущёвка", 0),
            (Model.House, GazoprovodSource, "9 этажей", -18),
            (Model.House, SchoolSource, "Школа", SchoolPreview),
            (Model.Rowan, null, "Рябина", RowanPreview),
            (Model.Linden, null, "Липа", -21),
            (Model.Tree, null, "Дерево", 1),
            (Model.Lilac, null, "Сирень", -4),
            (Model.Spruce, null, "Ель", -5),
            (Model.LargeSpruce, null, "Большая ель", -9),
            (Model.NewYearSpruce, null, "Новогодняя ель", -23),
            (Model.StreetLamp, null, "Фонарь", 2),
            (Model.TrafficLight, null, "Светофор", -19),
            (Model.Bench, null, "Скамейка", 3),
            (Model.Crate, null, "Ящик", 4),
            (Model.Dome, null, "Паутинка", 5),
            (Model.Sandbox, null, "Песочница", 6),
            (Model.Slide, null, "Горка", 7),
            (Model.Swing, null, "Качели", 8),
            (Model.HockeyRink, null, "Коробка", -17),
            (Model.PhoneBooth, null, PhoneBooth.Label, -29),
            (Model.OpenPhoneBooth, null, "Полукабина", -30),
            (Model.Kiosk, null, "Ларёк", 9),
            (Model.MetalGarage, null, "Гараж", -2),
            (Model.ShellGarage, null, "Ракушка", -3),
            (Model.RuinedWall, null, "Стена", 10),
            (Model.Fence, null, "Забор ПО-2", -31),
            (Model.Substation, null, "Подстанция", 11),
            (Model.Dumpster, null, "Контейнер", 12),
            (Model.VAZFullTyre, null, "Легковая", TyrePreview),
            (Model.VAZHalfTyre, null, "½ легковой", TyrePreview),
            (Model.IkarusFullTyre, null, "Грузовая", TyrePreview),
            (Model.IkarusHalfTyre, null, "½ грузовой", TyrePreview),
            (Model.Gopnik, null, "Гопник", 13),
            (Model.GopnikFriend, null, "Гопник в кожанке", -11),
            (Model.FsbOfficer, null, "ФСБ · пиджак", -13),
            (Model.FsbCoat, null, "ФСБ · пальто", -14),
            (Model.YoungWoman, null, "Девушка", -7),
            (Model.Woman, null, "Женщина", 14),
            (Model.ElderlyMan, null, "Дедушка", -10),
            (Model.Grandmother, null, "Бабушка", -1),
            (Model.Dog, null, "Бездомная собака", -12),
            (Model.BlackDog, null, "Чёрная собака", -15),
            (Model.Pigeon, null, "Голубь", -16),
            (Model.Car, VazSource, "ВАЗ-2107", 15),
            (Model.Car, Vaz2106Source, "ВАЗ-2106", 16),
            (Model.Car, Vaz2109Source, "ВАЗ-2109", 17),
            (Model.Car, MercedesSource, "Mercedes W140", 18),
            (Model.Car, ZazSource, "ЗАЗ-968М", ZazPreview),
            (Model.Car, Lc80Source, "Toyota Land Cruiser 80", Lc80Preview),
            (Model.Car, ZjSource, "Jeep Grand Cherokee ZJ", ZjPreview),
            (Model.Car, Audi80Source, "Audi 80 B3 1.8 S", Audi80Preview),
            (Model.Car, BmwSource, "BMW 525i E34", BmwPreview),
            (Model.Car, VolgaSource, "ГАЗ-3102 Волга", -6),
            (Model.Car, TaxiSource, "Волга · такси", -8),
            (Model.Car, BusSource, "Икарус-280", 19)
        };

        void SetCatalogView(bool list)
        {
            if (listView == list) return;
            listView = list;
            scroll = Vector2.zero;
            PlayerPrefs.SetInt(CatalogViewKey, list ? 1 : 0);
            PlayerPrefs.Save();
        }

        void DrawCatalogHeader()
        {
            DrawObjectTabs();
            GUILayout.BeginHorizontal();
            GUILayout.Label("Добавить на карту");
            if (GUILayout.Button("Плитка", FlatButtons.Style(!listView), GUILayout.Width(68))) SetCatalogView(false);
            if (GUILayout.Button("Список", FlatButtons.Style(listView), GUILayout.Width(68))) SetCatalogView(true);
            GUILayout.EndHorizontal();
        }

        internal void FocusDog()
        {
            int start = selected == null ? 0 : objects.IndexOf(selected) + 1;
            for (int i = 0; i < objects.Count; i++)
            {
                var placed = objects[(start + i) % objects.Count];
                if (!IsDog((Model)placed.item.model) || !placed.root || placed.hidden) continue;
                ChooseTool(Tool.Select);
                SelectOne(placed);
                FrameSelection();
                return;
            }
        }

        void DrawCatalog()
        {
            if (activeTab == EditorTab.Npc && objects.Exists(p => IsDog((Model)p.item.model) && p.root && !p.hidden)
                && GUILayout.Button("Найти собаку")) FocusDog();
            if (activeTab == EditorTab.Objects && GUILayout.Button("Точка старта игрока", FlatButtons.Style(tool == Tool.StartPoint)))
            {
                ChooseTool(Tool.StartPoint);
                status = "Кликни по земле, где герой появится при запуске";
            }
            if (streets && activeTab == EditorTab.Objects)
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Цель маршрута", FlatButtons.Style(tool == Tool.Destination)))
                {
                    ChooseTool(Tool.Destination);
                    status = "Кликни по земле, куда нужно доехать";
                }
                if (CityDestination.HasValue && GUILayout.Button("Убрать цель")) SetDestination(null);
                GUILayout.EndHorizontal();
                if (tool == Tool.Destination || CityDestination.HasValue)
                {
                    GUILayout.Label("Диаметр маркера");
                    GUILayout.BeginHorizontal();
                    foreach (var size in CityDestinationMarker.Sizes)
                        if (GUILayout.Button(CityDestinationMarker.Label(size),FlatButtons.Style(size == DestinationSize)))
                            SetDestinationSize(size);
                    GUILayout.EndHorizontal();
                }
            }
            if (!listView && !catalog) catalog = Resources.Load<Texture2D>("CityCatalog");
            int columns = activeTab == EditorTab.Objects ? 3 : 2;
            int column = 0;
            Rect row = default;
            foreach (var item in CatalogItems)
            {
                var tab = item.type switch
                {
                    Model.Tree or Model.Lilac or Model.Spruce or Model.LargeSpruce or Model.NewYearSpruce or Model.Linden or Model.Rowan => EditorTab.Plants,
                    Model.Car => EditorTab.Cars,
                    Model.Gopnik or Model.GopnikFriend or Model.Woman or Model.YoungWoman or Model.ElderlyMan or Model.Grandmother or Model.Dog or Model.BlackDog
                        or Model.Pigeon or Model.FsbOfficer or Model.FsbCoat => EditorTab.Npc,
                    _ => EditorTab.Objects
                };
                if (activeTab != tab) continue;
                if (item.type == Model.Car ? !copySources.TryGetValue(item.source, out var car) || !car
                    : item.type is not (Model.LargeSpruce or Model.NewYearSpruce or Model.Linden or Model.Rowan) && !PlacementPrefab(item.type))
                    continue;

                bool active = (tool is Tool.Place or Tool.Scatter) && model == item.type && carSource == item.source;
                bool clicked;
                if (listView || !catalog)
                {
                    string label = item.source == GazoprovodSource ? "Девятиэтажка · Газопровод, 9к1" :
                        item.type is Model.Car or Model.House ? item.caption : ModelNames[(int)item.type];
                    clicked = GUILayout.Button(label, FlatButtons.Style(active));
                }
                else
                {
                    if (column == 0) row = GUILayoutUtility.GetRect(1, columns == 3 ? 94 : 126, GUILayout.ExpandWidth(true));
                    float step = row.width / columns;
                    var tile = new Rect(row.x + column * step + 2, row.y + 2, step - 4, row.height - 4);
                    clicked = DrawCatalogTile(tile, item.type, item.image, item.caption, active);
                    column = (column + 1) % columns;
                }
                if (clicked) ChooseModel(item.type, item.source);
            }
        }

        bool DrawCatalogTile(Rect tile, Model type, int image, string caption, bool active)
        {
            bool hit = GUI.Button(tile, GUIContent.none, FlatButtons.Style(active));
            if (Event.current.type != EventType.Repaint) return hit;
            tileCaption ??= new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter, fontSize = 12, padding = new RectOffset()
            };
            // Sample exactly two source pixels per screen pixel, with no mip-level jumps.
            int width = activeTab == EditorTab.Objects ? 96 : 144;
            int height = width * 2 / 3;
            var preview = new Rect(Mathf.Round(tile.center.x - width / 2), Mathf.Round(tile.y + 2), width, height);
            var uv = new Rect((image % 5 * 288 + 144 - width) / (float)catalog.width,
                ((3 - image / 5) * 192 + 96 - height) / (float)catalog.height,
                width * 2f / catalog.width, height * 2f / catalog.height);
            if (type == Model.Fence)
            {
                if (!fencePreview) fencePreview = Resources.Load<Texture2D>("PO2Preview");
                GUI.DrawTexture(preview, fencePreview, ScaleMode.ScaleToFit);
            }
            else if (type == Model.PhoneBooth)
            {
                if (!boothPreview) boothPreview = Resources.Load<Texture2D>("PhoneBooth/Preview");
                GUI.DrawTexture(preview, boothPreview, ScaleMode.ScaleToFit);
            }
            else if (type == Model.OpenPhoneBooth)
            {
                if (!openBoothPreview) openBoothPreview = Resources.Load<Texture2D>("PhoneBooth/OpenPreview");
                GUI.DrawTexture(preview, openBoothPreview, ScaleMode.ScaleToFit);
            }
            else if (type == Model.Rowan)
            {
                if (!rowanPreview) rowanPreview = Resources.Load<Texture2D>("RowanPreview");
                GUI.DrawTexture(preview, rowanPreview, ScaleMode.ScaleToFit);
            }
            else if (image == TyrePreview) GUI.DrawTexture(preview, tyres[type].preview, ScaleMode.ScaleToFit);
            else if (image == Audi80Preview)
            {
                if (!audi80Preview) audi80Preview = Resources.Load<Texture2D>("Audi80Preview");
                GUI.DrawTexture(preview, audi80Preview, ScaleMode.ScaleToFit);
            }
            else if (image == ZjPreview)
            {
                if (!zjPreview) zjPreview = Resources.Load<Texture2D>("ZJPreview");
                GUI.DrawTexture(preview, zjPreview, ScaleMode.ScaleToFit);
            }
            else if (image == Lc80Preview)
            {
                if (!lc80Preview) lc80Preview = Resources.Load<Texture2D>("LC80Preview");
                GUI.DrawTexture(preview, lc80Preview, ScaleMode.ScaleToFit);
            }
            else if (image == ZazPreview)
            {
                if (!zazPreview) zazPreview = Resources.Load<Texture2D>("ZAZ968MPreview");
                GUI.DrawTexture(preview, zazPreview, ScaleMode.ScaleToFit);
            }
            else if (image == BmwPreview)
            {
                if (!bmwPreview) bmwPreview = Resources.Load<Texture2D>("BMW_E34Preview");
                GUI.DrawTexture(preview, bmwPreview, ScaleMode.ScaleToFit);
            }
            else if (image == -21)
            {
                if (!lindenPreview) lindenPreview = Resources.Load<Texture2D>("LindenPreview");
                GUI.DrawTexture(preview, lindenPreview, ScaleMode.ScaleToFit);
            }
            else if (image == -19)
            {
                if (!trafficLightPreview) trafficLightPreview = Resources.Load<Texture2D>("TrafficLightPreview");
                GUI.DrawTexture(preview, trafficLightPreview, ScaleMode.ScaleToFit);
            }
            else if (image == SchoolPreview)
            {
                if (!schoolPreview) schoolPreview = Resources.Load<Texture2D>("SchoolPreview");
                GUI.DrawTexture(preview, schoolPreview, ScaleMode.ScaleToFit);
            }
            else if (image == -18)
            {
                if (!ninePreview) ninePreview = Resources.Load<Texture2D>("GazoprovodPreview");
                GUI.DrawTexture(preview, ninePreview, ScaleMode.ScaleToFit);
            }
            else if (image == -17)
            {
                if (!hockeyRinkPreview) hockeyRinkPreview = Resources.Load<Texture2D>("HockeyRinkPreview");
                GUI.DrawTexture(preview, hockeyRinkPreview, ScaleMode.ScaleToFit);
            }
            else if (image == -16)
            {
                if (!pigeonPreview) pigeonPreview = Resources.Load<Texture2D>("CityPigeonPreview");
                GUI.DrawTexture(preview, pigeonPreview, ScaleMode.ScaleToFit);
            }
            else if (image == -15)
            {
                if (!blackDogPreview) blackDogPreview = Resources.Load<Texture2D>("BlackStrayDogPreview");
                GUI.DrawTexture(preview, blackDogPreview);
            }
            else if (image == -14)
            {
                if (!fsbCoatPreview) fsbCoatPreview = Resources.Load<Texture2D>("FsbCoatPreview");
                GUI.DrawTexture(preview, fsbCoatPreview);
            }
            else if (image == -13)
            {
                if (!fsbOfficerPreview) fsbOfficerPreview = Resources.Load<Texture2D>("FsbOfficerPreview");
                GUI.DrawTexture(preview, fsbOfficerPreview);
            }
            else if (image == -12)
            {
                if (!dogPreview) dogPreview = Resources.Load<Texture2D>("StrayDogPreview");
                GUI.DrawTexture(preview, dogPreview);
            }
            else if (image == -11)
            {
                if (!friendPreview) friendPreview = Resources.Load<Texture2D>("GopnikFriendPreview");
                GUI.DrawTexture(preview, friendPreview, ScaleMode.ScaleAndCrop);
            }
            else if (image == -10)
            {
                if (!elderlyManPreview) elderlyManPreview = Resources.Load<Texture2D>("ElderlyManPreview");
                GUI.DrawTexture(preview, elderlyManPreview);
            }
            else if (type == Model.NewYearSpruce)
            {
                if (!newYearPreview) newYearPreview = Resources.Load<Texture2D>("NewYearSprucePreview");
                GUI.DrawTexture(preview, newYearPreview);
            }
            else if (image == -9)
            {
                if (!largeSprucePreview) largeSprucePreview = Resources.Load<Texture2D>("LargeSprucePreview");
                GUI.DrawTexture(preview, largeSprucePreview);
            }
            else if (image == -8)
            {
                if (!taxiPreview) taxiPreview = Resources.Load<Texture2D>("GAZ3102TaxiPreview");
                GUI.DrawTexture(preview, taxiPreview);
            }
            else if (image == -7)
            {
                if (!youngWomanPreview) youngWomanPreview = Resources.Load<Texture2D>("YoungWomanPreview");
                GUI.DrawTexture(preview, youngWomanPreview);
            }
            else if (image == -6)
            {
                if (!volgaPreview) volgaPreview = Resources.Load<Texture2D>("GAZ3102Preview");
                GUI.DrawTexture(preview, volgaPreview);
            }
            else if (image == -5)
            {
                if (!sprucePreview) sprucePreview = Resources.Load<Texture2D>("WinterSprucePreview");
                GUI.DrawTexture(preview, sprucePreview);
            }
            else if (image == -4)
            {
                if (!lilacPreview) lilacPreview = Resources.Load<Texture2D>("WinterLilacPreview");
                GUI.DrawTexture(preview, lilacPreview);
            }
            else if (image == -3)
            {
                if (!shellPreview) shellPreview = Resources.Load<Texture2D>("ShellGaragePreview");
                GUI.DrawTexture(preview, shellPreview);
            }
            else if (image == -2)
            {
                if (!garagePreview) garagePreview = Resources.Load<Texture2D>("MetalGaragePreview");
                GUI.DrawTexture(preview, garagePreview);
            }
            else if (image == -1)
            {
                if (!grandmotherPreview) grandmotherPreview = Resources.Load<Texture2D>("GrandmotherPreview");
                GUI.DrawTexture(preview, grandmotherPreview);
            }
            else GUI.DrawTextureWithTexCoords(preview, catalog, uv);
            tileCaption.normal.textColor = active ? FlatButtons.Ink : Color.white;
            GUI.Label(new Rect(tile.x, tile.yMax - 22, tile.width, 20), caption, tileCaption);
            return hit;
        }
    }
}
