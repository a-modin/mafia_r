using UnityEngine;
namespace Driving
{
    public sealed class DrivingHUD : MonoBehaviour
    {
        public VehicleController vehicle;
        public VehicleInput driver;
        bool showSpeedometer;
        const int MaxPatrol = 5;
        readonly MilitiaPursuit[] patrol = new MilitiaPursuit[MaxPatrol];
        readonly Pose[] spots = new Pose[MaxPatrol];
        int activeCount;
        internal int PursuitCount { get; private set; } = 2;
        float noSpawnUntil;

        void Awake()
        {
            showSpeedometer = false;
        }

        internal void DrawSpeedometerSetting(Rect rect)
        {
            bool selected = GUI.Toggle(rect, showSpeedometer, "Спидометр");
            if (selected == showSpeedometer) return;
            showSpeedometer = selected;
        }

        internal static void DrawHealth(WalkingPlayer actor, Camera view, bool player)
        {
            if (!actor.animator || !actor.animator.isHuman) return;
            DrawHealth(actor.animator.GetBoneTransform(HumanBodyBones.Head), actor.HealthFraction, view, player);
        }

        internal static void DrawHealth(Transform head, float health, Camera view, bool player)
        {
            if (!head) return;
            var point = view.WorldToScreenPoint(head.position + view.transform.up * .23f);
            if (point.z <= view.nearClipPlane || !view.pixelRect.Contains(point)) return;
            float scale = Mathf.Clamp(Screen.height / 900f, .85f, 2f);
            float width = Mathf.Round(62 * scale);
            float height = Mathf.Round(4 * scale);
            float x = Mathf.Round(point.x - width * .5f);
            float y = Mathf.Round(Screen.height - point.y - height - 5 * scale);
            var previous = GUI.color;
            GUI.color = new Color(.025f, .035f, .05f, .92f);
            GUI.DrawTexture(new Rect(x - 1, y - 1, width + 2, height + 2), Texture2D.whiteTexture);
            GUI.color = player ? new Color(.36f, .92f, .57f) : new Color(1f, .33f, .28f);
            GUI.DrawTexture(new Rect(x, y, width * health, height), Texture2D.whiteTexture);
            GUI.color = previous;
        }

        // One complete segment pays for one strike, regardless of the selected animation.
        internal static void DrawStamina(WalkingPlayer hero, float center, float bottom)
        {
            if (!hero || !hero.IsWalking || hero.IsFallen || Event.current.type != EventType.Repaint) return;
            if (!hero.InGuard && !hero.FacingOpponent && hero.Stamina >= WalkingPlayer.MaxStamina) return;
            var previous = GUI.color;
            float step = 216f / WalkingPlayer.MaxStamina;
            float x = Mathf.Round(center) - 107f;
            var texture = Texture2D.whiteTexture;
            GUI.color = new Color(.025f, .04f, .065f, .88f);
            GUI.DrawTexture(new Rect(x - 3, bottom - 14, 220, 14), texture);
            for (int i = 0; i < WalkingPlayer.MaxStamina; i++, x += step)
            {
                var slot = new Rect(x, bottom - 11, step - 2f, 8);
                GUI.color = hero.Stamina < 1f ? new Color(.43f, .14f, .11f) : new Color(.19f, .24f, .29f);
                GUI.DrawTexture(slot, texture);
                slot.width *= Mathf.Clamp01(hero.Stamina - i);
                if (slot.width <= 0f) continue;
                GUI.color = hero.Stamina < 2f ? new Color(1f, .65f, .26f) : new Color(.37f, .91f, .74f);
                GUI.DrawTexture(slot, texture);
            }
            GUI.color = previous;
        }

