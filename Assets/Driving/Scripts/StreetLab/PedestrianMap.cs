using System.Collections.Generic;
using UnityEngine;

namespace Driving.Streets
{
    internal sealed class PedestrianMap
    {
        internal const float Step = .5f;
        internal static Vector2Int Cell(Vector2 p) => Vector2Int.RoundToInt(p / Step);
        internal static Vector2 Point(Vector2Int cell) => (Vector2)cell * Step;
        readonly HashSet<Vector2Int> cells = new();
        const float BlockSize = 32f;
        readonly Dictionary<Vector2Int, List<Vector2>> startsByBlock = new();
        readonly List<Vector2> lane = new();
        readonly List<Vector2Int> frontier = new();
        // Only nodes strictly inside the search radius expand. Their neighbours
        // fit in this fixed window, including the outermost ring. Store the
        // parent's frontier index + 1 so zero means unvisited.
        const int Radius = 80, Side = 2 * Radius + 1;
        readonly ushort[] parent = new ushort[Side * Side];

        static int Slot(Vector2Int p, Vector2Int start)
            => (p.y - start.y + Radius) * Side + (p.x - start.x + Radius);

        static Vector2Int Block(Vector2 point) => Vector2Int.FloorToInt(point / BlockSize);

        internal void Add(List<Vector2Int> tile)
        {
            foreach (var cell in tile)
            {
                if (!cells.Add(cell)) continue; // Tile edges overlap.
                var point = Point(cell);
                var block = Block(point);
                if (!startsByBlock.TryGetValue(block, out var starts))
                    startsByBlock.Add(block, starts = new List<Vector2>());
                starts.Add(point);
            }
        }
        internal bool Contains(Vector2 p) => cells.Contains(Cell(p));

        // A shove or a fall may leave a walker outside the baked grid.
        // Return a destination only. WalkingRoute still checks the way back.
        internal bool NearestPavement(Vector2 position, out Vector2 point)
        {
            var centre = Cell(position);
            const int range = 12;
            float best = range * Step * range * Step;
            point = default;
            bool found = false;
            for (int x = -range; x <= range; x++)
            for (int y = -range; y <= range; y++)
            {
                var cell = centre + new Vector2Int(x, y);
                float distance = (Point(cell) - position).sqrMagnitude;
                if (distance > best || !cells.Contains(cell)) continue;
                best = distance;
                point = Point(cell);
                found = true;
            }
            return found;
        }

        internal void Nearby(Vector2 centre, List<Vector2> starts)
        {
            const float radius = 90f;
            starts.Clear();
            var first = Block(centre - Vector2.one * radius);
            var last = Block(centre + Vector2.one * radius);
            for (int x = first.x; x <= last.x; x++)
            for (int y = first.y; y <= last.y; y++)
            {
                if (!startsByBlock.TryGetValue(new Vector2Int(x, y), out var points)) continue;
                foreach (var point in points)
                {
                    float distance = (point - centre).sqrMagnitude;
                    if (distance >= 10 * 10 && distance <= radius * radius) starts.Add(point);
                }
            }
        }

        // A bounded breadth-first search picks only reachable destinations.
        // Store the path backwards so consuming the next corner is O(1).
        internal bool Route(Vector2 position, List<Vector2> path, Vector2 heading = default)
        {
            path.Clear();
            var start = Cell(position);
            if (!cells.Contains(start)) return false;
            frontier.Clear();
            System.Array.Clear(parent, 0, parent.Length);
            frontier.Add(start);
            parent[Slot(start, start)] = 1;
            int trips = 0, onward = 0;
            var continuation = start;
            var goal = start;
            int farthest = 0;
            for (int i = 0; i < frontier.Count && i < 1600; i++)
            {
                var p = frontier[i];
                int distance = (p - start).sqrMagnitude;
                if (distance > farthest && trips == 0)
                {
                    farthest = distance;
                    goal = p;
                }
                if (distance >= 12 * 12)
                {
                    if (Random.Range(0, ++trips) == 0) goal = p;
                    // Continue down the street when possible. A dead end still permits a return trip.
                    if (Vector2.Dot(Point(p - start).normalized, heading) > .25f &&
                        Random.Range(0, ++onward) == 0) continuation = p;
                }
                if (distance >= Radius * Radius) continue;
                for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                {
                    var q = p + new Vector2Int(x, y);
                    int slot = Slot(q, start);
                    if (parent[slot] != 0 || !cells.Contains(q)) continue;
                    if (x != 0 && y != 0 && !cells.Contains(new(p.x, q.y)) && !cells.Contains(new(q.x, p.y))) continue;
                    parent[slot] = (ushort)(i + 1);
                    frontier.Add(q);
                }
            }
            // Short disconnected paths still allow a walk to the far end.
            if (trips == 0 && farthest < 4 * 4) return false;
            if (onward > 0) goal = continuation;
            for (var p = goal; p != start; p = frontier[parent[Slot(p, start)] - 1]) path.Add(Point(p));
            KeepRight(position, path);
            return true;
        }

        // Derive the walking lane from both edges, independent of which edge
        // the shortest path happened to follow. Opposite trips get opposite lanes.
        internal void KeepRight(Vector2 start, List<Vector2> path)
        {
            lane.Clear();
            for (int i = 0; i < path.Count; i++)
            {
                var before = i + 4 < path.Count ? path[i + 4] : start;
                var forward = (path[Mathf.Max(0, i - 4)] - before).normalized;
                var right = new Vector2(forward.y, -forward.x);
                float leftRoom = Room(path[i], -right), rightRoom = Room(path[i], right);
                float offset = (rightRoom - leftRoom) * .5f + Mathf.Min(.48f, (leftRoom + rightRoom) * .4f);
                var target = path[i] + right * offset;
                lane.Add(Clear(path[i], target) ? target : path[i]);
            }
            path.Clear();
            path.AddRange(lane);
        }

        float Room(Vector2 p, Vector2 direction)
        {
            float room = 0;
            while (room < 2.5f && Contains(p + direction * (room + .1f))) room += .1f;
            return Mathf.Max(0, room - .15f);
        }

        internal bool Clear(Vector2 a, Vector2 b)
        {
            int count = Mathf.CeilToInt(Vector2.Distance(a, b) / (Step * .4f));
            for (int i = 1; i <= count; i++)
                if (!Contains(Vector2.Lerp(a, b, (float)i / count))) return false;
            return true;
        }
    }
}
