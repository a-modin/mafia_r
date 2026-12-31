using UnityEngine;
using static Driving.KhrushchevkaWorkshop;

namespace Driving
{
    internal sealed partial class KhrushchevkaWorkshopModel
    {
        const float SchoolBase = SchoolSteps * .15f, SchoolStorey = 3.6f, SchoolBand = .58f;
        const float SchoolEndSpan = Depth - .72f;
        internal static float SchoolHeightFor(int floors) => SchoolBase + floors * SchoolStorey + SchoolBand;
        float SchoolHeight => settings.SchoolRoofY;
        const float OpeningWidth = 1.52f, InsertHeight = .85f;
        const float OpeningHeight = SchoolStorey - SchoolBand - InsertHeight;

        GameObject BuildSchool()
        {
            materials.Apply(settings.wear, settings.night, settings.roofWear);
            var lit = Pick(settings.ApartmentWindowCount, settings.litWindows, settings.seed ^ 0x52A1);
            int window = 0;
            if (settings.placedInWorld)
            {
                shadow = Part(materials.recess, "Тень дома");
                shadow.Box(Vector3.up * (SchoolHeight / 2),
                    new Vector3(Length - .8f, SchoolHeight, Depth - .8f), Quaternion.identity);
            }
            Box(materials.plinthFoot, 0, .07f, 0, Length + .18f, .14f, Depth + .18f);
            Box(materials.schoolPlinth, 0, (SchoolBase - .07f) / 2, 0, Length + .08f, SchoolBase - .07f, Depth + .08f, "Цоколь школы");
            Box(materials.concrete, 0, SchoolBase - .035f, 0, Length + .14f, .07f, Depth + .14f);
            Box(materials.recess, 0, SchoolHeight / 2, 0, Length - .76f, SchoolHeight, Depth - .76f);

            foreach (int side in new[] { -1, 1 })
            {
                Wall(side, Length, settings.schoolBays, false);
                endOffset = side * (Length - Depth) / 2;
                // The long walls wrap the corners. Only one end has a blank bay.
                Wall(side, SchoolEndSpan, SchoolEndBays, side < 0);
                endOffset = 0;
            }

            SchoolPorch();
            SchoolRoof();
            return Assemble(settings.SchoolTitle);

            void Wall(int side, float span, int bays, bool blankEnd)
            {
                float pitch = span / bays, pier = (pitch - OpeningWidth) / 2;
                float z = side * 5.32f;
                var joint = Part(materials.joint, null);
                var panel = Part(materials.panel, null);
                for (int floor = 0; floor < settings.SchoolFloors; floor++)
                {
                    float bottom = SchoolBase + floor * SchoolStorey;
                    float head = bottom + SchoolStorey - SchoolBand;
                    float y = (bottom + head) / 2;
                    joint.Seal(-span / 2, bottom, span, side, false, settings.seed, .53f);
                    joint.Seal(-span / 2, head, span, side, false, settings.seed, .53f);
                    for (int i = 0; i < bays; i++)
                    {
                        float x = pitch * (i + .5f) - span / 2;
                        bool blank = blankEnd && i == 0;
                        // Keep the blind bay behind the ladder free of sill runoff and lintel cracks.
                        panel.opening = blank ? Vector4.zero :
                            new Vector4(x, bottom + InsertHeight, OpeningWidth / 2, OpeningHeight);
                        Box(materials.panel, x, head + SchoolBand / 2, z, pitch, SchoolBand, .36f);
                        if (i > 0 && i % 2 == 0)
                            joint.Seal(x - pitch / 2, head, SchoolBand, side, true, settings.seed, .53f);
                        if (floor == 0 && side < 0 && endOffset == 0 &&
                            i >= settings.FirstEntranceBay && i < settings.FirstEntranceBay + SchoolEntranceBays)
                            continue;
                        if (blank)
                        {
                            Box(materials.panel, x, y, z, pitch, head - bottom, .36f);
                            continue;
                        }
                        float offset = (OpeningWidth + pier) / 2;
                        Box(materials.panel, x - offset, y, z, pier, head - bottom, .36f);
                        Box(materials.panel, x + offset, y, z, pier, head - bottom, .36f);
                        Box(materials.schoolInsert, x, bottom + InsertHeight / 2, side * 5.30f,
                            OpeningWidth, InsertHeight, .32f);
                        SchoolWindow(x, bottom + InsertHeight, side, lit[window++]);
                    }
                }
                joint.Seal(-span / 2, SchoolHeight - SchoolBand, span, side, false, settings.seed, .53f);
                Box(materials.panel, 0, SchoolHeight - SchoolBand / 2, z, span, SchoolBand, .36f);
                for (int i = 1; i < bays; i += 2)
                    joint.Seal(i * pitch - span / 2, SchoolHeight - SchoolBand, SchoolBand, side, true, settings.seed, .53f);
            }
        }

        void SchoolWindow(float x, float sill, int side, bool occupied)
        {
            float y = sill + OpeningHeight / 2;
            int tone = interiors.Next(WorkshopMaterials.ToneCount);
            var on = materials.roomLights[tone];
            roomGroup = null;
            var room = lighting?.Add(on, materials.window, out roomGroup);
            Frame(x, y, side * 5.22f, OpeningWidth, OpeningHeight, materials.WhiteFrame(details.Next(5)),
                occupied ? on : materials.window, side, 1);
            WindowSill(x, sill, OpeningWidth, side);

            // Vertical blinds behind both panes, with a different opening and angle per room.
            int fabric = interiors.Next(materials.unlitFabric.Length);
            var dark = materials.blinds[fabric];
            var light = materials.backlitFabric[fabric];
            if (room != null)
            {
                room.darkCloth = dark;
                room.litCloth = light;
            }
            var blinds = Part(occupied ? light : dark, room == null ? null : roomGroup + ApartmentLights.CurtainSuffix);
            const int strips = 16;
            float spacing = (OpeningWidth - .09f) / strips;
            float depth = .003f + (float)interiors.NextDouble() * .027f;
            int count = interiors.Next(4) == 0 ? interiors.Next(3, 13) : strips;
            for (int i = 0; i < count; i++)
            {
                var a = new Vector3(x + side * (i - strips / 2) * spacing, sill + .04f, side * (5.248f + depth));
                var b = a + new Vector3(side * (spacing - .0025f), 0, -side * depth);
                var up = Vector3.up * (OpeningHeight - .08f);
                blinds.Face(a, b, b + up, a + up);
            }
        }
    }
}
