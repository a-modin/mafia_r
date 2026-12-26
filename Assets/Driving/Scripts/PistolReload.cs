using UnityEngine;

namespace Driving
{
    // Sample in the same LateUpdate as the aiming IK, after locomotion and recoil.
    internal sealed class PistolReload
    {
        readonly PistolAmmo ammo;
        readonly Transform root, hips, weapon, parent, magazine, slide;
        readonly Material steel;
        readonly Collider player;
        float TimeInPose => ammo.ReloadTime;
        float SlidePull => Ease(2.06f, PistolAmmo.ReleaseAt, TimeInPose + ammo.TimeOffset);
        static float Ease(float a, float b, float t) => Mathf.SmoothStep(0, 1, Mathf.InverseLerp(a, b, t));
        internal float Weight => Ease(ammo.SlideOnly ? 0f : .12f, ammo.SlideOnly ? .36f : .51f, TimeInPose)
            * (1 - Ease(ammo.Duration - .35f, ammo.Duration, TimeInPose));

        internal PistolReload(PistolAmmo ammo, Transform parent, Transform weapon, Transform hips, Transform slide)
        {
            this.ammo = ammo;
            this.parent = parent;
            this.weapon = weapon;
            this.hips = hips;
            this.slide = slide;
            root = weapon.parent;
            player = root.GetComponent<CharacterController>();
            steel = new Material(Shader.Find("Standard")) { color = new Color(.15f, .16f, .18f) };
            steel.SetFloat("_Metallic", .62f);
            steel.SetFloat("_Glossiness", .48f);
            magazine = CreateMagazine(weapon, "Запасной магазин");
            magazine.gameObject.SetActive(false);
            ammo.Removed += Drop;
        }

        internal void Dispose()
        {
            ammo.Removed -= Drop;
            Object.Destroy(steel);
        }

        // The origin is at the floorplate. The seated magazine is part of the TT mesh.
        Transform CreateMagazine(Transform owner, string name)
        {
            var body = new GameObject(name).transform;
            body.SetParent(owner, false);
            void Part(string label, Vector3 size, float y)
            {
                var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
                part.name = label;
                var collider = part.GetComponent<Collider>();
                collider.enabled = false;
                Object.Destroy(collider);
                part.transform.SetParent(body, false);
                part.transform.localScale = size;
                part.transform.localPosition = Vector3.up * y;
                part.GetComponent<Renderer>().sharedMaterial = steel;
            }
            Part("Корпус", new Vector3(.018f, .117f, .036f), .059f);
            Part("Пятка", new Vector3(.024f, .008f, .047f), .004f);
            return body;
        }

        static readonly Vector3 Seat = new(0, -.125f, -.009f);
        static readonly Quaternion Tilt = Quaternion.Euler(9, 0, 0);

        void Drop()
        {
            var body = CreateMagazine(parent, "Выпавший магазин");
            body.SetPositionAndRotation(weapon.TransformPoint(Seat), weapon.rotation * Tilt);
            body.localScale = weapon.lossyScale;
            body.gameObject.layer = LayerMask.NameToLayer("Ignore Raycast");
            var box = body.gameObject.AddComponent<BoxCollider>();
            box.center = Vector3.up * .059f;
            box.size = new Vector3(.019f, .118f, .038f);
            if (player) Physics.IgnoreCollision(box, player);
            var rb = body.gameObject.AddComponent<Rigidbody>();
            rb.mass = .12f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.linearVelocity = -body.up * 1.65f + root.right * .24f;
            rb.angularVelocity = root.right * 2.2f + root.forward * 1.4f;
            Object.Destroy(body.gameObject, 6f);
        }

        internal void Cancel()
        {
            // The hand prop can already be gone when leaving the scene.
            if (magazine) magazine.gameObject.SetActive(false);
        }

        internal void PullSlide()
        {
            if (!ammo.Reloading || !ammo.RackSlide || ammo.Chambered) return;
            // Already locked open after the last shot. Only show the short overtravel.
            float pull = SlidePull;
            if (pull > 0) slide.localPosition = Vector3.back * (.036f + .008f * pull);
        }

