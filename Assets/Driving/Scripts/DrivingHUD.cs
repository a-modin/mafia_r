using UnityEngine;
namespace Driving
{
    public sealed class DrivingHUD : MonoBehaviour
    {
        public VehicleController vehicle;
        public VehicleInput driver;
        bool showSpeedometer;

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

        GUIStyle title,small,speed,label;
        float FirePercentInView()
        {
            if (vehicle) return vehicle.TryGetComponent<VehicleDamage>(out var current) ? current.BurningPercent : 0f;
            if (!driver || !driver.walker || driver.vehicles == null) return 0f;
            float nearest = 30f * 30f, percent = 0f;
            foreach (var car in driver.vehicles)
            {
                if (!car || !car.gameObject.activeInHierarchy) continue;
                float distance = (car.transform.position - driver.walker.transform.position).sqrMagnitude;
                if (distance >= nearest || !car.TryGetComponent<VehicleDamage>(out var damage) || damage.BurningPercent <= 0f) continue;
                percent = damage.BurningPercent;
                nearest = distance;
            }
            return percent;
        }

        void OnGUI()
        {
            if (driver) vehicle = driver.vehicle;
            bool showControls = SceneModeSwitch.InterfaceVisible;
            bool drawSpeedometer = vehicle && showSpeedometer;
            float burning = FirePercentInView();
            if (!drawSpeedometer && !showControls && burning <= 0f) return;
            if(!vehicle&&!driver) return;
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
            float gaugesBottom = h - 54f / scale;
            if (burning > 0f)
            {
                var rect = new Rect(w-210, gaugesBottom-(drawSpeedometer ? 203 : 50), 186, 32);
                GUI.Label(rect, $"Огонь  {Mathf.Max(1, Mathf.FloorToInt(burning))}%", label);
            }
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
                if(GamepadControls.Connected) GUI.Label(new Rect(30,h-98,w-280,28),"R3 — камера · R1 — авто · ↑ свет · ← аварийка · ↓ двигатель · → закрыть всё",small);
                GUI.Label(new Rect(30,h-70,w-280,28),GamepadControls.Connected?(vehicle?"L — руль · R2/L2 — газ/тормоз · ✕ — ручник · △ — выйти":"L — движение · ✕ — бег · △ — сесть · Options — вернуть героя"):vehicle?"WASD — ехать  SPACE — ручник  E — выйти  R — ремонт  TAB — авто":"W/S — вперёд/назад  A/D — поворот  Shift — бег  E — сесть  R — вернуть героя",small);
                GUI.Label(new Rect(30,h-44,w-280,24),driver&&!string.IsNullOrEmpty(driver.Hint)?driver.Hint:"E — сесть в ближайшую машину или выйти.",small);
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
                float d=Vector3.Distance(car.transform.position,origin.position);
                if(d<distance) { nearest=controls; distance=d; }
            }
            return nearest;
        }
        static readonly string[] DoorLabels={"Передняя Л","Передняя П","Задняя Л","Задняя П","Капот","Багажник"};
        internal void DrawVehicleControls()
        {
            var controls = ControlTarget();
            if (driver && driver.firePreview && driver.firePreview.PlayerNearby && !driver.vehicle &&
                (!controls || controls.gameObject == driver.firePreview.gameObject))
            {
                driver.firePreview.DrawControl();
                return;
            }
            if(!controls) { GUI.Label(new Rect(15,55,310,30),"Подойди к машине для управления"); return; }
            var panel=new Rect(0,44,340,212);
            GUI.Label(new Rect(panel.x+15,panel.y+8,310,24),driver.vehicle&&controls.gameObject==driver.vehicle.gameObject?"Управление машиной":"Управление машиной рядом");
            bool enabled=GUI.enabled; GUI.enabled=enabled&&!driver.IsTransitioning&&!SceneModeSwitch.IsPaused;
            if (controls.TryGetComponent<VehiclePaint>(out var paint) && paint.palette?.Length > 0 &&
                GUI.Button(new Rect(184,49,141,24), paint.ColourName + "  ›"))
                paint.Apply(paint.colourIndex + 1);
            for(int i=0;i<6;i++)
            {
                bool open=controls.IsPanelOpen(i);
                if(GUI.Button(Button(panel,i%2,i/2),DoorLabels[i]+(open?": закрыть":": открыть"))) controls.SetPanelOpen(i,!open);
            }
            if(GUI.Button(Button(panel,0,3),controls.WindowsOpen?"Стёкла: поднять":"Стёкла: опустить")) controls.SetWindowsOpen(!controls.WindowsOpen);
            if(controls.vents.Length>0 && GUI.Button(Button(panel,1,3),controls.VentsOpen?"Форточки: закрыть":"Форточки: открыть")) controls.SetVentsOpen(!controls.VentsOpen);
            string lamps=controls.Headlights==VehicleInteractions.HeadlightMode.Auto?"авто":controls.Headlights==VehicleInteractions.HeadlightMode.On?"вкл":"выкл";
            if(GUI.Button(Button(panel,0,4),"Фары: "+lamps)) controls.CycleHeadlights();
            if(GUI.Button(Button(panel,1,4),"Аварийка: "+(controls.HazardsEnabled?"вкл":"выкл"))) controls.SetHazards(!controls.HazardsEnabled);
            if(GUI.Button(Button(panel,0,5),controls.EngineRunning?"Двигатель: заглушить":"Двигатель: завести")) controls.ToggleEngine();
            if(GUI.Button(Button(panel,1,5),"Закрыть всё")) controls.CloseAll();
            if (controls.TryGetComponent<VehicleDamage>(out var damage))
                DrawIgnitionButton(Button(panel,0,6), damage);
            if (controls.TryGetComponent<VehicleGrime>(out var grime))
            {
                GUI.Label(new Rect(15,278,105,22), $"Грязь {grime.Percent}%");
                grime.Percent = Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(123,285,202,15), grime.Percent, 0, 100));
                DrawSootControl(grime, 302);
            }
            GUI.enabled=enabled;
        }
        internal static void DrawSootControl(VehicleGrime finish, float y)
        {
            GUI.Label(new Rect(15,y,105,22), $"Копоть {finish.SootPercent}%");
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
