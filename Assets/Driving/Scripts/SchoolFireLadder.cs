using UnityEngine;

namespace Driving
{
    internal sealed partial class KhrushchevkaWorkshopModel
    {
        // Type 1 fire ladder, СНиП 2.01.02-85*, 2.12–2.13. The first bay of the left
        // end wall is blank, and the end-wall rotation maps its local -X to +Z.
        const float LadderZ = SchoolEndSpan * (.5f - .5f / KhrushchevkaWorkshop.SchoolEndBays);
        const float LadderBottom = 2.5f, LadderRadius = .35f, LadderStandOff = .43f;
        const float LandingHalfWidth = .42f, LandingLength = .8f;
        bool HasSchoolLadder => SchoolHeight >= 10;
        float LadderX => -Length / 2 - LadderStandOff;
        Bounds LadderLanding => new(new Vector3(LadderX + LandingLength / 2, ParapetCapY + .04f, LadderZ),
            new Vector3(LandingLength, .08f, LandingHalfWidth * 2));
        Bounds LadderFrame => new(new Vector3(LadderX, (LadderBottom + ParapetCapY) / 2, LadderZ),
            new Vector3(.064f, ParapetCapY - LadderBottom, 2 * LadderRadius + .05f));

        void SchoolFireLadder()
        {
            var steel = Part(materials.iron, "Пожарная лестница");
            var frame = LadderFrame;
            var landing = LadderLanding;
            float x = LadderX, wall = -Length / 2, top = landing.max.y;
            int brackets = Mathf.CeilToInt((frame.size.y - .85f) / 2.8f);
            for (int side = -1; side <= 1; side += 2)
            {
                float z = LadderZ + side * LadderRadius;
                var centre = new Vector3(x, frame.center.y, z);
                var size = new Vector3(frame.size.x, frame.size.y, .046f);
                steel.Box(centre, size, Quaternion.identity);
                shadow?.Box(centre, size, Quaternion.identity);
                for (int i = 0; i <= brackets; i++)
                {
                    float y = Mathf.Lerp(LadderBottom + .27f, ParapetCapY - .58f, (float)i / brackets);
                    steel.Box(new Vector3(wall - .01f, y, z), new Vector3(.03f, .22f, .145f), Quaternion.identity);
                    steel.Box(new Vector3((x + wall) / 2, y, z), new Vector3(LadderStandOff, .055f, .05f), Quaternion.identity);
                    for (int bolt = -1; bolt <= 1; bolt += 2)
                        steel.Box(new Vector3(wall - .033f, y + bolt * .075f, z), Vector3.one * .026f, Quaternion.identity);
                }
                steel.RoundBar(new[] { new Vector3(wall, top - .62f, z), new Vector3(x, top - .08f, z) }, .022f);
            }

            float first = LadderBottom + .07f;
            int steps = Mathf.CeilToInt((top - first) / .30f);
            for (int i = 0; i < steps; i++)
            {
                float y = Mathf.Lerp(first, top, (float)i / steps);
                steel.RoundBar(new[] { new Vector3(x, y, LadderZ - LadderRadius),
                    new Vector3(x, y, LadderZ + LadderRadius) }, .015f);
            }
            LadderCage(steel, top);
            LadderPlatform(landing);
        }

        void LadderCage(Geometry steel, float top)
        {
            const float bottom = 10f, spacing = .7f, reach = .45f;
            float x = LadderX;
            int hoops = Mathf.FloorToInt((top - .1f - bottom) / spacing) + 1;
            Vector3 Arc(float angle, float y) => new(x - reach - LadderRadius * Mathf.Sin(angle), y,
                LadderZ + LadderRadius * Mathf.Cos(angle));

            // Bent flat-steel hoops with three continuous straps down the back.
            const int segments = 12;
            for (int i = 0; i < hoops; i++)
            {
                float y = bottom + i * spacing;
                for (int side = -1; side <= 1; side += 2)
                    steel.Box(new Vector3(x - reach / 2, y, LadderZ + side * LadderRadius),
                        new Vector3(reach, .046f, .015f), Quaternion.identity);
                var a = Arc(0, y);
                for (int j = 1; j <= segments; j++)
                {
                    var b = Arc(Mathf.PI * j / segments, y);
                    steel.Box((a + b) / 2, new Vector3(.015f, .046f, (b - a).magnitude + .002f),
                        Quaternion.LookRotation(b - a));
                    a = b;
                }
            }
            float height = (hoops - 1) * spacing;
            for (int i = 1; i <= 3; i++)
            {
                float angle = Mathf.PI * i / 4;
                steel.Box(Arc(angle, bottom + height / 2), new Vector3(.018f, height, .032f),
                    Quaternion.Euler(0, 90 - i * 45, 0));
            }
        }

        void LadderPlatform(Bounds deck)
        {
            var steel = Part(materials.iron, "Площадка пожарной лестницы");
            shadow?.Box(deck.center, deck.size, Quaternion.identity);
            float top = deck.max.y;
            for (int side = -1; side <= 1; side += 2)
            {
                float z = LadderZ + side * LandingHalfWidth;
                Vector3 Point(float x, float y) => new(x, y, z);
                steel.Box(Point(deck.center.x, deck.center.y), new Vector3(deck.size.x, deck.size.y, .042f), Quaternion.identity);
                steel.Box(new Vector3(deck.center.x + side * (deck.extents.x - .02f), deck.center.y, LadderZ),
                    new Vector3(.04f, deck.size.y, deck.size.z), Quaternion.identity);
                steel.RoundBar(new[] {
                    Point(deck.min.x, top), Point(deck.min.x, top + .62f), Point(deck.min.x + .08f, top + .70f),
                    Point(deck.max.x - .08f, top + .70f), Point(deck.max.x, top + .62f), Point(deck.max.x, top)
                }, .024f);
                steel.RoundBar(new[] { Point(deck.min.x, GuardY), Point(deck.max.x, GuardY) }, .016f);
            }
            // Open grating spans the parapet without closing the path between the handrails.
            for (int i = 1; i < 13; i++)
                steel.Box(new Vector3(deck.min.x + deck.size.x * i / 13, top - .018f, LadderZ),
                    new Vector3(.028f, .036f, deck.size.z), Quaternion.identity);
            for (int i = -2; i <= 2; i++)
                steel.Box(new Vector3(deck.center.x, top - .049f, LadderZ + i * .15f),
                    new Vector3(deck.size.x, .027f, .027f), Quaternion.identity);
            SnowCap(deck.center.x, top, LadderZ, deck.size.x, deck.size.z, .055f, canopy: true);
        }
    }
}
