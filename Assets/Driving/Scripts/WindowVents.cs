using System;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Driving
{
    // One picker per house. The leaves share two meshes instead of a renderer and collider per window.
    public sealed class WindowVents : MonoBehaviour
    {
        internal enum Opening { Closed, Vent, Sash }

        [Serializable]
        internal sealed class Leaf
        {
            public Vector3 hinge, across;
            public float height, swing, lowerHeight;
            public int frameStart, frameCount, glassStart, lowerFrameCount;
            [NonSerialized] public float ventAngle, sashAngle;
            [NonSerialized] public Opening target;
            internal float angle => ventAngle + sashAngle;

            internal Quaternion Rotation => Quaternion.Euler(0, angle, 0);

            internal bool Hit(Ray ray, bool lower, float rotation, out float distance)
            {
                Vector3 span = rotation == 0 ? across : Quaternion.Euler(0, rotation, 0) * across;
                var plane = new Plane(Vector3.Cross(span, Vector3.up), hinge);
                if (!plane.Raycast(ray, out distance)) return false;
                Vector3 delta = ray.GetPoint(distance) - hinge;
                float along = Vector3.Dot(delta, span);
                float y = delta.y + height * .5f;
                bool inside = lower ? y < 0 && y >= -lowerHeight : y >= 0 && y <= height;
                return inside && along >= 0 && along <= span.sqrMagnitude;
            }
        }

        [SerializeField] Leaf[] leaves;
        [SerializeField] MeshFilter frames, glass;
        internal Leaf[] Leaves => leaves;
        MovingMesh wood, panes;
        int pressed = -1;
        bool pressedLower;
        Vector2 start;
        bool moving;

        internal void Configure(Leaf[] list, MeshFilter trim, MeshFilter windows)
        {
            leaves = list;
            frames = trim;
            glass = windows;
        }

        void OnDisable() => pressed = -1;
        void OnDestroy()
        {
            wood?.Dispose();
            panes?.Dispose();
        }

        void Update()
        {
            if (moving) Advance(Time.deltaTime);
            if (pressed < 0 && !Input.GetMouseButtonDown(0)) return;
            Vector2 mouse = Input.mousePosition;
            if (SceneManager.GetActiveScene() != gameObject.scene || !Application.isFocused ||
                Cursor.lockState == CursorLockMode.Locked || Input.GetMouseButton(1) ||
                (pressed >= 0 && Vector2.Distance(start, mouse) > 6f))
            {
                pressed = -1;
                return;
            }
            if (!Input.GetMouseButtonDown(0) && !Input.GetMouseButtonUp(0)) return;
            var camera = Camera.main;
            if (!camera || !camera.pixelRect.Contains(mouse) || Blocked(camera, mouse))
            {
                pressed = -1;
                return;
            }
            Ray ray = camera.ScreenPointToRay(mouse);
            int hit = Pick(ray, out bool lower);
            if (hit >= 0 && Physics.Raycast(ray, out var obstacle, camera.farClipPlane,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
                obstacle.transform != transform && !obstacle.transform.IsChildOf(transform) &&
                obstacle.distance < Vector3.Distance(ray.origin, transform.TransformPoint(leaves[hit].hinge)))
                hit = -1;
            if (Input.GetMouseButtonDown(0))
            {
                start = mouse;
                pressed = hit;
                pressedLower = lower;
            }
            if (Input.GetMouseButtonUp(0))
            {
                if (pressed >= 0 && pressed == hit && pressedLower == lower) Toggle(hit, lower);
                pressed = -1;
            }
        }

        bool Blocked(Camera camera, Vector2 mouse)
        {
            if (!SceneModeSwitch.InterfaceVisible) return false;
            var pixel = new Vector2(mouse.x, Screen.height - mouse.y);
            var house = GetComponentInParent<KhrushchevkaWorkshop>();
            if (house && !house.placedInWorld && KhrushchevkaWorkshop.ControlsArea.Contains(pixel)) return true;
            if (camera.TryGetComponent<CourtyardObjectEditor>(out var editor) &&
                (editor.MenuOpen || editor.PointerOverMenu(pixel))) return true;
            var ui = FindFirstObjectByType<SceneModeSwitch>();
            return ui ? ui.PointerOverControls(pixel) : SceneModeSwitch.ToolbarArea.Contains(pixel);
        }

        internal int Pick(Ray world) => Pick(world, out _);

        internal int Pick(Ray world, out bool lower)
        {
            lower = false;
            var ray = new Ray(transform.InverseTransformPoint(world.origin), transform.InverseTransformVector(world.direction));
            int best = -1;
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < leaves.Length; i++)
            {
                var leaf = leaves[i];
                Vector3 outward = Vector3.Cross(Vector3.up, leaf.across.normalized) * Mathf.Sign(leaf.swing);
                if (Vector3.Dot(ray.origin - leaf.hinge, outward) <= 0) continue;
                // Both the swung leaf and its original opening can be clicked to close it.
                for (int part = 0; part < 2; part++)
                {
                    bool below = part == 1;
                    float rotation = below ? leaf.sashAngle : leaf.angle;
                    bool hit = leaf.Hit(ray, below, 0, out float distance);
                    if (rotation != 0 && leaf.Hit(ray, below, rotation, out float swung) && (!hit || swung < distance))
                    {
                        distance = swung;
                        hit = true;
                    }
                    if (!hit || distance >= nearest) continue;
                    best = i;
                    lower = below;
                    nearest = distance;
                }
            }
            return best;
        }

        internal void Toggle(int index, bool lower = false)
        {
            var leaf = leaves[index];
            var requested = lower ? Opening.Sash : Opening.Vent;
            SetOpening(index, leaf.target == Opening.Sash || leaf.target == requested ? Opening.Closed : requested);
        }

        internal void SetOpening(int index, Opening target)
        {
            leaves[index].target = target;
            moving = true;
        }

        internal void Advance(float dt)
        {
            if (!moving) return;
            wood ??= new MovingMesh(frames);
            panes ??= new MovingMesh(glass);
            moving = false;
            foreach (var leaf in leaves)
            {
                // Close the active hinge before switching. Both hinges share the same vertical axis.
                float vent = leaf.target == Opening.Vent ? leaf.swing : 0;
                float sash = leaf.target == Opening.Sash ? leaf.swing : 0;
                if (leaf.ventAngle == vent && leaf.sashAngle == sash) continue;
                float step = 145f * dt;
                if (leaf.target == Opening.Sash)
                {
                    float remaining = Mathf.Max(0, step - Mathf.Abs(leaf.ventAngle));
                    leaf.ventAngle = Mathf.MoveTowards(leaf.ventAngle, 0, step);
                    leaf.sashAngle = Mathf.MoveTowards(leaf.sashAngle, sash, remaining);
                }
                else
                {
                    float remaining = Mathf.Max(0, step - Mathf.Abs(leaf.sashAngle));
                    leaf.sashAngle = Mathf.MoveTowards(leaf.sashAngle, 0, step);
                    leaf.ventAngle = Mathf.MoveTowards(leaf.ventAngle, vent, remaining);
                }
                moving |= leaf.ventAngle != vent || leaf.sashAngle != sash;
                wood.Rotate(leaf, leaf.frameStart, leaf.frameCount, leaf.angle);
                panes.Rotate(leaf, leaf.glassStart, 4, leaf.angle);
                if (leaf.lowerFrameCount > 0)
                {
                    wood.Rotate(leaf, leaf.frameStart + leaf.frameCount, leaf.lowerFrameCount, leaf.sashAngle);
                    panes.Rotate(leaf, leaf.glassStart + 4, 4, leaf.sashAngle);
                }
            }
            wood.Upload();
            panes.Upload();
        }

        // Copy only on first use so instances of an exported prefab never edit the asset.
        sealed class MovingMesh
        {
            readonly Mesh mesh;
            readonly Vector3 offset;
            readonly Vector3[] original, positions, normals, originalNormals;
            readonly Vector4[] tangents, originalTangents;
            internal MovingMesh(MeshFilter filter)
            {
                offset = filter.transform.localPosition;
                mesh = Instantiate(filter.sharedMesh);
                mesh.MarkDynamic();
                filter.sharedMesh = mesh;
                original = mesh.vertices;
                positions = mesh.vertices;
                originalNormals = mesh.normals;
                normals = mesh.normals;
                originalTangents = mesh.tangents;
                tangents = mesh.tangents;
            }
            internal void Rotate(Leaf leaf, int start, int count, float angle)
            {
                Vector3 pivot = leaf.hinge - offset;
                Quaternion turn = Quaternion.Euler(0, angle, 0);
                for (int i = start; i < start + count; i++)
                {
                    positions[i] = angle == 0 ? original[i] : pivot + turn * (original[i] - pivot);
                    normals[i] = turn * originalNormals[i];
                    tangents[i] = turn * (Vector3)originalTangents[i];
                    tangents[i].w = originalTangents[i].w;
                }
            }
            internal void Upload()
            {
                mesh.vertices = positions;
                mesh.normals = normals;
                mesh.tangents = tangents;
                mesh.RecalculateBounds();
            }
            internal void Dispose()
            {
                if (!mesh) return;
                if (Application.isPlaying) Destroy(mesh);
                else DestroyImmediate(mesh);
            }
        }
    }
}
