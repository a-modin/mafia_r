using UnityEngine;
namespace Driving
{
    public sealed class VehicleVisuals : MonoBehaviour
    {
        public WheelCollider[] wheels;
        public Transform[] visuals;
        public bool preserveImportedOrientation;
        Quaternion[] rotationOffsets;
        void Awake()
        {
            if (!preserveImportedOrientation || wheels == null || visuals == null) return;
            rotationOffsets = new Quaternion[Mathf.Min(wheels.Length, visuals.Length)];
            for (int i = 0; i < rotationOffsets.Length; i++)
                if (wheels[i] && visuals[i])
                    rotationOffsets[i] = Quaternion.Inverse(wheels[i].transform.rotation) * visuals[i].rotation;
        }
        void LateUpdate()
        {
            if(wheels==null||visuals==null) return;
            for(int i=0;i<Mathf.Min(wheels.Length,visuals.Length);i++)
                if(wheels[i] && wheels[i].enabled && visuals[i])
                { wheels[i].GetWorldPose(out Vector3 position,out Quaternion rotation); visuals[i].SetPositionAndRotation(position,rotationOffsets == null || i >= rotationOffsets.Length ? rotation : rotation * rotationOffsets[i]); }
        }
    }
}
