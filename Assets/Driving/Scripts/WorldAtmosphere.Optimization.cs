using UnityEngine;

namespace Driving
{
    public sealed partial class WorldAtmosphere
    {
        ShadowQuality? savedShadows;
        SimulationMode? savedSimulation;
        bool snowfallOff, lampsOff, reflectionsOff, trafficOff, trafficWasPaused;
        internal bool TrafficOff => trafficOff;
        internal bool PedestriansOff { get; private set; }
        internal static bool SnowTracksOff { get; private set; }
        Vector2Int originalScreen;
        internal static bool PhysicsOff { get; private set; }

        internal void SetShadowsOff(bool off)
        {
            if (savedShadows.HasValue == off) return;
            if (off) savedShadows = QualitySettings.shadows;
            QualitySettings.shadows = off ? ShadowQuality.Disable : savedShadows.Value;
            if (!off) savedShadows = null;
        }

        internal void SetPhysicsOff(bool off)
        {
            if (savedSimulation.HasValue == off) return;
            // Keep the frame loop running. Skip continuous forces in FixedUpdate
            // so that they don't accumulate until the first simulation after resume.
            if (off) savedSimulation = Physics.simulationMode;
            Physics.simulationMode = off ? SimulationMode.Script : savedSimulation.Value;
            PhysicsOff = off;
            if (!off) savedSimulation = null;
        }

        internal void SetTrafficOff(bool off)
        {
            if (trafficOff == off) return;
            trafficOff = off;
            if (traffic)
            {
                if (off) trafficWasPaused = traffic.TrafficPaused;
                traffic.SetTrafficPaused(off || trafficWasPaused);
            }
            if (off && follow && follow.TryGetComponent<CourtyardObjectEditor>(out var yard))
                yard.ClearStreetCars();
        }

        internal void SetSnowfallOff(bool off)
        {
            if (snowfallOff == off) return;
            snowfallOff = off;
            ApplySnowfall();
        }

        internal void ResetOptimization()
        {
            SetPhysicsOff(false);
            SetShadowsOff(false);
            SetTrafficOff(false);
            SetSnowfallOff(false);
            PedestriansOff = lampsOff = reflectionsOff = SnowTracksOff = false;
            if (originalScreen.x > 0)
            {
                Screen.SetResolution(originalScreen.x, originalScreen.y, Screen.fullScreenMode);
                originalScreen = default;
            }
            if (follow) follow.ManualScale = 0;
        }

        static bool Check(int column, int row, string label, bool value, bool available = true)
        {
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && available;
            bool result = GUI.Toggle(new Rect(15 + column * 158, 95 + row * 26, 155, 23), value, label);
            GUI.enabled = enabled;
            return result;
        }

        void ScreenPreset(float x, int height)
        {
            if (!GUI.Button(new Rect(x,284,79,24), $"{height}p")) return;
            if (originalScreen.x == 0) originalScreen = new Vector2Int(Screen.width, Screen.height);
            int width = Mathf.RoundToInt((float)originalScreen.x / originalScreen.y * height);
            Screen.SetResolution(width, height, Screen.fullScreenMode);
        }

        void DrawOptimization(CourtyardObjectEditor yard)
        {
            float fps = follow ? follow.DisplayFPS : 0;
            GUI.Label(new Rect(15,44,310,24), fps > 0 ? $"{fps:0} FPS     ·     {1000f / fps:0.0} мс / кадр" : "Замер FPS…");
            GUI.Label(new Rect(15,69,310,23), "Отметь, чтобы отключить");
            SetShadowsOff(Check(0,0,"Тени",savedShadows.HasValue));
            SetTrafficOff(Check(1,0,"Трафик",trafficOff,traffic || yard));
            SetPhysicsOff(Check(0,1,"Физика 3D",savedSimulation.HasValue));
            SetSnowfallOff(Check(1,1,"Снегопад",snowfallOff,snow));
            lampsOff = Check(0,2,"Фонари",lampsOff,streetLights?.Length > 0);
            reflectionsOff = Check(1,2,"Отражения",reflectionsOff,reflections);
            if (yard) PedestriansOff = Check(0,3,"Пешеходы",PedestriansOff);

            SnowTracksOff = Check(1,3,"Следы на снегу",SnowTracksOff);

            if (follow)
            {
                float width = ScalableBufferManager.widthScaleFactor;
                float height = ScalableBufferManager.heightScaleFactor;
                GUI.Label(new Rect(15,202,310,23),
                    $"Рендер  {Mathf.RoundToInt(Screen.width * width)} × {Mathf.RoundToInt(Screen.height * height)}   ·   {width:P0}");
                bool auto = GUI.Toggle(new Rect(15,229,75,22), follow.ManualScale == 0, "Авто");
                float scale = follow.ManualScale > 0 ? follow.ManualScale : width;
                float selected = GUI.HorizontalSlider(new Rect(95,235,230,18), scale, .25f, 1f);
                if (selected != scale || !auto)
                    follow.ManualScale = Mathf.Round(Mathf.Clamp(selected,.25f,1f) * 20) / 20;
                else follow.ManualScale = 0;

                for (int i = 1; i <= 4; i++)
                    if (GUI.Button(new Rect(15+(i-1)*79,256,74,24), $"{i*25}%"))
                        follow.ManualScale = i * .25f;
            }
            if (Application.isEditor)
                GUI.Label(new Rect(15,282,310,24), PhysicsOff ? "Физика остановлена. Машины замрут." : "Интерфейс остаётся в полном разрешении.");
            else
            {
                GUI.Label(new Rect(15,284,100,24), "Экран");
                ScreenPreset(82, 720);
                ScreenPreset(164, 1080);
                ScreenPreset(246, 1440);
            }
            if (GUI.Button(new Rect(15,312,310,28), "Сбросить оптимизацию")) ResetOptimization();
        }
    }
}
