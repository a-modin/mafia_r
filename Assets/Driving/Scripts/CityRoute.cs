using System.Collections.Generic;
using Driving.Streets;
using UnityEngine;

namespace Driving
{
    // One routing cell per 2x2 atlas pixels. Keep a blocked border for neighbour lookups.
    internal sealed class CityRoute
    {
        const int Size = CityAtlas.Raster.Size / 2;
        const float Scale = Size / (2f * StreetPlan.Limit);
        readonly byte[] clearance = new byte[Size*Size];
        readonly List<int> roads = new();
        static readonly int[] Steps = { -1, 1, -Size, Size, -Size-1, -Size+1, Size-1, Size+1 };
        int[] cost, next;
        int goal = -1;
        Vector2 destination;
        float metresFromEntry;
        readonly List<Vector2> path = new();
        static Vector2 World(Vector2 point) => (point-Grid(Vector2.zero)) / Scale;
        internal Vector2 Entry => World(path[0]);
        internal Vector2 Exit => World(path[^1]);
        internal Texture2D Overlay { get; private set; }

        public CityRoute(CityAtlas.Raster atlas)
        {
            for (int y = 1; y < Size-1; y++)
            for (int x = 1; x < Size-1; x++)
            {
                int pixel = 2*y*CityAtlas.Raster.Size + 2*x;
                if (!atlas.Drivable(pixel) || !atlas.Drivable(pixel+1) ||
                    !atlas.Drivable(pixel+CityAtlas.Raster.Size) || !atlas.Drivable(pixel+CityAtlas.Raster.Size+1)) continue;
                int cell = y*Size+x;
                roads.Add(cell);
                clearance[cell] = (byte)System.Math.Min(255, 1 + System.Math.Min(clearance[cell-1], clearance[cell-Size]));
            }
            for (int i = roads.Count-1; i >= 0; i--)
            {
                int c = roads[i];
                clearance[c] = (byte)System.Math.Min(clearance[c], 1 + System.Math.Min(clearance[c+1], clearance[c+Size]));
            }
        }

        static Vector2 Grid(Vector2 world) => world * Scale + Vector2.one * ((Size-1)*.5f);
        static Vector2 Point(int c) => new(c%Size, c/Size);

        int Nearest(Vector2 world)
        {
            var p = Grid(world);
            int x = Mathf.Clamp(Mathf.RoundToInt(p.x),0,Size-1), y = Mathf.Clamp(Mathf.RoundToInt(p.y),0,Size-1);
            if (clearance[y*Size+x] > 0) return y*Size+x;
            float best = float.MaxValue;
            int result = -1;
            foreach (int c in roads)
            {
                float d = (Point(c)-p).sqrMagnitude;
                if (d >= best) continue;
                best = d;
                result = c;
            }
            return result;
        }

        // Reverse Dijkstra. Small integer edge costs allow a circular queue of buckets.
        // Moving or missing a turn only requires following the cached successors.
        void Build(int target)
        {
            goal = target;
            cost ??= new int[Size*Size];
            next ??= new int[Size*Size];
            System.Array.Fill(cost, int.MaxValue);
            const int count = 32; // largest step is 14 + 12
            var buckets = new Queue<int>[count];
            for (int i = 0; i < count; i++) buckets[i] = new Queue<int>();
            cost[target] = 0;
            buckets[0].Enqueue(target);
            int pending = 1;
            for (int distance = 0; pending > 0; distance++)
            {
                var queue = buckets[distance % count];
                while (queue.Count > 0)
                {
                    int c = queue.Dequeue();
                    pending--;
                    if (cost[c] != distance) continue;
                    foreach (int step in Steps)
                    {
                        int n = c+step;
                        if (clearance[n] == 0) continue;
                        bool diagonal = System.Math.Abs(step) > 1 && System.Math.Abs(step) != Size;
                        if (diagonal)
                        {
                            int side = n%Size - c%Size;
                            if (clearance[c+side] == 0 || clearance[n-side] == 0) continue;
                        }
                        int value = distance + (diagonal ? 14 : 10) + 12 / clearance[n];
                        if (value >= cost[n]) continue;
                        cost[n] = value;
                        next[n] = c;
                        buckets[value % count].Enqueue(n);
                        pending++;
                    }
                }
            }
        }

