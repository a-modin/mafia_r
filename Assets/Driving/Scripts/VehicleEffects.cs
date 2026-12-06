using UnityEngine;
namespace Driving
{
    public sealed class VehicleEffects : MonoBehaviour
    {
        public VehicleController vehicle;
        public Renderer[] runningLenses;
        public Renderer[] brakeLenses;
        public Light[] brakeLights;
        public Renderer[] reverseLenses;
        public Light[] reverseLights;
        [Range(0,1)] public float nightAmount;
        public ParticleSystem exhaust;
        [ColorUsage(false,true)] public Color brakeEmission=new Color(5f,0.025f,0.01f);
        MaterialPropertyBlock block;
        float glow;
        VehicleDamage damage;
        static readonly int Emission=Shader.PropertyToID("_EmissionColor");
        static readonly int Tint=Shader.PropertyToID("_Color");
        void Awake() { block=new MaterialPropertyBlock(); damage=GetComponent<VehicleDamage>();
            if(exhaust)
            {
                var fade=exhaust.colorOverLifetime;
                var density=new Gradient();
                density.SetKeys(new[]{new GradientColorKey(Color.gray,0),new GradientColorKey(Color.gray,1)},
                    new[]{new GradientAlphaKey(.72f*1.15f,0),new GradientAlphaKey(.42f*1.15f,.22f),new GradientAlphaKey(0,1)});
                fade.color=density;
                var shape=exhaust.shape;
                shape.radius=.012f;
            }
            if(reverseLights!=null) foreach(var lamp in reverseLights) if(lamp) lamp.range=2.2f;
        }
        void LateUpdate() => UpdateEffects(Time.deltaTime);
        public void UpdateEffects(float deltaTime)
        {
            if(!vehicle) return;
            glow=vehicle.EquipmentDisabled ? 0f : Mathf.MoveTowards(glow,vehicle.BrakeAmount,deltaTime*14f);
            if(block==null) block=new MaterialPropertyBlock();
            if(!damage) damage=GetComponent<VehicleDamage>();
            var controls=GetComponent<VehicleInteractions>();
            float running=controls?(controls.ResolveHeadlights(nightAmount>.5f)?1:0):Mathf.Clamp01(nightAmount);
            bool separateRunningLamps = runningLenses != null && runningLenses.Length > 0;
            if (separateRunningLamps)
            {
                EnsureEmission(runningLenses);
                block.Clear();
                block.SetColor(Emission,new Color(.85f,.016f,.005f)*running);
                foreach (var lens in runningLenses)
                    if (lens) lens.SetPropertyBlock(damage && damage.IsLampBroken(lens) ? null : block);
                block.Clear();
            }
            float brakeRunning = separateRunningLamps ? 0f : running;
            EnsureEmission(brakeLenses); EnsureEmission(reverseLenses);
            block.SetColor(Emission,Color.Lerp(new Color(2.3f,0.018f,0.007f)*brakeRunning,brakeEmission,glow));
            block.SetColor(Tint,Color.Lerp(new Color(0.28f,0.012f,0.008f),new Color(1f,0.055f,0.025f),glow));
            if(brakeLenses!=null) foreach(var lens in brakeLenses) if(lens) { if(damage&&damage.IsLampBroken(lens)) lens.SetPropertyBlock(null); else lens.SetPropertyBlock(block); }
            if(brakeLights!=null) for(int i=0;i<brakeLights.Length;i++) if(brakeLights[i])
                brakeLights[i].intensity=(damage&&brakeLenses!=null&&i<brakeLenses.Length&&damage.IsLampBroken(brakeLenses[i]))?0f:Mathf.Lerp(running*0.48f,2.8f,glow);
            float reverse=!vehicle.EquipmentDisabled && vehicle.ForwardSpeed < -0.15f ? 1f : 0f;
            block.SetColor(Emission,Color.white*reverse*.85f);
            block.SetColor(Tint,Color.Lerp(new Color(0.48f,0.5f,0.52f),Color.white,reverse));
            if(reverseLenses!=null) foreach(var lens in reverseLenses) if(lens)
            { if(damage&&damage.IsLampBroken(lens)) lens.SetPropertyBlock(null); else lens.SetPropertyBlock(block); }
            if(reverseLights!=null) for(int i=0;i<reverseLights.Length;i++) if(reverseLights[i])
                reverseLights[i].intensity=(damage&&reverseLenses!=null&&i<reverseLenses.Length&&damage.IsLampBroken(reverseLenses[i]))?0:reverse*.35f;
            if(exhaust)
            {
                var emission=exhaust.emission;
                // Allow small suspension movements while the wheels are at rest.
                bool stopped=vehicle.SpeedKph<0.3f;
                emission.rateOverTime=vehicle.EngineRunning && stopped ? Mathf.Lerp(10f,21f,vehicle.EngineLoad) : 0f;
            }
        }
        static void EnsureEmission(Renderer[] lenses)
        {
            if(lenses==null) return;
            foreach(var lens in lenses) if(lens&&lens.sharedMaterial&&!lens.sharedMaterial.IsKeywordEnabled("_EMISSION"))
            {
                // Standard may disable emission when its base material is dark;
                // our brightness comes from a per-renderer property block instead.
                lens.sharedMaterial.globalIlluminationFlags=MaterialGlobalIlluminationFlags.None;
                lens.sharedMaterial.EnableKeyword("_EMISSION");
            }
        }
        public void ClearExhaust()
        {
            if(exhaust) exhaust.Clear(true);
        }
    }
}
