using UnityEngine;
namespace Driving
{
    public static class EntryTimeline
    {
        static float Range(float frame,float from,float to)=>Mathf.Clamp01((frame-from)/(to-from));
        public static float Approach(float frame)=>Range(frame,24f,37f);
        public static float Turn(float frame)=>Range(frame,65f,95f);
        public static float Seat(float frame)=>Range(frame,90f,118f);
        public static float FootLift(float frame)=>Mathf.SmoothStep(0f,1f,Range(frame,150f,200f));
        public static float Door(float frame)=>frame<190f?Range(frame,37f,50f):1f-Range(frame,190f,213f);
    }
}
