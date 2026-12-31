using UnityEngine;
using static Driving.KhrushchevkaWorkshop;

namespace Driving
{
    internal sealed partial class KhrushchevkaWorkshopModel
    {
        const int SchoolSteps = 6;
        const float LandingZ = -9.32f, DoorZ = -7.55f, PorchWidth = 5.6f;
        const float CanopyWidth = 6f, CanopyFront = -9.74f, CanopyBottom = SchoolBase + SchoolStorey - SchoolBand;
        const float LeafWidth = .84f, LeafHeight = 2.12f;
        float SchoolEntryX => settings.SchoolEntryX;

        // The sixth tread is flush with the landing. Both use the same bounds for walking and rendering.
        Bounds SchoolStep(int i)
        {
            const float run = .32f;
            float height = SchoolBase * (i + 1) / SchoolSteps;
            return new Bounds(new Vector3(SchoolEntryX, height / 2, LandingZ - (SchoolSteps - i - .5f) * run),
                new Vector3(PorchWidth, height, run));
        }

        Bounds Landing => new(new Vector3(SchoolEntryX, SchoolBase / 2, (LandingZ - Depth / 2) / 2),
            new Vector3(PorchWidth, SchoolBase, -Depth / 2 - LandingZ));
        Bounds Hood => new(new Vector3(SchoolEntryX, CanopyBottom + .21f, (CanopyFront - Depth / 2) / 2),
            new Vector3(CanopyWidth, .42f, -Depth / 2 - CanopyFront));

        void SchoolPorch()
        {
            float x = SchoolEntryX;
            var landing = Landing;
            var footprint = landing;
            footprint.Encapsulate(SchoolStep(0));
            PorchSlab(landing, footprint, true);
            for (int i = 0; i < SchoolSteps; i++)
            {
                var step = SchoolStep(i);
                PorchSlab(step, footprint, false);
                // One continuous layer across the flush top step and landing, up to the vestibule.
                float back = i == SchoolSteps - 1 ? DoorZ - .18f : step.max.z;
                PorchSnow(step, back);
            }
            shadow?.Box(landing.center, landing.size, Quaternion.identity);
            SchoolVestibule(x);
            SchoolCanopy(x);
        }

        void PorchSlab(Bounds slab, Bounds footprint, bool landing)
        {
            var sides = Part(materials.schoolInsert, landing ? "Основание крыльца" : "Подступёнки школы");
            var across = Vector3.right * slab.extents.x;
            var up = Vector3.up * slab.extents.y;
            var along = Vector3.forward * slab.extents.z;
            sides.Quad(slab.center + across, up, along);
            sides.Quad(slab.center - across, up, -along);
            if (!landing)
            {
                var halfRise = Vector3.up * (SchoolBase / SchoolSteps / 2);
                sides.Quad(slab.center + up - halfRise - along, across, -halfRise);
            }
            Part(materials.schoolTread, landing ? "Площадка школы" : "Ступени школы").TopSurface(slab, footprint);
        }

        void PorchSnow(Bounds step, float back)
        {
            var snow = Part(materials.snow, "Снег");
            var offset = materials.snow.GetVector("_WeatherOffset");
            const float spacing = .065f;
            int columns = Mathf.CeilToInt(step.size.x / spacing);
            int rows = Mathf.CeilToInt((back - step.min.z) / spacing);
            int first = snow.VertexCount;
            for (int row = 0; row <= rows; row++)
            for (int col = 0; col <= columns; col++)
            {
                float x = Mathf.Lerp(step.min.x, step.max.x, (float)col / columns);
                float z = Mathf.Lerp(step.min.z, back, (float)row / rows);
                float grain = Mathf.PerlinNoise(offset.x + x * 3.8f, offset.y + z * 4.7f);
                float side = Mathf.Abs(x - step.center.x);
                float edge = Mathf.Min(step.extents.x - side, z - step.min.z);
                float rim = Mathf.SmoothStep(0, 1, edge / .085f);
                // Foot traffic compacts the middle. Under the canopy the layer fades into bare stone.
                float traffic = 1 - Mathf.SmoothStep(0, 1, (side - 1f) / 1.5f);
                float shelter = Mathf.SmoothStep(0, 1, (z - CanopyFront) / (DoorZ - CanopyFront));
                float depth = (.021f + .021f * grain) * (1 - .63f * traffic) * rim;
                float loss = shelter * (.043f - .023f * grain) + .004f * traffic * (1 - grain);
                var point = new Vector3(x, step.max.y - loss, z);
                snow.SnowVertex(point, depth, .042f, false, true, false);
                if (row > 0 && col > 0)
                    snow.SnowCell(first + row * (columns + 1) + col, columns + 1);
            }
        }

