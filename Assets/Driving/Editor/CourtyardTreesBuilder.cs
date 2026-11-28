using UnityEditor;
using UnityEngine;
namespace Driving.Editor
{
    public static class CourtyardTreesBuilder
    {
        // Leave the eastern entrance between the apartment blocks clear.
        internal static bool InDriveway(Vector3 position) => position == new Vector3(14f, 0f, 11f);

        // Turn the two southern rows along the back edge of the widened parking area.
        internal static Vector3 TreePosition(Vector3 position)
        {
            if (Mathf.Abs(position.x) == 105 && position.z >= -140 && position.z <= -114)
                return new Vector3(Mathf.Sign(position.x) * (105 + position.z + 140), position.y, -163);
            // Place trunks halfway between entrance paths. Keep the inner rows away from the cross street.
            foreach (var house in CourtyardHouseLayout.Houses)
            {
                if (!house.roadX.HasValue) continue;
                float road = house.roadX.Value;
                if ((position.x - road) * (position.x - house.position.x) >= 0) continue;
                if (Mathf.Abs(position.x - house.position.x) < 6.65f) continue;
                float direction = Mathf.Sign(house.position.x - road);
                for (int entrance = 0; entrance < 4; entrance++)
                {
                    float doorZ = house.position.z - direction * ((1 + entrance * 4 - 7.5f) * 3.5f);
                    if (Mathf.Abs(position.z - doorZ) >= 5f) continue;
                    float side = Mathf.Sign(position.z - doorZ);
                    if (position.x == 14f) side = Mathf.Sign(house.position.z);
                    if (house.position.x < 0 && house.position.z < 0) side = 1f;
                    position.z = doorZ + side * 7f;
                    return position;
                }
            }
            return position;
        }

        public static void Create()
        {
            WinterBirchInstaller.EnsurePrefabs();
            var old=GameObject.Find("Courtyard trees"); if(old) Object.DestroyImmediate(old);
            var group=new GameObject("Courtyard trees").transform;
            for(int i=0;i<102;i++)
            {
                int row=i/2; float x=i%2==0?-11.5f:14f,z=-41+row*13;
                if(i>=14)
                {
                    int n=i-14; int edge=n/22; float along=-140+(n%22)*13;
                    x=edge<2?(edge==0?-105:105):along;
                    z=edge<2?along:(edge==2?-105:105);
                    // Preserve original placements and clearance around street crossings.
                    if(edge<2&&(Mathf.Abs(z-45)<8||Mathf.Abs(z-90)<8||Mathf.Abs(z+90)<8)) continue;
                    if(edge>=2&&(Mathf.Abs(x-90)<8||Mathf.Abs(x+90)<8||Mathf.Abs(x+45)<8)) continue;
                }
                var position = TreePosition(new Vector3(x, 0, z));
                if (InDriveway(position)) continue;
                if (position == new Vector3(3, 0, 105)) position = new Vector3(-3, 0, 113); // Northern ring-road approach.
                float collisionHeight=5.2f+(i%4)*.55f;
                WinterBirchInstaller.CreateInstance(group,i,position,collisionHeight);
            }
        }
    }
}
