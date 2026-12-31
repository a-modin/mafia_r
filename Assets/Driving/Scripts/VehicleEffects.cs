using UnityEngine;
namespace Driving
{
    public sealed partial class VehicleEffects : MonoBehaviour
    {
        public VehicleController vehicle;
        public Renderer[] runningLenses;
        public Renderer taxiSign;
        public bool TaxiSignOn { get; set; } = true;
        public Renderer[] brakeLenses;
        public Light[] brakeLights;
        public Renderer[] reverseLenses;
        public Light[] reverseLights;
        [Range(0,1)] public float nightAmount;
        public ParticleSystem exhaust;
        [SerializeField] Color brakeLensTint = new Color(.28f, .012f, .008f);
        [SerializeField] Color reverseLensTint = new Color(.48f, .50f, .52f);
        [ColorUsage(false,true)] public Color brakeEmission=new Color(5f,0.025f,0.01f);
        MaterialPropertyBlock block;
        float glow;
        VehicleDamage damage;
        bool inArena;
        static readonly int Emission=Shader.PropertyToID("_EmissionColor");
        static readonly int Tint=Shader.PropertyToID("_Color");
        void Awake() { block=new MaterialPropertyBlock(); damage=GetComponent<VehicleDamage>();
            inArena = gameObject.scene.path == SceneModeSwitch.SparringPath;
            if(exhaust) ConfigureExhaust();
            if(reverseLights!=null) foreach(var lamp in reverseLights) if(lamp) lamp.range=2.2f;
        }
        VehicleInteractions controls;
        float lastRunning, lastGlow, lastReverse;
        bool lightsReady, lastSign;

        void OnEnable() => lightsReady = false;

        // A broken/disabled lamp can change independently of the controls.
        // Damage clears its block, and repairs must light it on the next frame.
        static bool Intact(Renderer[] lenses)
        {
            if (lenses == null) return true;
            foreach (var lens in lenses)
                if (!lens || !lens.enabled || !lens.HasPropertyBlock()) return false;
            return true;
        }

        static bool AtIntensity(Light[] lamps, float intensity)
        {
            if (lamps == null) return true;
            foreach (var lamp in lamps)
                if (!lamp || lamp.intensity != (lamp.enabled ? intensity : 0f)) return false;
            return true;
        }

        void LateUpdate() => ApplyEffects(Time.deltaTime, true);
        public void UpdateEffects(float deltaTime) => ApplyEffects(deltaTime, false);
        void ApplyEffects(float deltaTime, bool reuse)
        {
            if(!vehicle) return;
            glow=vehicle.EquipmentDisabled ? 0f : Mathf.MoveTowards(glow,vehicle.BrakeAmount,deltaTime*14f);
            if(block==null) block=new MaterialPropertyBlock();
            if(!damage) damage=GetComponent<VehicleDamage>();
            if (!controls) TryGetComponent(out controls);
            float running=controls?(controls.ResolveHeadlights(nightAmount>.5f)?1:0):Mathf.Clamp01(nightAmount);
            float reverse = !vehicle.EquipmentDisabled && vehicle.ForwardSpeed < -.15f ? 1f : 0f;
            bool sign = TaxiSignOn && !vehicle.EquipmentDisabled;
            if (reuse && !inArena && lightsReady && running == lastRunning && glow == lastGlow &&
                reverse == lastReverse && sign == lastSign && (!taxiSign || taxiSign.HasPropertyBlock()) &&
                Intact(runningLenses) && Intact(brakeLenses) && Intact(reverseLenses) &&
                AtIntensity(brakeLights, Mathf.Lerp(running * .48f, 2.8f, glow)) &&
                AtIntensity(reverseLights, reverse * .35f))
            {
                if (exhaust) UpdateExhaust(deltaTime);
                return;
            }
            lastRunning = running;
            lastGlow = glow;
            lastReverse = reverse;
            lastSign = sign;
            lightsReady = true;
            if (inArena && damage) damage.ApplyArenaHeadlights(running > 0f, block);
            if (taxiSign)
            {
                taxiSign.GetPropertyBlock(block);
                block.SetColor(Emission, sign
                    ? new Color(2.4f, 1.65f, .8f) : Color.black);
                taxiSign.SetPropertyBlock(block);
                block.Clear();
            }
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
            block.SetColor(Tint,Color.Lerp(brakeLensTint,new Color(1f,0.055f,0.025f),glow));
            if(brakeLenses!=null) foreach(var lens in brakeLenses) if(lens) { if(!lens.enabled || (damage&&damage.IsLampBroken(lens))) lens.SetPropertyBlock(null); else lens.SetPropertyBlock(block); }
            if(brakeLights!=null) for(int i=0;i<brakeLights.Length;i++) if(brakeLights[i])
                brakeLights[i].intensity=!brakeLights[i].enabled || (damage&&brakeLenses!=null&&i<brakeLenses.Length&&damage.IsLampBroken(brakeLenses[i]))?0f:Mathf.Lerp(running*0.48f,2.8f,glow);
            block.SetColor(Emission,Color.white*reverse*.85f);
            block.SetColor(Tint,Color.Lerp(reverseLensTint,Color.white,reverse));
            if(reverseLenses!=null) foreach(var lens in reverseLenses) if(lens)
            { if(!lens.enabled || (damage&&damage.IsLampBroken(lens))) lens.SetPropertyBlock(null); else lens.SetPropertyBlock(block); }
            if(reverseLights!=null) for(int i=0;i<reverseLights.Length;i++) if(reverseLights[i])
                reverseLights[i].intensity=!reverseLights[i].enabled || (damage&&reverseLenses!=null&&i<reverseLenses.Length&&damage.IsLampBroken(reverseLenses[i]))?0:reverse*.35f;
            if(exhaust) UpdateExhaust(deltaTime);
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
            surge = previousLoad = 0f;
            if(exhaust) exhaust.Clear(true);
        }
    }
}
