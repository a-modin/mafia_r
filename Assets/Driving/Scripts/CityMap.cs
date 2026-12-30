using Driving.Streets;
using UnityEngine;
using Key = UnityEngine.InputSystem.Key;

namespace Driving
{
    public sealed partial class CourtyardObjectEditor
    {
        internal VehicleInput MapDriver => streets && streets.plan != null && !restoringCity && !EditingYard &&
            cameraMode && !cameraMode.FreeMode && driver && driver.walker ? driver : null;

        internal CityAtlas CaptureAtlas()
        {
            var atlas = new CityAtlas(streets.plan);
            foreach (var placed in objects)
                if (placed.root && (Model)placed.item.model == Model.House &&
                    placed.root.TryGetComponent(out KhrushchevkaWorkshop house))
                    atlas.AddHouse(house.transform.position, house.transform.eulerAngles.y, house.HouseLength);
            foreach (var item in unbuilt)
            {
                if ((Model)item.model != Model.House) continue;
                bool nine = item.house?.gazoprovod == true || item.source == GazoprovodSource;
                float length = nine ? KhrushchevkaWorkshop.NineBays * KhrushchevkaWorkshop.NineBayWidth :
                    Mathf.Clamp(item.house?.entrances ?? 4, 3, 8) * 14f;
                atlas.AddHouse(item.position, item.yaw, length);
            }
            return atlas;
        }
    }

    internal sealed class CityMap
    {
        CourtyardObjectEditor source;
        Texture2D texture;
        Material material;
        Vector2 player, centre;
        float heading, rotation, radius, zoom = StreetPlan.Limit;
        bool resume;
        internal bool Ready => texture;
        internal bool Open { get; private set; }
        internal Vector2? Destination { get; private set; }
        GUIStyle caption;

        internal static float Radius(bool driving, float speed) =>
            driving ? Mathf.Lerp(150, 300, Mathf.InverseLerp(30, 110, speed)) : 80;

        internal static Vector2 WorldAt(Rect rect, Vector2 pointer, Vector2 origin, float range)
        {
            var offset = (pointer - rect.center) * (2 * range / rect.width);
            return origin + new Vector2(offset.x, -offset.y);
        }

        static Rect Bounds(bool full)
        {
            float scale = Mathf.Min(Screen.height / 900f, Screen.width / 800f);
            float size = full ? Mathf.Min(Screen.width - 32*scale, Screen.height - 108*scale) : 250*scale;
            return full ? new Rect((Screen.width-size)/2, (Screen.height-size)/2, size, size)
                : new Rect(24*scale, Screen.height-360*scale, size, size);
        }

        internal bool Tick(SceneModeSwitch modes, bool available)
        {
            var camera = available ? Camera.main : null;
            var editor = camera ? camera.GetComponent<CourtyardObjectEditor>() : null;
            var driver = editor && editor.isActiveAndEnabled ? editor.MapDriver : null;
            if (source != editor || !driver)
            {
                Close(modes);
                if (source != editor) Destination = null;
                source = editor;
                if (texture) Object.Destroy(texture);
                texture = null;
                if (!driver) return false;
            }
            var car = driver.vehicle;
            Transform target = car ? car.transform : driver.walker.transform;
            player = new Vector2(target.position.x, target.position.z);
            heading = target.eulerAngles.y;
            float range = Radius(car, car ? car.SpeedKph : 0);
            if (!texture)
            {
                if (!SceneModeSwitch.InterfaceVisible && !DesktopInput.Pressed(Key.M)) return false;
                texture = editor.CaptureAtlas().Bake();
                if (!material) material = new Material(Resources.Load<Shader>("CityMap"));
                rotation = heading;
                radius = range;
            }
            radius = Mathf.Lerp(radius, range, 1-Mathf.Exp(-3*Time.unscaledDeltaTime));
            rotation = Mathf.LerpAngle(rotation, heading, 1-Mathf.Exp(-12*Time.unscaledDeltaTime));
            if (Open)
            {
                if (DesktopInput.Pressed(Key.M)) Close(modes);
                else HandlePointer();
                return true;
            }
            if (!DesktopInput.Pressed(Key.M) || driver.IsTransitioning) return false;
            editor.GetComponent<TopDownCamera>().HidePointerForAim(false);
            resume = !SceneModeSwitch.IsPaused;
            modes.SetPaused(true);
            Open = true;
            centre = Vector2.zero;
            zoom = StreetPlan.Limit;
            return true;
        }

