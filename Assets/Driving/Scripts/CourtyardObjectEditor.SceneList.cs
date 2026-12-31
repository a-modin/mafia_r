using UnityEngine;

namespace Driving
{
    public sealed partial class CourtyardObjectEditor
    {
        bool showAll;
        Vector2 listScroll;
        Rect SceneListRect => new(Screen.width - 292, PanelRect.y, 276, showAll ? PanelRect.height : Mathf.Min(PanelRect.height, 69 + 32 * Mathf.Max(1, selection.Count)));

        static bool Locked(PlacedObject placed)
        {
            for (var part = placed; part != null; part = part.above)
                if (part.item.falling || part.frozen || part.hidden) return true;
            return false;
        }

        bool SafeToEdit(PlacedObject placed) => !Locked(placed) && VehicleAvailable(placed);

        void RestoreVisibility()
        {
            foreach (var placed in objects)
                if (placed.hidden && placed.root) ToggleVisibility(placed);
        }

        void ToggleVisibility(PlacedObject placed)
        {
            if (grabbed != null) EndGrab(true);
            placed.hidden = !placed.hidden;
            placed.root.SetActive(!placed.hidden);
            hovered = null;
        }

        void ToggleFreeze(PlacedObject placed)
        {
            EndGrab(true);
            placed.frozen = !placed.frozen;
        }

        void DrawSceneList()
        {
            var panel = SceneListRect;
            GUI.Box(panel, GUIContent.none);
            GUI.BeginGroup(panel);
            GUI.Label(new Rect(10,4,255,22), selection.Count == 0 ? "Объекты сцены" : "Объекты сцены   ·   Z — в кадр");
            if (SceneModeSwitch.CityToolbar.TextButton(new Rect(7,29,148,23),"Выбранные",!showAll))
            {
                showAll = false;
                listScroll = Vector2.zero;
            }
            if (SceneModeSwitch.CityToolbar.TextButton(new Rect(159,29,110,23),"Все",showAll)) showAll = true;
            int count = showAll ? objects.Count : selection.Count;
            PlacedObject clicked = null;
            if (count == 0) GUI.Label(new Rect(10,63,254,24),showAll ? "На сцене нет объектов" : "Выбери объект на сцене");
            var area = new Rect(7,58,262,panel.height-64);
            float width = area.width - (count*32 > area.height ? 13 : 0);
            listScroll = GUI.BeginScrollView(area,listScroll,new Rect(0,0,width,count*32));
            int first = Mathf.Max(0,Mathf.FloorToInt(listScroll.y / 32));
            for (int i = first; i < count && i*32 < listScroll.y + area.height; i++)
            {
                var placed = showAll ? objects[i] : selection[i];
                if (!placed.root) continue;
                float y = i*32;
                string title = SelectionLabel(placed);
                if ((Model)placed.item.model == Model.Car)
                    foreach (var entry in CatalogItems)
                        if (entry.type == Model.Car && entry.source == placed.item.source) title = entry.caption;
                if (showAll) title = $"{i+1}  {title}";
                if (GUI.Button(new Rect(0,y,width-64,28),title,FlatButtons.Style(selection.Contains(placed))))
                {
                    if (tool is Tool.Place or Tool.Scatter or Tool.StartPoint or Tool.Destination) ChooseTool(Tool.Select);
                    clicked = placed;
                    revealSettings = true;
                }
                var enabledBefore = GUI.enabled;
                GUI.enabled &= !placed.item.falling && (placed.hidden || placed.root.activeInHierarchy && VehicleAvailable(placed));
                if (SceneIcon(new Rect(width-60,y,28,28),false,placed.hidden)) ToggleVisibility(placed);
                GUI.enabled = enabledBefore;
                if (SceneIcon(new Rect(width-28,y,28,28),true,placed.frozen)) ToggleFreeze(placed);
            }
            GUI.EndScrollView();
            GUI.EndGroup();
            if (clicked != null) SelectOne(clicked, OffsetCrate, ToggleKey);
        }

        static bool SceneIcon(Rect rect, bool padlock, bool active)
        {
            var tip = padlock ? active ? "Разморозить" : "Заморозить" : active ? "Показать" : "Скрыть";
            bool click = GUI.Button(rect,new GUIContent("",tip),FlatButtons.Style(active));
            if (Event.current.type != EventType.Repaint) return click;
            var color = active ? FlatButtons.Ink : Color.white;
            var c = rect.center;
            void Line(float x,float y,float a,float b) => Stroke(c+new Vector2(x,y),c+new Vector2(a,b),color,1.6f);
            if (padlock)
            {
                Line(-6,-1,6,-1); Line(-6,7,6,7); Line(-6,-1,-6,7); Line(6,-1,6,7);
                Line(-4,-1,-4,-5); Line(-4,-5,-2,-8); Line(-2,-8,2,-8); Line(2,-8,4,-5);
                if (active) Line(4,-5,4,-1);
                Line(0,2,0,4);
            }
            else
            {
                for (int sign = -1; sign <= 1; sign += 2)
                {
                    Line(-9,0,-5,sign*4); Line(-5,sign*4,0,sign*5);
                    Line(0,sign*5,5,sign*4); Line(5,sign*4,9,0);
                }
                GUI.DrawTexture(new Rect(c.x-2.5f,c.y-2.5f,5,5),Texture2D.whiteTexture,ScaleMode.StretchToFill,true,0,color,0,3);
                if (active) Line(-8,-8,8,8);
            }
            return click;
        }
    }
}