        GUIStyle title,small,speed,label;
        void OnGUI()
        {
            if (ReelsMode.Active) return;
            using var flatButtons = FlatButtons.Use();
            if (driver) vehicle = driver.vehicle;
            bool showControls = SceneModeSwitch.InterfaceVisible;
            bool drawSpeedometer = vehicle && showSpeedometer;
            if (!drawSpeedometer && !showControls) return;
            if(!vehicle&&!driver) return;
            if (showControls && !vehicle && driver) BoxingOpponent.DrawHealthBars(driver.walker, Camera.main);
            var previousMatrix=GUI.matrix; var previousColor=GUI.color;
            float scale=Mathf.Max(0.6f,Screen.height/900f);
            GUI.matrix=Matrix4x4.TRS(Vector3.zero,Quaternion.identity,Vector3.one*scale);
            float w=Screen.width/scale,h=Screen.height/scale;
            if(title==null)
            {
                title=new GUIStyle(GUI.skin.label){fontSize=25,fontStyle=FontStyle.Bold};
                title.normal.textColor=Color.white;
                small=new GUIStyle(GUI.skin.label){fontSize=14}; small.normal.textColor=new Color(0.65f,0.75f,0.8f);
                speed=new GUIStyle(title){fontSize=66,alignment=TextAnchor.MiddleRight};
                label=new GUIStyle(small){alignment=TextAnchor.MiddleRight};
            }
            float gaugesBottom = h - (showControls ? FpsGraph.BottomSpace + 10f : 54f) / scale;
            if (drawSpeedometer)
            {
                var panel = new Rect(w-246, gaugesBottom-169, 222, 145);
                GUI.color = new Color(.03f, .06f, .09f, .93f);
                GUI.DrawTexture(panel, Texture2D.whiteTexture);
                GUI.color = Color.white;
                string model = vehicle.name.Split('·')[0].Trim();
                GUI.Label(new Rect(panel.x+12,panel.y+6,198,22), model, label);
                GUI.Label(new Rect(panel.x+8,panel.y+25,200,79), Mathf.RoundToInt(vehicle.SpeedKph).ToString("000"), speed);
                GUI.Label(new Rect(panel.x+12,panel.y+99,196,21), "км/ч", label);
                string gear = vehicle.Gear < 0 ? "R" : vehicle.Gear == 0 ? "N" : vehicle.Gear.ToString();
                GUI.Label(new Rect(panel.x+8,panel.y+119,200,22), $"{Mathf.RoundToInt(vehicle.EngineRpm)} об/мин   ·   Передача {gear}", label);
            }
            if (showControls)
            {
                if (!vehicle && driver) DrawStamina(driver.walker, w * .5f, h - 108f);
                var gun = driver && driver.walker ? driver.walker.Gun : null;
                if(GamepadControls.Connected) GUI.Label(new Rect(30,h-98,w-280,28), !vehicle && gun
                    ? "R3 — камера · L1 / LB — предыдущее оружие · R1 / RB — следующее"
                    : "R3 — камера · R1 — авто · ↑ свет · ← аварийка · ↓ двигатель · → закрыть всё",small);
                else
                {
                    var camera = Camera.main;
                    bool overhead = camera && camera.TryGetComponent<TopDownCamera>(out var follow) && follow.OverheadView;
                    GUI.Label(new Rect(30,h-98,w-280,28),overhead ? (!vehicle && gun ? TopDownCamera.ArmedHint : TopDownCamera.OverheadHint) :
                        "Мышь — обзор · Alt — удерживать для курсора · Esc — переключить курсор",small);
                }
                if (gun && gun.HoldingPistol && gun.SwitchingWeapon)
                    GUI.Label(new Rect(30,h-70,w-280,28), gun.Selected ? "Достаёт пистолет" : "Убирает пистолет", small);
                else if (gun && gun.HoldingPistol)
                    GUI.Label(new Rect(30,h-70,w-280,28), gun.CanAimPistol
                        ? "Зажми ПКМ / L2 — прицел · ЛКМ / R2 — выстрел · R / □ — перезарядка · G — убрать ТТ"
                        : "Стрельба доступна шагом и стоя в виде сверху · G — убрать ТТ", small);
                else GUI.Label(new Rect(30,h-70,w-280,28),GamepadControls.Connected?(vehicle?"L — руль · R2/L2 — газ/тормоз · ✕ — ручник · △ — выйти":"L — движение · ✕ — бег · L2 — блок · □ — удар · ○ — выйти из стойки · △ — сесть · Options — вернуть героя"):vehicle?"WASD — ехать  W+S — буксовать  SPACE — ручник  E — выйти  R — ремонт  TAB — авто":"WASD — движение · Shift — бег · ЛКМ — удар · ПКМ — блок · Space — уклонение · E — сесть",small);
                string hint = driver && !string.IsNullOrEmpty(driver.Hint) ? driver.Hint :
                    !vehicle && driver && driver.Holiday && !driver.walker.HandsBusy
                        ? (driver.Holiday.enabled ? "J — бенгальский огонь · G — пистолет" : "G — пистолет")
                        : "E — сесть в ближайшую машину или выйти.";
                GUI.Label(new Rect(30,h-44,w-280,24),hint,small);
            }
            GUI.matrix=previousMatrix; GUI.color=previousColor;
        }
        VehicleInteractions ControlTarget()
        {
            if(!driver) return null;
            if(driver.vehicle)
            {
                var current=driver.vehicle.GetComponent<VehicleInteractions>(); if(current) return current;
            }
            var origin=driver.vehicle?driver.vehicle.transform:driver.walker?driver.walker.transform:null;
            if(!origin||driver.vehicles==null) return null;
            VehicleInteractions nearest=null; float distance=8;
            foreach(var car in driver.vehicles)
            {
                if(!car||!car.gameObject.activeInHierarchy) continue;
                var controls=car.GetComponent<VehicleInteractions>(); if(!controls) continue;
                float d=controls.ikarus ? car.GetComponent<ArticulatedBus>().BodyDistance(origin.position)
                    : Vector3.Distance(car.transform.position,origin.position);
                if(d<distance) { nearest=controls; distance=d; }
            }
            return nearest;
        }

