using UnityEngine;

namespace Driving
{
    public sealed class EntranceDoor : MonoBehaviour
    {
        [SerializeField] float targetAngle;
        Vector2 pressedAt;
        bool click;

        // This transform is the hinge. The opening stays fixed as the leaf swings.
        internal Vector3 Threshold => transform.position - transform.parent.right * .696f;

        internal void SetInitialAngle(float angle)
        {
            targetAngle = angle;
            transform.localRotation = Quaternion.Euler(0, -angle, 0);
        }

        public void SetOpen(bool open) => targetAngle = open ? 78f : 0f;

        void Update()
        {
            var target = Quaternion.Euler(0, -targetAngle, 0);
            if (transform.localRotation != target)
                transform.localRotation = Quaternion.RotateTowards(transform.localRotation, target, 110f * Time.deltaTime);
            if (click && Vector2.Distance(pressedAt, Input.mousePosition) > 6f) click = false;
        }

        void OnMouseDown()
        {
            pressedAt = Input.mousePosition;
            var pointer = new Vector2(pressedAt.x, Screen.height - pressedAt.y);
            var workshop = GetComponentInParent<KhrushchevkaWorkshop>();
            click = !SceneModeSwitch.InterfaceVisible || (!SceneModeSwitch.ToolbarArea.Contains(pointer) &&
                !(workshop && !workshop.placedInWorld && KhrushchevkaWorkshop.ControlsArea.Contains(pointer)));
        }

        void OnMouseUpAsButton()
        {
            if (click && Vector2.Distance(pressedAt, Input.mousePosition) <= 6f) SetOpen(targetAngle < 45f);
            click = false;
        }
    }
}
