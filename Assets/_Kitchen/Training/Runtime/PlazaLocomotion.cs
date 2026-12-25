using UnityEngine;
using UnityEngine.InputSystem;

namespace Kitchen.Training
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CharacterController))]
    public sealed class PlazaLocomotion : MonoBehaviour
    {
        [SerializeField] private Transform head;
        [SerializeField] private InputActionProperty move;
        [SerializeField] private InputActionProperty rotate;
        [SerializeField] private float walkSpeed = 1.65f;
        [SerializeField] private float snapDegrees = 30f;

        private CharacterController body;
        private float fallSpeed;
        private bool turnHeld;
        public bool ControlsEnabled { get; internal set; } = true;

        private PlazaDesktopInput desktop;

        private void Awake()
        {
            body = GetComponent<CharacterController>();
#if UNITY_EDITOR || UNITY_STANDALONE
            desktop = gameObject.AddComponent<PlazaDesktopInput>();
#endif
        }

        private void OnEnable()
        {
            move.action.Enable();
            rotate.action.Enable();
        }

        private void OnDisable()
        {
            move.action.Disable();
            rotate.action.Disable();
        }

        private void Update()
        {
            if (!head || !ControlsEnabled) return;
            float height = Mathf.Clamp(head.position.y - transform.position.y, 1.05f, 2.22f);
            Vector3 local = transform.InverseTransformPoint(head.position);
            body.height = height;
            body.center = new Vector3(local.x, height * .5f + .016f, local.z);

            Vector2 walk = move.action.ReadValue<Vector2>();
            float turn = rotate.action.ReadValue<Vector2>().x;
            var keyboard = Keyboard.current;
            if (desktop && desktop.Active && keyboard != null)
            {
                walk = new Vector2(
                    (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f),
                    (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f));
                turn = (keyboard.eKey.isPressed ? 1f : 0f) - (keyboard.qKey.isPressed ? 1f : 0f);
            }
            if (Mathf.Abs(turn) < .29f) turnHeld = false;
            if (!turnHeld && Mathf.Abs(turn) > .69f)
            {
                turnHeld = true;
                transform.RotateAround(head.position, Vector3.up, Mathf.Sign(turn) * snapDegrees);
            }

            Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < .01f) forward = transform.forward;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            walk = walk.sqrMagnitude < .0225f ? Vector2.zero : Vector2.ClampMagnitude(walk, 1f);
            fallSpeed = body.isGrounded ? -1f : Mathf.Max(-10f, fallSpeed - 9.81f * Time.deltaTime);
            Vector3 velocity = (right * walk.x + forward * walk.y) * walkSpeed + Vector3.up * fallSpeed;
            body.Move(velocity * Time.deltaTime);
        }

        public void PlaceAt(Transform destination)
        {
            if (destination) PlaceAt(destination.position, destination.rotation);
        }

        internal void PlaceAt(Vector3 floorPosition, Quaternion orientation)
        {
            if (!head) return;
            if (!body) body = GetComponent<CharacterController>();
            body.enabled = false;
            transform.rotation = orientation;
            Vector3 eyeOffset = head.position - transform.position;
            transform.position = floorPosition - Vector3.ProjectOnPlane(eyeOffset, Vector3.up);
            fallSpeed = 0f;
            turnHeld = true;
            body.enabled = true;
            Physics.SyncTransforms();
        }
    }
}
