using UnityEngine;
using UnityEngine.Rendering;

namespace Driving
{
    // A world-space visual pulse. It never participates in physics or follows the wreck.
    public sealed class ExplosionShockwave : MonoBehaviour
    {
        const int Segments = 128;
        const float Lifetime = .8f;
        readonly Vector3[] vertices = new Vector3[(Segments + 1) * 2];
        Mesh mesh;
        Material material;
        float age;

        internal static ExplosionShockwave Create(Vector3 centre)
        {
            var shader = Resources.Load<Shader>("ExplosionShockwave");
            if (!shader) return null;
            var ring = new GameObject("Explosion shockwave ring").AddComponent<ExplosionShockwave>();
            ring.transform.position = centre;
            ring.mesh = new Mesh { name = "Expanding explosion annulus" };
            ring.mesh.MarkDynamic();
            var uv = new Vector2[ring.vertices.Length];
            var triangles = new int[Segments * 6];
            for (int i = 0; i <= Segments; i++)
            {
                uv[i * 2] = new Vector2((float)i / Segments, 0f);
                uv[i * 2 + 1] = new Vector2((float)i / Segments, 1f);
                if (i == Segments) continue;
                int v = i * 2, t = i * 6;
                triangles[t] = v;
                triangles[t + 1] = v + 2;
                triangles[t + 2] = v + 1;
                triangles[t + 3] = v + 1;
                triangles[t + 4] = v + 2;
                triangles[t + 5] = v + 3;
            }
            ring.mesh.vertices = ring.vertices;
            ring.mesh.uv = uv;
            ring.mesh.triangles = triangles;
            ring.gameObject.AddComponent<MeshFilter>().sharedMesh = ring.mesh;
            var renderer = ring.gameObject.AddComponent<MeshRenderer>();
            ring.material = new Material(shader) { name = "Explosion ring glow" };
            renderer.sharedMaterial = ring.material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            ring.UpdateShape();
            return ring;
        }

        void Update()
        {
            if (SceneModeSwitch.IsPaused) return;
            age += Time.deltaTime;
            if (age >= Lifetime) { Destroy(gameObject); return; }
            UpdateShape();
        }

        void UpdateShape()
        {
            float progress = Mathf.Clamp01(age / Lifetime);
            float radius = Mathf.Lerp(.65f, 9f, 1f - Mathf.Pow(1f - progress, 2f));
            float width = Mathf.Lerp(.35f, .85f, progress);
            for (int i = 0; i <= Segments; i++)
            {
                float angle = i * (Mathf.PI * 2f / Segments);
                var direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                vertices[i * 2] = direction * (radius - width * .5f);
                vertices[i * 2 + 1] = direction * (radius + width * .5f);
            }
            mesh.vertices = vertices;
            mesh.RecalculateBounds();
            var color = Color.Lerp(new Color(1f, .75f, .4f), new Color(.8f, .83f, .86f), progress);
            color.a = .65f * Mathf.Pow(1f - progress, 1.5f);
            material.SetColor("_Color", color);
        }

        void OnDestroy()
        {
            if (mesh) { if (Application.isPlaying) Destroy(mesh); else DestroyImmediate(mesh); }
            if (material) { if (Application.isPlaying) Destroy(material); else DestroyImmediate(material); }
        }
    }
}
