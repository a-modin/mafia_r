using UnityEngine;

namespace Driving
{
    // One hinge for the visual LODs, the metal collision shapes and both panes.
    public sealed partial class PhoneBooth : MonoBehaviour
    {
        internal const string Label = "Таксофон";
        internal const string Resource = "PhoneBooth/Booth";
        internal const string OpenLabel = "Таксофон · полукабина";
        internal const string OpenResource = "PhoneBooth/OpenBooth";
        [SerializeField] internal Transform hinge;
        internal bool InViewer { get; set; }
        public bool HasDoor => hinge;
        public float Opening { get; private set; }
        public bool IsOpen => FreeDoor && !driving ? Mathf.Abs(Swing) > 3f : Opening > 0;
        internal System.Action<float> OnInteraction;
        float start, travel = 1;
        Vector2 press;
        bool pressed;
        GlassDebris debris;

        public void SetOpen(bool open)
        {
            if (!hinge) return;
            start = Current;
            Opening = open ? 1f : 0f;
            travel = 0;
            if (FreeDoor) DriveDoor();
            OnInteraction?.Invoke(Opening);
        }

        float Current => Mathf.SmoothStep(start, Opening, travel);

        // A slider percentage describes the actual angle, not animation time.
        internal void ApplyOpening(float value)
        {
            if (!hinge) return;
            Opening = Mathf.Clamp01(value);
            travel = 1;
            hinge.localRotation = Quaternion.Euler(0, -104f * Opening, 0);
            AlignLeaf();
        }

        internal bool DrawOpening(GUIStyle label, out float value)
        {
            value = Opening;
            if (!hinge) return false;
            GUILayout.Label($"Открытие двери · {Mathf.RoundToInt(Opening * 100)} %", label);
            value = GUILayout.HorizontalSlider(Opening, 0, 1);
            return !Mathf.Approximately(value, Opening);
        }

        internal void Toggle(Transform part)
        {
            if (hinge && part && part.IsChildOf(hinge)) SetOpen(!IsOpen);
        }

        internal void Advance(float dt)
        {
            if (travel == 1 || !hinge || FreeDoor) return;
            float duration = .73f * Mathf.Abs(Opening - start);
            travel = duration > 0 ? Mathf.MoveTowards(travel, 1, dt / duration) : 1;
            hinge.localRotation = Quaternion.Euler(0, -104f * Current, 0);
        }

        void Update()
        {
            if (!hinge || (!InViewer && SceneModeSwitch.IsPaused)) return;
            Advance(Time.deltaTime);
            if (InViewer) return;
            if (DesktopInput.LeftPressed)
            {
                press = DesktopInput.Position;
                pressed = UnderPointer() == this;
            }
            if (!pressed) return;
            if (DesktopInput.RightHeld || Vector2.Distance(press, DesktopInput.Position) > 6f)
                pressed = false;
            else if (DesktopInput.LeftReleased)
            {
                if (UnderPointer() == this) SetOpen(!IsOpen);
                pressed = false;
            }
        }

        static int pointerFrame = -1;
        static PhoneBooth picked;
        static PhoneBooth UnderPointer()
        {
            if (pointerFrame == Time.frameCount) return picked;
            pointerFrame = Time.frameCount;
            picked = null;
            var cam = Camera.main;
            Vector2 pos = DesktopInput.Position;
            if (!cam || !cam.pixelRect.Contains(pos) || DesktopInput.RightHeld ||
                SceneModeSwitch.PlacementEditor || SceneModeSwitch.ChoosingView ||
                (SceneModeSwitch.InterfaceVisible && SceneModeSwitch.ToolbarArea.Contains(new Vector2(pos.x, Screen.height-pos.y))))
                return null;
            if (cam.TryGetComponent<TopDownCamera>(out var follow) && follow.target &&
                follow.target.TryGetComponent<WalkingPlayer>(out var walker) && walker.Gun && walker.Gun.AimingPistol)
                return null;
            if (Physics.Raycast(cam.ScreenPointToRay(pos), out var hit, cam.farClipPlane, cam.cullingMask,
                QueryTriggerInteraction.Ignore))
            {
                var booth = hit.collider.GetComponentInParent<PhoneBooth>();
                if (booth && booth.hinge && hit.collider.transform.IsChildOf(booth.hinge)) picked = booth;
            }
            return picked;
        }

        internal void Scatter(Renderer pane, Vector3 point, Vector3 impulse)
        {
            if (!debris)
            {
                var root = new GameObject("Settled glass · " + name);
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, gameObject.scene);
                debris = root.AddComponent<GlassDebris>();
            }
            debris.Emit(pane.bounds, point, impulse);
            debris.Crumble(pane, impulse);
        }

        void OnDestroy()
        {
            if (debris) Destroy(debris.gameObject);
        }
    }
}
