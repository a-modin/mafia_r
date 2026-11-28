using UnityEngine;
namespace Driving
{
    [DisallowMultipleComponent,RequireComponent(typeof(VehicleController))]
    public sealed class VehicleInteractions : MonoBehaviour
    {
        // FL, FR, RL, RR, hood, trunk. The imported pivots are the actual hinges.
        public float hoodOpenAngle=62f;
        public Transform[] panels=new Transform[0];
        public Transform[] windows=new Transform[0];
        public Transform[] vents=new Transform[0];
        public Renderer[] indicatorLenses=new Renderer[0];
        public Light[] indicatorLights=new Light[0];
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
        public bool IsPanelOpen(int index) { Initialize(); return index>=0 && index<open.Length && open[index]; }
        public void SetPanelOpen(int index,bool value) { Initialize(); if(index>=0 && index<open.Length) open[index]=value; }
        public void SetPanelProgress(int index,float value)
        {
            Initialize(); if(index<0||index>=progress.Length||!panels[index]) return;
            controlledPanels[index]=true; progress[index]=Mathf.Clamp01(value); open[index]=progress[index]>0;
            ApplyPanel(index);
        }
        public void ReleasePanel(int index) { Initialize(); if(index>=0&&index<controlledPanels.Length) controlledPanels[index]=false; }
        void ApplyPanel(int i)
        {
            float angle=i<4?(i%2==0?58:-58):i==4?hoodOpenAngle:65;
            panels[i].localRotation=closedPanels[i]*Quaternion.AngleAxis(angle*Mathf.SmoothStep(0,1,progress[i]),panelAxes[i]);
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
        public void ToggleEngine()=>Car.SetEngineRunning(!Car.EngineRunning);
        public void Advance(float deltaTime)
        {
            Initialize();
            for(int i=0;i<panels.Length;i++) if(panels[i])
            {
                if(controlledPanels[i]) continue;
                progress[i]=Mathf.MoveTowards(progress[i],open[i]?1:0,deltaTime/.35f);
                ApplyPanel(i);
            }
            windowProgress=Mathf.MoveTowards(windowProgress,WindowsOpen?1:0,deltaTime/.6f);
            for(int i=0;i<windows.Length;i++) if(windows[i]) windows[i].localPosition=windowPositions[i]+windowTravel[i]*Mathf.SmoothStep(0,1,windowProgress);
            ventProgress=Mathf.MoveTowards(ventProgress,VentsOpen?1:0,deltaTime/.35f);
            for(int i=0;i<vents.Length;i++) if(vents[i]) vents[i].localRotation=closedVents[i]*Quaternion.AngleAxis((i==0?45:-45)*Mathf.SmoothStep(0,1,ventProgress),ventAxes[i]);
            if(HazardsEnabled) signalTime=Mathf.Repeat(signalTime+deltaTime,1f);
            bool showHazard=HazardLit;
            signalBlock.SetColor("_EmissionColor",showHazard?new Color(5f,1.2f,.015f):Color.black);
            foreach(var lens in indicatorLenses) if(lens) lens.SetPropertyBlock(signalBlock);
            foreach(var light in indicatorLights) if(light) light.intensity=showHazard?1.1f:0;
        }
    }
}
