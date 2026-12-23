using UnityEngine;
using static UnityEngine.HumanBodyBones;

namespace Driving
{
    // Arena prototype. Solve after the locomotion clip and camera follow have both advanced.
    internal sealed class PistolAim
    {
        const float BarrelHeight = 1.4f;
        readonly Transform root, hand, index, middle, little;
        readonly HumanoidLimb arm;
        readonly Transform[] fingers = new Transform[12];
        internal readonly Transform Weapon;
        const float BarrelLength = .25f;
        internal Vector3 Pivot => root.position + Vector3.up * BarrelHeight;
        internal Vector3 Muzzle => Weapon.position + Weapon.forward * BarrelLength;
        internal Vector3 Target { get; private set; }
        bool hasTarget;
        RaycastHit[] hits = new RaycastHit[8];
        internal Vector2 Reticle { get; private set; }
        bool stick;
        const float ScreenHeightsPerSecond = 1.2f;

        internal PistolAim(WalkingPlayer hero, Material grip, Material steel)
        {
            root = hero.transform;
            var rig = hero.animator;
            arm = new HumanoidLimb(rig, RightUpperArm, RightLowerArm, RightHand);
            hand = rig.GetBoneTransform(RightHand);
            for (int i = 0; i < fingers.Length; i++)
                fingers[i] = rig.GetBoneTransform(RightIndexProximal + i);
            index = fingers[0];
            middle = fingers[3];
            little = fingers[9];

            Weapon = new GameObject("Пистолет").transform;
            Weapon.SetParent(root, false);
            Part("Рукоять", PrimitiveType.Cube, new Vector3(0,-.076f,0),
                new Vector3(.052f,.155f,.068f), 12f, grip);
            Part("Ствол", PrimitiveType.Cylinder, Vector3.forward * (BarrelLength - .145f),
                new Vector3(.058f,.145f,.058f), 90f, steel);
        }

        void Part(string name, PrimitiveType shape, Vector3 offset, Vector3 size, float pitch, Material material)
        {
            var part = GameObject.CreatePrimitive(shape);
            part.name = name;
            var collider = part.GetComponent<Collider>();
            collider.enabled = false;
            Object.Destroy(collider);
            part.transform.SetParent(Weapon, false);
            part.transform.localPosition = offset;
            part.transform.localRotation = Quaternion.Euler(pitch, 0, 0);
            part.transform.localScale = size;
            part.GetComponent<Renderer>().sharedMaterial = material;
        }

        internal void Aim(Camera view, Vector2 look, Vector2 pointer, bool mouseMoved, bool mouseAvailable, float dt)
        {
            var bounds = view.pixelRect;
            if (look.sqrMagnitude > .01f)
            {
                if (!stick) Reticle = mouseAvailable ? pointer : bounds.center;
                stick = true;
                // Keep small corrections slow and allow a fast sweep at full deflection.
                var input = Vector2.ClampMagnitude(look, 1f);
                Reticle += input * (input.magnitude * ScreenHeightsPerSecond * bounds.height * dt);
            }
            else if (mouseMoved && mouseAvailable) stick = false;

            if (stick)
                Reticle = new Vector2(Mathf.Clamp(Reticle.x, bounds.xMin, bounds.xMax - 1f),
                    Mathf.Clamp(Reticle.y, bounds.yMin, bounds.yMax - 1f));
            else if (mouseAvailable) Reticle = pointer;

            var pivot = Pivot;
            if (!stick && !mouseAvailable) return;
            var ray = view.ScreenPointToRay(Reticle);
            hasTarget = true;
            Target = Cast(ray, view.farClipPlane, out var hit) ? hit.point : ray.GetPoint(view.farClipPlane);
            var facing = Vector3.ProjectOnPlane(Target - pivot, Vector3.up);
            if (facing.sqrMagnitude > .001f) root.rotation = Quaternion.LookRotation(facing);
        }

        // Both the camera ray and the moving bullet must skip the shooter's capsule.
        internal bool Cast(Ray ray, float distance, out RaycastHit nearest)
        {
            int count;
            while ((count = Physics.RaycastNonAlloc(ray, hits, distance, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore)) == hits.Length)
                System.Array.Resize(ref hits, hits.Length * 2);
            nearest = default;
            for (int i = 0; i < count; i++)
            {
                var hit = hits[i];
                if (hit.collider.transform.IsChildOf(root)) continue;
                if (!nearest.collider || hit.distance < nearest.distance) nearest = hit;
            }
            return nearest.collider;
        }

        internal bool ShowReticle(bool mouseAvailable) => stick || mouseAvailable;

        internal void Pose()
        {
            var pivot = Pivot;
            var forward = !hasTarget || Target == pivot ? root.forward : (Target - pivot).normalized;
            var rotation = Quaternion.LookRotation(forward, Vector3.Cross(forward, root.right));
            var wrist = pivot + rotation * new Vector3(.035f, -.08f, .46f);
            arm.Reach(wrist, Vector3.down + root.right * .6f, 1f);
            if (middle && index && little)
            {
                var palm = Quaternion.LookRotation(middle.position - hand.position, index.position - little.position);
                hand.rotation = rotation * Quaternion.Inverse(palm) * hand.rotation;
                var hinge = hand.InverseTransformDirection(-Vector3.up);
                for (int i = 3; i < fingers.Length; i++)
                    if (fingers[i]) fingers[i].localRotation = Quaternion.AngleAxis(i % 3 == 1 ? 90 : 65, hinge);
            }
            var grip = hand.position + rotation * new Vector3(-.035f, .08f, .08f);
            if (hasTarget && (Target - grip).sqrMagnitude > .0001f)
                rotation = Quaternion.LookRotation(Target - grip, rotation * Vector3.up);
            Weapon.SetPositionAndRotation(grip, rotation);
        }

        internal void Draw()
        {
            if (Event.current.type != EventType.Repaint) return;
            float x = Mathf.Round(Reticle.x), y = Mathf.Round(Screen.height - Reticle.y);
            var old = GUI.color;
            void Bar(float dx, float dy, float w, float h)
            {
                GUI.color = Color.black;
                GUI.DrawTexture(new Rect(x+dx-1,y+dy-1,w+2,h+2), Texture2D.whiteTexture);
                GUI.color = Color.white;
                GUI.DrawTexture(new Rect(x+dx,y+dy,w,h), Texture2D.whiteTexture);
            }
            Bar(-11,-1,7,2);
            Bar(4,-1,7,2);
            Bar(-1,-11,2,7);
            Bar(-1,4,2,7);
            Bar(-1,-1,2,2);
            GUI.color = old;
        }
    }
}
