using System.Collections;
using UnityEngine;

namespace Driving
{
    // After the player's input and the walking poses, before BoxingOpponent processes contacts.
    [DefaultExecutionOrder(50)]
    public sealed class GopnikGathering : MonoBehaviour
    {
        public VehicleInput driver;
        public VehicleController car;
        public BoxingOpponent prefab;
        readonly BoxingOpponent[] members = new BoxingOpponent[3];
        internal SparringGroup Fight { get; private set; }
        bool chatting;

        IEnumerator Start()
        {
            // The saved courtyard can move or remove this particular car.
            yield return null;
            yield return null;
            if (!car || !car.gameObject.activeInHierarchy || !driver || !driver.walker || !prefab) yield break;
            var panels = car.GetComponent<VehicleInteractions>();
            panels.SetPanelProgress(0, 1f);
            panels.ReleasePanel(0);
            Physics.SyncTransforms();
            PlaceFriends();
        }

        internal bool PlaceFriends()
        {
            // Leave the hinge and the space swept by the driver's door clear.
            var offsets = new[] { new Vector3(-1.48f, 0, -.57f), new Vector3(-2.59f, 0, .16f),
                new Vector3(-2.52f, 0, -1.22f) };
            var points = new Vector3[3];
            var rotation = Quaternion.Euler(0, car.transform.eulerAngles.y, 0);
            foreach (float shift in new[] { 0f, -.55f, -1.1f, 2.45f })
            {
                bool clear = true;
                var centre = Vector3.zero;
                for (int i = 0; i < points.Length; ++i)
                {
                    var point = car.transform.position + rotation * (offsets[i] + Vector3.forward * shift);
                    if (!Physics.Raycast(point + Vector3.up * 2f, Vector3.down, out var ground, 4f,
                            ~0, QueryTriggerInteraction.Ignore) || ground.rigidbody || ground.normal.y < .75f ||
                        Mathf.Abs(ground.point.y - point.y) > .45f ||
                        Physics.CheckCapsule(ground.point + Vector3.up * .36f, ground.point + Vector3.up * 1.5f,
                            .3f, ~0, QueryTriggerInteraction.Ignore))
                    {
                        clear = false;
                        break;
                    }
                    points[i] = ground.point + Vector3.up * .04f;
                    centre += points[i] / 3f;
                }
                if (!clear) continue;
                var friend = Resources.Load<GameObject>("GopnikFriend")?.GetComponent<BoxingOpponent>();
                for (int i = 0; i < members.Length; ++i)
                {
                    var facing = Quaternion.LookRotation(Vector3.ProjectOnPlane(centre - points[i], Vector3.up));
                    var npc = members[i] = Instantiate(i == 1 && friend ? friend : prefab, points[i], facing, transform);
                    npc.name = $"Гопник у девятки · {i + 1}";
                    npc.GetComponent<GopnikResident>().enabled = false;
                    npc.Bind(driver);
                    npc.Gathering = this;
                    npc.Fighter.SetWalking(true, points[i]);
                    npc.Fighter.controller.Move(Vector3.down * .15f);
                    npc.Fighter.animator.Play("Idle", 0, i / 3f);
                }
                chatting = true;
                return true;
            }
            return false;
        }

        internal void JoinFight(BoxingOpponent struck)
        {
            chatting = false;
            foreach (var npc in members)
                if (npc && npc.isActiveAndEnabled && npc.Fighter.IsWalking && !npc.Fighter.IsFallen)
                    npc.Retaliating = true;
            if (Fight != null) return;
            int index = System.Array.IndexOf(members, struck);
            (members[0], members[index]) = (struck, members[0]);
            Fight = new SparringGroup(driver.walker, members);
        }

        void Update()
        {
            if (Fight == null || SceneModeSwitch.IsPaused) return;
            if (!System.Array.Exists(members, npc => npc && npc.Retaliating)) Fight = null;
            else if (!driver.vehicle && !driver.IsTransitioning && !driver.walker.ControlsLocked)
                Fight.Advance(Time.deltaTime);
        }

        void LateUpdate()
        {
            if (!chatting || SceneModeSwitch.IsPaused || Time.deltaTime <= 0f) return;
            // Take turns gesturing and nodding over the normal humanoid idle animation.
            for (int i = 0; i < members.Length; i++)
            {
                var npc = members[i];
                if (!npc || npc.Fighter.ControlsLocked || npc.Fighter.InGuard) continue;
                var rig = npc.Fighter.animator;
                float phase = Mathf.Repeat(Time.time - i * 2.8f, 8.4f);
                float beat = Mathf.Sin(phase * 6f);
                bool speaking = phase < 2.8f;
                float gesture = speaking ? Mathf.Sin(Mathf.PI * phase / 2.8f) : 0f;
                var head = rig.GetBoneTransform(HumanBodyBones.Head);
                head.Rotate(Vector3.up, 13f * Mathf.Sin(phase * Mathf.PI / 4.2f), Space.World);
                head.Rotate(npc.transform.right, beat * (speaking ? 2f : 4f), Space.World);
                if (!speaking) continue;
                var upper = rig.GetBoneTransform(i == 1 ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                var lower = rig.GetBoneTransform(i == 1 ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                upper.Rotate(npc.transform.right, -gesture * 18f, Space.World);
                lower.Rotate(npc.transform.right, -gesture * (55f + 12f * beat), Space.World);
            }
        }
    }
}
