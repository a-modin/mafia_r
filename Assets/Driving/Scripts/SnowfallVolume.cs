using UnityEngine;
namespace Driving
{
    // Keep a populated world-space snow volume around the player while travelling.
    // Only particles crossing an outer edge are wrapped; nearby flakes retain motion.
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(ParticleSystem))]
    public sealed class SnowfallVolume : MonoBehaviour
    {
        ParticleSystem snow;
        ParticleSystem.Particle[] particles;
        Vector3 previousCentre;
        bool initialized;
        public int LastParticleCount {get;private set;}
        public static Vector3 WrapPosition(Vector3 point,Vector3 centre,float halfExtent)
        {
            point.x=centre.x+Mathf.Repeat(point.x-centre.x+halfExtent,2*halfExtent)-halfExtent;
            point.z=centre.z+Mathf.Repeat(point.z-centre.z+halfExtent,2*halfExtent)-halfExtent;
            return point;
        }
        void LateUpdate()=>WrapNow();
        public void WrapNow()
        {
            if(!snow) snow=GetComponent<ParticleSystem>();
            var centre=transform.position;
            var delta=centre-previousCentre; delta.y=0;
            if(initialized&&delta.sqrMagnitude<.25f) return;
            previousCentre=centre; initialized=true;
            int capacity=Mathf.NextPowerOfTwo(Mathf.Max(256, snow.particleCount));
            if(particles==null||particles.Length<capacity) particles=new ParticleSystem.Particle[capacity];
            LastParticleCount=snow.GetParticles(particles);
            float halfExtent=Mathf.Max(8,snow.shape.scale.x*.5f);
            for(int i=0;i<LastParticleCount;i++) {
                var particle=particles[i]; particle.position=WrapPosition(particle.position,centre,halfExtent); particles[i]=particle;
            }
            snow.SetParticles(particles,LastParticleCount);
        }
    }
}
