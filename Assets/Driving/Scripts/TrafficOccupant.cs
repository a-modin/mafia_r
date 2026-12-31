using UnityEngine;

namespace Driving
{
    // The chassis finds the seated rig for shots without adding colliders to the car.
    internal static class TrafficOccupant
    {
        static readonly string[] civilians = { "GopnikFriend", "YoungWoman", "ElderlyMan" };

        internal static GameObject Seat(Transform car, bool patrol, string preferred = null)
        {
            var model = patrol ? "MilitiaOfficer" : !string.IsNullOrEmpty(preferred) ? preferred : civilians[Random.Range(0, civilians.Length)];
            var source = Resources.Load<GameObject>(model).GetComponent<WalkingPlayer>();
            var visual = Object.Instantiate(source.visual, car, false);
            visual.name = "NPC driver";
            foreach (var script in visual.GetComponentsInChildren<MonoBehaviour>(true)) script.enabled = false;
            var rig = visual.GetComponentInChildren<Animator>();
            Pose(car, visual, rig);
            CharacterMeshes.RegisterNpc(visual.gameObject);
            var vehicle = car.GetComponent<VehicleController>();
            vehicle.DriverTarget = ShotReaction.Bind(rig, rig);
            return visual.gameObject;
        }

        internal static void Pose(Transform car, Transform root, Animator rig)
        {
            var culling = rig.cullingMode;
            rig.enabled = true;
            rig.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            rig.Play("Idle", 0, 0f);
            rig.Update(0f);
            rig.enabled = false;

            rig.cullingMode = culling;
            Vector3 seat, hub;
            Vector3 grip = new(.155f, .055f, -.035f);
            bool bus = car.TryGetComponent<ArticulatedBus>(out _);
            if (bus)
            {
                seat = ArticulatedBus.DriverSeat;
                hub = ArticulatedBus.SteeringHub;
                grip = new Vector3(.167f, -.018f, -.066f);
            }
            else
            {
                var cabin = car.GetComponent<VehicleInteractions>();
                seat = car.InverseTransformPoint(cabin.panels[0].position)
                    + new Vector3(.34f, -.115f, -.79f) + cabin.driverSeatOffset;
                hub = cabin.driverWheel ? car.InverseTransformPoint(cabin.driverWheel.position)
                    : seat + new Vector3(0, .36f, .42f);
                if (cabin.driverWheel) seat.x = hub.x;
                if (cabin.wheelWristOffset != Vector3.zero) grip = cabin.wheelWristOffset;
            }
            root.localRotation = Quaternion.Euler(bus ? -3 : -8, 0, 0);
            root.position += car.TransformPoint(seat) - rig.GetBoneTransform(HumanBodyBones.Hips).position;
            var head = rig.GetBoneTransform(HumanBodyBones.Head);
            head.rotation = Quaternion.AngleAxis(bus ? 3 : 8, car.right) * head.rotation;
            for (int side = -1; side <= 1; side += 2)
            {
                var arm = side < 0
                    ? new HumanoidLimb(rig, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand)
                    : new HumanoidLimb(rig, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand);
                var leg = side < 0
                    ? new HumanoidLimb(rig, HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot)
                    : new HumanoidLimb(rig, HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot);
                arm.Reach(car.TransformPoint(hub + new Vector3(side * grip.x, grip.y, grip.z)),
                    side * car.right - car.up, 1);
                leg.Reach(car.TransformPoint(seat + new Vector3(side * .12f, bus ? -.435f : -.28f, bus ? .43f : .52f)), car.up, 1);
            }
        }
    }
}
