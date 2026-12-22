using System;
using UnityEngine;

namespace Driving
{
    [DisallowMultipleComponent]
    internal sealed class MetalGarage : MonoBehaviour
    {
        internal enum Opening { Closed, Gates, Wicket }
        [Serializable]
        internal struct Settings
        {
            public int colour;
            public bool withoutLock;
            public Opening opening;
            // A missing value in an old layout keeps the original, moderately worn finish.
            public bool customWear;
            public float wear;
            internal float Wear => customWear ? Mathf.Clamp01(wear) : .35f;
        }

        static readonly string[] Names = { "Красно-коричневый", "Тёмно-зелёный", "Оливковый", "Синий", "Голубой", "Серый" };
        static readonly Color32[] Colours = {
            new(147, 76, 62, 255), new(51, 101, 73, 255), new(103, 111, 73, 255),
            new(53, 83, 123, 255), new(105, 145, 162, 255), new(117, 121, 119, 255)
        };
        [SerializeField] internal Transform left, right, wicket;
        [SerializeField] internal GameObject padlock;
        [SerializeField] internal MeshRenderer[] painted;
        internal Settings Current { get; private set; }
        internal bool InViewer { get; set; }
        internal Action<Settings> OnInteraction;
        MaterialPropertyBlock block;
        bool expanded;
        readonly Leaf leftGate = new(), rightGate = new(), inset = new();

        sealed class Leaf
        {
            public float angle;
            float speed;
            bool free;

            public void ResetDrive(bool instant)
            {
                if (instant) angle = 0;
                free = false;
                speed = 0;
            }

            public bool Drive(float target, float step)
            {
                if (free) return false;
                angle = Mathf.MoveTowards(angle, target, step);
                return angle != target;
            }

            public void Push(float angularImpulse)
            {
                if (Mathf.Abs(angularImpulse) < 3f || (angle == 100 && angularImpulse > 0)) return;
                free = true;
                // Effective hinge inertia in kg m². Limit the swing even in a fast crash.
                speed = Mathf.Clamp(speed + angularImpulse / 850f * Mathf.Rad2Deg, -185f, 185f);
            }

            public bool Coast(float dt)
            {
                if (speed == 0) return false;
                angle = Mathf.Clamp(angle + speed * dt, 0, 100);
                speed = angle == 0 || angle == 100 ? 0 : Mathf.MoveTowards(speed, 0, 155f * dt);
                return true;
            }
        }

        bool GatesShut => leftGate.angle == 0 && rightGate.angle == 0;
        bool driving;
        Vector2 pressedAt;
        Opening pressed;

        internal bool Draw(GUIStyle button, GUIStyle label, out Settings next)
        {
            next = Current;
            bool changed = false;
            if (GUILayout.Button($"Цвет · {Names[next.colour]}  {(expanded ? "▴" : "▾")}", button))
                expanded = !expanded;
            if (expanded)
            {
                for (int i = 0; i < Names.Length; i++)
                {
                    if (GUILayout.Button("      " + Names[i], i == next.colour ? FlatButtons.Style(true) : button))
                    {
                        next.colour = i;
                        expanded = false;
                        changed = true;
                    }
                    if (Event.current.type == EventType.Repaint)
                    {
                        var row = GUILayoutUtility.GetLastRect();
                        var saved = GUI.color;
                        GUI.color = Colours[i];
                        GUI.DrawTexture(new Rect(row.x + 7, row.center.y - 6, 14, 12), Texture2D.whiteTexture);
                        GUI.color = saved;
                    }
                }
            }
            GUILayout.Label($"Износ и ржавчина · {next.Wear:P0}", label);
            float wear = GUILayout.HorizontalSlider(next.Wear, 0, 1);
            if (!Mathf.Approximately(wear, next.Wear))
            {
                next.wear = wear;
                next.customWear = true;
                changed = true;
            }
            bool withLock = GUILayout.Toggle(!next.withoutLock, "Навесной замок");
            next.withoutLock = !withLock;
            if (GUILayout.Button(next.opening == Opening.Gates ? "Закрыть ворота" : "Открыть ворота", button))
                next.opening = next.opening == Opening.Gates ? Opening.Closed : Opening.Gates;
            if (GUILayout.Button(next.opening == Opening.Wicket ? "Закрыть калитку" : "Открыть калитку", button))
                next.opening = next.opening == Opening.Wicket ? Opening.Closed : Opening.Wicket;
            return changed || next.withoutLock != Current.withoutLock || next.opening != Current.opening;
        }