        internal bool Trace(Vector2 start, Vector2 end)
        {
            path.Clear();
            int target = Nearest(end);
            if (target < 0) return false;
            if (goal != target) Build(target);
            int c = Nearest(start);
            if (cost[c] == int.MaxValue) return false;
            for (; c != target; c = next[c]) path.Add(Point(c));
            path.Add(Point(target));
            destination = end;
            // Routing costs include a penalty near kerbs. Measure actual geometry instead.
            metresFromEntry = Vector2.Distance(Exit, end);
            for (int i = 1; i < path.Count; i++)
                metresFromEntry += Vector2.Distance(path[i-1],path[i]) / Scale;
            return true;
        }

        internal float RemainingMetres(Vector2 player)
        {
            // The overlay refreshes every three metres. Advance along its first few
            // segments between refreshes, otherwise the distance grows behind the car.
            float remaining = metresFromEntry;
            float best = Vector2.Distance(player,Entry) + remaining;
            for (int i = 1; i < path.Count && i <= 4; i++)
            {
                remaining -= Vector2.Distance(path[i-1],path[i]) / Scale;
                best = Mathf.Min(best,Vector2.Distance(player,World(path[i])) + remaining);
            }
            // Once on the final approach, don't send the player back to the kerb.
            float direct = Vector2.Distance(player,destination);
            return path.Count <= 5 || direct < 3f ? direct : best;
        }

        // Stamp a distance field so zoom and rotation never require a new texture.
        // Cache quarter-cell offsets for the smoothed corners.
        const int Radius = 13, Diameter = Radius*2+1;
        static readonly byte[] Brush = CreateBrush();
        byte[] pixels;

        static byte[] CreateBrush()
        {
            var brush = new byte[16*Diameter*Diameter];
            int i = 0;
            for (int fy = 0; fy < 4; fy++)
            for (int fx = 0; fx < 4; fx++)
            for (int y = -Radius; y <= Radius; y++)
            for (int x = -Radius; x <= Radius; x++)
            {
                float distance = new Vector2(x-fx*.25f,y-fy*.25f).magnitude / Scale;
                brush[i++] = (byte)Mathf.Max(0,255-distance*20);
            }
            return brush;
        }

        internal void Paint()
        {
            if (!Overlay) Overlay = new Texture2D(Size, Size, TextureFormat.R8, false, true)
                { name = "City route", wrapMode = TextureWrapMode.Clamp };
            pixels ??= new byte[Size*Size];
            System.Array.Clear(pixels,0,pixels.Length);
            for (int i = 0; i < path.Count; i++)
            {
                var p = path[i];
                if (i > 0 && i+1 < path.Count) p = (path[i-1]+2*p+path[i+1])*.25f;
                int variant = ((int)(4*p.x) & 3) + 4*((int)(4*p.y) & 3);
                int x0 = (int)p.x-Radius, y0 = (int)p.y-Radius;
                int left = Mathf.Max(0,x0), right = Mathf.Min(Size,x0+Diameter);
                int top = Mathf.Min(Size,y0+Diameter);
                for (int y = Mathf.Max(0,y0); y < top; y++)
                {
                    int j = (variant*Diameter+y-y0)*Diameter + left-x0;
                    for (int x = left; x < right; x++, j++)
                        if (Brush[j] > pixels[y*Size+x]) pixels[y*Size+x] = Brush[j];
                }
            }
            Overlay.SetPixelData(pixels,0);
            Overlay.Apply(false);
        }
    }
}
