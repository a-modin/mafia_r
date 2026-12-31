using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Driving
{
    internal sealed class TrafficProfile : ScriptableObject
    {
        [Flags]
        public enum Outfit
        {
            GopnikFriend = 1, YoungWoman = 2, ElderlyMan = 4,
            WalkingGrandmother = 8, FsbOfficer = 16, FsbCoat = 32
        }

        [Serializable]
        public class DriverType
        {
            public string title;
            public Outfit outfits;
        }

        [Serializable]
        public class Row
        {
            public string id;
            public float frequency = 1;
            public List<float> drivers = new();
            public bool Patrol => id.EndsWith("-patrol", StringComparison.Ordinal);
        }

        public List<DriverType> types = new();
        public List<Row> rows = new();
        static TrafficProfile city;
        const string SaveKey = "Driving.CityTraffic.v1";
        internal static TrafficProfile City
        {
            get
            {
                if (city) return city;
                city = Resources.Load<TrafficProfile>("CityTraffic");
#if !UNITY_EDITOR
                if (city && PlayerPrefs.HasKey(SaveKey))
                    JsonUtility.FromJsonOverwrite(PlayerPrefs.GetString(SaveKey), city);
#endif
                return city;
            }
        }

        internal static int Revision { get; private set; }

        internal void Save()
        {
            Revision++;
#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(this);
            UnityEditor.AssetDatabase.SaveAssetIfDirty(this);
#else
            PlayerPrefs.SetString(SaveKey, JsonUtility.ToJson(this));
            PlayerPrefs.Save();
#endif
        }

        internal Row Find(string id) => rows.Find(row => row.id == id);

        internal Row Ensure(string id)
        {
            var row = Find(id);
            if (row == null)
            {
                row = new Row { id = id };
                rows.Add(row);
            }
            while (row.drivers.Count < types.Count) row.drivers.Add(row.Patrol ? 0 : 1);
            return row;
        }

        internal float DriverWeight(Row row, int i) =>
            types[i].outfits == 0 || i >= row.drivers.Count ? 0 : Mathf.Max(0, row.drivers[i]);

        internal float DriverTotal(Row row)
        {
            float total = 0;
            for (int i = 0; i < types.Count; i++) total += DriverWeight(row, i);
            return total;
        }

        internal float Weight(string id)
        {
            var row = Find(id);
            if (row == null) return 1;
            return row.Patrol || DriverTotal(row) > 0 ? Mathf.Max(0, row.frequency) : 0;
        }

        // Random.value includes 1. Never select a zero-weight entry at the upper boundary.
        internal static int Pick(int count, Func<int, float> weight, float sample)
        {
            float total = 0;
            for (int i = 0; i < count; i++) total += weight(i);
            float remaining = sample * total;
            int last = -1;
            for (int i = 0; i < count; i++)
            {
                float w = weight(i);
                if (w <= 0) continue;
                if (remaining < w) return i;
                remaining -= w;
                last = i;
            }
            return last;
        }

        internal string Driver(string id)
        {
            var row = Find(id);
            if (row == null) return null;
            if (row.Patrol) return "MilitiaOfficer";
            int index = Pick(types.Count, i => DriverWeight(row, i), Random.value);
            if (index < 0) return null;
            var options = types[index].outfits;
            // Reservoir sampling gives each checked outfit the same chance.
            int seen = 0;
            Outfit chosen = 0;
            for (int bit = 1; bit <= (int)Outfit.FsbCoat; bit <<= 1)
                if ((options & (Outfit)bit) != 0 && Random.Range(0, ++seen) == 0) chosen = (Outfit)bit;
            return chosen.ToString();
        }
    }
}
