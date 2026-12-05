using UnityEngine;
namespace Driving
{
    [DisallowMultipleComponent,RequireComponent(typeof(VehicleController))]
    public sealed class VehicleInteractions : MonoBehaviour
    {
        // FL, FR, RL, RR, hood, trunk. The imported pivots are the actual hinges.
        public bool useSedanEntryMotion;
        [Tooltip("Use the low roof rail and forward footwell of the VAZ-2107.")]
        public bool useZhiguliDrivingPose;
        [Tooltip("Driver seat adjustment in vehicle-local metres")] public Vector3 driverSeatOffset;
        public float hoodOpenAngle=62f;
        public Transform[] panels=new Transform[0];
        public Transform[] windows=new Transform[0];
        public Transform[] vents=new Transform[0];
        public Renderer[] indicatorLenses=new Renderer[0];
        public Light[] indicatorLights=new Light[0];
        [SerializeField] Transform wiperRig;
        [SerializeField] AnimationClip wiperSweep;
        [SerializeField] bool wipersEnabled = true;
        public bool WipersEnabled => wipersEnabled;
        const float WiperStrokeSeconds = 1.1f;
        const float WiperPauseSeconds = 2f;
        const float WiperStartDelay = 1f;
        float startDelayRemaining = WiperStartDelay;
        float wiperClock, lastWiperPose;
        VehicleSnowCover wiperSnow;

        [SerializeField] bool startEngineOff;
        int wipePass;

        void Awake()
        {
            bool snowy = TryGetComponent(out wiperSnow) && wiperSnow.StartsWithSnow;
            Car.SetEngineRunning(!startEngineOff && !snowy);
            Headlights = Car.EngineRunning ? HeadlightMode.On : HeadlightMode.Off;
        }

        public void SetWipersEnabled(bool value)
        {
            if (wipersEnabled == value) return;
            wipersEnabled = value;
            if (wiperClock >= WiperStrokeSeconds) { wipePass = Mathf.Min(2, wipePass + 1); wiperClock = 0f; }
        }

        void AdvanceWipers(float dt)
        {
            if (!EngineRunning)
            {
                startDelayRemaining = WiperStartDelay;
                return;
            }
            float waiting = Mathf.Min(startDelayRemaining, dt);
            startDelayRemaining -= waiting;
            dt -= waiting;
            if (dt <= 0 || !wiperRig || !wiperSweep || (!wipersEnabled && wiperClock == 0f)) return;
            float apex = WiperStrokeSeconds * .5f;
            float period = WiperStrokeSeconds + WiperPauseSeconds;
            float start = wiperClock;
            float end = start + dt;
            int cycles = wipersEnabled ? Mathf.FloorToInt(end / period) : 0;
            if (wiperSnow && wiperSnow.isActiveAndEnabled)
            {
                if (end >= apex) wiperSnow.WipeWindshield(wipePass, 1f);
                for (int i = 1; i <= Mathf.Min(cycles, 3); i++)
                    if (end >= i * period + apex) wiperSnow.WipeWindshield(Mathf.Min(2, wipePass+i), 1f);
            }
            wipePass = Mathf.Min(2, wipePass + cycles);
            wiperClock = end;
            if (wipersEnabled)
                wiperClock = Mathf.Repeat(wiperClock, period);
            else if (wiperClock >= WiperStrokeSeconds)
            {
                wipePass = Mathf.Min(2, wipePass + 1);
                wiperClock = 0f;
            }

            // The clip contains the outward arc. Retrace it on the return stroke.
            float pose = wiperClock >= WiperStrokeSeconds ? 0f :
                .5f * (1f - Mathf.Cos(2f * Mathf.PI * wiperClock / WiperStrokeSeconds));
            if (wiperSnow && wiperSnow.isActiveAndEnabled && wiperClock > 0f && wiperClock < apex)
                wiperSnow.WipeWindshield(wipePass, pose);
            if (wiperSnow && wiperSnow.isActiveAndEnabled)
            {
                // Include the tip or park position if this frame crossed a reversal.
                float low = Mathf.Min(lastWiperPose, pose), high = Mathf.Max(lastWiperPose, pose);
                if ((start < apex && end >= apex) || (cycles > 0 && end >= period + apex)) high = 1f;
                if (cycles > 0 || (start < WiperStrokeSeconds && end >= WiperStrokeSeconds)) low = 0f;
                if (high > low) wiperSnow.ClearGlassFlecks(low, high);
            }
            if (pose == lastWiperPose) return;
            wiperSweep.SampleAnimation(wiperRig.gameObject, pose * wiperSweep.length);
            lastWiperPose = pose;
        }

