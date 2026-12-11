using UnityEngine;

namespace Driving
{
    public sealed partial class CourtyardObjectEditor
    {
        static readonly string[] LampColours = { "Авто", "Белый", "Оранжевый" };
        static readonly string[] LampConditions = { "Авто", "Исправен", "Не горит", "Тусклый", "Гаснет и разгорается", "Мерцает" };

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
