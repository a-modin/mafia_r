using Driving.Streets;
using UnityEngine;
using Key = UnityEngine.InputSystem.Key;

namespace Driving
{
    public sealed partial class CourtyardObjectEditor
    {
        internal VehicleInput MapDriver => streets && streets.plan != null && !restoringCity && !EditingYard &&
            cameraMode && !cameraMode.FreeMode && driver && driver.walker ? driver : null;

        internal Vector3 MarkerPosition(Vector2 point)
        {
            var position = OnGround(new Vector3(point.x,0,point.y),0);
            if (streets.Banks && streets.Banks.IsStreetGround)
                position.y = Mathf.Max(position.y,streets.Banks.StreetStainHeight(position));
            return position + Vector3.up*.06f;
        }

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
                var bays = item.house?.schoolBays ?? 0;
                if (bays <= 0 && item.source == SchoolSource) bays = KhrushchevkaWorkshop.SchoolDefault;
                float length = bays > 0 ? Mathf.Clamp(bays, KhrushchevkaWorkshop.SchoolMin, KhrushchevkaWorkshop.SchoolMax) * KhrushchevkaWorkshop.SchoolPitch :
                    nine ? KhrushchevkaWorkshop.NineBays * KhrushchevkaWorkshop.NineBayWidth :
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
        CityRoute route;
        Vector2? savedGoal, routedGoal;
        MarkerSize? savedSize;
        internal MarkerSize Size { get; private set; }
        Vector2 routedFrom;
        internal bool HasRoute { get; private set; }
        Material material, markerMaterial;
        Mesh markerMesh;
        Vector2 player, centre;
        float heading, radius, zoom = StreetPlan.Limit;
        bool resume, driving;

        internal static float MapAngle(bool full, bool driving, float heading, Vector3 cameraRight)
        {
            if (full) return 0;
            // Right stays horizontal even when the camera looks straight down.
            return driving ? heading : Mathf.Atan2(-cameraRight.z,cameraRight.x) * Mathf.Rad2Deg;
        }

