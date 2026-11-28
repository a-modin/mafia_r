using UnityEngine;
namespace Driving
{
    public sealed class TrafficStopLine : MonoBehaviour
    {
        public TrafficSignal signal;
        public bool northSouth;
        public SignalColour Colour=>signal?signal.SignalFor(northSouth):SignalColour.Green;
        public bool AheadOf(Vector3 position,Vector3 heading,out float distance)
        {
            var forward=transform.forward; var difference=transform.position-position;
            distance=Vector3.Dot(difference,forward);
            return Vector3.Dot(heading,forward)>0.75f&&distance>=0&&distance<125&&Mathf.Abs(Vector3.Dot(difference,transform.right))<3;
        }
    }
}
