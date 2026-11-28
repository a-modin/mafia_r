using UnityEngine;
namespace Driving
{
    [RequireComponent(typeof(VehicleController))]
    public sealed class ParkedVehicle : MonoBehaviour
    {
        void Start() { GetComponent<VehicleController>().SetInput(0f,0f,true); }
    }
}
