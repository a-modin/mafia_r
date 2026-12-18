using System.Collections.Generic;
using UnityEngine;

namespace Driving.Streets
{
    internal sealed partial class StreetMesh
    {
        const float OpeningX = .2f, OpeningZ = .305f;
        readonly List<int> uncut = new(), previousFaces = new();
        readonly List<int> polygon = new(8), inside = new(8), outside = new(8);

        // Keep the original road triangles for wheels. Cut the visible asphalt
        // on every intersected tile, including neighbours of the grate owner.
        void CutDrains(StreetSurface surface)
        {
            uncut.Clear();
            foreach (var part in surface.iron)
            {
                if (!part.anchor.grate && !part.anchor.open) continue;
                var local = part.centre - origin;
                const float reach = .42f;
                if (local.x < -reach || local.y < -reach || local.x > Size + reach || local.y > Size + reach) continue;
                var source = uncut.Count == 0 ? uncut : previousFaces;
                source.Clear();
                source.AddRange(triangles);
                triangles.Clear();
                for (int i = 0; i < source.Count; i += 3)
                {
                    int a = source[i], b = source[i+1], c = source[i+2];
                    var p = vertices[a];
                    var q = vertices[b];
                    var r = vertices[c];
                    float x = part.centre.x, z = part.centre.y;
                    if (Mathf.Min(p.x, Mathf.Min(q.x,r.x)) > x+reach || Mathf.Max(p.x, Mathf.Max(q.x,r.x)) < x-reach ||
                        Mathf.Min(p.z, Mathf.Min(q.z,r.z)) > z+reach || Mathf.Max(p.z, Mathf.Max(q.z,r.z)) < z-reach)
                    {
                        Triangle(a,b,c);
                        continue;
                    }
                    polygon.Clear();
                    polygon.Add(a);
                    polygon.Add(b);
                    polygon.Add(c);
                    // The cut runs under the rim, hiding the join on sloping surfaces.
                    if (part.anchor.open)
                    {
                        // An inscribed round cut, hidden under the iron collar.
                        for (int k = 0; k < 12 && polygon.Count > 0; k++)
                        {
                            float angle = k * Mathf.PI / 6;
                            Trim(part.centre, new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)), .334f);
                        }
                        continue;
                    }
                    Trim(part.centre, part.Right, OpeningX+.015f);
                    Trim(part.centre, -part.Right, OpeningX+.015f);
                    Trim(part.centre, part.axis, OpeningZ+.015f);
                    Trim(part.centre, -part.axis, OpeningZ+.015f);
                }
            }
        }

        // Emit the outside half of a convex polygon, keep the inside for
        // the next edge. After four edges only the opening is discarded.
        void Trim(Vector2 centre, Vector2 normal, float limit)
        {
            if (polygon.Count == 0) return;
            inside.Clear();
            outside.Clear();
            float Distance(int i)
            {
                var p = vertices[i];
                return (p.x-centre.x)*normal.x + (p.z-centre.y)*normal.y - limit;
            }
            int a = polygon[^1];
            float da = Distance(a);
            foreach (int b in polygon)
            {
                float db = Distance(b);
                if (da * db < 0)
                {
                    float t = da / (da - db);
                    int mid = vertices.Count;
                    vertices.Add(Vector3.Lerp(vertices[a], vertices[b], t));
                    snow.Add(Vector2.Lerp(snow[a], snow[b], t));
                    colours.Add(Color.Lerp(colours[a], colours[b], t));
                    details.Add(Vector4.Lerp(details[a], details[b], t));
                    inside.Add(mid);
                    outside.Add(mid);
                }
                if (db <= 0) inside.Add(b);
                if (db >= 0) outside.Add(b);
                a = b;
                da = db;
            }
            for (int i = 2; i < outside.Count; i++) Triangle(outside[0], outside[i-1], outside[i]);
            polygon.Clear();
            polygon.AddRange(inside);
        }

        void Drain(StreetIron part, float y)
        {
            int Point(Vector3 local)
            {
                var p = part.centre + part.Right * local.x + part.axis * local.z;
                float level = y + local.y;
                vertices.Add(new Vector3(p.x, level, p.y));
                snow.Add(new Vector2(level,0));
                colours.Add(Color.white * Mathf.Lerp(.055f,1,Mathf.Exp(local.y*31)));
                details.Add(new Vector4(local.x,local.z,1,-3));
                return vertices.Count - 1;
            }
            void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d) =>
                Quad(Point(a), Point(b), Point(c), Point(d));

            // Clockwise corners viewed from above. Duplicate edges for flat normals.
            Vector3 Corner(int i, float x, float z) => new(i < 2 ? -x : x, 0, i == 1 || i == 2 ? z : -z);
            const float w = OpeningX, l = OpeningZ;
            Vector3 depth = Vector3.down * .16f, skirt = Vector3.down * .04f;
            for (int i = 0; i < 4; i++)
            {
                int j = (i+1)%4;
                var a = Corner(i,.235f,.345f);
                var b = Corner(j,.235f,.345f);
                var c = Corner(j,w,l);
                var d = Corner(i,w,l);
                Face(a,b,c,d);
                Face(b,a,a+skirt,b+skirt);
                Face(d,c,c+depth,d+depth);
            }
            Face(Corner(0,w,l)+depth,Corner(1,w,l)+depth,Corner(2,w,l)+depth,Corner(3,w,l)+depth);

            // Three 46 mm bars, with a small bevel catching the headlights.
            for (int i = -1; i <= 1; i++)
            {
                float x = i * .1f;
                void Strip(float u, float h, float v, float k) =>
                    Face(new(x+u,h,-l),new(x+u,h,l),new(x+v,k,l),new(x+v,k,-l));
                Strip(-.023f,-.054f,-.023f,-.006f);
                Strip(-.023f,-.006f,-.017f,0);
                Strip(-.017f,0,.017f,0);
                Strip(.017f,0,.023f,-.006f);
                Strip(.023f,-.006f,.023f,-.054f);
                Strip(.023f,-.054f,-.023f,-.054f);
            }
        }
    }
}
