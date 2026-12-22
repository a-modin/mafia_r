using UnityEngine;
using Key = UnityEngine.InputSystem.Key;

namespace Driving
{
    internal enum CityView { Top, Left, Right }

    internal sealed class CityViewMenu
    {
        static readonly (string label, string digit, Key key, Key numpad)[] Options =
        {
            ("Сверху", "8", Key.Digit8, Key.Numpad8),
            ("Слева", "4", Key.Digit4, Key.Numpad4),
            ("Справа", "6", Key.Digit6, Key.Numpad6)
        };
        static readonly Vector2[] Offsets = { new(0, -89), new(-128, 0), new(128, 0) };
        Vector2 centre, origin;
        float scale;
        CityView? hover;
        bool held;
        Camera camera;
        TopDownCamera controller;
        GUIStyle text;
        int closedFrame = -1;
        internal bool Blocking => camera || closedFrame == Time.frameCount;

        static Vector2 Pointer => new(DesktopInput.Position.x, Screen.height - DesktopInput.Position.y);

        internal void Close()
        {
            if (camera) closedFrame = Time.frameCount;
            camera = null;
            controller = null;
        }

        internal void Update()
        {
            bool pressed = DesktopInput.Pressed(Key.Backquote);
            if (!camera && !pressed) return;
            if (!Application.isFocused || !SceneModeSwitch.InterfaceVisible || SceneModeSwitch.IsPaused)
            {
                Close();
                return;
            }
            if (!camera)
            {
                if (DesktopInput.LeftHeld || DesktopInput.RightHeld || Cursor.lockState == CursorLockMode.Locked) return;
                var roads = Streets.StreetWorkshop.ActiveYard;
                var owner = roads ? roads.ViewController : SceneModeSwitch.PlacementEditor?.ViewController;
                if (!owner) return;
                Open(owner, roads ? roads.view : owner.GetComponent<Camera>(), Pointer);
            }
            else if (!camera.isActiveAndEnabled || !controller || pressed || DesktopInput.Pressed(Key.Escape) || DesktopInput.RightPressed)
            {
                Close();
                return;
            }

            if (!TryShortcut(DesktopInput.Pressed))
                Track(Pointer, DesktopInput.Held(Key.Backquote), DesktopInput.LeftPressed);
        }

        internal bool TryShortcut(System.Func<Key, bool> pressed)
        {
            if (!camera) return false;
            for (int i = 0; i < Options.Length; i++)
            {
                if (!pressed(Options[i].key) && !pressed(Options[i].numpad)) continue;
                controller.AlignViewport(camera, (CityView)i);
                Close();
                return true;
            }
            return false;
        }

        internal void Open(TopDownCamera owner, Camera target, Vector2 pointer)
        {
            controller = owner;
            camera = target;
            origin = pointer;
            scale = Mathf.Min(1, Screen.width / 400f, Screen.height / 160f);
            centre = new Vector2(Mathf.Clamp(origin.x, 198 * scale, Screen.width - 198 * scale),
                Mathf.Clamp(origin.y, 118 * scale, Screen.height - 40 * scale));
            held = true;
            hover = null;
        }

        internal void Track(Vector2 pointer, bool keyHeld, bool clicked)
        {
            hover = held ? Direction((pointer - origin) / scale) : null;
            for (int i = 0; i < Options.Length; i++)
                if (Button((CityView)i).Contains(pointer) && (!held || clicked || (pointer - origin).sqrMagnitude > 64))
                    hover = (CityView)i;
            bool released = held && !keyHeld;
            if (released) held = false;
            if (clicked || (released && hover.HasValue))
            {
                if (hover.HasValue) controller.AlignViewport(camera, hover.Value);
                Close();
            }
        }

        internal static CityView? Direction(Vector2 delta)
        {
            if (delta.sqrMagnitude < 24 * 24 || delta.y > Mathf.Abs(delta.x)) return null;
            if (-delta.y > Mathf.Abs(delta.x)) return CityView.Top;
            return delta.x < 0 ? CityView.Left : CityView.Right;
        }

        internal Rect Button(CityView side) => new(centre + (Offsets[(int)side] - new Vector2(61, 19)) * scale, new Vector2(122, 38) * scale);

        internal void Draw()
        {
            if (!camera || Event.current.type != EventType.Repaint) return;
            text ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            text.fontSize = Mathf.RoundToInt(15 * scale);
            var dark = new Color(.085f, .095f, .115f, .97f);
            var line = new Color(.55f, .59f, .65f, .88f);
            void Fill(Rect rect, Color colour, float radius) =>
                GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, colour, 0, radius * scale);
            for (int i = 0; i < Options.Length; i++)
            {
                bool active = hover == (CityView)i;
                var rect = Button((CityView)i);
                Fill(Rect.MinMaxRect(Mathf.Min(centre.x, rect.center.x)-scale, Mathf.Min(centre.y, rect.center.y)-scale,
                    Mathf.Max(centre.x, rect.center.x)+scale, Mathf.Max(centre.y, rect.center.y)+scale),
                    active ? FlatButtons.Selected : line, 0);
                Fill(rect, active ? FlatButtons.Selected : dark, 7);
                text.normal.textColor = active ? FlatButtons.Ink : Color.white;
                GUI.Label(new Rect(rect.x, rect.y, rect.width - 20 * scale, rect.height), Options[i].label, text);
                text.normal.textColor = active ? FlatButtons.Ink : new Color(.72f, .76f, .81f);
                GUI.Label(new Rect(rect.xMax - 30 * scale, rect.y, 22 * scale, rect.height), Options[i].digit, text);
            }
            var hub = new Rect(centre - Vector2.one * (26 * scale), Vector2.one * (52 * scale));
            Fill(hub, dark, 26);
            text.normal.textColor = Color.white;
            GUI.Label(hub, "Вид", text);
        }
    }
}
