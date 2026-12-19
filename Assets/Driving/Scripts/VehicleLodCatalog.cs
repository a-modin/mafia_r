using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    public sealed class VehicleLodCatalog : ScriptableObject
    {
        [System.Serializable]
        public class Entry
        {
            public Mesh source;
            public byte[] targets;
        }

        public List<Mesh> underHood = new();
        public List<Entry> entries = new();
    }
}
