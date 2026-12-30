using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Driving.Streets
{
    internal sealed partial class StreetGround
    {
        internal static string CachePath(StreetPlan plan) => CityBake.PathFor("streets4", plan.Save());

        string BakeFile(StreetPlan plan) => Application.isPlaying && owner &&
            owner.gameObject.scene.path == SceneModeSwitch.CourtyardPath ? CachePath(plan) : null;

        internal void SaveEditedStreets(StreetPlan plan)
        {
            if (baselinePath != null) return;
            var path = BakeFile(plan);
            if (path == null || !CityBake.Write(path, WriteBase)) return;
            baselinePath = path;
            StartStreetStreaming();
        }

        // Each payload can be read independently. The index at the end lets a
        // warm start skip all meshes and authored textures outside the spawn.
        internal void WriteBase(BinaryWriter w)
        {
            long header = w.BaseStream.Position;
            w.Write(0L);
            foreach (var tile in tiles)
            {
                tile.baselineOffset = w.BaseStream.Position;
                CityBake.SaveMesh(w, tile.mesh);
                w.Write((bool)tile.contact);
                if (tile.contact) CityBake.SaveMesh(w, tile.contact);
                w.Write((bool)tile.distant);
                if (tile.distant) CityBake.SaveMesh(w, tile.distant);
                WriteMask(w, tile.roadPaint);
                WriteMask(w, tile.bootTrail);
                w.Write(tile.steps?.Count ?? 0);
                if (tile.steps != null)
                    foreach (var (position, axis, depth) in tile.steps)
                    {
                        w.Write(position.x); w.Write(position.y);
                        w.Write(axis.x); w.Write(axis.y); w.Write(depth);
                    }
                tile.baselineLength = checked((int)(w.BaseStream.Position - tile.baselineOffset));
            }
            long index = w.BaseStream.Position;
            w.BaseStream.Position = header;
            w.Write(index);
            w.BaseStream.Position = index;
            w.Write(tiles.Count);
            foreach (var tile in tiles)
            {
                w.Write(tile.baselineLength);
                tile.border.Store(w);
                w.Write(tile.walks?.Count ?? 0);
                if (tile.walks != null)
                    foreach (var point in tile.walks) { w.Write(point.x); w.Write(point.y); }
                w.Write(tile.tufts.Count);
                foreach (var t in tile.tufts) { w.Write(t.x); w.Write(t.y); w.Write(t.z); w.Write(t.w); }
            }
        }

        static void WriteMask(BinaryWriter output, Texture2D texture)
        {
            output.Write((bool)texture);
            if (texture) output.Write(texture.GetPixelData<byte>(0).ToArray());
        }

        static Texture2D ReadMask(BinaryReader input, int size, string name, int anisotropy)
        {
            if (!input.ReadBoolean()) return null;
            var pixels = input.ReadBytes(size * size);
            if (pixels.Length != size * size) throw new EndOfStreamException();
            var mask = new Texture2D(size, size, TextureFormat.R8, true, true)
                { name = name, wrapMode = TextureWrapMode.Clamp, anisoLevel = anisotropy };
            mask.SetPixelData(pixels, 0);
            mask.Apply();
            return mask;
        }

        void ReadTile(BinaryReader r, Tile tile)
        {
            CreateSurface(tile);
            CityBake.LoadMesh(r, tile.mesh);
            if (r.ReadBoolean())
            {
                tile.contact = new Mesh { name = "Street contact" };
                CityBake.LoadMesh(r, tile.contact);
            }
            if (r.ReadBoolean())
            {
                tile.distant = new Mesh { name = "Distant street snow" };
                CityBake.LoadMesh(r, tile.distant);
            }
            tile.roadPaint = ReadMask(r, PaintSize, "Дорожная разметка", 4);
            tile.bootTrail = ReadMask(r, TrackSize, "Тропинка", 1);
            int steps = CityBake.Count(r, 100000);
            if (steps > 0) tile.steps = new(steps);
            for (int i = 0; i < steps; i++)
                tile.steps.Add((new Vector2(r.ReadSingle(), r.ReadSingle()),
                    new Vector2(r.ReadSingle(), r.ReadSingle()), r.ReadSingle()));
            if (tile.roadPaint || tile.bootTrail || tile.parking != null) BindBase(tile);
        }

        internal void ReadBase(BinaryReader r)
        {
            long index = r.ReadInt64();
            long offset = r.BaseStream.Position;
            if (index < offset || index >= r.BaseStream.Length) throw new InvalidDataException();
            r.BaseStream.Position = index;
            if (r.ReadInt32() != tiles.Count) throw new InvalidDataException();
            foreach (var tile in tiles)
            {
                tile.baselineOffset = offset;
                tile.baselineLength = CityBake.Count(r, 32000000);
                offset += tile.baselineLength;
                if (offset > index || tile.baselineLength == 0) throw new InvalidDataException();
                tile.border.Restore(r);
                int walks = CityBake.Count(r, 100000);
                if (walks > 0) tile.walks = new List<Vector2Int>(walks);
                for (int i = 0; i < walks; i++) tile.walks.Add(new Vector2Int(r.ReadInt32(), r.ReadInt32()));
                int tufts = CityBake.Count(r, 100000);
                for (int i = 0; i < tufts; i++)
                    tile.tufts.Add(new Vector4(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle()));
            }
            if (offset != index || r.BaseStream.Position != r.BaseStream.Length) throw new InvalidDataException();
            foreach (var tile in tiles)
            {
                tile.border.Gather();
                if (!AtStart(tile)) continue;
                r.BaseStream.Position = tile.baselineOffset;
                ReadTile(r, tile);
                if (r.BaseStream.Position != tile.baselineOffset + tile.baselineLength) throw new InvalidDataException();
            }
        }
    }
}