        void SchoolVestibule(float x)
        {
            const string trim = "Переплёты тамбура";
            const float height = CanopyBottom - SchoolBase, head = SchoolBase + LeafHeight + .05f;
            const float sideDepth = -Depth / 2 - DoorZ;
            float y = SchoolBase + height / 2;
            var frame = materials.WhiteFrame(2);
            var glass = materials.balconyGlass;

            // Recessed inner doors at the original wall line, seen through the outer glazing.
            Box(materials.recess, x, y, -5.18f, 2 * SchoolPitch, height, .08f);
            for (int i = 0; i < 4; i++)
            {
                float u = x + (i - 1.5f) * .86f;
                Box(materials.iron, u, SchoolBase + 1.06f, -5.26f, .83f, 2.12f, .05f);
                Box(materials.window, u, SchoolBase + 1.42f, -5.30f, .64f, 1.05f, .025f);
                Box(materials.zinc, u + (i % 2 == 0 ? .31f : -.31f), SchoolBase + 1.05f, -5.34f, .025f, .26f, .06f);
            }
            foreach (int side in new[] { -1, 1 })
            {
                float pier = x + side * 2.39f, edge = x + side * 2.48f;
                Box(materials.panel, pier, y, DoorZ, .30f, height, .34f, "Пилоны входа");
                for (int k = 1; k < 28; k++)
                    Box(materials.concrete, pier, SchoolBase + k * height / 28, DoorZ, .31f, .012f, .35f, "Швы пилонов");
                Box(materials.panel, x + side * 2.55f, y, -5.34f, .18f, height, .32f, "Пилоны входа");
                Box(frame, x + side * 1.78f, y, DoorZ, .084f, height, .12f, trim);
                Box(frame, x + side * 2.03f, SchoolBase + .43f, DoorZ, .43f, .86f, .07f, trim);
                GlassQuad(glass, trim, x + side * 2.03f - .22f, x + side * 2.03f + .22f,
                    SchoolBase + .86f, CanopyBottom, DoorZ, -1);

                // Three glazed lights on each return and solid lower panels.
                float middle = DoorZ + sideDepth / 2;
                Box(frame, edge, SchoolBase + .43f, middle, .074f, .86f, sideDepth, trim);
                foreach (float rail in new[] { SchoolBase + .86f, head, CanopyBottom - .05f })
                    Box(frame, edge, rail, middle, .11f, .082f, sideDepth, trim);
                for (int i = 0; i < 3; i++)
                {
                    float z = DoorZ + i * sideDepth / 3;
                    if (i > 0) Box(frame, edge, y, z, .115f, height, .066f, trim);
                    var a = new Vector3(edge, SchoolBase + .86f, z);
                    var b = a + Vector3.back * (sideDepth / 3);
                    var up = Vector3.up * (height - .86f);
                    Part(glass, trim).Decal(a, b, b + up, a + up, -side);
                }
            }

            Box(frame, x, head, DoorZ, 4.5f, .12f, .14f, trim);
            Box(frame, x, CanopyBottom - .05f, DoorZ, 4.5f, .10f, .14f, trim);
            Box(frame, x, y, DoorZ, .09f, height, .14f, trim);
            Box(materials.zinc, x, SchoolBase + .013f, DoorZ, 3.56f, .026f, .18f);
            for (int i = 0; i < 4; i++)
            {
                float u = LeafX(i);
                GlassQuad(glass, trim, u - .44f, u + .44f, head, CanopyBottom, DoorZ, -1);
                if (i % 2 == 0)
                    Box(frame, u + .42f, (head + CanopyBottom) / 2, DoorZ, .064f, CanopyBottom - head, .12f, trim);
                SteelLeaf(i, u);
            }
        }