        internal bool Ready => texture;
        internal bool Open { get; private set; }
        internal Vector2? Destination { get; private set; }
        GUIStyle caption;
        int displayedMetres = -1;
        string distanceLabel, mapTitle;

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
                if (source != editor)
                {
                    Destination = savedGoal = null;
                    savedSize = null;
                }
                source = editor;
                ReleaseAtlas();
                if (!driver) return false;
            }
            var car = driver.vehicle;
            Transform target = car ? car.transform : driver.walker.transform;
            player = new Vector2(target.position.x, target.position.z);
            driving = car;
            heading = target.eulerAngles.y;
            float range = Radius(car, car ? car.SpeedKph : 0);
            if (!texture)
            {
                if (!SceneModeSwitch.InterfaceVisible && !DesktopInput.Pressed(Key.M)) return false;
                Vector2? goal = editor.CityDestination is Vector3 pos ? new Vector2(pos.x,pos.z) : null;
                if (savedGoal != goal || savedSize != editor.DestinationSize)
                {
                    Destination = savedGoal = goal;
                    savedSize = Size = editor.DestinationSize;
                }
                texture = editor.CaptureAtlas().Bake(out route);
                if (!material) material = new Material(Resources.Load<Shader>("CityMap"));
                radius = range;
            }
            radius = Mathf.Lerp(radius, range, 1-Mathf.Exp(-3*Time.unscaledDeltaTime));
            if (Open && !DesktopInput.Pressed(Key.M)) HandlePointer();
            if (!Open && SceneModeSwitch.InterfaceVisible && Destination is Vector2 pin)
            {
                if (!markerMesh) markerMesh = CityDestinationMarker.CreateMesh();
                if (!markerMaterial) markerMaterial = new Material(Resources.Load<Shader>("CityDestination"));
                CityDestinationMarker.Draw(camera,markerMesh,markerMaterial,editor.MarkerPosition(pin),Size);
            }
            if (Destination != routedGoal || (Destination.HasValue && (player-routedFrom).sqrMagnitude >= 9))
            {
                routedGoal = Destination;
                routedFrom = player;
                HasRoute = Destination.HasValue && route.Trace(player, Destination.Value);
                if (HasRoute)
                {
                    route.Paint();
                    material.SetTexture("_Route", route.Overlay);
                    material.SetVector("_Ends", new Vector4(route.Entry.x,route.Entry.y,route.Exit.x,route.Exit.y));
                }
            }
            if (Open)
            {
                if (DesktopInput.Pressed(Key.M)) Close(modes);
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

        internal static Rect SizeButton(int index)
        {
            var rect = Bounds(true);
            float scale = Mathf.Min(Screen.height/900f, Screen.width/800f);
            return new Rect(rect.center.x+(index-1.5f)*136*scale,rect.yMax+4*scale,132*scale,24*scale);
        }

        void HandlePointer()
        {
            var rect = Bounds(true);
            Vector2 mouse = DesktopInput.Position;
            mouse.y = Screen.height - mouse.y;
            if (DesktopInput.RightPressed) Destination = null;
            if (!rect.Contains(mouse))
            {
                if (DesktopInput.LeftPressed)
                    for (int i = 0; i < CityDestinationMarker.Sizes.Length; i++)
                        if (SizeButton(i).Contains(mouse)) Size = CityDestinationMarker.Sizes[i];
                return;
            }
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

        void ReleaseAtlas()
        {
            if (texture) Object.Destroy(texture);
            if (route?.Overlay) Object.Destroy(route.Overlay);
            texture = null;
            route = null;
            HasRoute = false;
            routedGoal = null;
        }

        internal void Dispose(SceneModeSwitch modes)
        {
            Close(modes);
            ReleaseAtlas();
            if (material) Object.Destroy(material);
            if (markerMaterial) Object.Destroy(markerMaterial);
            if (markerMesh) Object.Destroy(markerMesh);
            savedGoal = null;
            savedSize = null;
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
            // Sample the camera after LateUpdate so the map matches the rendered view.
            float angle = MapAngle(Open, driving, heading, source.transform.right);
            float radians = angle * Mathf.Deg2Rad;
            material.SetVector("_View", new Vector4(origin.x,origin.y,Open ? zoom : radius,StreetPlan.Limit));
            material.SetVector("_Axes", new Vector4(Mathf.Cos(radians),Mathf.Sin(radians),rect.width,scale));
            material.SetVector("_Player", new Vector4(player.x,player.y,(heading-angle)*Mathf.Deg2Rad,Open ? 1 : 0));
            var pin = Destination.GetValueOrDefault();
            material.SetVector("_Pin", new Vector4(pin.x,pin.y,Destination.HasValue ? 1 : 0,HasRoute ? 1 : 0));
            Graphics.DrawTexture(rect, texture, material);

            caption ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            caption.normal.textColor = Color.white;
            caption.fontSize = Mathf.Max(10, Mathf.RoundToInt((Open ? 16 : 13)*scale));
            const string title = "КАРТА ГОРОДА     /     СЕВЕР ↑";
            if (HasRoute)
            {
                int metres = Mathf.RoundToInt(route.RemainingMetres(player));
                if (metres != displayedMetres)
                {
                    displayedMetres = metres;
                    distanceLabel = $"До цели  ·  {metres} м";
                    mapTitle = title + "       /       " + distanceLabel;
                }
            }
            if (Open)
            {
                string header = HasRoute ? mapTitle : Destination.HasValue ? "Нет проезда по дорогам" : title;
                GUI.Label(new Rect(0,0,Screen.width,rect.y), header, caption);
                for (int i = 0; i < CityDestinationMarker.Sizes.Length; i++)
                {
                    var size = CityDestinationMarker.Sizes[i];
                    var button = SizeButton(i);
                    GUI.DrawTexture(button,Texture2D.whiteTexture,ScaleMode.StretchToFill,true,0,
                        size == Size ? new Color(1,.75f,.16f) : new Color(.13f,.19f,.24f),0,4*scale);
                    caption.normal.textColor = size == Size ? Color.black : Color.white;
                    GUI.Label(button,CityDestinationMarker.Label(size),caption);
                }
                caption.normal.textColor = Color.white;
                GUI.Label(new Rect(0,rect.yMax+28*scale,Screen.width,rect.y-28*scale),
                    "ЛКМ  ·  поставить метку      ПКМ  ·  убрать      Колесо  ·  масштаб      M / Esc  ·  закрыть", caption);
            }
            else
            {
                var tag = new Rect(rect.xMax+6*scale,rect.yMax-26*scale,80*scale,26*scale);
                GUI.DrawTexture(tag,Texture2D.whiteTexture,ScaleMode.StretchToFill,true,0,new Color(.04f,.08f,.1f,.88f),0,5*scale);
                GUI.Label(tag,"M  ·  Карта",caption);
                if (HasRoute)
                {
                    var distance = new Rect(rect.x,rect.y-32*scale,rect.width,28*scale);
                    GUI.DrawTexture(distance,Texture2D.whiteTexture,ScaleMode.StretchToFill,true,0,new Color(.04f,.08f,.1f,.92f),0,5*scale);
                    caption.normal.textColor = new Color(1,.75f,.16f);
                    GUI.Label(distance,distanceLabel,caption);
                }
            }
        }
    }
}
