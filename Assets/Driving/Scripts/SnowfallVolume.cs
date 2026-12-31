using UnityEngine;
using UnityEngine.ParticleSystemJobs;
namespace Driving
{
    // Keep a populated world-space snow volume around the player while travelling.
    // Only particles crossing an outer edge are wrapped; nearby flakes retain motion.
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(ParticleSystem))]
    public sealed class SnowfallVolume : MonoBehaviour
    {
        ParticleSystem snow;
        // The storm is already simulated in world space. Keep the particles in
        // Unity's buffers, writing only the axes that cross the moving boundary.
        struct WrapBatch : IJobParticleSystemParallelForBatch
        {
            public Vector3 centre;
            public float half;
            public void Execute(ParticleSystemJobData data, int startIndex, int count)
            {
                var x = data.positions.x;
                var z = data.positions.z;
                float left = centre.x - half, right = centre.x + half;
                float back = centre.z - half, front = centre.z + half;
                for (int i = startIndex; i < startIndex + count; i++)
                {
                    float px = x[i], pz = z[i];
                    if (px < left || px >= right) x[i] = WrapAxis(px, centre.x, half);
                    if (pz < back || pz >= front) z[i] = WrapAxis(pz, centre.z, half);
                }
            }
        }
        static float WrapAxis(float value, float origin, float half) =>
            origin + Mathf.Repeat(value - origin + half, 2 * half) - half;
        Vector3 previousCentre;
        bool initialized;
        public int LastParticleCount => snow ? snow.particleCount : 0;
        public static Vector3 WrapPosition(Vector3 point,Vector3 centre,float halfExtent)
        {
            point.x = WrapAxis(point.x, centre.x, halfExtent);
            point.z = WrapAxis(point.z, centre.z, halfExtent);
            return point;
        }
        WrapBatch pending;
        bool wrapPending;

        void LateUpdate()
        {
            if (!snow) snow = GetComponent<ParticleSystem>();
            if (!snow.isPlaying) return;
            var centre = transform.position;
            var delta = centre - previousCentre;
            delta.y = 0;
            if (initialized && delta.sqrMagnitude < .25f && !wrapPending) return;
            pending = new WrapBatch { centre = centre, half = Mathf.Max(8, snow.shape.scale.x * .5f) };
            wrapPending = true;
        }

        void OnParticleUpdateJobScheduled()
        {
            if (!wrapPending) return;
            pending.ScheduleBatch(snow, 512);
            wrapPending = false;
            previousCentre = pending.centre;
            initialized = true;
        }

        // Explicit editor calls can run outside the particle simulation loop.
        public void WrapNow()
        {
            if(!snow) snow=GetComponent<ParticleSystem>();
            var centre=transform.position;
            var delta=centre-previousCentre; delta.y=0;
            if(initialized&&delta.sqrMagnitude<.25f) return;
            previousCentre=centre; initialized=true;
            wrapPending = false;
            var particles = new ParticleSystem.Particle[snow.particleCount];
            int count = snow.GetParticles(particles);
            float half = Mathf.Max(8, snow.shape.scale.x * .5f);
            for (int i = 0; i < count; i++)
                particles[i].position = WrapPosition(particles[i].position, centre, half);
            snow.SetParticles(particles, count);
        }
    }
}
