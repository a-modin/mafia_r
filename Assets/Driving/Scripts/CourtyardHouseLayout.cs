using UnityEngine;

namespace Driving
{
    internal static class CourtyardHouseLayout
    {
        internal const string PlaygroundName = "Courtyard playground";
        internal const int DefaultHouseCount = 5;
        internal static readonly Vector3 PlaygroundCenter = new(-20, 0, 38);

        internal static Vector3 BenchPosition(float doorX) => new Vector3(doorX + 3.2f, 0, -7.2f);

        internal readonly struct House
        {
            internal readonly Vector3 position;
            internal readonly float yaw;
            internal readonly float? roadX;

            internal House(float x, float z, float yaw, float? roadX = null)
            {
                position = new Vector3(x, 0, z);
                this.yaw = yaw;
                this.roadX = roadX;
            }
        }

        internal static readonly House[] Houses =
        {
            new House(-20, -30, 90),
            new House(23, -26, 90, 5.5f),
            new House(23, 42, 90, 5.5f),
            new House(-125, -55, -90, -90),
            new House(125, 0, 90, 90),
            new House(-125, 120, -90, -90),
            new House(125, -60, 90, 90)
        };
    }
}
