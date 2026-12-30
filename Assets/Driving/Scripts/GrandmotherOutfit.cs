using UnityEngine;

namespace Driving
{
    internal static class GrandmotherOutfit
    {
        // Keep coat indices stable for existing yards. Each coat has three scarf choices.
        static readonly Color32[] Coats =
        {
            new(39, 44, 53, 255), new(69, 48, 45, 255), new(52, 54, 46, 255),
            new(78, 61, 49, 255), new(40, 38, 39, 255), new(68, 66, 62, 255)
        };
        static readonly Color32 Wine = new(97, 46, 44, 255);
        static readonly Color32 Oatmeal = new(139, 125, 108, 255);
        static readonly Color32 Slate = new(61, 68, 77, 255);
        static readonly Color32 Umber = new(85, 63, 49, 255);
        static readonly Color32 Charcoal = new(48, 44, 43, 255);
        static readonly Color32 Rose = new(115, 77, 72, 255);
        static readonly Color32[,] Scarves =
        {
            { Wine, Oatmeal, Rose },
            { Slate, Charcoal, Oatmeal },
            { Umber, Wine, Charcoal },
            { Charcoal, Slate, Wine },
            { Oatmeal, Rose, Wine },
            { Wine, Umber, Slate }
        };
        const int Weaves = 4;
        static readonly int Coat = Shader.PropertyToID("_Coat");
        static readonly int Scarf = Shader.PropertyToID("_Scarf");
        static readonly int Weave = Shader.PropertyToID("_Weave");

        // Preserve the six scarf slots per coat in the original save format.
        const int ScarfSlots = 6;
        static int Count => Coats.Length * ScarfSlots * Weaves;

        internal static int FromPosition(Vector3 position) =>
            1 + (Vector3Int.RoundToInt(position * 100).GetHashCode() & int.MaxValue) % Count;

        internal static int Choose(int previous)
        {
            int value = Random.Range(0, Count);
            if (previous > 0 && value % Coats.Length == (previous - 1) % Coats.Length)
                value = (value + Random.Range(1, Coats.Length)) % Count;
            return 1 + value;
        }

        internal static void Apply(GameObject root, int outfit)
        {
            int n = outfit - 1;
            var renderer = root.GetComponentInChildren<SkinnedMeshRenderer>(true);
            var block = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(block);
            int coat = n % Coats.Length;
            block.SetColor(Coat, Coats[coat]);
            n /= Coats.Length;
            block.SetColor(Scarf, Scarves[coat, n % ScarfSlots % Scarves.GetLength(1)]);
            block.SetFloat(Weave, 1 + n / ScarfSlots % Weaves);
            renderer.SetPropertyBlock(block);
            if (renderer.TryGetComponent<CharacterLod>(out var lod)) lod.Far.SetPropertyBlock(block);
        }
    }
}
