using UnityEngine;

namespace Driving
{
    public sealed partial class MarketCrate
    {
        internal const float PalletHeight = .144f;
        internal const int PalletDamageLimit = 5;
        const float BoardHeight = .022f;
        static readonly int[] PalletOrder = { 1, 3, 8, 2, 0, 4, 5, 6, 7, 9, 10 };
        public bool IsPallet { get; private set; }
        GameObject pallet;
        MeshRenderer[] crateParts;
        MeshFilter[] boards;
        Mesh[] brokenBoards;
        Transform[] heads;

        // Only build the alternative geometry for a pallet or a preview that caches materials.
        internal void PreparePallet()
        {
            if (pallet) return;
            crateParts ??= System.Array.FindAll(GetComponentsInChildren<MeshRenderer>(true),
                r => r.sharedMaterial == wood || r.sharedMaterial == iron);
            pallet = new GameObject("Палет");
            pallet.transform.SetParent(transform, false);
            pallet.SetActive(false);
            boards = new MeshFilter[PalletOrder.Length];
            brokenBoards = new Mesh[boards.Length];
            heads = new Transform[15];

            MeshFilter Plank(string label, Vector3 position, float length, float width, float height, int strip, bool across = false)
            {
                var part = new GameObject(label, typeof(MeshFilter), typeof(MeshRenderer));
                var t = part.transform;
                t.SetParent(pallet.transform, false);
                t.localPosition = position;
                if (across) t.localRotation = Quaternion.Euler(0, 90, 0);
                // Lay the crate's bevelled long rail flat, with the grain along local X.
                var size = intact[0].bounds.size;
                t.localScale = new Vector3(length / size.x, height / size.y, width / size.z);
                var filter = part.GetComponent<MeshFilter>();
                filter.sharedMesh = intact[0];
                var renderer = part.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = wood;
                var block = new MaterialPropertyBlock();
                block.SetVector("_Center", new Vector4(position.x, position.y, 0, 100));
                block.SetVector("_Rail", new Vector4(.30f, .06f + (strip * 7 % 20) * .046f,
                    strip % 2 == 0 ? 1 : -1, 0));
                renderer.SetPropertyBlock(block);
                return filter;
            }

            for (int i = 0; i < 5; i++)
            {
                float z = (i - 2) * .16375f;
                boards[i] = Plank("Настил " + i, new Vector3(0, PalletHeight - BoardHeight / 2, z),
                    1.2f, i % 2 == 0 ? .145f : .10f, BoardHeight, i);
                for (int j = 0; j < 3; j++)
                {
                    var nail = Instantiate(nails[0].nail, pallet.transform);
                    nail.localPosition = new Vector3((j - 1) * .53f, PalletHeight, z);
                    nail.localRotation = Quaternion.Euler(-90, 0, 0);
                    nail.localScale = Vector3.one * 145;
                    heads[i * 3 + j] = nail;
                }
            }
            float blockHeight = PalletHeight - BoardHeight * 3;
            for (int i = 0; i < 3; i++)
            {
                float x = (i - 1) * .53f;
                boards[5 + i] = Plank("Полоз " + i, new Vector3(0, BoardHeight / 2, (i - 1) * .34f),
                    1.2f, .12f, BoardHeight, 5 + i);
                boards[8 + i] = Plank("Поперечина " + i, new Vector3(x, PalletHeight - 1.5f * BoardHeight, 0),
                    .8f, .14f, BoardHeight, 8 + i, true);
                for (int j = 0; j < 3; j++)
                    Plank("Шашка " + i + "-" + j, new Vector3(x, BoardHeight + blockHeight / 2, (j - 1) * .34f),
                        .14f, .12f, blockHeight, 11 + i * 3 + j);
            }
        }

        void ShowPallet(bool value)
        {
            if (value == IsPallet) return;
            PreparePallet();
            IsPallet = value;
            foreach (var part in crateParts) part.gameObject.SetActive(!value);
            pallet.SetActive(value);
        }

        void UpdatePalletBoard(int i, bool visible, bool split)
        {
            var board = boards[i];
            board.gameObject.SetActive(visible);
            if (split && !brokenBoards[i]) brokenBoards[i] = BreakRail(intact[0], i, 0);
            board.sharedMesh = split ? brokenBoards[i] : intact[0];
            if (i >= 5) return;
            for (int j = 0; j < 3; j++)
            {
                var nail = heads[i * 3 + j];
                nail.gameObject.SetActive(visible && (!split || j == (i % 2 == 0 ? 0 : 2)));
            }
        }
    }
}
