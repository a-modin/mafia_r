using System;
using UnityEngine;

namespace Driving
{
    internal static class BenchDetail
    {
        static readonly string[] Names = { "", "BenchIron_75", "BenchIron_50", "BenchIron_25", "BenchIron_12" };
        internal static int Minimum => Names.Length - 1;
        static Mesh[] variants;

        internal static MeshFilter[] Castings(GameObject bench) =>
            Array.FindAll(bench.GetComponentsInChildren<MeshFilter>(true),
                filter => filter.name.StartsWith("Iron_", StringComparison.Ordinal));

        internal static Mesh Variant(int level)
        {
            if (level <= 0 || level > Minimum) return null;
            if (variants == null)
            {
                var resource = Resources.Load<GameObject>("BenchSupportDetail");
                if (!resource) return null;
                MeshFilter[] filters = resource.GetComponentsInChildren<MeshFilter>(true);
                variants = new Mesh[Names.Length];
                for (int i = 1; i < variants.Length; i++)
                {
                    var mesh = Array.Find(filters, filter => filter.name == Names[i]);
                    if (mesh) variants[i] = mesh.sharedMesh;
                }
            }
            return variants[level];
        }

        internal static void SetMinimum(GameObject bench)
        {
            var mesh = Variant(Minimum);
            if (!mesh) return;
            foreach (var casting in Castings(bench)) casting.sharedMesh = mesh;
        }
    }
}
