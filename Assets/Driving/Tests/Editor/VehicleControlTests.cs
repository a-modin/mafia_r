using NUnit.Framework;
namespace Driving.Tests
{
    public class VehicleControlTests
    {
        [TestCase(-1f, 10f, 0f, 1f)]
        [TestCase(-1f, 0f, -1f, 0f)]
        [TestCase(1f, -10f, 0f, 1f)]
        [TestCase(1f, 0f, 1f, 0f)]
        [TestCase(0f, 10f, 0f, 0f)]
        [TestCase(-0.5f, 1f, 0f, 0.5f)]
        [TestCase(1f, -0.4f, 1f, 0f)]
        public void OppositePedalBrakesBeforeChangingDirection(float demand, float speed, float drive, float brake)
        {
            VehiclePedals.Resolve(demand, speed, out float actualDrive, out float actualBrake);
            Assert.That(actualDrive, Is.EqualTo(drive));
            Assert.That(actualBrake, Is.EqualTo(brake));
        }
    }
}