        public enum HeadlightMode { Auto, On, Off }
        public HeadlightMode Headlights {get;private set;}
        public bool WindowsOpen {get;private set;}
        public bool VentsOpen {get;private set;}
        public bool HazardsEnabled {get;private set;}
        public bool HazardLit=>HazardsEnabled && signalTime%1f<.5f;
        public bool EngineRunning=>Car.EngineRunning;
        VehicleController car;
        VehicleController Car {get { if(!car) car=GetComponent<VehicleController>(); return car; } }
        Quaternion[] closedPanels,closedVents;
        Vector3[] panelAxes,windowPositions,windowTravel,ventAxes;
        bool[] open;
        float[] progress;
        bool[] controlledPanels;
        float windowProgress,ventProgress,signalTime;
        MaterialPropertyBlock signalBlock;
        void Update()=>Advance(Time.deltaTime);
        void Initialize()
        {
            // Unity restores the panel arrays after a script reload, but not this native object.
            signalBlock ??= new MaterialPropertyBlock();
            if(closedPanels!=null && closedPanels.Length==panels.Length && windowPositions.Length==windows.Length && closedVents.Length==vents.Length) return;
            wiperSnow = GetComponent<VehicleSnowCover>();
            closedPanels=new Quaternion[panels.Length]; panelAxes=new Vector3[panels.Length]; open=new bool[panels.Length]; progress=new float[panels.Length]; controlledPanels=new bool[panels.Length];
            for(int i=0;i<panels.Length;i++) if(panels[i])
            {
                closedPanels[i]=panels[i].localRotation;
                panelAxes[i]=panels[i].InverseTransformDirection(i<4?transform.up:transform.right).normalized;
            }
            windowPositions=new Vector3[windows.Length]; windowTravel=new Vector3[windows.Length];
            for(int i=0;i<windows.Length;i++) if(windows[i])
            {
                windowPositions[i]=windows[i].localPosition;
                windowTravel[i]=windows[i].parent.InverseTransformVector(-transform.up*.34f);
            }
            closedVents=new Quaternion[vents.Length]; ventAxes=new Vector3[vents.Length];
            for(int i=0;i<vents.Length;i++) if(vents[i]) { closedVents[i]=vents[i].localRotation; ventAxes[i]=vents[i].InverseTransformDirection(transform.up).normalized; }
        }
        internal Quaternion ClosedPanelRotation(int index) => closedPanels[index];
        public bool IsPanelOpen(int index) { Initialize(); return index>=0 && index<open.Length && open[index]; }
        public void SetPanelOpen(int index,bool value) { Initialize(); if(index>=0 && index<open.Length) open[index]=value; }
        public void SetPanelProgress(int index,float value)
        {
            Initialize(); if(index<0||index>=progress.Length||!panels[index]) return;
            controlledPanels[index]=true; open[index]=value>0;
            ApplyPanel(index,Mathf.Clamp01(value));
        }
        public void ReleasePanel(int index) { Initialize(); if(index>=0&&index<controlledPanels.Length) controlledPanels[index]=false; }
        void ApplyPanel(int i,float next)
        {

            float angle=i<4?(i%2==0?58:-58):i==4?hoodOpenAngle:65;
            panels[i].localRotation=closedPanels[i]*Quaternion.AngleAxis(angle*Mathf.SmoothStep(0,1,next),panelAxes[i]);
            RecordPanelProgress(i,next);
        }

        internal void TrackAnimatedPanel(int i, float next)
        {
            controlledPanels[i]=true;
            open[i]=next>0;
            RecordPanelProgress(i,next);
        }

        void RecordPanelProgress(int i,float next)
        {
            bool latched=i<4 && progress[i]>0 && next==0;
            progress[i]=next;
            if(latched && TryGetComponent<VehicleSnowCover>(out var snow) && snow.isActiveAndEnabled)
                snow.OnDoorLatched(panels[i]);
        }
        public int AccessDoor(Vector3 position)=>transform.InverseTransformPoint(position).x<=0?0:1;
        public void SetWindowsOpen(bool value) { Initialize(); WindowsOpen=value; }
        public void SetVentsOpen(bool value) { Initialize(); VentsOpen=value; }
        public void CloseAll()
        {
            Initialize(); for(int i=0;i<open.Length;i++) open[i]=false;
            WindowsOpen=false; VentsOpen=false;
        }
        public void CycleHeadlights()=>Headlights=(HeadlightMode)(((int)Headlights+1)%3);
        public bool ResolveHeadlights(bool automatic)=>Headlights==HeadlightMode.Auto?automatic:Headlights==HeadlightMode.On;
        public void SetHazards(bool value) { HazardsEnabled=value; signalTime=0; }
        public void StartEngineWithHeadlights()
        {
            Car.SetEngineRunning(true);
            Headlights = HeadlightMode.On;
        }
        public void ToggleEngine()=>Car.SetEngineRunning(!Car.EngineRunning);
        public void Advance(float deltaTime)
        {
            Initialize();
            for(int i=0;i<panels.Length;i++) if(panels[i])
            {
                if(controlledPanels[i]) continue;
                ApplyPanel(i,Mathf.MoveTowards(progress[i],open[i]?1:0,deltaTime/.35f));
            }
            windowProgress=Mathf.MoveTowards(windowProgress,WindowsOpen?1:0,deltaTime/.6f);
            for(int i=0;i<windows.Length;i++) if(windows[i]) windows[i].localPosition=windowPositions[i]+windowTravel[i]*Mathf.SmoothStep(0,1,windowProgress);
            ventProgress=Mathf.MoveTowards(ventProgress,VentsOpen?1:0,deltaTime/.35f);
            for(int i=0;i<vents.Length;i++) if(vents[i]) vents[i].localRotation=closedVents[i]*Quaternion.AngleAxis((i==0?45:-45)*Mathf.SmoothStep(0,1,ventProgress),ventAxes[i]);
            AdvanceWipers(deltaTime);
            if(HazardsEnabled) signalTime=Mathf.Repeat(signalTime+deltaTime,1f);
            bool showHazard=HazardLit;
            signalBlock.SetColor("_EmissionColor",showHazard?new Color(5f,1.2f,.015f):Color.black);
            foreach(var lens in indicatorLenses) if(lens) lens.SetPropertyBlock(signalBlock);
            foreach(var light in indicatorLights) if(light) light.intensity=showHazard?1.1f:0;
        }
    }
}
