using System;
using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    internal sealed class ApartmentLights
    {
        internal sealed class Room
        {
            internal MeshRenderer backing, curtain;
            internal Material on, off, litCloth, darkCloth;
            internal bool lit;

            internal void Set(bool value)
            {
                lit = value;
                backing.sharedMaterial = value ? on : off;
                if (curtain) curtain.sharedMaterial = value ? litCloth : darkCloth;
            }
        }

        readonly List<Room> rooms = new();
        readonly Dictionary<string, Action<MeshRenderer>> bindings = new();
        readonly System.Random random;
        readonly int seed;
        int target, count, last = -1;
        float delay;

        internal ApartmentLights(int seed)
        {
            this.seed = seed;
            random = new System.Random(seed ^ 0x7552);
        }

        internal Room Add(Material on, Material off, out string group)
        {
            var room = new Room { on = on, off = off };
            group = $"Комната {rooms.Count + 1}";
            rooms.Add(room);
            bindings.Add(group, r => room.backing = r);
            bindings.Add(group + " · шторы", r => room.curtain = r);
            return room;
        }

        internal void Bind(string group, MeshRenderer renderer)
        {
            if (group != null && bindings.TryGetValue(group, out var bind))
            {
                bind(renderer);
                bindings.Remove(group);
            }
        }

        internal void SetTarget(float fraction)
        {
            var selected = KhrushchevkaWorkshopModel.Pick(rooms.Count, fraction, seed ^ 0x52A1);
            for (int i = 0; i < rooms.Count; i++) rooms[i].Set(selected[i]);
            count = target = Mathf.RoundToInt(Mathf.Clamp01(fraction) * rooms.Count);
            last = -1;
            Schedule();
        }

        void Schedule() => delay = 12f + 18f * (float)random.NextDouble();

        internal void Tick(float elapsed, float night)
        {
            if (night < .35f || target == 0 || target == rooms.Count) return;
            delay -= elapsed;
            if (delay > 0) return;
            Schedule();
            bool turnOn = count < target || (count == target && random.Next(2) == 0);
            int chosen = -1, candidates = 0;
            for (int i = 0; i < rooms.Count; i++)
            {
                if (i == last || rooms[i].lit == turnOn) continue;
                if (random.Next(++candidates) == 0) chosen = i;
            }
            if (chosen < 0) chosen = last;
            rooms[chosen].Set(turnOn);
            count += turnOn ? 1 : -1;
            last = chosen;
        }
    }
}
