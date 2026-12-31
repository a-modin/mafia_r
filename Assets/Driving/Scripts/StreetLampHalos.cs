using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Driving
{
    // Fixed street lamps and moving headlights each use one batch of camera-facing quads.
    public sealed class StreetLampHalos : MonoBehaviour
    {
        const float StreetRadius = 2.3f, HeadlightRadius = 1.05f;
        Mesh mesh;
        Material material;
        MeshRenderer target;
        Light[] lights;
        bool headlights;
        bool[] litHeadlights;
        readonly List<Vector3> centres = new();
        readonly List<Vector3> directions = new();
        readonly List<Color> colours = new();
        readonly List<Vector2> corners = new();
        readonly List<int> triangles = new();

        public void Initialize(Light[] lamps, bool movingHeadlights = false)
        {
            lights = lamps;
            headlights = movingHeadlights;
            if (headlights) System.Array.Resize(ref litHeadlights, lamps.Length);
            if (!mesh)
            {
                mesh = new Mesh { name = headlights ? "Headlight halos" : "Street lamp halos" };
                mesh.MarkDynamic();
                gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                material = new Material(Resources.Load<Shader>("StreetLampHalo"));
                target = gameObject.AddComponent<MeshRenderer>();
                target.sharedMaterial = material;
                target.shadowCastingMode = ShadowCastingMode.Off;
                target.receiveShadows = false;
            }
            material.SetFloat("_Radius", headlights ? HeadlightRadius : StreetRadius);
            material.SetFloat("_Brightness", 1f);
            mesh.Clear();
            UpdateLights();
            corners.Clear();
            triangles.Clear();
            for (int first = 0; first < centres.Count; first += 4)
            {
                for (int i = 0; i < 4; i++)
                    corners.Add(new Vector2((i & 1) * 2 - 1, (i >> 1) * 2 - 1));
                triangles.Add(first);
                triangles.Add(first + 1);
                triangles.Add(first + 2);
                triangles.Add(first + 2);
                triangles.Add(first + 1);
                triangles.Add(first + 3);
            }
            mesh.SetUVs(0, corners);
            mesh.SetTriangles(triangles, 0, false);
        }

        internal void SetHeadlightLit(int index, bool lit)
        {
            if (litHeadlights == null) litHeadlights = new bool[lights.Length];
            litHeadlights[index] = lit;
        }

        void LateUpdate()
        {
            if (mesh) UpdateLights();
        }

        void UpdateLights()
        {
            centres.Clear();
            colours.Clear();
            directions.Clear();
            bool visible = false;
            for (int index = 0; index < lights.Length; index++)
            {
                var lamp = lights[index];
                bool active = lamp && lamp.isActiveAndEnabled && (headlights && litHeadlights != null ? litHeadlights[index] : lamp.intensity > 0f);
                visible |= active;
                Vector3 centre = lamp ? transform.InverseTransformPoint(lamp.transform.position) : Vector3.zero;
                Color colour = active ? lamp.color * (headlights ? 1f : Mathf.Clamp01(lamp.intensity/3.1f)) : Color.black;
                // Use the lens facing, independent of the downward aim of the road beam.
                Vector3 facing = headlights && lamp ? Vector3.ProjectOnPlane(lamp.transform.forward, Vector3.up).normalized : Vector3.zero;
                for (int i = 0; i < 4; i++)
                {
                    centres.Add(centre);
                    colours.Add(colour);
                    directions.Add(facing);
                }
            }
            mesh.SetVertices(centres);
            mesh.SetColors(colours);
            mesh.SetUVs(1, directions);
            mesh.RecalculateBounds();
            var bounds = mesh.bounds;
            bounds.Expand(2f * (headlights ? HeadlightRadius : StreetRadius));
            mesh.bounds = bounds;
            target.enabled = visible;
        }

        public void SetBrightness(float night)
        {
            material.SetFloat("_Brightness", headlights ? night : 1f);
            gameObject.SetActive(night > 0f);
        }

        void OnDestroy()
        {
            Destroy(mesh);
            Destroy(material);
        }
    }
}
