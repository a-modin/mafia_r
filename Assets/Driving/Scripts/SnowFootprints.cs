using UnityEngine;
namespace Driving
{
    /// <summary>Observes actual grounded travel; never changes the walking controller.</summary>
    [DisallowMultipleComponent,RequireComponent(typeof(WalkingPlayer))]
    [DefaultExecutionOrder(150)]
    public sealed class SnowFootprints : MonoBehaviour
    {
        public const float StepDistance=0.55f;
        WalkingPlayer walker;
        internal DeformableSnow StreetSnow { get; set; }
        internal DeformableSnow Ground => StreetSnow ? StreetSnow : DeformableSnow.Active;
        internal bool OnGround(RaycastHit hit) => StreetSnow
            ? hit.collider.transform.parent == StreetSnow.transform.parent
            : DeformableSnow.Covers(hit.point);
        struct Boot
        {
            public Transform ankle,toe,knee,hip;
            public Vector3 lastFront,lastAnkle,lastKnee,lastHip,lastPrint;
            public bool sampled,planted;
        }
        Boot leftBoot,rightBoot;
        Animator boundAnimator;
        readonly RaycastHit[] groundHits=new RaycastHit[16];
        Vector3 previous;
        Quaternion previousFacing;
        bool connected,left=true;
        float untilNext=StepDistance*0.5f;
        public int FootprintCount { get; private set; }
        public event System.Action<Vector3> FootPlanted;
        void Awake() { walker=GetComponent<WalkingPlayer>(); }
        void OnEnable() => ResetStride();
        public void ResetStride() { leftBoot.sampled=rightBoot.sampled=false; connected=false; left=true; untilNext=StepDistance*0.5f; }
        void LateUpdate()
        {
#if UNITY_EDITOR
            using var measureFootprints = DriveMainTrace.Measure(MainPart.Footprints);
#endif
            if(WorldAtmosphere.SnowTracksOff || !walker || !walker.IsWalking || !walker.controller || !walker.controller.enabled)
            { ResetStride(); return; }
            var snow=Ground;
            bool grounded=walker.controller.isGrounded && !walker.ControlsLocked && !walker.IsFallen;
            if(!snow || !grounded) { ResetStride(); return; }
            // Culled bones keep their last pose. Use real travel for distant
            // footsteps and resume sampling the boots when the walker returns.
            if(walker.passer?.Detailed == false || !UsesAnimatedFeet)
            {
                RecordPose(snow,transform.position,transform.rotation,true);
                return;
            }
            if(connected && (transform.position-previous).sqrMagnitude>4f) ResetStride();
            previous=transform.position; connected=true;
            SampleBoot(ref leftBoot,true,snow);
            SampleBoot(ref rightBoot,false,snow);
        }
        internal bool UsesAnimatedFeet
        {
            get
            {
                var animator=walker ? walker.animator : null;
                if(!isActiveAndEnabled || !animator || !animator.isHuman || !animator.isInitialized) return false;
                if(boundAnimator!=animator)
                {
                    boundAnimator=animator;
                    leftBoot=Bind(animator,true);
                    rightBoot=Bind(animator,false);
                }
                return leftBoot.toe && rightBoot.toe && leftBoot.ankle && rightBoot.ankle;
            }
        }
        static Boot Bind(Animator animator,bool leftSide) => new Boot
        {
            ankle=animator.GetBoneTransform(leftSide?HumanBodyBones.LeftFoot:HumanBodyBones.RightFoot),
            toe=animator.GetBoneTransform(leftSide?HumanBodyBones.LeftToes:HumanBodyBones.RightToes),
            knee=animator.GetBoneTransform(leftSide?HumanBodyBones.LeftLowerLeg:HumanBodyBones.RightLowerLeg),
            hip=animator.GetBoneTransform(leftSide?HumanBodyBones.LeftUpperLeg:HumanBodyBones.RightUpperLeg)
        };
        // Sweep overlapping cross-sections of the trouser leg. Only submerged slices displace snow.
        static void SweepLimb(DeformableSnow snow,Vector3 oldBase,Vector3 oldEnd,Vector3 start,Vector3 end,float radius,float waist)
        {
            const int slices=2;
            for(int i=0;i<slices;i++)
            {
                float t=(i+.5f)/slices;
                var a=Vector3.Lerp(oldBase,oldEnd,t);var b=Vector3.Lerp(start,end,t);
                snow.PressLegPath(a-Vector3.up*radius,b-Vector3.up*radius,waist,radius);
            }
        }
        void SampleBoot(ref Boot boot,bool isLeft,DeformableSnow snow)
        {
            var ankle=boot.ankle.position; var toe=boot.toe.position;
            // An animator can resume at a new pose after culling or relocation.
            // Never stamp a swept groove across the gap between unrelated poses.
            if (boot.sampled && (ankle - boot.lastAnkle).sqrMagnitude > 4f) boot.sampled = false;
            var sole=Vector3.Lerp(ankle,toe,.38f);
            int count=Physics.RaycastNonAlloc(sole+Vector3.up*.18f,Vector3.down,groundHits,.9f,~0,QueryTriggerInteraction.Ignore);
            float nearest=float.PositiveInfinity; RaycastHit ground=default;
            for(int i=0;i<count;i++)
            {
                var hit=groundHits[i];
                if(hit.distance>=nearest || hit.collider.transform.IsChildOf(transform)) continue;
                nearest=hit.distance; ground=hit;
            }
            if(count==0 || float.IsInfinity(nearest) || ground.normal.y<.7f || !OnGround(ground))
            { boot.sampled=false; return; }
            // The retargeted boot pivots are above the sole. Hysteresis keeps
            // toe-off and sliding during the planted phase from making extra prints.
            float baseY=ground.point.y+walker.controller.skinWidth;
            var contact=sole;
            contact.y=ground.point.y+Mathf.Max(0,Mathf.Min(ankle.y-baseY-.13f,toe.y-baseY-.055f));
            var axis=Vector3.ProjectOnPlane(toe-ankle,Vector3.up).normalized;
            var front=contact+axis*.095f;
            var heel=contact-axis*.09f;
            front.y=ground.point.y+Mathf.Max(0,toe.y-baseY-.055f);
            heel.y=ground.point.y+Mathf.Max(0,ankle.y-baseY-.13f);
            bool combatMovement=walker.InGuard && boot.sampled &&
                Vector3.ProjectOnPlane(front-boot.lastFront,Vector3.up).sqrMagnitude>.000004f;
            if((!StreetSnow || StreetSnow.HasStreetSnow) &&
                (walker.MovementAmount>.01f || combatMovement))
            {
                float waist=walker.controller.bounds.size.y*.55f;
                // Cut up to the rounded toe in the current animation pose, including during swing.
                snow.PressLegPath(heel,front,waist,.05f);
                if(boot.sampled) snow.PressLegPath(boot.lastFront,front,waist,.05f);
                if(boot.sampled && boot.knee && boot.hip)
                {
                    SweepLimb(snow,boot.lastAnkle,boot.lastKnee,ankle,boot.knee.position,.065f,waist);
                    SweepLimb(snow,boot.lastKnee,boot.lastHip,boot.knee.position,boot.hip.position,.085f,waist);
                }
            }
            boot.lastFront=front;boot.lastAnkle=ankle;
            if(boot.knee) boot.lastKnee=boot.knee.position;
            if(boot.hip) boot.lastHip=boot.hip.position;
            bool down=ankle.y-baseY<.16f && toe.y-baseY<.10f;
            if(!boot.sampled) { boot.sampled=true; boot.planted=down; boot.lastPrint=ground.point; return; }
            // The low pistol steps can slide through a full stride without lifting
            // above the release threshold. Re-arm each boot by its own travel.
            bool aiming = walker.Gun && walker.Gun.AimingPistol;
            float travelSq = aiming ? Vector3.ProjectOnPlane(ground.point - boot.lastPrint, Vector3.up).sqrMagnitude : 0f;
            if (aiming && down && walker.MovementAmount > .01f && travelSq >= .95f * .95f)
                boot.planted = false;
            if(boot.planted)
            {
                if(ankle.y-baseY>.20f || toe.y-baseY>.145f) boot.planted=false;
                else if(walker.InGuard && down &&
                    Vector3.ProjectOnPlane(ground.point-boot.lastPrint,Vector3.up).sqrMagnitude>.01f)
                {
                    Plant(ref boot,snow,ground.point,toe-ankle,isLeft);
                }
                return;
            }
            if(!down) return;
            boot.planted=true;
            if(walker.MovementAmount<=.01f && !combatMovement) return;
            // A small lift just after a sliding contact is still the same step.
            if (aiming && travelSq < .4f * .4f) return;
            // Audio samples the surface before this boot compacts it.
            FootPlanted?.Invoke(ground.point);
            Plant(ref boot,snow,ground.point,toe-ankle,isLeft);
        }
        void Plant(ref Boot boot,DeformableSnow snow,Vector3 contact,Vector3 forward,bool isLeft)
        {
            // Street StampBoot already compresses deep snow under the sole.
            if(!StreetSnow) snow.PressPlantedBoot(contact,forward,walker.controller.bounds.size.y*.55f);
            snow.StampBoot(contact,forward,isLeft);
            boot.lastPrint=contact;
            FootprintCount++;
        }
        public void RecordPose(DeformableSnow snow,Vector3 position,Quaternion facing,bool grounded)
        {
            if(!snow || !grounded) { ResetStride(); return; }
            if(!connected) { previous=position; previousFacing=facing; connected=true; return; }
            Vector3 delta=position-previous; delta.y=0;
            float distance=delta.magnitude;
            if(distance>2f || Mathf.Abs(position.y-previous.y)>0.5f)
            { ResetStride(); previous=position; previousFacing=facing; connected=true; return; }
            float travelled=0;
            while(distance-travelled>=untilNext)
            {
                travelled+=untilNext;
                float t=travelled/distance;
                var rotation=Quaternion.Slerp(previousFacing,facing,t);
                var foot=Vector3.Lerp(previous,position,t)+rotation*Vector3.right*(left?-0.13f:0.13f);
                // Snow has no collider. Sample the original floor below each shoe.
                if(Physics.Raycast(foot+Vector3.up*0.3f,Vector3.down,out var hit,0.65f,~0,QueryTriggerInteraction.Ignore)
                    && hit.normal.y>0.7f && OnGround(hit))
                {
                    FootPlanted?.Invoke(hit.point);
                    snow.StampBoot(hit.point,rotation*Vector3.forward,left);
                    FootprintCount++;
                }
                left=!left; untilNext=StepDistance;
            }
            untilNext-=distance-travelled;
            previous=position; previousFacing=facing;
        }
    }
}
