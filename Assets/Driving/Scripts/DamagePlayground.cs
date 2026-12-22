using UnityEngine;

namespace Driving
{
    [DefaultExecutionOrder(-100)]
    public sealed class DamagePlayground : MonoBehaviour
    {
        public VehicleInput driver;
        static readonly string[] Tabs = { "Камера", "Авто" };
        int tab;

        void Start()
        {
            driver.walker.SitIn(driver.vehicle, null);
            foreach (var car in driver.vehicles)
            {
                if (!car || !car.name.Contains("милиция")) continue;
                var paint = car.GetComponent<VehiclePaint>();
                if (paint && paint.Lightbar) paint.Lightbar.SetFlashing(true);
            }
        }

        void OnGUI()
        {
            if (!SceneModeSwitch.InterfaceVisible) return;
            using var flatButtons = FlatButtons.Use();
            var camera = Camera.main ? Camera.main.GetComponent<TopDownCamera>() : null;
            var hud = FindFirstObjectByType<DrivingHUD>();
            float scale = WorldAtmosphere.SettingsScale;
            var previous = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            GUI.BeginGroup(WorldAtmosphere.SettingsRect(scale), GUI.skin.box);
            tab = GUI.Toolbar(new Rect(10, 10, 320, 30), tab, Tabs);
            if (tab == 0 && camera) camera.DrawCameraSettings();
            if (tab == 1 && hud)
            {
                hud.DrawVehicleControls(310);
                hud.DrawSpeedometerSetting(new Rect(180, 257, 145, 27));
            }
            GUI.EndGroup();
            GUI.matrix = previous;
        }
    }
}
