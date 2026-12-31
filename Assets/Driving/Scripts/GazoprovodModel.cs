using UnityEngine;
using static Driving.KhrushchevkaWorkshop;

namespace Driving
{
    // I-515-178/9М. The two entrances share the central pair of balcony stacks.
    internal sealed partial class KhrushchevkaWorkshopModel
    {
        const float StepHeight = .66f;
        const float Projection = 1.38f;
        const float GasY = Base + FloorHeight - .22f;
        const string Loggias = "Торцевые лоджии";
        const string Gas = "Газопровод";
        static float NineX(int i) => (i - (NineBays - 1) * .5f) * NineBayWidth;

        // A 64 m facade spans several reflection faces, even when only one end
        // is near the car. Keep the roof separate and cut both sides at a bay.
        bool SplitNine => settings.gazoprovod && settings.placedInWorld && !settings.IsSchool;
        string JointGroup(float x) => SplitNine && x > 0 ? "Межпанельные швы справа" : null;

        GameObject BuildGazoprovod()
        {
            materials.Apply(settings.wear, settings.night, settings.roofWear);
            var glazed = Pick(settings.BalconyCount, settings.glazing, settings.seed ^ 0x4517);
            var barred = Pick(settings.EligibleWindowCount, settings.grilles, settings.seed ^ 0x21933);
            var lit = Pick(settings.ApartmentWindowCount, settings.litWindows, settings.seed ^ 0x52A1);
            int window = 0, grille = 0, balconyIndex = 0;
            if (settings.placedInWorld)
            {
                shadow = Part(materials.recess, "Тень дома");
                shadow.Box(Vector3.up * Eaves * .5f, new Vector3(Length - .5f, Eaves, Depth - .7f), Quaternion.identity);
            }
            Box(materials.recess, 0, Eaves / 2, 0, Length - .5f, Eaves, 10.2f);
            PlinthLayer(materials.redBase, Base / 2, Base, Depth + .06f, .06f);
            foreach (int side in new[] { -1, 1 })
            {
                for (int f = 0; f < NineFloors; f++)
                for (int i = 0; i < NineBays; i++)
                {
                    float x = NineX(i);
                    bool entry = side < 0 && f == 0 && (i == 4 || i == 15);
                    bool balcony = side < 0 && f >= 2 && (i == 9 || i == 10);
                    bool wide = i % 5 == 1 || i % 5 == 2;
                    FacadeBay(x, side, f, false, entry, balcony,
                        !entry && f == 0 && barred[grille++], !entry && lit[window++],
                        NineBayWidth, panes: wide ? 3 : 2);
                    if (entry) NineEntrance(x);
                    if (f == 0)
                    {
                        Box(materials.iron, x, GasY, side * 5.555f, .037f, .044f, .18f);
                        Box(materials.gas, x, GasY, side * 5.62f, .046f, .127f, .127f);
                    }
                    // Condensers hang just below a few sills, clear of the balcony stacks.
                    if (f >= 2 && !balcony && (i * 13 + f * 17 + side * 8) % 43 == 7)
                        Condenser(x, Base + f * FloorHeight + .21f, side);
                    if (balcony)
                    {
                        NineBalcony(x, f, glazed[balconyIndex], balconyIndex);
                        balconyIndex++;
                    }
                    if (f == 0 && !entry)
                        Box(materials.recess, x, .45f, side * 5.54f, .34f, .19f, .03f);
                    if (i % 2 == 0 && f == NineFloors - 1)
                        Box(materials.iron, x, Eaves + .31f, side * 5.595f, .41f, .19f, .035f);
                }
                NineEnd(side);
                VentedBox(side * 7.5f, 2);
                float lift = side * 17.6f;
                Box(materials.concrete, lift, Eaves + .92f, 0, 3.6f, 1.84f, 3);
                Box(materials.zinc, lift, Eaves + 1.89f, 0, 3.75f, .12f, 3.15f);
                Box(materials.iron, lift, Eaves + 1.17f, -1.51f, .76f, .63f, .06f);
                SnowCap(lift, Eaves + 1.95f, 0, 3.76f, 3.16f, .25f);
                Part(materials.gas, Gas).RoundBar(new[] {
                    new Vector3(-Length / 2, GasY, side * 5.62f),
                    new Vector3(Length / 2, GasY, side * 5.62f) }, .052f);
            }
            FlatRoof();
            Icicles();
            return AddNineColliders(Assemble("Газопровод, 9к1 · I-515-178/9М"));
        }

