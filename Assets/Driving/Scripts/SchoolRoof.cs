using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    internal sealed partial class KhrushchevkaWorkshopModel
    {
        const float ValleyZ = -.95f, ParapetWidth = .24f;
        const float ExitDoorOffset = .62f;
        float SchoolDeckY => SchoolHeight + .04f;
        float SchoolDeckAt(float z) => SchoolDeckY + Mathf.Abs(z - ValleyZ) * .015f;
        float GuardY => SchoolDeckAt(Depth / 2) + .60f;
        float ParapetCapY => GuardY - .39f;
        Bounds StairHead => new(new Vector3(-Length * .25f, SchoolDeckY + 1.29f, 2.1f),
            new Vector3(3.42f, 2.58f, 4.12f));

        void SchoolRoof()
        {
            // Both fields of roofing felt fall towards the row of internal rainwater outlets.
            var felt = Part(materials.felt, "Кровля школы");
            var laps = Part(materials.recess, null);
            var rolls = new System.Random(settings.seed ^ 0x53F31);
            float half = Length / 2 - ParapetWidth;
            float endZ = Depth / 2 - ParapetWidth;
            for (int side = -1; side <= 1; side += 2)
            {
                float end = side * endZ;
                int strips = Mathf.CeilToInt(Mathf.Abs(end - ValleyZ) / .95f);
                for (int i = 0; i < strips; i++)
                {
                    float a = Mathf.Lerp(ValleyZ, end, (float)i / strips);
                    float b = Mathf.Lerp(ValleyZ, end, (i + 1f) / strips);
                    var start = RoofPoint(0, a);
                    var finish = RoofPoint(0, b);
                    var run = (finish - start) * (.5f * side);
                    var centre = (finish + start) / 2;
                    felt.FeltStrip(centre, run, half, (float)rolls.NextDouble());
                    if (i > 0) laps.Box(start, new Vector3(half * 2, .012f, .032f), Quaternion.identity);
                    // Stagger the short end laps of adjacent rolls.
                    for (float x = -half + 1.7f + 7f * (float)rolls.NextDouble(); x < half - .2f; x += 9.9f)
                        laps.Quad(centre + new Vector3(x, .005f, 0), run, Vector3.right * .012f);
                }
            }
            SnowCap(0, SchoolDeckY, 0, half * 2, endZ * 2, .23f, pitched: true);
            SchoolParapet();
            if (HasSchoolLadder) SchoolFireLadder();
            RoofExit();
            foreach (var shaft in SchoolShafts()) SchoolVent(shaft);
            RoofDuct();
            int drains = Mathf.Max(2, Mathf.CeilToInt(Length / 13f));
            for (int i = 0; i < drains; i++)
            {
                float x = Length * ((i + .5f) / drains - .5f);
                float door = StairHead.center.x + ExitDoorOffset;
                RainOutlet(Mathf.Abs(x - door) < 1.6f ? door - 1.6f : x);
            }
            SoilVent(StairHead.min.x - .73f, 2.96f);
            SoilVent(StairHead.min.x - .73f, 2.48f);
            SoilVent(Length / 2 - 1.1f, -2.42f);
        }

        void SchoolParapet()
        {
            float x = (Length - ParapetWidth) / 2, z = (Depth - ParapetWidth) / 2;
            float cap = ParapetCapY;
            var steel = Part(materials.iron, "Ограждение кровли");
            for (int side = -1; side <= 1; side += 2)
            {
                Run(new Vector3(-x, cap, side * z), new Vector3(x, cap, side * z),
                    Vector3.back * side, Length, ParapetWidth);
                Run(new Vector3(side * x, cap, -z), new Vector3(side * x, cap, z),
                    Vector3.left * side, ParapetWidth, Depth - 2 * ParapetWidth);
            }

            void Run(Vector3 a, Vector3 b, Vector3 inward, float width, float depth)
            {
                var middle = (a + b) / 2;
                float height = cap - SchoolHeight - .042f;
                Box(materials.panel, middle.x, SchoolHeight + height / 2, middle.z,
                    width, height, depth, "Парапет школы");
                float w = width + .06f, d = depth + (depth > width ? -.06f : .06f);
                Box(materials.zinc, middle.x, cap - .021f, middle.z, w, .042f, d);
                SnowCap(middle.x, cap, middle.z, w, d, .065f, canopy: true);
                // The platform bridges the coping. Only the steel rails stop at the opening.
                bool end = depth > width;
                if (end && a.x < 0 && HasSchoolLadder)
                {
                    Rail(a, new Vector3(a.x, cap, LadderZ - LandingHalfWidth), inward, true, false);
                    Rail(new Vector3(a.x, cap, LadderZ + LandingHalfWidth), b, inward, false, true);
                }
                else Rail(a, b, inward, end, end);
            }

            void Rail(Vector3 a, Vector3 b, Vector3 inward, bool skipStart, bool skipEnd)
            {
                var top = Vector3.up * (GuardY - cap);
                var mid = top - Vector3.up * .26f;
                steel.RoundBar(new[] { a + top, b + top }, .021f);
                steel.RoundBar(new[] { a + mid, b + mid }, .014f);
                int count = Mathf.CeilToInt(Vector3.Distance(a, b) / 1.7f);
                for (int k = skipStart ? 1 : 0; k <= (skipEnd ? count - 1 : count); k++)
                {
                    var foot = Vector3.Lerp(a, b, (float)k / count);
                    steel.Box(foot + top / 2, new Vector3(.041f, top.y, .041f), Quaternion.identity);
                    steel.Box(foot, new Vector3(.13f, .028f, .13f), Quaternion.identity);
                    if (k % 3 != 1) continue;
                    var anchor = foot + inward * .42f;
                    anchor.y = SchoolDeckAt(anchor.z);
                    steel.RoundBar(new[] { anchor, foot + top * .85f }, .015f);
                    steel.Box(anchor, new Vector3(.14f, .045f, .14f), Quaternion.identity);
                }
            }
        }

        void RoofExit()
        {
            var head = StairHead;
            float x = head.center.x, z = head.center.z, front = head.min.z, y = head.max.y;
            float width = head.size.x, depth = head.size.z;
            Part(materials.panel, "Выход на крышу").Box(head.center, head.size, Quaternion.identity);
            shadow?.Box(head.center, head.size, Quaternion.identity);
            RoofSkirt(head);
            Box(materials.concrete, x, y + .06f, z, width + .23f, .12f, depth + .23f);
            Box(materials.felt, x, y + .133f, z, width + .21f, .026f, depth + .21f);
            for (int side = -1; side <= 1; side += 2)
            {
                Box(materials.zinc, x, y + .12f, z + side * (depth / 2 + .12f), width + .27f, .077f, .044f);
                Box(materials.zinc, x + side * (width / 2 + .12f), y + .12f, z, .044f, .077f, depth + .2f);
                Box(materials.joint, x + side * (width / 2 + .003f), head.center.y, z, .014f, head.size.y, .023f);
            }
            SnowCap(x, y + .147f, z, width + .25f, depth + .25f, .19f, canopy: true);

            float door = x + ExitDoorOffset, sill = SchoolDeckY + .31f;
            Box(materials.concrete, door, SchoolDeckY + .085f, front - .45f, 1.34f, .17f, .9f);
            Box(materials.concrete, door, sill - .073f, front - .29f, 1.26f, .146f, .58f);
            Box(materials.iron, door, sill + .99f, front - .04f, 1.06f, 2.05f, .105f);
            Part(materials.entranceDoor, "Дверь выхода на крышу").Panel(
                new Vector3(door, sill + .985f, front - .11f), new Vector3(.94f, 1.96f, .055f), 1);
            for (int i = 0; i < 3; i++)
                Part(materials.iron, null).Cylinder(door - .47f, sill + .22f + .76f * i, front - .14f, .023f, .13f);
            Box(materials.iron, door + .36f, sill + .92f, front - .145f, .103f, .24f, .023f);
            Box(materials.zinc, door + .31f, sill + .98f, front - .18f, .17f, .026f, .065f);
            RoofLouvres(x - .83f, sill + 1.51f, front, .75f, -1);
        }

        void RoofSkirt(Bounds body)
        {
            // Turn the felt up against the masonry and protect its edge with folded flashing.
            float x = body.center.x, z = body.center.z;
            Box(materials.felt, x, SchoolDeckY + .127f, z, body.size.x + .08f, .254f, body.size.z + .08f);
            Box(materials.zinc, x, SchoolDeckY + .268f, z, body.size.x + .11f, .042f, body.size.z + .11f);
        }

        IEnumerable<Bounds> SchoolShafts()
        {
            int count = Mathf.Max(2, Mathf.RoundToInt(Length / 8.6f));
            for (int i = 0; i < count; i++)
            {
                float x = Length * ((i + .5f) / count - .5f);
                yield return Shaft(x, -2.74f, i % 2 == 0 ? 1.65f : 2.28f, 1.17f);
            }
            if (Length > 30) yield return Shaft(-Length / 2 + 2.8f, 2.35f, 1.82f, 1.09f);
            yield return Shaft(.09f * Length, DuctZ, 1.24f, 1.22f);
            yield return Shaft(Length / 2 - 2.05f, DuctZ, 1.87f, 1.65f);

            Bounds Shaft(float x, float z, float w, float h) =>
                new(new Vector3(x, SchoolDeckY + h / 2, z), new Vector3(w, h, .87f));
        }

        void SchoolVent(Bounds body)
        {
            float x = body.center.x, y = body.max.y, z = body.center.z, w = body.size.x;
            Part(materials.panel, "Вентшахты школы").Box(body.center, body.size, Quaternion.identity);
            shadow?.Box(body.center, body.size, Quaternion.identity);
            RoofSkirt(body);
            int openings = w > 1.5f ? 2 : 1;
            for (int side = -1; side <= 1; side += 2)
            for (int i = 0; i < openings; i++)
            {
                float span = w / openings;
                RoofLouvres(x - w / 2 + span * (i + .5f), y - .32f,
                    z + side * body.extents.z, span - .17f, side);
            }
            Box(materials.concrete, x, y + .048f, z, w + .19f, .096f, 1.05f);
            Box(materials.zinc, x, y + .104f, z, w + .24f, .04f, 1.11f);
            SnowCap(x, y + .124f, z, w + .24f, 1.11f, .15f, canopy: true);
        }

        void RoofLouvres(float x, float y, float z, float width, int side)
        {
            Box(materials.recess, x, y, z + side * .01f, width, .44f, .024f);
            for (int i = -2; i <= 2; i++)
                Box(materials.zinc, x, y + .08f * i, z + side * .051f, width, .022f, .088f, angle: side * 23);
        }

        const float DuctZ = 2.32f;
        Bounds Duct
        {
            get
            {
                float start = Length * .09f, end = Length / 2 - 2.05f;
                return new Bounds(new Vector3((start + end) / 2, SchoolDeckY + .64f, DuctZ),
                    new Vector3(end - start, .46f, .55f));
            }
        }

        void RoofDuct()
        {
            var duct = Duct;
            Part(materials.zinc, "Воздуховод на кровле").Box(duct.center, duct.size, Quaternion.identity);
            shadow?.Box(duct.center, duct.size, Quaternion.identity);
            int spans = Mathf.CeilToInt(duct.size.x / 1.4f);
            for (int i = 1; i < spans; i++)
            {
                float x = Mathf.Lerp(duct.min.x, duct.max.x, (float)i / spans);
                Box(materials.iron, x, duct.center.y, DuctZ, .04f, .5f, .59f);
                if (i % 2 == 0) continue;
                Box(materials.concrete, x, SchoolDeckY + .13f, DuctZ, .29f, .26f, .81f);
                Box(materials.iron, x, SchoolDeckY + .32f, DuctZ, .085f, .16f, .64f);
            }
            SnowCap(duct.center.x, duct.max.y, DuctZ, duct.size.x, duct.size.z, .115f, canopy: true);
        }

        void SoilVent(float x, float z)
        {
            float y = SchoolDeckAt(z);
            var pipe = Part(materials.iron, "Фановые стояки");
            Part(materials.felt, null).Cylinder(x, y, z, .24f, .064f);
            pipe.Cylinder(x, y + .14f, z, .114f, .27f);
            Part(materials.zinc, null).Cylinder(x, y + .27f, z, .118f, .044f);
            pipe.Cylinder(x, y + .52f, z, .073f, .58f);
            pipe.Cylinder(x, y + .79f, z, .087f, .104f);
            Part(materials.recess, null).Cylinder(x, y + .843f, z, .067f, .006f);
        }

        void RainOutlet(float x)
        {
            float y = SchoolDeckY;
            var grille = Part(materials.iron, "Водосточные воронки");
            Part(materials.felt, null).Cylinder(x, y, ValleyZ, .37f, .028f);
            Part(materials.recess, null).Cylinder(x, y + .019f, ValleyZ, .19f, .015f);
            for (int i = 0; i < 4; i++)
            {
                float angle = i * Mathf.PI / 4;
                var centre = new Vector3(x, y + .023f, ValleyZ);
                var edge = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * .156f;
                var up = Vector3.up * .124f;
                grille.RoundBar(new[] { centre - edge, centre + up - edge * .62f,
                    centre + up + edge * .62f, centre + edge }, .012f);
            }
        }

        void AssembleSchoolRoof(GameObject root)
        {
            void Solid(Bounds bounds)
            {
                var box = root.AddComponent<BoxCollider>();
                box.center = bounds.center;
                box.size = bounds.size;
            }
            Solid(StairHead);
            Solid(Duct);
            foreach (var vent in SchoolShafts()) Solid(vent);
            float height = GuardY - SchoolDeckY, y = SchoolDeckY + height / 2;
            for (int side = -1; side <= 1; side += 2)
            {
                Solid(new Bounds(new Vector3(0, y, side * (Depth - ParapetWidth) / 2),
                    new Vector3(Length, height, ParapetWidth)));
                if (side < 0 && HasSchoolLadder)
                {
                    float end = Depth / 2 - ParapetWidth;
                    EndWall(-end, LadderZ - LandingHalfWidth);
                    EndWall(LadderZ + LandingHalfWidth, end);
                    Solid(LadderLanding);
                    Solid(LadderFrame);
                }
                else EndWall(-Depth / 2 + ParapetWidth, Depth / 2 - ParapetWidth);

                void EndWall(float start, float stop) =>
                    Solid(new Bounds(new Vector3(side * (Length - ParapetWidth) / 2, y, (start + stop) / 2),
                        new Vector3(ParapetWidth, height, stop - start)));
            }
        }
    }
}
