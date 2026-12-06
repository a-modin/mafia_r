using UnityEngine;
namespace Driving
{
    [DisallowMultipleComponent]
    public sealed class VehicleAudio : MonoBehaviour
    {
        public VehicleController vehicle;
        public AudioSource idleEngine;
        public AudioSource loadedEngine;
        public EngineSoundBank engineBank;
        EngineLoopMixer mixer;
        EngineAudioOutput engineOutput;
        AudioClip engineStream, originalClip;
        public AudioSource tireSlip;
        public AudioSource brakeFriction;
        [Range(0,1)] public float engineVolume=0.38f;
        [Range(0,1)] public float tireVolume=0f;
        [Range(0,1)] public float brakeVolume=0f;
        [Min(0)] public float slipThreshold=0.18f;
        void OnEnable()
        {
            if (engineBank && loadedEngine)
            {
                if (idleEngine) idleEngine.Stop();
                originalClip = loadedEngine.clip;
                mixer = engineBank.CreateMixer();
                loadedEngine.Stop();
                SetOutputRate(false);
                AudioSettings.OnAudioConfigurationChanged += SetOutputRate;
                engineOutput = loadedEngine.GetComponent<EngineAudioOutput>();
                if (!engineOutput) engineOutput = loadedEngine.gameObject.AddComponent<EngineAudioOutput>();
                engineOutput.mixer = mixer;
                var carrier = new float[1024];
                System.Array.Fill(carrier, 1f);
                engineStream = AudioClip.Create("Engine RPM and load", carrier.Length, 1, mixer.outputRate, false);
                engineStream.SetData(carrier, 0);
                loadedEngine.clip = engineStream;
                loadedEngine.loop = true;
                loadedEngine.pitch = 1f;
                loadedEngine.volume = 0f;
            }
            else
            {
                StartLoop(idleEngine);
                StartLoop(loadedEngine);
            }
            StartLoop(tireSlip); StartLoop(brakeFriction);
        }
        void SetOutputRate(bool deviceChanged) => mixer.outputRate = AudioSettings.outputSampleRate;
        static void StartLoop(AudioSource source)
        {
            if(!source||!source.clip) return;
            source.loop=true; source.volume=0;
            if(!source.isPlaying) source.Play();
        }
        void Update()
        {
            if(SceneModeSwitch.IsPaused) return;
            if(!vehicle) return;
            float speed=vehicle.SpeedKph;
            float load=vehicle.EngineLoad*(1f-vehicle.BrakeAmount);
            float rpm = vehicle.EngineRpm;
            if (mixer != null)
            {
                mixer.SetControls(rpm, load * vehicle.ClutchEngagement);
                if (vehicle.EngineRunning && !loadedEngine.isPlaying) loadedEngine.Play();
                SetSound(loadedEngine, vehicle.EngineRunning ? engineVolume : 0f, 1f);
                if (!vehicle.EngineRunning && loadedEngine.volume < .001f && loadedEngine.isPlaying)
                    loadedEngine.Stop();
            }
            else
            {
                float pullMix=Mathf.InverseLerp(1100,2700,rpm);
                SetSound(idleEngine,vehicle.EngineRunning?engineVolume*(1f-pullMix)*0.5f:0,Mathf.Clamp(rpm/900f,0.75f,2.5f));
                SetSound(loadedEngine,vehicle.EngineRunning?engineVolume*pullMix*Mathf.Lerp(.45f,1f,vehicle.ClutchEngagement)*Mathf.Lerp(0.45f,1f,load):0,Mathf.Clamp(rpm/2200f,0.65f,2.4f));
            }
            float slip=0;
            if(vehicle.wheels!=null)
                foreach(var wheel in vehicle.wheels)
                    if(wheel && wheel.enabled && wheel.GetGroundHit(out WheelHit hit))
                        slip=Mathf.Max(slip,Mathf.Max(Mathf.Abs(hit.sidewaysSlip),Mathf.Abs(hit.forwardSlip)));
            float moving=Mathf.InverseLerp(2,12,Mathf.Max(speed,vehicle.DrivenWheelSpeedKph));
            float sliding=Mathf.InverseLerp(slipThreshold,0.8f,slip)*moving;
            SetSound(tireSlip,tireVolume*sliding,Mathf.Lerp(0.85f,1.15f,Mathf.Clamp01(speed/90f)));
            float braking=vehicle.BrakeAmount*Mathf.InverseLerp(2,30,speed);
            SetSound(brakeFriction,brakeVolume*braking*(1f-0.6f*sliding),Mathf.Lerp(0.8f,1.2f,speed/120f));
        }
        static void SetSound(AudioSource source,float volume,float pitch)
        {
            if(!source) return;
            source.volume=Mathf.Lerp(source.volume,volume,1f-Mathf.Exp(-12f*Time.deltaTime));
            source.pitch=pitch;
        }
        void OnDisable()
        {
            if(idleEngine) idleEngine.Stop(); if(loadedEngine) loadedEngine.Stop();
            if (engineStream)
            {
                AudioSettings.OnAudioConfigurationChanged -= SetOutputRate;
                if (engineOutput) engineOutput.mixer = null;
                if (loadedEngine) loadedEngine.clip = originalClip;
                if (Application.isPlaying) Destroy(engineStream);
                else DestroyImmediate(engineStream);
                mixer = null;
            }
            if(tireSlip) tireSlip.Stop(); if(brakeFriction) brakeFriction.Stop();
        }
    }
}