        internal void DrawPursuitButton(CourtyardObjectEditor editor, bool solo)
        {
            bool previous = GUI.enabled;
            GUI.enabled = previous && !SceneModeSwitch.IsPaused && !driver.IsTransitioning && !solo;
            bool crowded = Time.unscaledTime < noSpawnUntil;
            GUI.Label(new Rect(15,302,138,22), crowded ? $"Нет места · {PursuitCount}" : $"Машин в погоне: {PursuitCount}");
            int requested = Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(154,309,171,15),
                PursuitCount, 1, MaxPatrol));
            if (requested != PursuitCount) SetPursuitCount(editor, requested);

            string label = solo ? "Режим одной машины" :
                activeCount > 0 ? "Завершить погоню" : "Вызвать милицию";
            if (GUI.Button(new Rect(175,325,150,23), label)) TogglePursuit(editor);
            GUI.enabled = previous;
        }

        internal bool SetPursuitCount(CourtyardObjectEditor editor, int requested)
        {
            int count = Mathf.Clamp(requested, 1, MaxPatrol);
            if (activeCount > 0 && !ResizePatrol(editor, count)) return false;
            PursuitCount = count;
            noSpawnUntil = 0;
            return true;
        }

        internal bool TogglePursuit(CourtyardObjectEditor editor) =>
            ResizePatrol(editor, activeCount == 0 ? PursuitCount : 0);

        bool ResizePatrol(CourtyardObjectEditor editor, int count)
        {
            // Reserve only the new places. A failed increase must leave the chase intact.
            for (int i = 0; i < activeCount; i++)
                spots[i] = new Pose(patrol[i].transform.position, patrol[i].transform.rotation);
            for (int i = activeCount; i < count; i++)
            {
                if (!editor.HasPatrolCars ||
                    !MilitiaPursuit.TryFindSpawn(driver, out spots[i], i, spots))
                {
                    noSpawnUntil = Time.unscaledTime + 2f;
                    return false;
                }
            }

            for (int i = count; i < activeCount; i++) patrol[i].gameObject.SetActive(false);
            for (int i = activeCount; i < count; i++)
            {
                if (!patrol[i]) patrol[i] = MilitiaPursuit.Create(editor, spots[i], i % 2 == 0);
                patrol[i].Begin(driver, spots[i], i);
            }
            // The first pair can trade the lead. A third car can pass on the other side.
            for (int i = 0; i < count; i++) patrol[i].SetFormation(count >= 3 ? patrol[0] : null);
            if (count > 0) patrol[0].SetPartner(count > 1 ? patrol[1] : null);
            if (count > 1) patrol[1].SetPartner(patrol[0]);
            activeCount = count;
            noSpawnUntil = 0;
            return true;
        }

        static readonly string[] DoorLabels={"Передняя Л","Передняя П","Задняя Л","Задняя П","Капот","Багажник"};
        internal void DrawVehicleControls(float buttonWidth)
        {
            if (driver && driver.walker && !driver.vehicle)
            {
                var walker = driver.walker;
                bool previous = GUI.enabled;
                GUI.enabled = previous && walker.IsWalking && !driver.IsTransitioning && !SceneModeSwitch.IsPaused;
                if (GUI.Button(new Rect(15,325,buttonWidth,23), walker.IsBurning ? "Потушить персонажа" : "Поджечь персонажа"))
                    walker.ToggleFire();
                GUI.enabled = previous;
            }
            var controls = ControlTarget();
            if (driver && driver.firePreview && driver.firePreview.PlayerNearby && !driver.vehicle &&
                (!controls || controls.gameObject == driver.firePreview.gameObject))
            {
                driver.firePreview.DrawControl();
                return;
            }
            if(!controls) { GUI.Label(new Rect(15,55,310,30),"Подойди к машине для управления"); return; }
            var panel=new Rect(0,44,340,212);
            GUI.Label(new Rect(panel.x+15,panel.y+8,310,24),controls.ikarus ? "Икарус-280" :
                driver.vehicle&&controls.gameObject==driver.vehicle.gameObject?"Управление машиной":"Управление машиной рядом");
            bool enabled=GUI.enabled; GUI.enabled=enabled&&!driver.IsTransitioning&&!SceneModeSwitch.IsPaused;
            if (controls.TryGetComponent<VehiclePaint>(out var paint) && !controls.ikarus && paint.palette?.Length > 1 &&
                GUI.Button(new Rect(184,49,141,24), paint.ColourName + "  ›"))
                paint.Apply(paint.colourIndex + 1);
            if (controls.ikarus)
            {
                var doors = controls.ikarus;
                bool canControl = GUI.enabled;
                GUI.enabled = canControl && controls.EngineRunning;
                if (GUI.Button(new Rect(184,49,141,24), controls.WipersEnabled ? "Дворники · вкл" : "Дворники · выкл"))
                    controls.SetWipersEnabled(!controls.WipersEnabled);
                GUI.enabled = canControl;
                if (controls.TryGetComponent<VehicleSnowCover>(out var cover))
                {
                    var row = Button(panel, 0, 3);
                    int current = cover.RemainingPercent;
                    GUI.Label(row, $"Шапка снега {current}%");
                    int next = Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(row.x + 160, row.y + 7, 150, 15), current, 0, 100));
                    if (next != current) cover.SetRemainingPercent(next);
                }
                if (controls.TryGetComponent<VehicleGrime>(out var finish))
                {
                    var row = Button(panel, 0, 6);
                    GUI.Label(row, $"Низ и стёкла {finish.BusSnowPercent}%");
                    finish.BusSnowPercent = Mathf.RoundToInt(GUI.HorizontalSlider(
                        new Rect(row.x + 160, row.y + 7, 150, 15), finish.BusSnowPercent, 0, 100));
                }
                var all = Button(panel, 0, 0);
                all.width = 310;
                if (GUI.Button(all, doors.AllOpen ? "Закрыть все двери" : "Открыть все двери"))
                    doors.SetAll(!doors.AllOpen);
                for (int i = 0; i < IkarusEquipment.DoorCount; i++)
                {
                    bool open = doors.IsOpen(i);
                    if (GUI.Button(Button(panel, i%2, 1+i/2), $"Дверь {i+1} · " + (open ? "закрыть" : "открыть")))
                        doors.SetDoor(i, !open);
                }
            }
            else
            {
                for(int i=0;i<6;i++)
                {
                    bool open=controls.IsPanelOpen(i);
                    if(GUI.Button(Button(panel,i%2,i/2),DoorLabels[i]+(open?": закрыть":": открыть"))) controls.SetPanelOpen(i,!open);
                }
                if(GUI.Button(Button(panel,0,3),controls.WindowsOpen?"Стёкла: поднять":"Стёкла: опустить")) controls.SetWindowsOpen(!controls.WindowsOpen);
                if(controls.vents.Length>0 && GUI.Button(Button(panel,1,3),controls.VentsOpen?"Форточки: закрыть":"Форточки: открыть")) controls.SetVentsOpen(!controls.VentsOpen);
            }
            string lamps=controls.Headlights==VehicleInteractions.HeadlightMode.Auto?"авто":controls.Headlights==VehicleInteractions.HeadlightMode.On?"вкл":"выкл";
            if(GUI.Button(Button(panel,0,4),"Фары: "+lamps)) controls.CycleHeadlights();
            if(GUI.Button(Button(panel,1,4),"Аварийка: "+(controls.HazardsEnabled?"вкл":"выкл"))) controls.SetHazards(!controls.HazardsEnabled);
            string engineAction = controls.EngineStarting ? "Двигатель: отменить запуск" :
                controls.EngineRunning ? "Двигатель: заглушить" : "Двигатель: завести";
            if(GUI.Button(Button(panel,0,5),engineAction)) controls.ToggleEngine();
            if(GUI.Button(Button(panel,1,5),"Закрыть всё")) controls.CloseAll();
            if (controls.TryGetComponent<VehicleDamage>(out var damage))
                DrawIgnitionButton(Button(panel,0,6), damage);
            if (paint && paint.SupportsBrushGuard)
                paint.BrushGuardInstalled = GUI.Toggle(Button(panel,1,6), paint.BrushGuardInstalled, "Кенгурятник");
            else if (paint && paint.Lightbar)
            {
                var bar = paint.Lightbar;
                bar.SetFlashing(GUI.Toggle(Button(panel,1,6), bar.Flashing, "Мигалки"));
            }
            else if (controls.TryGetComponent<VehicleEffects>(out var effects) && effects.taxiSign)
                effects.TaxiSignOn = GUI.Toggle(Button(panel,1,6), effects.TaxiSignOn, "Шашка");
            if (controls.TryGetComponent<VehicleGrime>(out var grime))
            {
                if (buttonWidth < 310)
                {
                    GUI.Label(new Rect(15,278,85,22), $"Грязь {grime.Percent}%");
                    grime.Percent = Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(101,285,64,15), grime.Percent, 0, 100));
                    GUI.Label(new Rect(175,278,65,22), "Копоть");
                    grime.SootPercent = Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(242,285,83,15), grime.SootPercent, 0, 100));
                }
                else
                {
                    GUI.Label(new Rect(15,278,105,22), $"Грязь {grime.Percent}%");
                    grime.Percent = Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(123,285,202,15), grime.Percent, 0, 100));
                    DrawSootControl(grime, 302);
                }
            }
            GUI.enabled=enabled;
        }
        internal static void DrawSootControl(VehicleGrime finish, float y)
        {
            GUI.Label(new Rect(15,y,105,22), "Копоть");
            finish.SootPercent = Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(123,y+7,202,15), finish.SootPercent, 0, 100));
        }

        internal static void DrawIgnitionButton(Rect rect, VehicleDamage damage)
        {
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && damage.CanStartFire && !SceneModeSwitch.IsPaused;
            if (GUI.Button(rect, "Поджечь")) damage.StartFire();
            GUI.enabled = enabled;
        }

        static Rect Button(Rect panel,int column,int row)=>new Rect(panel.x+15+column*160,panel.y+32+row*25,150,23);
    }
}
