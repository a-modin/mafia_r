using UnityEngine;

namespace Driving
{
    [DefaultExecutionOrder(-100)]
    public sealed class DamagePlayground : MonoBehaviour
    {
        public VehicleInput driver;

        void Start()
        {
            driver.walker.SitIn(driver.vehicle, null);
            Camera.main.GetComponent<TopDownCamera>().SetThirdPersonMode(true);
        }
    }
}
