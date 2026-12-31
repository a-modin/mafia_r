using System;
using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    [Serializable]
    internal sealed class WorkshopMaterials
    {
        public Material brick, plinth, concrete, recess, zinc, iron, roof,
            ivory, timber, window, lit, curtains, sage, windowGlass, balconyGlass, brickPatina, ground, plinthCap, plinthFoot;

        public Material groundSnow;
        public Material stepConcrete, canopyConcrete, canopyMetal, entranceDoor;

        internal Material[] roomLights, unlitFabric, backlitFabric;
        internal static int ToneCount => LightTones.Length;
        const float DimIntensity = .26f;
        static readonly Color[] LightTones = {
            new(1.15f, .59f, .26f), new(.72f, .53f, .31f), new(.92f, .81f, .64f), new(.52f, .58f, .62f)
        };
        static readonly Color[] FabricTints = {
            new(.83f, .79f, .69f), new(.68f, .50f, .41f), new(.49f, .59f, .53f), new(.52f, .56f, .65f)
        };

        internal Material[] balconyFrames;
        Material warmFrame, neutralFrame, coolFrame;
        internal Material panel, joint, felt;
        internal Material mosaic, gas, ochre, redBase, portal, nineAddress, apron;

        internal Material schoolInsert, schoolPlinth, schoolTread, schoolPlaque;
        internal Material[] blinds;

        internal void PrepareSchool()
        {
            if (schoolInsert) return;
            schoolInsert = Copy(neutralFrame);
            schoolInsert.name = "Подоконные вставки";
            schoolInsert.color = new Color(.37f, .176f, .205f);
            schoolInsert.SetFloat("_Glossiness", .09f);
            schoolPlinth = Copy(concrete);
            schoolPlinth.name = "Тёмная штукатурка цоколя";
            schoolPlinth.color = new Color(.40f, .35f, .34f);
            schoolTread = Copy(concrete);
            schoolTread.name = "Бетон крыльца школы";
            schoolTread.mainTexture = Resources.Load<Texture2D>("SchoolPorchStone");
            schoolTread.color = new Color(.90f, .92f, .95f);
            schoolTread.mainTextureScale = Vector2.one;
            schoolTread.mainTextureOffset = Vector2.zero;
            schoolTread.SetTexture("_BumpMap", null);
            schoolTread.DisableKeyword("_NORMALMAP");
            schoolPlaque = Copy(iron);
            schoolPlaque.name = "Синяя эмаль вывески";
            schoolPlaque.color = new Color(.10f, .27f, .45f);
            blinds = new Material[FabricTints.Length];
            for (int i = 0; i < blinds.Length; i++)
            {
                var slat = blinds[i] = Copy(curtains);
                slat.name = $"Вертикальные жалюзи {i + 1}";
                slat.mainTexture = null;
                slat.color = Color.Lerp(new Color(.65f, .68f, .69f), FabricTints[i], .33f);
            }
            facadeMaterials = new List<Material>(facadeMaterials) { schoolInsert }.ToArray();
        }

        internal void PrepareGazoprovod()
        {
            if (mosaic) return;
            mosaic = Copy(panel);
            mosaic.name = "Бежевая фасадная плитка";
            mosaic.SetFloat("_Surface", -1);
            Material Tint(string name, Color tint)
            {
                var m = Copy(neutralFrame);
                m.name = name;
                m.color = tint;
                return m;
            }
            gas = Tint("Газовая труба", new Color(1f, .68f, .04f));
            ochre = Tint("Охристые ограждения", new Color(.88f, .51f, .14f));
            redBase = Tint("Красный цоколь", new Color(.63f, .17f, .12f));
            portal = Tint("Штукатурка подъезда", new Color(.97f, .72f, .59f));
            apron = Tint("Обшивка балконов", new Color(.91f, .9f, .85f));
            nineAddress = Copy(address);
            nineAddress.mainTexture = Resources.Load<Texture2D>("GazoprovodAddress");
            nineAddress.SetTexture("_EmissionMap", nineAddress.mainTexture);
            facadeMaterials = new List<Material>(facadeMaterials) { mosaic, gas, ochre, redBase, portal, apron }.ToArray();
        }
        Material[] facadeMaterials;

        internal void SetFacadeOffset(Vector4 offset)
        {
            foreach (var material in facadeMaterials) material.SetVector("_WeatherOffset", offset);
        }
        internal Material sill, lintel, ice, snow, weatheredBalconyPanels, roofPatch, downpipe, entranceLamp, address;

        internal Material WhiteFrame(int tone) => tone == 0 ? warmFrame : tone == 1 ? coolFrame : neutralFrame;

        internal WorkshopMaterials CreatePreview(float wear, float night, float roofWear, float snowAmount = .24f, float icicleAmount = .60f, float downpipeWear = .12f, int houseNumber = 12)
        {
            var palette = (WorkshopMaterials)MemberwiseClone();
            palette.ice = new Material(Resources.Load<Shader>("WorkshopIcicles")) { name = "Сосульки", hideFlags = HideFlags.DontSave };
            palette.ice.SetFloat("_Amount", icicleAmount);
            palette.snow = Copy(groundSnow);
            palette.snow.EnableKeyword("BUILDING_SNOW");
            palette.snow.SetFloat("_Amount", snowAmount);
            palette.roof = Copy(roof);
            palette.brick = Copy(brick);
            palette.panel = FacadeSurface(concrete, 0);
            palette.panel.name = "Бетонные панели";
            palette.joint = FacadeSurface(concrete, 1);
            palette.joint.name = "Межпанельные швы";
            palette.felt = Copy(Resources.Load<Material>("WorkshopFelt"));
            palette.felt.name = "Рубероид";
            palette.felt.mainTextureScale = new Vector2(.25f, .5f);
            palette.roomLights = new Material[LightTones.Length * 2];
            palette.unlitFabric = new Material[FabricTints.Length];
            palette.backlitFabric = new Material[FabricTints.Length * 2];
            for (int i = 0; i < palette.roomLights.Length; i++)
            {
                var room = palette.roomLights[i] = Copy(lit);
                room.name = $"Свет комнаты {i + 1}";
                room.mainTexture = null;
                room.SetTexture("_EmissionMap", null);
                room.color = new Color(.19f, .18f, .16f);
            }
            for (int i = 0; i < FabricTints.Length; i++)
            {
                var cloth = palette.unlitFabric[i] = Copy(curtains);
                cloth.name = $"Шторы {i + 1}";
                cloth.color = FabricTints[i];
                cloth.mainTextureScale = new Vector2(.8f + i * .35f, .5f);
            }
            for (int i = 0; i < palette.backlitFabric.Length; i++)
            {
                var cloth = palette.unlitFabric[i % FabricTints.Length];
                var glowing = palette.backlitFabric[i] = Copy(cloth);
                glowing.name = $"Шторы на просвет {i + 1}";
                glowing.EnableKeyword("_EMISSION");
                glowing.SetTexture("_EmissionMap", cloth.mainTexture);
            }
            palette.brickPatina = Copy(brickPatina);
            palette.windowGlass = Copy(windowGlass);
            palette.balconyGlass = Copy(balconyGlass);
            palette.sill = Copy(canopyMetal ? canopyMetal : zinc);
            palette.sill.name = "Оконные отливы";
            palette.sill.mainTextureScale = new Vector2(1.65f, 2.4f);
            palette.sill.SetFloat("_BumpScale", .16f);
            palette.sill.SetFloat("_Glossiness", .42f);
            palette.lintel = Copy(concrete);
            palette.lintel.name = "Оконные перемычки";
            palette.lintel.mainTextureScale = Vector2.one * 2.8f;
            palette.lintel.SetFloat("_BumpScale", .18f);
            palette.warmFrame = FrameTint("Белые рамы — молочный", new Color(.97f, .95f, .90f));
            palette.neutralFrame = FrameTint("Белые рамы — нейтральный", new Color(.95f, .95f, .94f));
            palette.coolFrame = FrameTint("Белые рамы — холодный", new Color(.93f, .95f, .97f));
            palette.balconyFrames = new[] {
                FrameTint("Балконные рамы — светло-серые", new Color(.85f, .86f, .86f)),
                FrameTint("Балконные рамы — пепельные", new Color(.65f, .64f, .62f)),
                FrameTint("Балконные рамы — серо-стальные", new Color(.48f, .51f, .53f))
            };
            palette.weatheredBalconyPanels = Copy(sage);
            palette.downpipe = Copy(roof);
            palette.downpipe.name = "Оцинкованные водостоки";
            palette.downpipe.SetFloat("_Wear", downpipeWear);
            palette.roofPatch = Copy(roof);
            palette.roofPatch.name = "Заплаты на кровле";
            palette.roofPatch.color = new Color(1.23f, 1.20f, 1.14f);
            palette.entranceLamp = Copy(lit);
            palette.entranceLamp.name = "Фонари под козырьками";
            palette.entranceLamp.mainTexture = null;
            palette.entranceLamp.SetTexture("_EmissionMap", null);
            palette.entranceLamp.color = new Color(.65f, .61f, .52f);
            palette.address = Copy(lit);
            palette.address.name = "Адресный фонарь";
            var lettering = Resources.Load<Texture2D>(houseNumber == 14 ? "WorkshopAddress14" : "WorkshopAddress");
            palette.address.mainTexture = lettering;
            palette.address.mainTextureScale = Vector2.one;
            palette.address.mainTextureOffset = Vector2.zero;
            palette.address.color = Color.white;
            palette.address.EnableKeyword("_EMISSION");
            palette.address.SetTexture("_EmissionMap", lettering);
            palette.facadeMaterials = new[] {
                palette.brick, palette.panel, palette.joint, palette.windowGlass, palette.balconyGlass,
                palette.warmFrame, palette.neutralFrame, palette.coolFrame,
                palette.balconyFrames[0], palette.balconyFrames[1], palette.balconyFrames[2]
            };
            palette.Apply(wear, night, roofWear);
            return palette;
        }

        internal void Apply(float wear, float night, float roofWear)
        {
            roof.SetFloat("_Wear", roofWear);
            roofPatch.SetFloat("_Wear", roofWear);
            weatheredBalconyPanels.SetFloat("_Wear", wear);
            foreach (var material in facadeMaterials) material.SetFloat("_Wear", wear);
            felt.color = Color.Lerp(Color.white * .64f, new Color(1.34f, 1.30f, 1.24f), roofWear);
            felt.SetFloat("_BumpScale", .35f + roofWear);
            // Reapply room emission to existing material instances when the clock changes.
            for (int i = 0; i < roomLights.Length; i++)
                roomLights[i].SetColor("_EmissionColor", LightTones[i % LightTones.Length] *
                    (i < LightTones.Length ? 1f : DimIntensity));
            for (int i = 0; i < backlitFabric.Length; i++)
                backlitFabric[i].SetColor("_EmissionColor", FabricTints[i % FabricTints.Length] *
                    new Color(.65f, .50f, .36f) * (i < FabricTints.Length ? 1f : DimIntensity));
            brickPatina.color = new Color(.36f, .31f, .24f, wear * .71f);
            address.SetColor("_EmissionColor", new Color(.74f, .73f, .66f) * night);
            if (nineAddress) nineAddress.SetColor("_EmissionColor", address.GetColor("_EmissionColor"));
            entranceLamp.SetColor("_EmissionColor", new Color(1f, .62f, .29f) * (.51f * night));
            windowGlass.SetFloat("_Daylight", 1f - night);
            balconyGlass.SetFloat("_Daylight", 1f - night);
        }

        internal IEnumerable<Material> PreviewInstances()
        {
            if (mosaic)
            {
                yield return mosaic;
                yield return gas;
                yield return ochre;
                yield return redBase;
                yield return portal;
                yield return apron;
                yield return nineAddress;
            }
            if (schoolInsert)
            {
                yield return schoolInsert;
                yield return schoolPlinth;
                yield return schoolTread;
                yield return schoolPlaque;
                foreach (var blind in blinds) yield return blind;
            }
            yield return ice;
            yield return sill;
            yield return lintel;
            yield return snow;
            yield return brick;
            yield return panel;
            yield return joint;
            yield return felt;
            foreach (var room in roomLights) yield return room;
            foreach (var cloth in unlitFabric) yield return cloth;
            foreach (var cloth in backlitFabric) yield return cloth;
            yield return brickPatina;
            yield return windowGlass;
            yield return balconyGlass;
            yield return warmFrame;
            yield return neutralFrame;
            yield return coolFrame;
            foreach (var frame in balconyFrames) yield return frame;
            yield return weatheredBalconyPanels;
            yield return roof;
            yield return roofPatch;
            yield return downpipe;
            yield return address;
            yield return entranceLamp;
        }

        static Material FacadeSurface(Material source, int surface)
        {
            var material = Copy(source);
            material.shader = Resources.Load<Shader>("WorkshopFacade");
            material.SetFloat("_Surface", surface);
            material.color = Color.white;
            return material;
        }

        Material FrameTint(string name, Color tint)
        {
            var frame = FacadeSurface(ivory, 2);
            frame.name = name;
            frame.color = tint * new Color(.95f, .94f, .92f);
            frame.mainTextureScale = new Vector2(3.1f, 2.5f);
            frame.SetFloat("_BumpScale", .20f);
            frame.SetFloat("_Glossiness", .24f);
            return frame;
        }

        static Material Copy(Material source) => new(source)
        {
            name = source.name,
            hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild
        };
    }
}
