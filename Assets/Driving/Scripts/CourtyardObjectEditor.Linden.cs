using UnityEngine;

namespace Driving
{
    public sealed partial class CourtyardObjectEditor
    {
        PlacedObject SpawnDeciduous(Item item, bool planting)
        {
            bool rowan = (Model)item.model == Model.Rowan;
            if (planting)
            {
                do item.lindenSeed = UnityEngine.Random.Range(1, int.MaxValue);
                while (System.IO.File.Exists(DeciduousTree.FileFor(item.lindenSeed, rowan)));
            }
            var root = new GameObject(ModelNames[item.model]);
            root.transform.SetParent(courtyard, false);
            root.transform.SetPositionAndRotation(item.position,item.Rotation);
            DeciduousTree tree = rowan ? root.AddComponent<RowanTree>() : root.AddComponent<LindenTree>();
            if (!tree.Initialize(item.lindenSeed, planting))
            {
                status = planting ? "Не удалось сохранить дерево" : "Нет сохранённой модели дерева";
                Debug.LogWarning($"{status}: {DeciduousTree.FileFor(item.lindenSeed, rowan)}");
                if (planting)
                {
                    Destroy(root);
                    return null;
                }
                // Keep the item in the layout even if the external mesh was lost.
            }
            var placed = Track(root,item);
            ApplyTreeHeight(placed);
            ApplySnow(placed);
            return placed;
        }

        static void ApplyTreeHeight(PlacedObject placed)
        {
            var item = placed.item;
            bool rowan = (Model)item.model == Model.Rowan;
            float reference = rowan ? RowanTree.Height : LindenTree.Height;
            item.lindenHeight = item.lindenHeight > 0 ? Mathf.Clamp(item.lindenHeight, rowan ? 2 : 4, rowan ? 9 : 24) : reference;
            float width = item.plantScale > 0 ? item.plantScale : 1;
            placed.root.transform.localScale = new Vector3(width,1,width) * (item.lindenHeight / reference);
            placed.localPickBounds = null;
        }

        void DrawTreeHeight()
        {
            float height = selected.item.lindenHeight;
            bool rowan = (Model)selected.item.model == Model.Rowan;
            GUILayout.Label($"Высота {(rowan ? "рябины" : "липы")} · {height:0.0} м");
            float next = Mathf.Round(GUILayout.HorizontalSlider(height, rowan ? 2 : 4, rowan ? 9 : 24)*10)/10;
            if (Mathf.Approximately(next,height)) return;
            RememberSettings(selected);
            selected.item.lindenHeight = next;
            ApplyTreeHeight(selected);
            savePending = true;
        }
    }
}
