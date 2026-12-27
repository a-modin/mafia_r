using UnityEngine;

namespace Driving
{
    public sealed partial class CourtyardObjectEditor
    {
        // City trees share the detailed meshes, including the snow that changes with the weather.
        // Only the hidden generator owns them, so removing one tree never releases another's mesh.
        const float SpruceMeshHeight = 24f, SpruceDiameter = .84f;
        const float DefaultSpruceHeight = 9f, MinSpruceHeight = 2f;
        SpruceTrunk largeSpruce;
        MeshRenderer[] spruceParts;
        float spruceSnowDepth;
        MaterialPropertyBlock spruceProperties;

        PlacedObject SpawnLargeSpruce(Item item)
        {
            if (!largeSpruce)
            {
                largeSpruce = SpruceTrunk.Create(SpruceMeshHeight, SpruceDiameter, 1);
                // Create the optional wood cover even if the first tree is planted in summer.
                spruceSnowDepth = BenchSnow.MaxDepth;
                largeSpruce.SetSnow(spruceSnowDepth);
                spruceParts = largeSpruce.GetComponentsInChildren<MeshRenderer>(true);
                largeSpruce.gameObject.SetActive(false);
                largeSpruce.transform.SetParent(transform, false);
            }

            var root = new GameObject(ModelNames[item.model]);
            root.transform.SetParent(courtyard, false);
            root.transform.SetPositionAndRotation(item.position, item.Rotation);
            var trunk = root.AddComponent<CapsuleCollider>();
            trunk.center = Vector3.up * (SpruceMeshHeight * .5f);
            trunk.height = SpruceMeshHeight;
            trunk.radius = SpruceDiameter * .5f;
            foreach (var source in spruceParts)
            {
                var mesh = source.GetComponent<MeshFilter>().sharedMesh;
                var part = new GameObject(mesh.name);
                part.transform.SetParent(root.transform, false);
                part.AddComponent<MeshFilter>().sharedMesh = mesh;
                part.AddComponent<MeshRenderer>().sharedMaterial = source.sharedMaterial;
            }
            root.AddComponent<SpruceImpact>();
            var placed = Track(root, item);
            ApplySettings(placed);
            UpdateSpruceSnow(placed);
            return placed;
        }

        static void ApplySpruceHeight(PlacedObject placed)
        {
            // Older layouts have no height. Scale around the base, including the trunk collider.
            float height = placed.item.spruceHeight;
            height = height > 0f ? Mathf.Clamp(height, MinSpruceHeight, SpruceMeshHeight) : DefaultSpruceHeight;
            placed.item.spruceHeight = height;
            float width = placed.item.plantScale > 0f ? placed.item.plantScale : 1f;
            placed.root.transform.localScale = new Vector3(width, 1f, width) * (height / SpruceMeshHeight);
        }

        void DrawSpruceHeight()
        {
            float height = selected.item.spruceHeight;
            GUILayout.Label($"Высота ели · {height:0.0} м");
            float next = Mathf.Round(GUILayout.HorizontalSlider(height, MinSpruceHeight, SpruceMeshHeight) * 10f) / 10f;
            if (Mathf.Approximately(next, height)) return;
            RememberSettings(selected);
            selected.item.spruceHeight = next;
            ApplySpruceHeight(selected);
            savePending = true;
        }

#if UNITY_EDITOR
        void RebindSpruce()
        {
            // Hot reload keeps shared meshes but loses the procedural snow surfaces.
            if (!largeSpruce) return;
            largeSpruce.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            largeSpruce.Generate(SpruceMeshHeight, SpruceDiameter, 1);
            largeSpruce.SetSnow(spruceSnowDepth);
        }
#endif

        void UpdateSpruceSnow(PlacedObject placed)
        {
            float depth = snowAmount * BenchSnow.MaxDepth;
            if (!Mathf.Approximately(spruceSnowDepth, depth))
            {
                largeSpruce.SetSnow(depth);
                spruceSnowDepth = depth;
            }
            spruceProperties ??= new MaterialPropertyBlock();
            for (int i = 0; i < spruceParts.Length; i++)
            {
                var source = spruceParts[i];
                var part = placed.root.transform.GetChild(i).GetComponent<MeshRenderer>();
                part.enabled = source.enabled;
                if (!source.HasPropertyBlock()) continue;
                source.GetPropertyBlock(spruceProperties);
                part.SetPropertyBlock(spruceProperties);
            }
            placed.root.GetComponent<SpruceImpact>().Bind(largeSpruce, snowAmount);
            placed.localPickBounds = null;
        }
    }
}