        void HandlePointer()
        {
            var rect = Bounds(true);
            Vector2 mouse = DesktopInput.Position;
            mouse.y = Screen.height - mouse.y;
            if (DesktopInput.RightPressed) Destination = null;
            if (!rect.Contains(mouse)) return;
            var point = WorldAt(rect, mouse, centre, zoom);
            if (DesktopInput.Scroll != 0)
            {
                zoom = Mathf.Clamp(zoom * (DesktopInput.Scroll > 0 ? .8f : 1.25f), 50, StreetPlan.Limit);
                centre += point - WorldAt(rect, mouse, centre, zoom);
                float limit = StreetPlan.Limit - zoom;
                centre = new Vector2(Mathf.Clamp(centre.x,-limit,limit), Mathf.Clamp(centre.y,-limit,limit));
            }
            if (DesktopInput.LeftPressed) Destination = point;
        }

        internal void Close(SceneModeSwitch modes)
        {
            if (Open && resume) modes.SetPaused(false);
            Open = false;
        }

        internal void Dispose(SceneModeSwitch modes)
        {
            Close(modes);
            if (texture) Object.Destroy(texture);
            if (material) Object.Destroy(material);
            texture = null;
            source = null;
            Destination = null;
        }

        internal void Draw()
        {
            if (!texture || (!Open && !SceneModeSwitch.InterfaceVisible)) return;
            if (Open)
            {
                GUI.depth = -2000;
                var e = Event.current;
                if (e.isMouse || e.isKey || e.type == EventType.ScrollWheel) e.Use();
            }
            if (Event.current.type != EventType.Repaint) return;
            var rect = Bounds(Open);
            float scale = Mathf.Min(Screen.height/900f, Screen.width/800f);
            if (Open)
                GUI.DrawTexture(new Rect(0,0,Screen.width,Screen.height), Texture2D.whiteTexture,
                    ScaleMode.StretchToFill, true, 0, new Color(.035f,.06f,.085f,.98f), 0, 0);
            var origin = Open ? centre : player;
            float angle = Open ? 0 : rotation;
            float radians = angle * Mathf.Deg2Rad;
            material.SetVector("_View", new Vector4(origin.x,origin.y,Open ? zoom : radius,StreetPlan.Limit));
            material.SetVector("_Axes", new Vector4(Mathf.Cos(radians),Mathf.Sin(radians),rect.width,scale));
            material.SetVector("_Player", new Vector4(player.x,player.y,(heading-angle)*Mathf.Deg2Rad,Open ? 1 : 0));
            var pin = Destination.GetValueOrDefault();
            material.SetVector("_Pin", new Vector4(pin.x,pin.y,Destination.HasValue ? 1 : 0,0));
            Graphics.DrawTexture(rect, texture, material);

            caption ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            caption.normal.textColor = Color.white;
            caption.fontSize = Mathf.Max(10, Mathf.RoundToInt((Open ? 16 : 13)*scale));
            if (Open)
            {
                GUI.Label(new Rect(0,0,Screen.width,rect.y), "КАРТА ГОРОДА     /     СЕВЕР ↑", caption);
                GUI.Label(new Rect(0,rect.yMax,Screen.width,rect.y),
                    "ЛКМ  ·  поставить метку      ПКМ  ·  убрать      Колесо  ·  масштаб      M / Esc  ·  закрыть", caption);
            }
            else
            {
                var tag = new Rect(rect.xMax+6*scale,rect.yMax-26*scale,80*scale,26*scale);
                GUI.DrawTexture(tag,Texture2D.whiteTexture,ScaleMode.StretchToFill,true,0,new Color(.04f,.08f,.1f,.88f),0,5*scale);
                GUI.Label(tag,"M  ·  Карта",caption);
            }
        }
    }
}