        internal void Apply(Settings settings, bool instant = false)
        {
            settings.colour = Mathf.Clamp(settings.colour, 0, Colours.Length - 1);
            if (instant || settings.opening != Current.opening)
            {
                leftGate.ResetDrive(instant);
                rightGate.ResetDrive(instant);
                inset.ResetDrive(instant);
                driving = true;
            }
            Current = settings;
            block ??= new MaterialPropertyBlock();
            block.SetColor("_Paint", Colours[settings.colour]);
            block.SetFloat("_Wear", settings.Wear);
            foreach (var part in painted) part.SetPropertyBlock(block);

            Advance(instant ? 100 : 0);
        }

        internal void Advance(float step)
        {
            // Close the inset door before rotating the leaf that carries it, and vice versa.
            var target = Current.opening;
            bool openInset = target == Opening.Wicket;
            driving = inset.Drive(openInset && GatesShut ? 100 : 0, step);
            driving |= openInset && !GatesShut;
            float gates = target == Opening.Gates && inset.angle == 0 ? 100 : 0;
            driving |= leftGate.Drive(gates, step);
            driving |= rightGate.Drive(gates, step);
            Pose();
        }

        internal void Push(Transform part, Vector3 point, Vector3 impulse)
        {
            if (InViewer) return;
            // A shut wicket transmits the load to the right leaf.
            if (part.IsChildOf(wicket) && inset.angle > 0) PushLeaf(inset, wicket, -1);
            else if (part.IsChildOf(left) && leftGate.angle > 0) PushLeaf(leftGate, left, 1);
            else if (part.IsChildOf(right) && rightGate.angle > 0) PushLeaf(rightGate, right, -1);

            void PushLeaf(Leaf leaf, Transform pivot, float sign)
            {
                var torque = Vector3.Cross(point - pivot.position, impulse);
                leaf.Push(sign * Vector3.Dot(torque, pivot.up));
            }
        }

        void FixedUpdate() => Coast(Time.fixedDeltaTime);

        internal void Coast(float dt)
        {
            if (!(leftGate.Coast(dt) | rightGate.Coast(dt) | inset.Coast(dt))) return;
            if (GatesShut && inset.angle == 0 && Current.opening != Opening.Closed)
            {
                Toggle(Current.opening);
                return;
            }
            Pose();
        }

        void Pose()
        {
            left.localRotation = Quaternion.Euler(0, leftGate.angle, 0);
            right.localRotation = Quaternion.Euler(0, -rightGate.angle, 0);
            wicket.localRotation = Quaternion.Euler(0, -inset.angle, 0);
            bool show = !Current.withoutLock && Current.opening == Opening.Closed && GatesShut && inset.angle == 0;
            if (padlock.activeSelf == show) return;
            padlock.SetActive(show);
            GetComponent<CourtyardPropSnow>().SurfaceChanged();
        }

        internal Opening Part(Transform part)
        {
            if (!part) return Opening.Closed;
            if (part.IsChildOf(wicket) || part == padlock.transform) return Opening.Wicket;
            if (part.IsChildOf(left) || part.IsChildOf(right)) return Opening.Gates;
            return Opening.Closed;
        }

        internal void Toggle(Opening part)
        {
            if (part == Opening.Closed) return;
            var next = Current;
            next.opening = next.opening == part ? Opening.Closed : part;
            Apply(next);
            OnInteraction?.Invoke(next);
        }

        void Update()
        {
            if (driving)
                Advance(110 * Time.deltaTime);
            if (InViewer || SceneModeSwitch.IsPaused) return;
            if (DesktopInput.LeftPressed)
            {
                pressedAt = DesktopInput.Position;
                pressed = UnderPointer();
            }
            if (pressed == Opening.Closed || !DesktopInput.LeftReleased) return;
            if (Vector2.Distance(pressedAt, DesktopInput.Position) < 6 && UnderPointer() == pressed) Toggle(pressed);
            pressed = Opening.Closed;
        }

        static int hitFrame = -1;
        static Transform hitPart;
        Opening UnderPointer()
        {
            if (hitFrame != Time.frameCount)
            {
                hitFrame = Time.frameCount;
                hitPart = null;
                var camera = Camera.main;
                Vector2 pos = DesktopInput.Position;
                if (camera && camera.pixelRect.Contains(pos) &&
                    !(SceneModeSwitch.InterfaceVisible && SceneModeSwitch.ToolbarArea.Contains(new Vector2(pos.x, Screen.height - pos.y))) &&
                    !(camera.TryGetComponent<CourtyardObjectEditor>(out var editor) && editor.MenuOpen) &&
                    Physics.Raycast(camera.ScreenPointToRay(pos), out var hit, camera.farClipPlane, camera.cullingMask))
                    hitPart = hit.transform;
            }
            return Part(hitPart);
        }
    }
}
