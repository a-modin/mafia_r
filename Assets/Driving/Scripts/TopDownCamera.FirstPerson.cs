using System.Collections.Generic;
using UnityEngine;

namespace Driving
{
    public sealed partial class TopDownCamera
    {
        public bool FirstPersonMode { get; private set; }
        internal VehicleInput Driver { get; set; }
        // A fallen player's camera follows the ragdoll pelvis from outside.
        internal bool EyeView => FirstPersonMode && !FreeMode && target &&
            (targetBody || !Driver || !Driver.walker || Driver.walker.transform == target);

        // Entry targets the car before the animated driver is parented to it.
        WalkingPlayer EyePlayer => targetBody && Driver && Driver.walker
            ? Driver.walker : eyeTarget.GetComponentInChildren<WalkingPlayer>(true);

        Transform eyeTarget, head;
        float eyeYaw, eyePitch;
        readonly List<(SkinnedMeshRenderer skin, Mesh original, Mesh body)> bodyMeshes = new();
        readonly List<Renderer> hiddenHeads = new();

        public void SetFirstPersonMode(bool enabled)
        {
            if (FirstPersonMode == enabled) return;
            FirstPersonMode = enabled;
            closeTarget = null;
            recenterDelay = 0f;
            if (!enabled) LeaveEyeView();
            if (view && target && !FreeMode) FollowStep(0f);
        }

        void FollowEyes(float dt)
        {
            if (eyeTarget != target)
            {
                LeaveEyeView();
                eyeTarget = target;
                closeTarget = null;
                eyeYaw = 0f;
                eyePitch = targetBody ? 5f : 0f;
                velocity = Vector3.zero;
                RestoreShadowDistance();
                var player = EyePlayer;
                if (player && player.visual) PrepareBody(player);
            }

            focus = target.position;
            recenterDelay = Mathf.Max(0f, recenterDelay - dt);
            if (targetBody && !dragging && recenterDelay <= 0f && targetBody.linearVelocity.sqrMagnitude > 1f)
            {
                eyeYaw = Mathf.MoveTowards(eyeYaw, 0f, 100f * dt);
                eyePitch = Mathf.MoveTowards(eyePitch, 5f, 70f * dt);
            }
            // Follow the cabin rigidly. On foot, keep the horizon stable through the walk cycle.
            var eyes = targetBody
                ? (head ? head.position + target.rotation * new Vector3(0f, .05f, .15f)
                        : target.TransformPoint(new Vector3(-.4f, 1.18f, .23f)))
                : target.TransformPoint(new Vector3(0f, 1.66f, .09f));
            transform.SetPositionAndRotation(eyes, target.rotation * Quaternion.Euler(eyePitch, eyeYaw, 0f));
            UpdateProjection();
        }

        void PrepareBody(WalkingPlayer player)
        {
            var rig = player.animator;
            bool humanoid = rig && rig.isHuman;
            head = humanoid ? rig.GetBoneTransform(HumanBodyBones.Head) : player.visual.Find("Head");
            if (!head) return;
            var neck = humanoid ? rig.GetBoneTransform(HumanBodyBones.Neck) : null;
            foreach (var renderer in head.GetComponentsInChildren<Renderer>(true)) HideHead(renderer);
            foreach (var skin in player.visual.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                // A cloth solver owns its mesh. The separate coat hem contains no head geometry.
                if (!skin.sharedMesh || skin.forceRenderingOff || skin.TryGetComponent<Cloth>(out _)) continue;
                var original = skin.sharedMesh;
                if (!original.isReadable) { HideHead(skin); continue; }

                // The hero's head and hands share a skinned mesh. Filter a private
                // copy once, keeping the original rig, animations and bone poses intact.
                var bones = skin.bones;
                var mask = new bool[bones.Length];
                for (int i = 0; i < bones.Length; i++)
                    mask[i] = bones[i] && bones[i].IsChildOf(neck ? neck : head);
                var weights = original.boneWeights;
                if (weights.Length != original.vertexCount || bones.Length == 0) { HideHead(skin); continue; }
                var omit = new bool[weights.Length];
                for (int i = 0; i < weights.Length; i++)
                {
                    var w = weights[i];
                    omit[i] = (w.weight0 > .2f && mask[w.boneIndex0]) || (w.weight1 > .2f && mask[w.boneIndex1])
                        || (w.weight2 > .2f && mask[w.boneIndex2]) || (w.weight3 > .2f && mask[w.boneIndex3]);
                }
                var body = Instantiate(original);
                body.hideFlags = HideFlags.HideAndDontSave;
                for (int sub = 0; sub < body.subMeshCount; sub++)
                {
                    var indices = original.GetTriangles(sub);
                    int length = 0;
                    for (int i = 0; i < indices.Length; i += 3)
                    {
                        if (omit[indices[i]] || omit[indices[i+1]] || omit[indices[i+2]]) continue;
                        indices[length++] = indices[i];
                        indices[length++] = indices[i+1];
                        indices[length++] = indices[i+2];
                    }
                    body.SetTriangles(indices, 0, length, sub, false);
                }
                bodyMeshes.Add((skin, original, body));
                skin.sharedMesh = body;
            }
        }

        void HideHead(Renderer part)
        {
            if (part.forceRenderingOff) return;
            hiddenHeads.Add(part);
            part.forceRenderingOff = true;
        }

        internal void RefreshBodyDetail(CharacterMeshes catalog)
        {
            if (!eyeTarget || bodyMeshes.Count == 0) return;
            var player = EyePlayer;
            if (!player || !player.visual) return;
            var previous = eyeTarget;
            LeaveEyeView();
            foreach (var skin in player.visual.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                catalog.Apply(skin);
            eyeTarget = previous;
            PrepareBody(player);
        }

        void LeaveEyeView()
        {
            if (!eyeTarget && bodyMeshes.Count == 0 && hiddenHeads.Count == 0) return;
            foreach (var (skin, original, body) in bodyMeshes)
            {
                if (skin && skin.sharedMesh == body) skin.sharedMesh = original;
                if (Application.isPlaying) Destroy(body);
                else DestroyImmediate(body);
            }
            bodyMeshes.Clear();
            foreach (var part in hiddenHeads) if (part) part.forceRenderingOff = false;
            hiddenHeads.Clear();
            eyeTarget = head = null;
        }
    }
}
