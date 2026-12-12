using System;
using UnityEngine;

namespace Driving
{
    internal enum GroundTool { Road, EraseRoad, PileSnow, ClearSnow, LevelSurface, Footpath }

    [Serializable]
    internal sealed class RoadJoin
    {
        public Vector2 tangent;
        public float radius;
    }

    [Serializable]
    internal sealed class GroundEdit
    {
        internal const float MinFootpathWidth = .5f;

        public GroundTool tool;
        public Vector2 from, to;
        public float radius;
        public float snowHeight;
        public bool noSideBanks, customLevel;
        public float surfaceHeight;
        public RoadJoin startJoin, endJoin;
        public float joinRun;
        [NonSerialized] internal Vector2? control;
    }
}
