using UnityEngine;

namespace Driving
{
    public sealed partial class CourtyardObjectEditor
    {
        static readonly string[] LampColours = { "Авто", "Белый", "Оранжевый" };
        static readonly string[] LampConditions = { "Авто", "Исправен", "Не горит", "Тусклый", "Гаснет и разгорается", "Мерцает" };

        internal void SetSelectedSignal(SignalColour colour)
        {
            if (selected == null || (Model)selected.item.model != Model.TrafficLight || selected.item.signal == colour) return;
            RememberSettings(selected);
            selected.item.signal = colour;
            ApplySettings(selected);
            savePending = true;
        }

        internal void SetSelectedSignalSettings(TrafficLightModel.Settings settings)
        {
            if (selected == null || (Model)selected.item.model != Model.TrafficLight) return;
            RememberSettings(selected);
            selected.item.signalSettings = settings;
            ApplySettings(selected);
            savePending = true;
        }

        float SignalSnowDepth(Item item) => item.signalSnowDepth < 0
            ? Mathf.Clamp01(snowAmount) * TrafficLightModel.MaxSnowDepth
            : Mathf.Min(item.signalSnowDepth, TrafficLightModel.MaxSnowDepth);

        internal void SetSelectedSignalSnow(float depth)
        {
            if (selected == null || (Model)selected.item.model != Model.TrafficLight ||
                Mathf.Approximately(selected.item.signalSnowDepth, depth)) return;
            RememberSettings(selected);
            selected.item.signalSnowDepth = depth;
            ApplySnow(selected);
            savePending = true;
        }

        void DrawSignalSnow()
        {
            float depth = SignalSnowDepth(selected.item);
            bool follow = selected.item.signalSnowDepth < 0;
            if (GUILayout.Toggle(follow, "Снег как во дворе") != follow)
                SetSelectedSignalSnow(follow ? depth : -1f);
            GUILayout.Label($"Снег · {depth * 100f:0.0} см");
            float next = GUILayout.HorizontalSlider(depth, 0f, TrafficLightModel.MaxSnowDepth);
            if (!Mathf.Approximately(next, depth)) SetSelectedSignalSnow(next);
        }

        void DrawLampSettings()
        {
            if (!weather) return;
            var settings = weather.CaptureStreetLampSettings(selected.root);
            GUILayout.Label("Цвет света");
            var colour = (StreetLampSettings.Colour)GUILayout.SelectionGrid((int)settings.colour, LampColours, 3);
            GUILayout.Label("Состояние фонаря");
            var condition = (StreetLampSettings.Condition)GUILayout.SelectionGrid((int)settings.condition, LampConditions, 2);
            GUILayout.Label("Авто — исходный вариант. Свет включается ночью.");
            if (colour == settings.colour && condition == settings.condition) return;
            RememberSettings(selected);
            settings.colour = colour;
            settings.condition = condition;
            selected.item.lamp = settings;
            ApplySettings(selected);
            savePending = true;
        }
    }
}
