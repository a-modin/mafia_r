using UnityEngine;

namespace Driving
{
    [ExecuteAlways, DisallowMultipleComponent, RequireComponent(typeof(MeshRenderer))]
    public sealed class CourtyardTyre : MonoBehaviour
    {
        [Range(0, 1), InspectorName("Износ протектора")] public float wear = .65f;
        [Range(0, 1), InspectorName("Грязь")] public float dirt = .48f;
        [Range(0, 1), InspectorName("Потёртости и порезы")] public float damage = .55f;
        [Range(0, 1), InspectorName("Снег")] public float snow = .7f;
        [Range(0, 100), InspectorName("Вариант рисунка")] public int seed;

        MaterialPropertyBlock block;
        void OnEnable() => Apply();
#if UNITY_EDITOR
        void OnValidate()
        {
            UnityEditor.EditorApplication.delayCall -= Refresh;
            UnityEditor.EditorApplication.delayCall += Refresh;
        }

        void Refresh()
        {
            if (this && isActiveAndEnabled) Apply();
        }
#endif
        public void Apply()
        {
            var target = GetComponent<MeshRenderer>();
            block ??= new MaterialPropertyBlock();
            target.GetPropertyBlock(block);
            block.SetVector("_Condition", new Vector4(wear, dirt, damage, snow));
            block.SetFloat("_Seed", seed);
            target.SetPropertyBlock(block);
        }

        void OnDisable()
        {
            if (TryGetComponent<MeshRenderer>(out var target)) target.SetPropertyBlock(null);
        }
    }
}
