using UnityEngine;

namespace Driving
{
    public sealed partial class CourtyardObjectEditor
    {
        int dragAxis = -1, hotAxis = -1;
        // Handles 0..2 move along an axis, 3..5 lock that axis.
        const int FirstPlane = 3;
        static readonly string[] PlaneNames = { "YZ", "XZ", "XY" };
        Plane dragPlane;
        Material ringMaterial;
        const float RingRadius = 68;
        const int HalfSegments = 96;
        int RotationAxis => dragAxis < 0 ? 1 : dragAxis;
        Vector2 axisScreen;
        static readonly Color[] AxisColors = { new(1,.32f,.29f), new(.38f,.94f,.42f), new(.3f,.64f,1) };

        void BeginAxisGrab(Vector2 pointer, int axis, Vector2 direction)
        {
            var pivot = selected.root.transform.position;
            var anchor = pivot;
            if (axis >= FirstPlane)
            {
                var normal = Vector3.zero;
                normal[axis - FirstPlane] = 1;
                dragPlane = new Plane(normal, pivot);
                if (!TryPlanePoint(pointer, out anchor)) return;
            }
            BeginGrab(pointer, anchor);
            dragAxis = axis;
            axisScreen = direction;
        }

        bool TryPlanePoint(Vector2 pointer, out Vector3 point)
        {
            var ray = view.ScreenPointToRay(new Vector3(pointer.x, Screen.height - pointer.y, 0));
            point = default;
            if (Mathf.Abs(Vector3.Dot(ray.direction, dragPlane.normal)) < .05f ||
                !dragPlane.Raycast(ray, out float distance)) return false;
            point = ray.GetPoint(distance);
            return true;
        }

        void DragOnPlane(Vector2 pointer)
        {
            if (!TryPlanePoint(pointer, out var point)) return;
            point += grabOffset;
            int locked = dragAxis - FirstPlane;
            point[locked] = grabStart[locked];
            if (GridSnap)
                for (int i = 0; i < 3; i++)
                    if (i != locked) point[i] = Mathf.Round(point[i] / GridStep) * GridStep;
            MoveGrab(point);
        }

        static void Stroke(Vector2 a, Vector2 b, Color color, float width = 2)
        {
            var d = b - a;
            var old = GUI.matrix;
            GUI.matrix = old * Matrix4x4.TRS(a, Quaternion.AngleAxis(Mathf.Atan2(d.y,d.x) * Mathf.Rad2Deg, Vector3.forward), Vector3.one);
            GUI.DrawTexture(new Rect(-.5f,-width/2,d.magnitude+1,width), Texture2D.whiteTexture,
                ScaleMode.StretchToFill, true, 0, color, 0, 0);
            GUI.matrix = old;
        }

