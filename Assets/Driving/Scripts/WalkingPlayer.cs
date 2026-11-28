using UnityEngine;
namespace Driving
{
    [RequireComponent(typeof(CharacterController))]
    public sealed class WalkingPlayer : MonoBehaviour
    {
        public CharacterController controller;
        public Transform visual;
        public Animator animator;
        public Transform[] legs,arms;
        public float walkSpeed=3.3f;
        public float runSpeed=4f;
        public float turnSpeed=180f;
        public bool IsWalking {get;private set;}
        public float MovementAmount {get;private set;}
        internal Vector3 GroundVelocity {get;private set;}
        public bool IsRunning {get;private set;}
        float falling,phase;
        public bool ControlsLocked {get;private set;}
        public void SetControlsLocked(bool locked) { ControlsLocked=locked; MovementAmount=0; IsRunning=false; }
        SnowFootprints footprints;
        Vector3 safePosition;
        void Start() { if(!controller) controller=GetComponent<CharacterController>(); SetWalking(false,transform.position); }
        public void SetWalking(bool walking,Vector3 position)
        {
            if(!controller) controller=GetComponent<CharacterController>();
            footprints=GetComponent<SnowFootprints>(); if(footprints) footprints.ResetStride();
            controller.enabled=false; transform.position=position; falling=0; IsWalking=walking;
            GroundVelocity=Vector3.zero;
            MovementAmount=0;
            IsRunning=false;
            ControlsLocked=false;
            if(visual) visual.gameObject.SetActive(walking);
            if(animator && walking) { animator.SetFloat("Speed",0); animator.SetBool("Running",false); }
            if(walking) safePosition=position;
            controller.enabled=walking;
        }
        void Update()
        {
            if(!IsWalking || TopDownCamera.FreeCameraActive) return;
            var pad=GamepadControls.Current;
            if(ControlsLocked) return;
            if(Input.GetKeyDown(KeyCode.R)||pad.ResetPressed) { ReturnToSafeGround(); return; }
            var input=new Vector2((Input.GetKey(KeyCode.D)?1:0)-(Input.GetKey(KeyCode.A)?1:0),(Input.GetKey(KeyCode.W)?1:0)-(Input.GetKey(KeyCode.S)?1:0));
            bool shiftHeld=Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift);
            if(input.sqrMagnitude>0) Move(input,Time.deltaTime,shiftHeld);
            else MoveWithStick(pad.Move,Camera.main?Camera.main.transform.rotation:Quaternion.identity,Time.deltaTime,pad.RunHeld);
        }
        public void Move(Vector2 input,float deltaTime) => Move(input,deltaTime,false);
        internal void Move(Vector2 input,float deltaTime,bool runHeld)
        {
            if(!IsWalking||ControlsLocked||!controller||!controller.enabled) return;
            if(transform.position.y < -8f) { ReturnToSafeGround(); return; }
            transform.Rotate(0,Mathf.Clamp(input.x,-1,1)*turnSpeed*deltaTime,0,Space.World);
            var movement=transform.forward*Mathf.Clamp(input.y,-1,1);
            ApplyMovement(movement,deltaTime,runHeld);
        }
        public void MoveWithStick(Vector2 input,Quaternion cameraRotation,float deltaTime)
        {
            MoveWithStick(input,cameraRotation,deltaTime,false);
        }
        public void MoveWithStick(Vector2 input,Quaternion cameraRotation,float deltaTime,bool runHeld)
        {
            if(!IsWalking||ControlsLocked||!controller||!controller.enabled) return;
            if(transform.position.y < -8f) { ReturnToSafeGround(); return; }
            // Camera yaw defines screen directions; pitch must not change movement speed.
            var yaw=Quaternion.Euler(0,cameraRotation.eulerAngles.y,0);
            var stick=Vector2.ClampMagnitude(input,1f);
            var movement=yaw*new Vector3(stick.x,0,stick.y);
            if(movement.sqrMagnitude>.0001f)
                transform.rotation=Quaternion.RotateTowards(transform.rotation,Quaternion.LookRotation(movement),540f*deltaTime);
            ApplyMovement(movement,deltaTime,runHeld);
        }
        void ApplyMovement(Vector3 movement,float deltaTime,bool runHeld)
        {
            var snow=DeformableSnow.Active;
            var bounds=controller.bounds;
            var feet=new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
            float waist=bounds.size.y*.55f;
            float radius=Mathf.Min(bounds.extents.x,bounds.extents.z);
            var step=movement*((runHeld?runSpeed:walkSpeed)*deltaTime);
            float requested=step.magnitude;
            if(snow && requested>0) step=snow.LimitWalkingStep(feet,step,radius,waist);
            MovementAmount=requested>0 ? Mathf.Clamp01(movement.magnitude*step.magnitude/requested) : 0f;
            IsRunning=runHeld && MovementAmount>.01f;
            if(animator) { animator.SetFloat("Speed",MovementAmount); animator.SetBool("Running",IsRunning); }
            falling=controller.isGrounded?-2f:Mathf.Max(falling-22f*deltaTime,-25f);
            var before=transform.position;
            controller.Move(step+Vector3.up*(falling*deltaTime));
            GroundVelocity=deltaTime>0 ? Vector3.ProjectOnPlane(transform.position-before,Vector3.up)/deltaTime : Vector3.zero;
            if(snow && controller.isGrounded && step.sqrMagnitude>0 && (!footprints || !footprints.UsesAnimatedFeet))
                snow.PressWalkingPath(feet,feet+transform.position-before,radius,waist);
            if(MovementAmount>.1f)
            {
                phase+=deltaTime*9f;
            }
            float swing=MovementAmount*Mathf.Sin(phase)*28f;
            if(legs!=null) for(int i=0;i<legs.Length;i++) if(legs[i]) legs[i].localRotation=Quaternion.Euler(i%2==0?swing:-swing,0,0);
            if(arms!=null) for(int i=0;i<arms.Length;i++) if(arms[i]) arms[i].localRotation=Quaternion.Euler(i%2==0?-swing:swing,0,i%2==0?5:-5);
        }
        public void ReturnToSafeGround() { if(IsWalking) SetWalking(true,safePosition); }
        void OnControllerColliderHit(ControllerColliderHit hit)
        {
            var body=hit.rigidbody;
            if(body&&!body.isKinematic&&body.mass<10f&&Mathf.Abs(hit.moveDirection.y)<0.3f)
                body.AddForceAtPosition(new Vector3(hit.moveDirection.x,0,hit.moveDirection.z)*6f,hit.point);
        }
    }
}