        float LeafX(int i) => SchoolEntryX + (i < 2 ? -.89f : .89f) + HingeSide(i) * LeafWidth / 2;
        static int HingeSide(int i) => i % 2 == 0 ? -1 : 1;
        static string LeafName(int i) => $"Створка школы {i + 1}";

        void SteelLeaf(int i, float x)
        {
            string name = LeafName(i);
            const float bottom = SchoolBase + .03f;
            const float rail = .095f, paneBase = .85f;
            int hand = HingeSide(i);
            var metal = Part(materials.entranceDoor, name);
            void Plate(float u, float v, float w, float h)
            {
                // Use the worn enamel pattern in local door coordinates.
                metal.Panel(new Vector3(u, bottom + v, DoorZ), new Vector3(w, h, .065f), 2);
            }
            Plate(x, paneBase / 2, LeafWidth - .01f, paneBase);
            Plate(x, LeafHeight - rail / 2, LeafWidth - .01f, rail);
            float paneHeight = LeafHeight - rail - paneBase;
            for (int side = -1; side <= 1; side += 2)
                Plate(x + side * (LeafWidth - rail - .01f) / 2, paneBase + paneHeight / 2, rail, paneHeight);
            GlassQuad(materials.balconyGlass, name + " · стекло", x - .33f, x + .33f,
                bottom + paneBase, bottom + LeafHeight - rail, DoorZ, -1);
            string hardware = name + " · фурнитура";
            Box(materials.zinc, x, bottom + .095f, DoorZ - .037f, .78f, .155f, .009f, hardware);
            float grip = x - hand * .37f;
            Part(materials.zinc, hardware).RoundBar(new[] {
                new Vector3(grip, bottom + .88f, DoorZ - .03f), new Vector3(grip, bottom + .88f, DoorZ - .122f),
                new Vector3(grip, bottom + 1.22f, DoorZ - .122f), new Vector3(grip, bottom + 1.22f, DoorZ - .03f) }, .018f);
            for (int j = 0; j < 3; j++)
                Part(materials.zinc, hardware).Cylinder(x + hand * .415f, bottom + .24f + j * .82f, DoorZ - .038f, .021f, .135f);
        }

        void SchoolCanopy(float x)
        {
            const string canopy = "Козырёк школы";
            var hood = Hood;
            float y = hood.center.y, z = hood.center.z, depth = hood.size.z;
            Box(materials.canopyConcrete, x, y, z, CanopyWidth, hood.size.y, depth, canopy);
            Box(materials.felt, x, hood.max.y + .015f, z, CanopyWidth, .03f, depth);
            shadow?.Box(hood.center, hood.size, Quaternion.identity);
            SnowCap(x, hood.max.y + .03f, z, CanopyWidth + .06f, depth + .06f, .18f, canopy: true);
            for (int side = -1; side <= 1; side += 2)
            {
                Box(materials.zinc, x, y + side * .208f, z, CanopyWidth + .10f, .047f, depth + .10f, canopy);
                Box(materials.entranceLamp, x + side * .93f, CanopyBottom - .03f, DoorZ - .73f,
                    .89f, .06f, .15f, "Светильники крыльца");
            }
            var paint = materials.WhiteFrame(2);
            for (int i = -29; i <= 29; i++)
                Box(paint, x + i * .1f, y, CanopyFront - .012f, .082f, .38f, .028f, canopy);
            for (int side = -1; side <= 1; side += 2)
            for (int i = 0; i < 42; i++)
                Box(paint, x + side * (CanopyWidth / 2 + .012f), y, CanopyFront + .05f + i * .1f, .028f, .38f, .082f, canopy);

            // Raised Cyrillic lettering on a small enamel plaque.
            Box(materials.schoolPlaque, x, y, CanopyFront - .055f, 1.05f, .44f, .045f, "Вывеска школы");
            void Stroke(float u, float v, float a, float b)
            {
                var delta = new Vector2(a - u, b - v);
                Part(materials.ivory, "ШКОЛА").Box(new Vector3(x + (u+a)/2, y + (v+b)/2, CanopyFront - .083f),
                    new Vector3(delta.magnitude + .014f, .022f, .009f), Quaternion.Euler(0,0,Mathf.Atan2(delta.y,delta.x)*Mathf.Rad2Deg));
            }
            foreach (float u in new[] { -.42f, -.35f, -.28f, -.215f, -.054f, .054f })
                Stroke(u, -.09f, u, .09f);
            Stroke(-.42f,-.09f,-.28f,-.09f);
            Stroke(-.215f,0,-.11f,.09f); Stroke(-.215f,0,-.11f,-.09f);
            Stroke(-.054f,-.09f,.054f,-.09f); Stroke(-.054f,.09f,.054f,.09f);
            Stroke(.109f,-.09f,.148f,.09f); Stroke(.148f,.09f,.223f,.09f); Stroke(.223f,.09f,.223f,-.09f);
            Stroke(.28f,-.09f,.35f,.09f); Stroke(.35f,.09f,.42f,-.09f); Stroke(.31f,-.02f,.39f,-.02f);
        }