        // Draw and hit-test the same projected segments. Keep their size constant in screen space.
        int HandlesAt(Vector2 pointer, bool draw, out Vector2 direction)
        {
            direction = default;
            if (tool is not (Tool.Move or Tool.Rotate) || selected == null || !selected.root ||
                !selected.root.activeInHierarchy || !SafeToEdit(selected)) return -1;
            var pivot = selected.root.transform.position;
            var screen = view.WorldToScreenPoint(pivot);
            if (screen.z <= view.nearClipPlane) return -1;
            Vector2 origin = new(screen.x, Screen.height - screen.y);
            float scale = view.pixelHeight / (2 * (view.orthographic ? view.orthographicSize :
                screen.z * Mathf.Tan(view.fieldOfView * Mathf.Deg2Rad * .5f)));
            Vector2 Project(Vector3 v)
            {
                var local = view.transform.InverseTransformDirection(v);
                return new Vector2(local.x,-local.y);
            }
            float best = 49;
            int hit = -1;
            if (tool == Tool.Rotate) return RotationRings(origin, pointer, draw, out direction);
            System.Span<Vector2> arrows = stackalloc Vector2[3];
            for (int i = 0; i < 3; i++)
            {
                Color color = grabbed != null && dragAxis == i ? FlatButtons.Selected : AxisColors[i];
                Vector3 axis = i == 0 ? Vector3.right : i == 1 ? Vector3.up : Vector3.forward;
                var unit = Project(axis);
                var arrow = unit.normalized;
                // Looking down a world axis can project two handles onto the same line.
                // Flip one handle while keeping the drag direction in world space.
                if (unit.sqrMagnitude < .001f) unit = arrow = new Vector2(.7071f, -.7071f);
                for (int j = 0; j < i; j++)
                    if (Vector2.Dot(arrow, arrows[j]) > .94f) { arrow = -arrow; break; }
                arrows[i] = arrow;
                var a = origin + 8 * arrow;
                var b = origin + 84 * arrow;
                if (draw)
                {
                    Stroke(a,b,color,3);
                    var side = Vector2.Perpendicular(arrow)*5;
                    Stroke(b-arrow*10+side,b,color,3);
                    Stroke(b-arrow*10-side,b,color,3);
                    var label = b + arrow*14;
                    GUI.Box(new Rect(label.x-10,label.y-11,20,22),"XYZ"[i].ToString());
                }
                else if (CloserSegment(pointer, a, b, ref best))
                {
                    hit = i;
                    direction = unit * scale;
                }
            }

            // Centre each square in the gap between its arrows that excludes the third arrow.
            for (int i = 0; i < 3; i++)
            {
                var a = arrows[(i + 1) % 3];
                var b = arrows[(i + 2) % 3];
                var bisector = (a + b).normalized;
                if (Vector2.Dot(bisector, arrows[i]) > Vector2.Dot(bisector, a)) bisector = -bisector;
                var centre = origin + 52 * bisector;
                var ray = view.ScreenPointToRay(new Vector3(centre.x, Screen.height - centre.y, 0));
                // Edge-on planes cannot be dragged reliably.
                if (bisector == Vector2.zero || Mathf.Abs(ray.direction[i]) < .1f) continue;
                int handle = FirstPlane + i;
                // Align the edges with the arrows, but keep narrow projections easy to grab.
                var basis = Matrix4x4.identity;
                if (Mathf.Abs(Vector2.Dot(a, b)) < .8f)
                {
                    basis.SetColumn(0, new Vector4(a.x, a.y, 0, 0));
                    basis.SetColumn(1, new Vector4(b.x, b.y, 0, 0));
                }
                basis.SetColumn(3, new Vector4(centre.x, centre.y, 0, 1));
                var rect = new Rect(-9, -9, 18, 18);
                if (!draw)
                {
                    if (rect.Contains(basis.inverse.MultiplyPoint3x4(pointer))) return handle;
                    continue;
                }
                bool active = (grabbed != null ? dragAxis : hotAxis) == handle;
                var color = active ? FlatButtons.Selected : AxisColors[i];
                var fill = color;
                fill.a = active ? .85f : .48f;
                var old = GUI.matrix;
                GUI.matrix = old * basis;
                GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, fill, 0, 2);
                GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, color, 2, 2);
                GUI.matrix = old;
                if (active)
                {
                    var label = centre + bisector * 31;
                    GUI.Box(new Rect(label.x - 18, label.y - 11, 36, 22), PlaneNames[i]);
                }
            }
            return hit;
        }

        static bool CloserSegment(Vector2 pointer, Vector2 a, Vector2 b, ref float best)
        {
            var d = b - a;
            if (d.sqrMagnitude < .0001f) return false;
            float f = Mathf.Clamp01(Vector2.Dot(pointer-a,d)/d.sqrMagnitude);
            float dist = (pointer-a-f*d).sqrMagnitude;
            if (dist >= best) return false;
            best = dist;
            return true;
        }

        int RotationRings(Vector2 origin, Vector2 pointer, bool draw, out Vector2 direction)
        {
            direction = default;
            int hit = -1;
            float best = 49;
            if (!draw && (pointer-origin).sqrMagnitude > (RingRadius+7)*(RingRadius+7)) return hit;
            var angles = moving ? previewAngles : selected.item.Angles;
            var toCamera = Quaternion.Inverse(view.transform.rotation);
            if (selected.space) toCamera *= selected.space.rotation;
            if (draw)
            {
                if (!ringMaterial)
                {
                    ringMaterial = new Material(Shader.Find("Hidden/Internal-Colored")) { hideFlags = HideFlags.HideAndDontSave };
                    ringMaterial.SetInt("_SrcBlend",(int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                    ringMaterial.SetInt("_DstBlend",(int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                    ringMaterial.SetInt("_Cull",0);
                    ringMaterial.SetInt("_ZWrite",0);
                    ringMaterial.SetInt("_ZTest",(int)UnityEngine.Rendering.CompareFunction.Always);
                }
                ringMaterial.SetPass(0);
                GL.PushMatrix();
                GL.LoadPixelMatrix(0,Screen.width,Screen.height,0);
                GL.Begin(GL.QUADS);
            }
            // Paint the rear halves first. Each half starts on the camera plane.
            for (int half = 0; half < 2; half++)
            for (int i = 0; i < 3; i++)
            {
                var axis = i == 0 ? Vector3.right : i == 1 ? Vector3.up : Vector3.forward;
                if (i != 1) axis = Quaternion.Euler(i == 2 ? angles.x : 0, angles.y, 0) * axis;
                axis = toCamera * axis;
                var u = Vector3.Cross(Vector3.forward, axis);
                u = u.sqrMagnitude < .000001f ? Vector3.right : u.normalized;
                if (half == 1) u = -u;
                var v = Vector3.Cross(axis,u);
                var major = new Vector2(u.x,-u.y);
                var minor = new Vector2(v.x,-v.y);
                bool active = (grabbed != null ? RotationAxis : hotAxis) == i;
                Color color = active ? FlatButtons.Selected : AxisColors[i];
                if (half == 0 && Mathf.Abs(axis.z) < .999f) color.a = active ? .72f : .35f;
                float width = active ? 1.65f : 1.1f;
                var a = origin + RingRadius * major;
                var normal = Vector2.Perpendicular(minor).normalized;
                for (int j = 1; j <= HalfSegments; j++)
                {
                    float t = j * (Mathf.PI / HalfSegments);
                    float c = Mathf.Cos(t), s = Mathf.Sin(t);
                    var b = origin + RingRadius * (major*c + minor*s);
                    if (draw)
                    {
                        var next = Vector2.Perpendicular(minor*c - major*s).normalized;
                        RingSegment(a,b,normal,next,width,color);
                        normal = next;
                    }
                    else if (CloserSegment(pointer,a,b,ref best))
                    {
                        hit = i;
                        direction = (b-a).normalized;
                    }
                    a = b;
                }
            }
            if (draw)
            {
                GL.End();
                GL.PopMatrix();
            }
            return hit;
        }

        // Adjacent strips share their vertices. Fade the outer pixel to smooth both edges.
        static void RingSegment(Vector2 a, Vector2 b, Vector2 n, Vector2 m, float width, Color color)
        {
            var clear = color;
            clear.a = 0;
            float inner = width - .6f, outer = width + .6f;
            Strip(-outer,-inner,clear,color);
            Strip(-inner,inner,color,color);
            Strip(inner,outer,color,clear);
            void Strip(float l, float r, Color left, Color right)
            {
                GL.Color(left);
                GL.Vertex(a+n*l);
                GL.Vertex(b+m*l);
                GL.Color(right);
                GL.Vertex(b+m*r);
                GL.Vertex(a+n*r);
            }
        }
    }
}
