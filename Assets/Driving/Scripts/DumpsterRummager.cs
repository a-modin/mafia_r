using System.Linq;
using UnityEngine;

namespace Driving
{
    [DefaultExecutionOrder(200)]
    public sealed class DumpsterRummager : MonoBehaviour
    {
        public GameObject womanPrefab;
        Transform bin, woman, spine, head;
        Quaternion spineRest, headRest;
        Arm left, right;
        Transform bottle, grip;

        sealed class Arm
        {
            readonly Transform upper, lower, hand, finger;
            readonly Quaternion shoulderRest, elbowRest, wristRest;

            public Arm(Transform[] bones, string side)
            {
                Transform Bone(string part) => bones.First(t => t.name == side + "_" + part);
                upper = Bone("UpperArm");
                lower = Bone("LowerArm");
                hand = Bone("Hand");
                finger = Bone("MiddleProximal");
                shoulderRest = upper.localRotation;
                elbowRest = lower.localRotation;
                wristRest = hand.localRotation;
            }

            public void Reach(Transform root, Vector3 elbow, Vector3 wrist, Vector3 palm)
            {
                upper.localRotation = shoulderRest;
                lower.localRotation = elbowRest;
                hand.localRotation = wristRest;
                Aim(upper, lower, root.TransformDirection(elbow));
                Aim(lower, hand, root.TransformDirection(wrist));
                Aim(hand, finger, root.TransformDirection(palm));
            }
        }

        static void Aim(Transform joint, Transform tip, Vector3 direction) =>
            joint.rotation = Quaternion.FromToRotation(tip.position - joint.position, direction) * joint.rotation;

        void Start()
        {
            bin = GameObject.Find("/Courtyard dumpster 2")?.transform;
            if (!bin || !womanPrefab) { enabled = false; return; }
            woman = Instantiate(womanPrefab, transform).transform;
            woman.name = "Winter woman · rummaging";
            var walker = woman.GetComponent<WalkingPlayer>();
            walker.enabled = false;
            woman.GetComponent<SnowFootprints>().enabled = false;
            woman.GetComponentInChildren<Animator>().enabled = false;
            var bones = woman.GetComponentsInChildren<Transform>();
            Transform Bone(string name) => bones.First(t => t.name == name);
            var visual = walker.visual;
            visual.localScale *= 1.2f;
            CharacterMeshes.RegisterNpc(visual.gameObject);
            // The imported pose starts mid-stride. Plant the raised heel.
            Aim(Bone("Right_UpperLeg"), Bone("Right_LowerLeg"), new Vector3(.04f,-1,.12f));
            Aim(Bone("Right_LowerLeg"), Bone("Right_Foot"), new Vector3(0,-1,-.12f));
            Bone("Right_Foot").rotation = Bone("Left_Foot").rotation;
            spine = Bone("Spine");
            head = Bone("Head");
            spineRest = spine.localRotation;
            headRest = head.localRotation;
            left = new Arm(bones, "Left");
            right = new Arm(bones, "Right");
            grip = Bone("Right_MiddleProximal");
            var litter = Resources.Load<GameObject>("Street litter");
            var empty = litter ? litter.transform.Find("Khmel_Empty") : null;
            if (empty) bottle = Instantiate(empty, woman);
            LateUpdate();
        }

        void LateUpdate()
        {
            if (!woman) return;
            bool visible = bin && bin.gameObject.activeInHierarchy;
            if (woman.gameObject.activeSelf != visible) woman.gameObject.SetActive(visible);
            if (!visible) return;
            // Stay on the courtyard side even when the layout editor moves the bin.
            var forward = bin.forward.x > 0 ? -bin.forward : bin.forward;
            woman.SetPositionAndRotation(bin.position - forward * .94f, Quaternion.LookRotation(forward));
            Pose(Time.time);
        }

        void Pose(float time)
        {
            float phase = time * (2 * Mathf.PI / 6f);
            float sweep = Mathf.Sin(phase * 3);
            float lift = Mathf.SmoothStep(0, 1, Mathf.Clamp01(-Mathf.Sin(phase) * 1.3f));
            float reach = 1 - lift;
            spine.localRotation = spineRest;
            spine.Rotate(woman.right, 12 + 17 * reach + 3 * sweep, Space.World);
            head.localRotation = headRest;
            head.Rotate(woman.right, 13 + 5 * lift, Space.World);
            head.Rotate(woman.up, 9 * sweep, Space.World);
            // Brace the left hand on the lip, sift with the right, then lift and inspect.
            left.Reach(woman, new Vector3(-.38f,-.65f,1), new Vector3(.2f,.72f,1), new Vector3(0,-.45f,1));
            right.Reach(woman, new Vector3(.35f,-.35f + .75f * lift + .24f * sweep * reach,1),
                new Vector3(-.32f + .42f * sweep + .15f * lift, .55f + lift, 1 - .65f * lift),
                new Vector3(-.2f,-.85f + lift,1));
            if (bottle)
            {
                bottle.gameObject.SetActive(lift > .04f);
                bottle.SetPositionAndRotation(grip.position - woman.up * .15f + woman.forward * .025f,
                    woman.rotation * Quaternion.Euler(12, 0, -12 + 8 * sweep));
            }
        }
    }
}
