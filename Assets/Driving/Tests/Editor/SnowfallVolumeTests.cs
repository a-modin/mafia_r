using NUnit.Framework;
using UnityEngine;
namespace Driving.Tests
{
    public class SnowfallVolumeTests
    {
        [Test] public void TeleportRetainsAltitudeAndKeepsExistingFlakesInsideNewArea()
        {
            var destination=new Vector3(140,22,-120);
            foreach(var p in new[]{new Vector3(-80,2,90),new Vector3(5,12,-45),new Vector3(10,21,-40)}) {
                var wrapped=SnowfallVolume.WrapPosition(p,destination,23);
                Assert.That(wrapped.y,Is.EqualTo(p.y));
                Assert.That(Mathf.Abs(wrapped.x-destination.x),Is.LessThanOrEqualTo(23));
                Assert.That(Mathf.Abs(wrapped.z-destination.z),Is.LessThanOrEqualTo(23));
            }
        }
        [Test] public void DrivingDoesNotDragFlakesAlreadyNearThePlayer()
        {
            var p=new Vector3(5,3,-40); var movedCentre=new Vector3(8,22,-44);
            Assert.That(Vector3.Distance(SnowfallVolume.WrapPosition(p,movedCentre,23),p),Is.LessThan(.0001f));
        }
    }
}