        internal void Hold(ref Vector3 grip, ref Quaternion rotation)
        {
            float t = TimeInPose;
            if (!ammo.Reloading) return;
            // Roll the grip towards the incoming magazine, then square it up
            // under the returning hand. Keep a little give at the seating impact.
            float seat = PistolAmmo.InsertAt;
            float bump = ammo.SlideOnly ? 0f : Ease(seat - .04f, seat + .04f, t) * (1 - Ease(seat + .04f, seat + .18f, t));
            float roll = ammo.SlideOnly ? 0f : Ease(.35f, .74f, t) * (1 - Ease(seat + .06f, seat + .34f, t));
            float brace = ammo.RackSlide ? Ease(1.94f, PistolAmmo.ReleaseAt, t + ammo.TimeOffset) *
                (1 - Ease(PistolAmmo.ReleaseAt, 2.39f, t + ammo.TimeOffset)) : 0f;
            var chest = root.position + root.rotation * new Vector3(.045f - .03f * roll,
                1.31f + .022f * bump + .036f * roll, .355f + .024f * brace);
            grip = Vector3.Lerp(grip, chest, Weight);
            rotation = Quaternion.Slerp(rotation, root.rotation *
                Quaternion.Euler(-9 - 9 * roll - 3 * bump, -12 - 6 * roll, -7 - 17 * roll), Weight);
        }

        // Glance down at the incoming magazine, then pick up the target again.
        internal float Glance => ammo.Reloading && !ammo.SlideOnly
            ? Ease(.69f, 1.12f, TimeInPose) * (1 - Ease(PistolAmmo.InsertAt, 1.88f, TimeInPose)) : 0f;

        internal float FingerCurl
        {
            get
            {
                if (!ammo.Reloading) return 1f;
                float t = TimeInPose;
                float open = ammo.SlideOnly ? 0f : Ease(.17f, .54f, t) - Ease(.61f, .76f, t)
                    + Ease(1.46f, 1.64f, t) - Ease(1.82f, 2.01f, t);
                if (ammo.RackSlide)
                {
                    float phase = t + ammo.TimeOffset;
                    if (ammo.SlideOnly) open += Ease(1.56f, 1.81f, phase) - Ease(1.87f, 2.01f, phase);
                    open += Ease(2.19f, 2.31f, phase) - Ease(2.38f, 2.56f, phase);
                }
                return 1f - .72f * open;
            }
        }

        static float Arc(float u) => 4 * u * (1 - u);

        internal void Support(ref Vector3 wrist, ref Quaternion palm)
        {
            float t = TimeInPose;
            bool carrying = ammo.Reloading && !ammo.SlideOnly && t >= .72f && !ammo.HasMagazine;
            if (magazine.gameObject.activeSelf != carrying) magazine.gameObject.SetActive(carrying);
            if (!ammo.Reloading) return;
            Vector3 Local(float x, float y, float z) => root.rotation * new Vector3(x, y, z);
            var rest = wrist;
            var restPalm = palm;
            if (!ammo.SlideOnly)
            {
                var pocket = hips.position + Local(-.167f, .175f, .116f);
                var axis = weapon.rotation * Tilt;
                var seat = weapon.TransformPoint(Seat);
                var under = seat - axis * Vector3.up * .17f;
                var reach = root.rotation * Quaternion.Euler(64, 18, 0);
                var feed = axis * Quaternion.Euler(-12, 30, 0);
                float down = Ease(.16f, .63f, t);
                float rise = Ease(.76f, 1.23f, t);
                // Guide the tip into the well before pushing the base home.
                float insert = .28f * Ease(1.24f, 1.38f, t) + .72f * Ease(1.38f, PistolAmmo.InsertAt, t);
                var hold = new Vector3(-.035f, .002f, -.084f);
                var bottom = Vector3.Lerp(pocket - reach * hold, under, rise)
                    + Local(-.055f, .022f, .085f) * Arc(rise);
                bottom = Vector3.Lerp(bottom, seat, insert);
                var hand = Quaternion.Slerp(reach, feed, rise);
                wrist = Vector3.Lerp(rest, bottom + hand * hold, down) + Local(-.085f, -.018f, .03f) * Arc(down);
                palm = Quaternion.Slerp(restPalm, hand, down);
                if (carrying) magazine.SetPositionAndRotation(bottom, Quaternion.Slerp(root.rotation, axis, rise));
            }
            if (ammo.RackSlide)
            {
                float phase = t + ammo.TimeOffset;
                float grab = Ease(ammo.SlideOnly ? PistolAmmo.InsertAt : 1.64f, 2.01f, phase);
                var contact = weapon.TransformPoint(new Vector3(-.064f, .028f, -.015f - .048f * SlidePull));
                wrist = Vector3.Lerp(wrist, contact, grab)
                    + Local(-.105f, .034f, -.025f) * Arc(grab);
                palm = Quaternion.Slerp(palm, weapon.rotation * Quaternion.Euler(15, 48, -78), grab);
            }
            // Re-establish the two-handed grip before extending the arms.
            float back = Ease(ammo.Duration - .53f, ammo.Duration - .25f, t);
            wrist = Vector3.Lerp(wrist, rest, back) + Local(-.065f, .006f, -.018f) * Arc(back);
            palm = Quaternion.Slerp(palm, restPalm, back);
        }
    }
}
