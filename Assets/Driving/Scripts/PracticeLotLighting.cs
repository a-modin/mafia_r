using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    internal static class PracticeLotLighting
    {
        const float Spacing = 30f, Setback = 1f, EntranceClearance = 10f;

        internal static void Install(WorldAtmosphere world)
        {
            var template = world.transform.Find("Street light");
            if (!template || world.transform.Find("Practice lot perimeter lights")) return;

            var lot = SnowRoadNetwork.PracticeLot;
            var perimeter = new GameObject("Practice lot perimeter lights").transform;
            perimeter.SetParent(world.transform, false);
            var lights = new List<Light>(world.streetLights);
            var bulbs = new List<Renderer>(world.streetBulbs);
            var inside = new Queue<Transform>();
            foreach (var light in lights)
            {
                if (!light) continue;
                var post = light.transform.parent;
                if (post && post.parent == world.transform && post.name == "Street light" &&
                    lot.Contains(new Vector2(post.position.x, post.position.z)))
                    inside.Enqueue(post);
            }

            void Place(Transform parent, float x, float z, Vector3 inward)
            {
                Transform post;
                if (parent == perimeter && inside.Count > 0)
                {
                    post = inside.Dequeue();
                    post.SetParent(parent, false);
                }
                else
                {
                    post = Object.Instantiate(template, parent, false);
                    var lamp = post.Find("Warm lamp");
                    lights.Add(lamp.GetComponent<Light>());
                    bulbs.Add(lamp.GetComponent<Renderer>());
                }
                post.name = "Perimeter street light";
                post.SetPositionAndRotation(new Vector3(x, 0f, z),
                    Quaternion.LookRotation(Vector3.Cross(inward, Vector3.up)));
                if (!post.TryGetComponent<BoxCollider>(out var pole))
                {
                    pole = post.gameObject.AddComponent<BoxCollider>();
                    pole.center = Vector3.up * 3.3f;
                    pole.size = new Vector3(.2f, 6.6f, .2f);
                }
            }

            int columns = Mathf.CeilToInt(lot.width / Spacing);
            for (int i = 0; i < columns; i++)
            {
                float x = Mathf.Lerp(lot.xMin, lot.xMax, (i + .5f) / columns);
                float offset = x - SnowRoadNetwork.PracticeLotEntrance.x;
                float northX = Mathf.Abs(offset) < EntranceClearance
                    ? SnowRoadNetwork.PracticeLotEntrance.x + Mathf.Sign(offset) * EntranceClearance : x;
                Place(perimeter, northX, lot.yMax + Setback, Vector3.back);
                Place(perimeter, x, lot.yMin - Setback, Vector3.forward);
            }

            int rows = Mathf.CeilToInt(lot.height / Spacing);
            for (int i = 0; i < rows; i++)
            {
                float z = Mathf.Lerp(lot.yMin, lot.yMax, (i + .5f) / rows);
                Place(perimeter, lot.xMin - Setback, z, Vector3.right);
                Place(perimeter, lot.xMax + Setback, z, Vector3.left);
            }
            var ring = new GameObject("Ring road lights").transform;
            ring.SetParent(world.transform, false);
            RingRoad.PlaceLights((p, inward) => Place(ring, p.x, p.y, inward));
            world.streetLights = lights.ToArray();
            world.streetBulbs = bulbs.ToArray();
        }
    }
}
