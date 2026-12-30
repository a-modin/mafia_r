using UnityEngine;
using Key = UnityEngine.InputSystem.Key;

namespace Driving
{
    [DefaultExecutionOrder(110)]
    public sealed class PistolController : MonoBehaviour
    {
        [SerializeField] GameObject pistolPrefab;
        [SerializeField] AudioClip pistolShot, magazineSound, releaseSound;
        [SerializeField, Min(0)] int spareMagazines = 24;
        readonly PistolHud pistolHud = new();
        [SerializeField] TopDownCamera follow;
        VehicleInput driver;
        WalkingPlayer hero;
        Camera view;
        Material tracer;
        bool FocusCar => driver.vehicle || driver.IsTransitioning;
        internal bool CanEquip => hero && hero.IsWalking && !hero.ControlsLocked && !hero.IsFallen &&
            !FocusCar && !SceneModeSwitch.IsPaused && !follow.FreeMode;
        internal bool UsesWeaponWheel => CanEquip && !DesktopInput.MiddleHeld &&
            !DesktopInput.Held(Key.LeftCtrl) && !DesktopInput.Held(Key.RightCtrl);
        float lastScroll = float.NegativeInfinity;
        float previousTapUntil = float.NegativeInfinity;
        int lastDirection;

        internal PistolAim Pistol { get; private set; }
        internal PistolShots Shots { get; private set; }
        bool pistolSelected, drawReticle, resetSight, aimedWithMouse;
        internal bool Selected => pistolSelected;
        internal float DrawAmount { get; private set; }
        internal bool SwitchingWeapon => DrawAmount != (Selected ? 1f : 0f);
        // Inspect the last gameplay pose even when F changes the camera projection.
        bool pistolPoseActive;
        Transform[] poseBones;
        Pose[] pausedPose;
        bool UsingHands => (pistolSelected || DrawAmount > 0f) && hero && hero.IsWalking && !hero.ControlsLocked &&
            !hero.IsFallen && !hero.InGuard && !FocusCar;
        internal bool HoldingPistol => SceneModeSwitch.IsPaused ? pistolPoseActive : UsingHands;

        internal bool CanAimPistol => HoldingPistol && follow.OverheadView && !hero.RunningWithPistol;
        bool MouseAimHeld => DesktopInput.RightHeld && follow.GameplayMouse;
        bool aimHeld;
        bool AimAllowed => Selected && CanAimPistol && !follow.CursorMode && !SceneModeSwitch.IsPaused;
        internal bool WantsAim => aimHeld && AimAllowed;
        internal bool AimRequested(GamepadControls.Frame pad) => AimAllowed && (pad.AimHeld || MouseAimHeld);
        internal bool AimingPistol => HoldingPistol && Pistol.ReadyToAim;
        internal Vector2? CameraReticle => drawReticle && AimingPistol ? Pistol.Reticle : null;

        internal void SelectPistol(bool selected)
        {
            if (selected && !CanEquip) return;
            if (selected && Pistol == null) CreateWeapon();
            if (selected && !pistolSelected)
            {
                Pistol.ResetSight();
                resetSight = aimedWithMouse = false;
            }
            if (selected != pistolSelected) pistolHud.ShowWeapon();
            pistolSelected = selected;
            previousTapUntil = float.NegativeInfinity;
            if (selected) hero.ExitGuard();
            else if (Shots != null && Shots.Ammo.Reloading) Shots.InterruptReload();
        }

        // The arena builds its player at runtime. The city has a serialized player and camera.
        internal void Initialize(TopDownCamera camera, GameObject prefab, AudioClip shot,
            AudioClip magazine, AudioClip release, int spares)
        {
            follow = camera;
            pistolPrefab = prefab;
            pistolShot = shot;
            magazineSound = magazine;
            releaseSound = release;
            spareMagazines = spares;
            Bind();
            CreateWeapon();
        }

        void Start()
        {
            if (!hero) Bind();
        }

        void Bind()
        {
            driver = GetComponent<VehicleInput>();
            follow.Driver = driver;
            hero = driver.walker;
            hero.Gun = this;
            view = follow.GetComponent<Camera>();
        }

        void CreateWeapon()
        {
            Pistol = new PistolAim(hero, pistolPrefab);
            tracer = new Material(Shader.Find("Sprites/Default"));
            Pistol.Weapon.gameObject.SetActive(false);
            Shots = new PistolShots(transform, Pistol, tracer, pistolShot, view.transform,
                spareMagazines, magazineSound, releaseSound);
        }

        internal void ToggleShooting()
        {
            SelectPistol(!pistolSelected);
            if (!pistolSelected) return;
            if (!follow.OverheadView) follow.SetOrbitMode(false);
            if (follow.CursorMode) follow.ToggleCursorMode();
        }

        void Update()
        {
            var pad = GamepadControls.Current;
            if (Application.isFocused && CanEquip)
                HandleWeaponInput(pad, DesktopInput.Pressed(Key.G),
                    follow.GameplayMouse && UsesWeaponWheel ? DesktopInput.Scroll : 0f, Time.unscaledTime);
            else previousTapUntil = float.NegativeInfinity;
            aimHeld = AimRequested(pad);
            if (Pistol != null && !SceneModeSwitch.IsPaused)
            {
                // Reverse the same motion in place if the player switches again mid-draw.
                DrawAmount = UsingHands ? Mathf.MoveTowards(DrawAmount, Selected ? 1f : 0f,
                    Time.deltaTime / (Selected ? .48f : .42f)) : 0f;
                Pistol.AnimateMovement(HoldingPistol, hero.GroundVelocity, hero.walkSpeed, Time.deltaTime);
            }
        }

