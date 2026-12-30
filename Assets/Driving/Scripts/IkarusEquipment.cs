using UnityEngine;

namespace Driving
{
    // One pair of folding wings on each jamb. The knuckle is a child
    // of the jamb leaf, so its pin follows the wing even on the trailer.
    [DisallowMultipleComponent]
    public sealed class IkarusEquipment : MonoBehaviour
    {
        public const int DoorCount = 4;
        public Transform[] jambLeaves, foldingLeaves;
        public Renderer[] headlamps, amberMarkers, redMarkers;
        public Light[] beams;
        public VehicleEffects effects;
        internal WorldAtmosphere lighting;
        readonly float[] travel = new float[DoorCount];
        int openMask;
        public bool AllOpen => openMask == (1 << DoorCount) - 1;
        public bool IsOpen(int door) => (uint)door < DoorCount && (openMask & (1 << door)) != 0;

        internal bool FrontDoorOpen => travel[0] >= 1f;

        internal Vector3 FrontDoorCentre => (jambLeaves[0].localPosition + jambLeaves[1].localPosition) * .5f;

        internal float FrontDoorDistance(Vector3 point)
        {
            // The two fixed hinge posts delimit the real entrance even mid-stroke.
            var p = transform.InverseTransformPoint(point);
            var centre = FrontDoorCentre;
            float lateral = p.x - centre.x, along = p.z - centre.z;
            if (lateral < -.18f || lateral > 1.55f || Mathf.Abs(along) > 1.05f ||
                p.y < -1.65f || p.y > .45f) return float.PositiveInfinity;
            return Mathf.Sqrt(lateral*lateral + along*along);
        }

        public void SetDoor(int door, bool value)
        {
            if ((uint)door >= DoorCount || IsOpen(door) == value) return;
            if (value) openMask |= 1 << door;
            else openMask &= ~(1 << door);
            if (Application.isPlaying && isActiveAndEnabled && TryGetComponent<VehicleInteractions>(out var controls))
                controls.PlayDoorSound(door, value);
        }

        public void SetAll(bool value)
        {
            for (int i = 0; i < DoorCount; i++) SetDoor(i, value);
        }

        internal void Restore(int mask)
        {
            openMask = mask & ((1 << DoorCount) - 1);
            for (int i = 0; i < DoorCount; i++) Pose(i, IsOpen(i) ? 1f : 0f);
        }

        internal void Advance(float dt)
        {
            for (int i = 0; i < DoorCount; i++)
            {
                bool opening = IsOpen(i);
                float next = Mathf.MoveTowards(travel[i], opening ? 1f : 0f, dt / (opening ? 1.15f : 1.35f));
                if (next != travel[i]) Pose(i, next);
            }
        }

        void Pose(int door, float t)
        {
            travel[door] = t;
            float yaw = Mathf.SmoothStep(0f, 85f, t);
            for (int j = door * 2; j < door * 2 + 2; j++)
            {
                // Equal links turn in opposite directions in section space.
                // The free edge slides along the lintel instead of swinging outside.
                jambLeaves[j].localRotation = Quaternion.AngleAxis(yaw, Vector3.up);
                foldingLeaves[j].localRotation = Quaternion.AngleAxis(-2f * yaw, Vector3.up);
                yaw = -yaw;
            }
        }

        static readonly int Emission = Shader.PropertyToID("_EmissionColor");
        MaterialPropertyBlock block;
        internal void ApplyLights(bool on)
        {
            bool night = lighting && lighting.isActiveAndEnabled ? lighting.VehicleLightsOn : effects.nightAmount > .5f;
            UpdateCabin(night);
            block ??= new MaterialPropertyBlock();
            Glow(amberMarkers, on ? new Color(1.7f,.45f,.035f) : Color.black);
            Glow(redMarkers, on ? new Color(2.3f,.018f,.007f) : Color.black);
            // In the city WorldAtmosphere controls beam range, shadows and halos.
            if (lighting && lighting.isActiveAndEnabled) return;
            Glow(headlamps, on ? WorldAtmosphere.HalogenColour * .9f : Color.black);
            foreach (var beam in beams) beam.intensity = on && beam.enabled ? 1.25f : 0f;
        }

        static readonly int CabinGlow = Shader.PropertyToID("_CabinGlow");
        static readonly Color TubeColour = new(1f, .89f, .69f);
        MaterialPropertyBlock cabinBlock;
        Transform frontLights, rearLights;
        bool? cabinOn;

        void UpdateCabin(bool night)
        {
            if (!night && cabinOn == false) return;
            if (!night && !cabinOn.HasValue && !transform.Find("Cabin lights"))
            {
                cabinOn = false;
                return;
            }
            if (!frontLights)
            {
                var bus = GetComponent<ArticulatedBus>();
                frontLights = CabinLights(bus.tractor.transform, 2.35f, 5.15f, 7.95f);
                rearLights = CabinLights(bus.trailer.transform, -2.05f, -5.05f);
            }
            if (night != cabinOn)
            {
                cabinOn = night;
                SetDiffusers(frontLights.parent, night);
                SetDiffusers(rearLights.parent, night);
            }
            // Keep the glowing tubes visible at distance without lighting distant snow.
            bool near = night && (!lighting || !lighting.follow ||
                (lighting.follow.transform.position - transform.position).sqrMagnitude < 85f * 85f);
            if (frontLights.gameObject.activeSelf != near) frontLights.gameObject.SetActive(near);
            if (rearLights.gameObject.activeSelf != near) rearLights.gameObject.SetActive(near);
        }

        void SetDiffusers(Transform section, bool on)
        {
            var interior = section.Find("Interior").GetComponent<Renderer>();
            cabinBlock ??= new MaterialPropertyBlock();
            interior.GetPropertyBlock(cabinBlock);
            cabinBlock.SetColor(CabinGlow, on ? TubeColour * 1.35f : Color.black);
            interior.SetPropertyBlock(cabinBlock);
        }

        static Transform CabinLights(Transform section, params float[] stations)
        {
            const string name = "Cabin lights";
            // A copy made in the city editor already contains the light rig.
            var root = section.Find(name);
            if (root) return root;
            root = new GameObject(name).transform;
            root.SetParent(section, false);
            foreach (float z in stations)
            {
                // Short ceiling cones stop above the road. Wider pools start at
                // the windows so the floor and roof do not leak light.
                Spot("Aisle", new Vector3(0, 1.84f, z), Vector3.down, 2.65f, 142, 3.2f);
                for (int side = -1; side <= 1; side += 2)
                    Spot("Window", new Vector3(side * 1.24f, 1.30f, z),
                        new Vector3(side * .78f, -1, 0), 4.8f, 110, .85f);
            }
            return root;

            void Spot(string label, Vector3 position, Vector3 direction, float range, float angle, float intensity)
            {
                var lamp = new GameObject(label, typeof(Light)).GetComponent<Light>();
                lamp.transform.SetParent(root, false);
                lamp.transform.localPosition = position;
                lamp.transform.localRotation = Quaternion.LookRotation(direction, Vector3.forward);
                lamp.type = LightType.Spot;
                lamp.color = TubeColour;
                lamp.range = range;
                lamp.spotAngle = angle;
                lamp.intensity = intensity;
                lamp.shadows = LightShadows.None;
            }
        }

        void Glow(Renderer[] lenses, Color colour)
        {
            block.SetColor(Emission, colour);
            foreach (var lens in lenses) if (lens.enabled) lens.SetPropertyBlock(block);
        }
    }
}