        void AssembleSchoolPorch(GameObject root)
        {
            void Solid(Bounds bounds)
            {
                var hit = root.AddComponent<BoxCollider>();
                hit.center = bounds.center;
                hit.size = bounds.size;
            }
            var fixture = new GameObject("Свет над входом в школу");
            fixture.transform.SetParent(root.transform, false);
            fixture.transform.localPosition = new Vector3(SchoolEntryX, CanopyBottom - .1f, DoorZ - .8f);
            fixture.transform.localRotation = Quaternion.Euler(90f, 0, 0);
            var light = fixture.AddComponent<Light>();
            light.type = LightType.Spot;
            light.spotAngle = 122;
            light.innerSpotAngle = 85;
            light.range = 5.6f;
            light.color = new Color(1f, .87f, .7f);
            light.renderMode = LightRenderMode.ForcePixel;
            var bulbs = root.transform.Find("Светильники крыльца").GetComponent<MeshRenderer>();
            fixture.AddComponent<EntranceLamp>().Configure(light, bulbs, new System.Random(settings.seed ^ 0x5D91AD), settings.night);

            Solid(Landing);
            Solid(Hood);
            for (int i = 0; i < SchoolSteps; i++) Solid(SchoolStep(i));
            float height = CanopyBottom - SchoolBase;
            for (int side = -1; side <= 1; side += 2)
            {
                Solid(new Bounds(new Vector3(SchoolEntryX + side * 2.45f, SchoolBase + height / 2, (DoorZ - 5.5f) / 2),
                    new Vector3(.20f, height, -5.5f - DoorZ)));
                Solid(new Bounds(new Vector3(SchoolEntryX + side * 2.14f, SchoolBase + height / 2, DoorZ),
                    new Vector3(.78f, height, .25f)));
            }
            Solid(new Bounds(new Vector3(SchoolEntryX, CanopyBottom - .43f, DoorZ), new Vector3(3.54f, .86f, .14f)));
            for (int i = 0; i < 4; i++)
            {
                string name = LeafName(i);
                var hinge = new GameObject("Петли · " + name).transform;
                hinge.SetParent(root.transform, false);
                float offset = HingeSide(i) * LeafWidth / 2;
                hinge.localPosition = new Vector3(LeafX(i) + offset, SchoolBase, DoorZ - .035f);
                foreach (string part in new[] { name, name + " · стекло", name + " · фурнитура" })
                    root.transform.Find(part).SetParent(hinge, true);
                var hit = hinge.gameObject.AddComponent<BoxCollider>();
                hit.center = new Vector3(-offset, .03f + LeafHeight / 2, .035f);
                hit.size = new Vector3(LeafWidth, LeafHeight, .07f);
                hinge.gameObject.AddComponent<EntranceDoor>().SetThresholdOffset(-offset);
            }
        }
    }
}