        GameObject AddNineColliders(GameObject root)
        {
            foreach (int side in new[] { -1, 1 })
            {
                var end = root.AddComponent<BoxCollider>();
                end.center = new Vector3(side * (Length + Projection) / 2, Eaves / 2, Depth / 4);
                end.size = new Vector3(Projection, Eaves, Depth / 2);
                for (int i = 0; i < StepCount; i++)
                {
                    var step = root.AddComponent<BoxCollider>();
                    var bounds = StepBounds(EntranceX(side < 0 ? 0 : 1), i);
                    step.center = bounds.center;
                    step.size = bounds.size;
                }
            }
            return root;
        }

        void Condenser(float x, float y, int side)
        {
            const string group = "Кондиционеры";
            Box(materials.apron, x, y, side * 5.72f, .82f, .51f, .32f, group);
            Box(materials.iron, x - .09f, y, side * 5.89f, .54f, .42f, .021f, group);
            for (int j = -5; j <= 5; j++)
                Box(materials.zinc, x - .09f, y + j * .037f, side * 5.91f, .54f, .012f, .02f, group);
            for (int j = -1; j <= 1; j += 2)
                Box(materials.iron, x + .28f * j, y - .27f, side * 5.69f, .043f, .036f, .4f, group);
            SnowCap(x, y + .255f, side * 5.72f, .82f, .32f, .08f);
        }

        const int StepCount = 5;
        static Bounds StepBounds(float x, int i)
        {
            float height = StepHeight * (StepCount - i) / StepCount;
            float depth = i == 0 ? .8f : .32f;
            float z = i == 0 ? -5.70f : -6.10f - (i - .5f) * depth;
            return new Bounds(new Vector3(x, height / 2, z), new Vector3(2.45f, height, depth));
        }

        void NineEntrance(float x)
        {
            for (int i = 0; i < StepCount; i++)
            {
                var bounds = StepBounds(x, i);
                Part(materials.stepConcrete, "Крыльцо").Box(bounds.center, bounds.size, Quaternion.identity);
            }
            foreach (int hand in new[] { -1, 1 })
            {
                Box(materials.portal, x + hand * 1.1f, 1.86f, -5.54f, .72f, 2.42f, .16f);
                float u = x + hand * 1.16f;
                var rail = Part(materials.zinc, "Перила крыльца");
                rail.RoundBar(new[] { new Vector3(u,.52f,-5.95f), new Vector3(u,1.56f,-5.95f),
                    new Vector3(u,1.02f,-7.08f), new Vector3(u,.09f,-7.08f) }, .032f);
            }
            Box(materials.portal, x, 3.17f, -5.53f, 2.92f, .64f, .13f);
            Box(materials.iron, x + 1.11f, 2.04f, -5.64f, .55f, .85f, .06f);
            for (int i = 0; i < 6; i++)
                Box(i % 3 == 0 ? materials.ochre : materials.ivory, x + 1 + .23f * (i % 2),
                    1.8f + .25f * (i / 2), -5.68f, .185f, .215f, .015f);
        }

        void NineBalcony(float x, int floor, bool glazed, int index)
        {
            float y = Base + floor * FloorHeight;
            const float w = NineBayWidth;
            const string group = "Парные балконы";
            Box(materials.concrete, x, y - .07f, -6.03f, w, .15f, 1.12f, group);
            Box(materials.apron, x, y + .5f, -6.55f, w - .03f, .98f, .07f, group);
            Box(materials.zinc, x, y + 1, -6.55f, w, .05f, .10f, group);
            shadow?.Box(new Vector3(x,y+.45f,-6), new Vector3(w,1.2f,1), Quaternion.identity);
            if (floor == NineFloors - 1)
            {
                Box(materials.zinc, x, y + 2.65f, -6.05f, w, .10f, 1.22f);
                SnowCap(x, y + 2.70f, -6.05f, w, 1.22f, .17f);
            }
            var trim = (index / 2) % 3 == 1 ? materials.timber : materials.balconyFrames[index % 3];
            foreach (int hand in new[] { -1, 1 })
            {
                float u = x + hand * (w / 2 - .04f);
                Box(materials.apron, u, y + .5f, -6.01f, .066f, 1, 1.02f, group);
                if (!glazed) continue;
                Box(materials.balconyGlass, u, y + 1.8f, -6.01f, .015f, 1.6f, 1);
                Box(trim, u, y + 1.8f, -6.01f, .06f, 1.6f, .064f);
            }
            if (!glazed)
            {
                SnowCap(x, y + 1.025f, -6.55f, w, .105f, .12f);
                return;
            }
            Box(materials.balconyGlass, x, y + 1.8f, -6.55f, w - .08f, 1.6f, .014f, "Остекление балконов");
            for (int k = 0; k <= 4; k++)
                Box(trim, x + (k - 2) * (w - .08f) / 4, y + 1.80f, -6.55f, .072f, 1.61f, .092f);
            Box(trim, x, y + 2.56f, -6.55f, w, .08f, .092f);
            Box(trim, x, y + 1.06f, -6.55f, w, .08f, .092f);
        }

