using UnityEngine;
namespace Driving
{
    public enum SignalColour { Red,Amber,Green }
    [System.Serializable]
    public sealed class SignalHead
    {
        public bool northSouth;
        public Renderer[] lenses;
        public Light glow;
    }
    public sealed class TrafficSignal : MonoBehaviour
    {
        public SignalHead[] heads;
        [SerializeField] float cycleTime;
        MaterialPropertyBlock block;
        // 14 seconds green, 3 amber, then one second with all approaches red.
        public SignalColour SignalFor(bool northSouth)
        {
            float phase=Mathf.Repeat(cycleTime+(northSouth?0:18),36);
            return phase<14?SignalColour.Green:phase<17?SignalColour.Amber:SignalColour.Red;
        }
        void Start()=>SetCycleTime(cycleTime);
        void Update()
        {
            var previousNorthSouth = SignalFor(true);
            var previousEastWest = SignalFor(false);
            cycleTime = Mathf.Repeat(cycleTime + Time.deltaTime, 36f);
            if (previousNorthSouth != SignalFor(true) || previousEastWest != SignalFor(false))
                ApplySignalVisuals();
        }
        public void Advance(float seconds)=>SetCycleTime(cycleTime+seconds);
        public void SetCycleTime(float seconds)
        {
            cycleTime=Mathf.Repeat(seconds,36);
            ApplySignalVisuals();
        }

        void ApplySignalVisuals()
        {
            if(heads==null) return;
            if(block==null) block=new MaterialPropertyBlock();
            foreach(var head in heads)
            {
                var state=SignalFor(head.northSouth);
                for(int i=0;i<head.lenses.Length;i++)
                {
                    var lens=head.lenses[i]; if(!lens) continue;
                    Color colour=i==0?new Color(1,0.025f,0.008f):i==1?new Color(1,0.48f,0.015f):new Color(0.02f,1,0.16f);
                    if(lens.sharedMaterial) lens.sharedMaterial.EnableKeyword("_EMISSION");
                    lens.GetPropertyBlock(block); block.SetColor("_Color",colour*(i==(int)state?0.5f:0.045f));
                    block.SetColor("_EmissionColor",i==(int)state?colour*3.2f:Color.black); lens.SetPropertyBlock(block);
                    if(head.glow&&i==(int)state) { head.glow.color=colour; head.glow.transform.position=lens.transform.position+Vector3.up*0.18f; }
                }
            }
        }
    }
}
