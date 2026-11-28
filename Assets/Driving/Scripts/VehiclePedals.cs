using System;
namespace Driving
{
    public static class VehiclePedals
    {
        public static void Resolve(float demand, float forwardSpeed, out float drive, out float brake)
        {
            demand = Math.Max(-1f, Math.Min(1f, demand));
            bool opposing = demand * forwardSpeed < 0f && Math.Abs(forwardSpeed) > 0.5f;
            drive = opposing ? 0f : demand;
            brake = opposing ? Math.Abs(demand) : 0f;
        }
    }
}
