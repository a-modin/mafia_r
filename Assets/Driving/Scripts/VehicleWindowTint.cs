using UnityEngine;

namespace Driving
{
    // Tint percentages are extra darkening over the stock material. A missing
    // value in an old layout therefore preserves the original factory glass.
    [System.Serializable]
    public struct VehicleWindowTint
    {
        [Range(0, 100), InspectorName("Задние стёкла (%)")] public int rear;
        [Range(0, 100), InspectorName("Передние боковые (%)")] public int front;
        [Range(0, 100), InspectorName("Лобовое (%)")] public int windshield;

        internal enum Group { None, Rear, Front, Windshield }

        // Resolve once on the actual glass slot. Names stay stable while the
        // door moves, the window rolls down or the panel is copied by damage.
        internal static Group Classify(Transform pane, bool bus)
        {
            if (bus)
            {
                return pane.name switch
                {
                    "Windshield L" or "Windshield R" => Group.Windshield,
                    "Window L1_1" or "Pane 1A" or "Pane 1B" or "Pane 1C" or "Pane 1D" => Group.Front,
                    // The small front destination display isn't a window.
                    "Glass" when pane.parent && pane.parent.name != "Trailer" => Group.None,
                    _ => Group.Rear
                };
            }
            return pane.name switch
            {
                "Glass_Windshield" => Group.Windshield,
                "Glass_SideFront_L" or "Glass_SideFront_R" or "Glass_FL_Main" or "Glass_FR_Main" or
                "Glass_Door_FL" or "Glass_Door_FR" or "Glass_Door_L" or "Glass_Door_R" or
                "Glass_Vent_L" or "Glass_Vent_R" => Group.Front,
                "Glass_Rear" or "Glass_SideRear_L" or "Glass_SideRear_R" or "Glass_RL_Main" or
                "Glass_RR_Main" or "Glass_Door_RL" or "Glass_Door_RR" or "Glass_Quarter_L" or
                "Glass_Quarter_R" or "Glass_SideQuarter_L" or "Glass_SideQuarter_R" => Group.Rear,
                _ => Group.None
            };
        }

        internal float Amount(Group group) => group switch
        {
            Group.Rear => rear * .01f,
            Group.Front => front * .01f,
            Group.Windshield => windshield * .01f,
            _ => 0
        };

        internal void Clamp()
        {
            rear = Mathf.Clamp(rear, 0, 100);
            front = Mathf.Clamp(front, 0, 100);
            windshield = Mathf.Clamp(windshield, 0, 100);
        }

        internal bool Matches(VehicleWindowTint other) =>
            rear == other.rear && front == other.front && windshield == other.windshield;

        internal VehicleWindowTint DrawControls(GUIStyle label)
        {
            var next = this;
            GUILayout.Label("Тонировка стёкол", label);
            next.rear = Slider("Задние боковые и заднее", rear);
            next.front = Slider("Передние боковые", front);
            next.windshield = Slider("Лобовое", windshield);
            return next;

            int Slider(string title, int value)
            {
                GUILayout.Label($"{title} · {value}%", label);
                return Mathf.RoundToInt(GUILayout.HorizontalSlider(value, 0, 100));
            }
        }
    }
}
