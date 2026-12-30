using NUnit.Framework;
using UnityEngine;

namespace Driving.Tests
{
    public class WeaponIconTests
    {
        [TestCase(false)]
        [TestCase(true)]
        public void LeftClickDismissesOnlyVisibleWeaponPanel(bool pistol)
        {
            var hud = new PistolHud();
            var area = PistolHud.WeaponRect(pistol, out _);
            Assert.IsFalse(hud.TryDismiss(area.center, 1, pistol));
            Assert.IsFalse(hud.TryDismiss(new Vector2(area.center.x, area.yMax + 20), 0, pistol));
            Assert.IsTrue(hud.OverWeapon(area.center, pistol));
            Assert.IsTrue(hud.TryDismiss(area.center, 0, pistol));
            Assert.IsFalse(hud.TryDismiss(area.center, 0, pistol));
            Assert.IsFalse(hud.OverWeapon(area.center, pistol));
            hud.ShowWeapon();
            Assert.IsTrue(hud.OverWeapon(area.center, pistol));
        }

        [Test]
        public void AtlasHasThreeDistinctPairsForHudAndPreviews()
        {
            var atlas = Resources.Load<Texture2D>("WeaponIcons");
            Assert.IsNotNull(atlas);
            Assert.AreEqual(atlas.width, atlas.height);
            Assert.Greater(atlas.mipmapCount, 1);
            Assert.AreEqual(3, WeaponIcons.Count);
            var regions = new System.Collections.Generic.List<Rect>();
            for (int i = 0; i < WeaponIcons.Count; i++)
            foreach (bool pistol in new[] { false, true })
            {
                var rect = WeaponIcons.UV(i, pistol);
                Assert.That(rect.xMin, Is.InRange(0f, 1f));
                Assert.That(rect.yMin, Is.InRange(0f, 1f));
                Assert.That(rect.xMax, Is.InRange(0f, 1f));
                Assert.That(rect.yMax, Is.InRange(0f, 1f));
                Assert.Greater(rect.height * atlas.height, 100f);
                Assert.AreEqual(pistol, rect.width / rect.height > 1.4f);
                foreach (var other in regions) Assert.IsFalse(other.Overlaps(rect));
                regions.Add(rect);
            }
        }

        [Test]
        public void EachSelectionPersistsAndInvalidPreferencesFallBackToComic()
        {
            const string key = "Driving.Fight.WeaponIcons";
            bool existed = PlayerPrefs.HasKey(key);
            int previous = PlayerPrefs.GetInt(key);
            try
            {
                PlayerPrefs.DeleteKey(key);
                FightSettings.LoadIconStyle();
                Assert.AreEqual(2, FightSettings.IconStyle);
                for (int i = 0; i < WeaponIcons.Count; i++)
                {
                    FightSettings.SetIconStyle(i);
                    Assert.AreEqual(i, FightSettings.IconStyle);
                    FightSettings.Save();
                    Assert.AreEqual(i, PlayerPrefs.GetInt(key, -1));
                    FightSettings.LoadIconStyle();
                    Assert.AreEqual(i, FightSettings.IconStyle);
                }
                PlayerPrefs.SetInt(key, 99);
                FightSettings.LoadIconStyle();
                Assert.AreEqual(2, FightSettings.IconStyle);
            }
            finally
            {
                if (existed) PlayerPrefs.SetInt(key, previous);
                else PlayerPrefs.DeleteKey(key);
                PlayerPrefs.Save();
                FightSettings.LoadIconStyle();
            }
        }
    }
}