        internal void HandleWeaponInput(GamepadControls.Frame pad, bool keyboard, float scroll, float now)
        {
            if (!CanEquip) { previousTapUntil = float.NegativeInfinity; return; }
            // L1 also routes the aiming stick to the camera. Only a tap without a pan cycles back.
            if (pad.PreviousWeaponPressed) previousTapUntil = now + .28f;
            if (pad.CameraLookHeld && pad.Look.sqrMagnitude > .01f)
                previousTapUntil = float.NegativeInfinity;
            bool previous = pad.PreviousWeaponReleased && now <= previousTapUntil;
            if (pad.PreviousWeaponReleased) previousTapUntil = float.NegativeInfinity;
            // Esc releases the mouse. Shoulder buttons still work like G.
            bool change = keyboard || pad.NextWeaponPressed || previous;
            if (scroll != 0f)
            {
                // A trackpad can send many events for one swipe. A reversal is immediate.
                int direction = scroll > 0f ? 1 : -1;
                change |= direction != lastDirection || now - lastScroll >= .12f;
                lastDirection = direction;
                lastScroll = now;
            }
            // With two slots, next and previous both wrap to the other weapon.
            if (change) ToggleShooting();
        }

        // Keyboard reload is independent of pointer capture and aiming.
        internal void HandleReloadInput(GamepadControls.Frame pad)
        {
            if (!follow.FreeMode && (DesktopInput.Pressed(Key.R) || (!follow.CursorMode && pad.ReloadPressed)))
                Shots.Ammo.BeginReload();
        }

        void LateUpdate()
        {
            if (Pistol == null) return;
            bool active = HoldingPistol;
            if (!SceneModeSwitch.IsPaused)
            {
                if (!active) resetSight = true;
                if (!active && Shots.Ammo.Reloading) Shots.InterruptReload();
                if (active && !SwitchingWeapon && !Shots.Ammo.Chambered && !Shots.Ammo.Reloading) Shots.Ammo.BeginReload();
                Shots.Advance(Time.deltaTime);
            }
            Pistol.Weapon.gameObject.SetActive(active && Pistol.InHand);
            drawReticle = false;
            if (active && SceneModeSwitch.IsPaused)
            {
                for (int i = 0; i < poseBones.Length; i++)
                    poseBones[i].SetLocalPositionAndRotation(pausedPose[i].position, pausedPose[i].rotation);
            }
            else if (active)
            {
                var pad = GamepadControls.Current;
                if (Application.isFocused && !SwitchingWeapon) HandleReloadInput(pad);
                bool aiming = WantsAim;
                bool mouse = aiming && MouseAimHeld;
                if (aiming)
                {
                    if (resetSight || (aimedWithMouse && !mouse)) Pistol.ResetSight();
                    Pistol.Aim(view, mouse ? Vector2.zero : pad.PistolLook, DesktopInput.Position,
                        mouse, mouse, Time.deltaTime);
                }
                // Reacquire straight ahead on the next L2 hold, including a handoff from the mouse.
                resetSight = !aiming;
                aimedWithMouse = mouse;
                Pistol.Pose();
                drawReticle = AimingPistol && Pistol.ShowReticle(mouse);
                if (drawReticle && (mouse ? DesktopInput.LeftPressed : pad.FirePressed)) Shots.Fire();
            }
            follow.HidePointerForAim(drawReticle && follow.GameplayMouse);
        }

        bool ShowHud => hero && hero.IsWalking && !hero.IsFallen && !FocusCar && !follow.FreeMode;

        internal bool OverWeaponIcon(Vector2 pixel) =>
            isActiveAndEnabled && !ReelsMode.Active && ShowHud && pistolHud.OverWeapon(pixel, Selected);

        void OnGUI()
        {
            if (ReelsMode.Active) return;
            if (drawReticle) Pistol.Draw();
            if (!ShowHud) return;
            pistolHud.Draw(Selected ? Shots.Ammo : null);
            if (SceneModeSwitch.InterfaceVisible && HoldingPistol)
            {
                var target = Shots.LastHit;
                if (FightSettings.ShowHealth && Event.current.type == EventType.Repaint &&
                    target && target.gameObject.activeInHierarchy && target.Health > 0f && target.Health < 1f &&
                    Time.time - Shots.LastHitTime < 3f)
                    DrivingHUD.DrawHealth(target.HeadBone, target.Health, view, false);
            }
        }

        void OnEnable() => SceneModeSwitch.Paused += CapturePistolPose;

        void CapturePistolPose()
        {
            pistolPoseActive = Pistol != null && UsingHands;
            if (!pistolPoseActive) return;
            // Animator can rewrite the skeleton even at zero time scale.
            poseBones ??= hero.animator.GetBoneTransform(HumanBodyBones.Hips).GetComponentsInChildren<Transform>();
            pausedPose ??= new Pose[poseBones.Length];
            for (int i = 0; i < poseBones.Length; i++)
                pausedPose[i] = new Pose(poseBones[i].localPosition, poseBones[i].localRotation);
        }

        void OnDisable()
        {
            previousTapUntil = float.NegativeInfinity;
            SceneModeSwitch.Paused -= CapturePistolPose;
            Shots?.InterruptReload();
            if (follow) follow.HidePointerForAim(false);
        }

        void OnDestroy()
        {
            Shots?.Dispose();
            if (tracer) Destroy(tracer);
        }
    }
}