        // Local +Z points away from the entrances. Only this half projects beyond the end wall.
        void NineEnd(int side)
        {
            const float width = Depth / 2;
            const float mid = width / 2;
            float edge = side * Length / 2;
            float nose = edge + side * Projection;
            float center = (edge + nose) / 2;
            var wall = Part(materials.mosaic, "Глухой торец");
            wall.Box(new Vector3(edge - side * .18f, (Eaves + Base) / 2, 0),
                new Vector3(.36f, Eaves - Base, Depth), Quaternion.identity);
            Box(materials.redBase, center, Base / 2, mid, Projection, Base, width);
            Box(materials.concrete, center, (Base + Eaves) / 2, .07f, Projection, Eaves - Base, .14f, Loggias);
            Box(materials.concrete, center, (Base + Eaves) / 2, width - .07f, Projection, Eaves - Base, .14f, Loggias);
            Box(materials.concrete, center, Eaves + .22f, mid, Projection, .62f, width, Loggias);
            Box(materials.zinc, center, Eaves + .55f, mid, Projection + .08f, .055f, width + .08f);
            SnowCap(center, Eaves + .58f, mid, Projection, width, .15f);
            var ladder = Part(materials.iron, "Пожарные лестницы лоджий");
            for (int f = 0; f < NineFloors; f++)
            {
                float y = Base + FloorHeight * f;
                Box(materials.joint, edge, y, -mid, .039f, .075f, width, JointGroup(edge));
                Box(materials.joint, edge, y + FloorHeight / 2, -mid, .037f, FloorHeight, .075f, JointGroup(edge));
                Box(materials.concrete, center, y - .057f, mid, Projection, .15f, width, Loggias);
                Box(materials.recess, center, y + FloorHeight - .14f, mid, .66f, .025f, .76f);
                for (int k = 0; k < 2; k++)
                    ladder.Cylinder(center, y + FloorHeight / 2, mid + (k - .5f) * .48f, .022f, FloorHeight);
                for (int k = 1; k <= 8; k++)
                    Box(materials.iron, center, y + k * .31f, mid, .034f, .034f, .5f, "Пожарные лестницы лоджий");
                if (f != 0)
                    Box(materials.ochre, nose - side * .065f, y + .55f, mid, .055f, .9f, width - .21f, "Экраны лоджий");
                var rail = f == 0 ? materials.zinc : materials.iron;
                for (int i = 0; i < 5; i++)
                    Box(rail, nose, y + .17f + i * .225f, mid, .05f, .039f, width - .16f, Loggias);
                for (int i = -2; i <= 2; i++)
                    Box(rail, nose, y + .54f, mid + i * 1.28f, .044f, 1.08f, .045f, Loggias);
                SnowCap(nose, y + 1.09f, mid, .07f, width - .18f, .084f);
            }
            float pipe = edge + side * .12f;
            Part(materials.gas, Gas).RoundBar(new[] { new Vector3(edge,GasY,-5.62f),
                new Vector3(pipe,GasY,-5.62f), new Vector3(pipe,GasY,-.12f),
                new Vector3(nose + side * .12f,GasY,-.12f), new Vector3(nose + side * .12f,GasY,5.62f),
                new Vector3(edge,GasY,5.62f) }, .052f);
            Part(materials.gas, Gas).Cylinder(pipe, GasY / 2, -4.46f, .048f, GasY);
            Box(materials.zinc, pipe, .9f, -3.4f, .32f, .94f, .66f);
            float sign = edge + side * .065f;
            Box(materials.iron, edge, 4.12f, -3.95f, .12f, .47f, 2.06f);
            Vector3 Corner(float dy, float dz) => new(sign, 4.12f + dy, -3.95f + side * dz);
            Part(materials.nineAddress, "Газопровод 9к1").Decal(Corner(-.22f,-1), Corner(-.22f,1),
                Corner(.22f,1), Corner(.22f,-1), -1);
        }
    }
}
