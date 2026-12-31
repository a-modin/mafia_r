using System;
using UnityEngine;

namespace Driving
{
    public sealed partial class CourtyardObjectEditor
    {
        // Value type so undo, clipboard and subsequent placements keep independent snapshots.
        [Serializable]
        internal struct CrateSettings
        {
            public int rows, broken, missing, seed;
            public float wear, snowDepth;
            public bool customSnow, hideSnow, pallet;

            internal static CrateSettings Default => new() { rows = 4, wear = .5f, snowDepth = .03f };
            internal float Height => pallet ? MarketCrate.PalletHeight : MarketCrate.HeightForRows(rows);
            internal float Depth(float worldSnow) => customSnow
                ? (hideSnow ? 0f : Mathf.Clamp(snowDepth, 0, BenchSnow.MaxDepth))
                : Mathf.Clamp01(worldSnow) * BenchSnow.MaxDepth;
        }

        void ApplyCrate(PlacedObject placed)
        {
            var crate = placed.root.GetComponent<MarketCrate>();
            var settings = placed.item.crate;
            if (!placed.snow)
            {
                placed.snow = placed.root.GetComponent<CourtyardPropSnow>();
                placed.snow.ManagedByEditor = true;
            }
            if (settings.pallet != crate.IsPallet || settings.rows != crate.Rows || settings.seed != crate.LayoutSeed ||
                settings.broken != crate.Broken || settings.missing != crate.Missing)
                crate.SetLayout(settings.rows, settings.seed, settings.broken, settings.missing, settings.pallet);
            crate.SetWear(settings.wear);
            settings.rows = crate.Rows;
            settings.broken = crate.Broken;
            settings.missing = crate.Missing;
            settings.wear = crate.Wear;
            placed.item.crate = settings;
            crate.FitCollider(placed.root.GetComponent<BoxCollider>());
            if (!placed.crateBody)
            {
                placed.crateBody = placed.root.AddComponent<CrateImpact>();
                placed.crateBody.ManagedByDistricts = streets;
                placed.crateBody.Initialize(() => ReleaseStack(placed), open || placed.item.noCollisions);
            }
            if (placed.item.pile)
            {
                crate.PileSnow = true;
                if (placed.item.falling) BeginDrop(placed);
                else MarkPile(placed.item.position);
            }
            ReflowStack(placed);
            ApplySnow(placed);
        }

        internal void SetSelectedCrate(CrateSettings settings, bool shuffle)
        {
            if (selected == null || !selected.root || (Model)selected.item.model != Model.Crate) return;
            RememberSettings(selected);
            selected.item.crate = settings;
            ApplyCrate(selected);
            if (shuffle)
            {
                var crate = selected.root.GetComponent<MarketCrate>();
                crate.ShuffleDamage();
                selected.item.crate.seed = crate.LayoutSeed;
            }
            savePending = true;
        }

        void DrawCrateSettings()
        {
            var original = selected.item.crate;
            var next = original;
            next.pallet = GUILayout.Toggle(next.pallet, "Палет");
            if (!next.pallet)
            {
                GUILayout.Label($"Досок по высоте · {next.rows}");
                next.rows = Mathf.RoundToInt(GUILayout.HorizontalSlider(next.rows, 3, 5));
            }
            next.wear = Setting("Износ", next.wear);
            int limit = next.pallet ? MarketCrate.PalletDamageLimit : next.rows * 2;
            next.broken = Mathf.Min(next.broken, limit);
            next.missing = Mathf.Min(next.missing, limit - next.broken);
            GUILayout.Label($"Повреждено · {next.broken + next.missing} из {limit} возможных");
            GUILayout.Label($"Сломано пополам · {next.broken}");
            next.broken = Mathf.RoundToInt(GUILayout.HorizontalSlider(next.broken, 0, limit));
            GUILayout.Label($"Отсутствует досок · {next.missing}");
            next.missing = Mathf.RoundToInt(GUILayout.HorizontalSlider(next.missing, 0, limit));
            if (next.missing > original.missing) next.broken = Mathf.Min(next.broken, limit - next.missing);
            else next.missing = Mathf.Min(next.missing, limit - next.broken);
            bool enabledBefore = GUI.enabled;
            GUI.enabled = enabledBefore && next.broken + next.missing > 0;
            bool shuffle = GUILayout.Button("Перемешать доски");
            GUI.enabled = enabledBefore;

            float depth = next.Depth(snowAmount);
            bool follow = !next.customSnow;
            if (GUILayout.Toggle(follow, "Снег как во дворе") != follow)
            {
                next.customSnow = !next.customSnow;
                if (next.customSnow)
                {
                    next.hideSnow = depth <= 0;
                    if (depth > 0) next.snowDepth = depth;
                }
            }
            depth = next.Depth(snowAmount);
            if (GUILayout.Button(depth > 0 ? "Убрать снег" : "Показать снег"))
            {
                next.customSnow = true;
                next.hideSnow = depth > 0;
                if (depth > 0) next.snowDepth = depth;
            }
            GUILayout.Label($"Снег · {depth * 100f:0.0} см");
            float newDepth = GUILayout.HorizontalSlider(depth, 0f, BenchSnow.MaxDepth);
            if (!Mathf.Approximately(depth, newDepth))
            {
                next.customSnow = true;
                next.hideSnow = newDepth <= 0;
                if (newDepth > 0) next.snowDepth = newDepth;
            }
            if (shuffle || !next.Equals(original)) SetSelectedCrate(next, shuffle);
        }
    }
}
