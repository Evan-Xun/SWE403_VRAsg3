using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using Unity.XR.CoreUtils;
using XrUsage = UnityEngine.XR.CommonUsages;
using XRController = UnityEngine.InputSystem.XR.XRController;
using UnityEngine.InputSystem.Controls;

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
        [SerializeField, Range(30f, 150f)] private float turnSpeed = 90f;
        [SerializeField, Range(1.4f, 1.9f)] private float targetEyeHeight = 1.56f;
        private XROrigin rig;
        private float heightLift;
        private bool calibrated;
        private Vector3 stanceLocal;
        internal Vector3 Stance => transform.TransformPoint(stanceLocal);

        // The tracked head may lean over furniture. Keep collision at the
        // standing position, following only physical steps beyond arm's reach.
        internal void UpdateStance(Vector3 local)
        {
            local.y = 0;
            stanceLocal = local - Vector3.ClampMagnitude(local - stanceLocal, .52f);
        }

        private CharacterController body;
        private float fallSpeed;
        private float turnRate;
        private bool loggedWalk, loggedTurn;
        private XRController leftDevice, rightDevice;
        private Vector2Control leftStick, rightStick;
        public bool ControlsEnabled { get; internal set; } = true;

        private PlazaDesktopInput desktop;

        private void Awake()
        {
            body = GetComponent<CharacterController>();
            rig = GetComponent<XROrigin>();
            // Keep solid collisions, but let the player stand closer to a worktop.
            if (Application.platform == RuntimePlatform.Android)
            {
                body.radius = .125f;
                body.skinWidth = .013f;
            }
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

        // Use the same offset for the camera and both controllers. Calibrate only
        // while the welcome panel is open, so crouching during play stays physical.
        internal void CalibrateHeight()
        {
            if (!rig || !rig.CameraFloorOffsetObject || rig.CurrentTrackingOriginMode != TrackingOriginModeFlags.Floor)
                return;
            Transform offset = rig.CameraFloorOffsetObject.transform;
            float trackedHeight = offset.InverseTransformPoint(head.position).y;
            if (trackedHeight < .75f || trackedHeight > 2.3f) return;
            heightLift = Mathf.Clamp(targetEyeHeight - trackedHeight, -.22f, .65f);
            calibrated = true;
            stanceLocal = Vector3.ProjectOnPlane(transform.InverseTransformPoint(head.position), Vector3.up);
            Debug.Log($"[KitchenXR] Eye height calibrated to {trackedHeight+heightLift:F2} m.");
            ApplyHeight();
        }

        private void ApplyHeight()
        {
            if (!rig || !rig.CameraFloorOffsetObject || rig.CurrentTrackingOriginMode != TrackingOriginModeFlags.Floor)
                return;
            Transform offset = rig.CameraFloorOffsetObject.transform;
            Vector3 position = offset.localPosition;
            if (Mathf.Abs(position.y - heightLift) < .001f) return;
            position.y = heightLift;
            offset.localPosition = position;
        }

        private static Vector2 Stick(InputAction action, XRNode hand, ref XRController device, ref Vector2Control stick)
        {
            Vector2 input = action.ReadValue<Vector2>();
#if UNITY_ANDROID && !UNITY_EDITOR
            // Resolve the real Touch thumbstick again when a controller reconnects.
            var current = hand == XRNode.LeftHand ? XRController.leftHand : XRController.rightHand;
            if (current != device)
            {
                device = current;
                stick = device?.TryGetChildControl<Vector2Control>("thumbstick");
                Debug.Log($"[KitchenXR] {hand} {device?.layout}, stick={stick != null}, bindings={action.controls.Count}");
            }
            if (input.sqrMagnitude < .01f && stick != null) input = stick.ReadValue();
            if (input.sqrMagnitude < .01f &&
                InputDevices.GetDeviceAtXRNode(hand).TryGetFeatureValue(XrUsage.primary2DAxis, out Vector2 axis))
                input = axis;
#endif
            return Vector2.ClampMagnitude(input, 1f);
        }

        private void Update()
        {
            if (!head || !ControlsEnabled)
            {
                turnRate = 0f;
                return;
            }
            if (calibrated) ApplyHeight();
            float height = Mathf.Clamp(head.position.y - transform.position.y, 1.05f, 2.22f);
            Vector3 local = transform.InverseTransformPoint(head.position);
            body.height = height;
            UpdateStance(local);
            body.center = stanceLocal + Vector3.up * (height * .5f + .016f);

            Vector2 walk = Stick(move.action, XRNode.LeftHand, ref leftDevice, ref leftStick);
            float turn = Stick(rotate.action, XRNode.RightHand, ref rightDevice, ref rightStick).x;
            var keyboard = Keyboard.current;
            if (desktop && desktop.Active && keyboard != null)
            {
                walk = new Vector2(
                    (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f),
                    (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f));
                turn = (keyboard.eKey.isPressed ? 1f : 0f) - (keyboard.qKey.isPressed ? 1f : 0f);
            }
            MoveAndTurn(walk, turn, Mathf.Min(Time.deltaTime, .05f));
        }

        private void MoveAndTurn(Vector2 walk, float turn, float dt)
        {
            float strength = Mathf.InverseLerp(.13f, 1f, Mathf.Abs(turn));
            float target = Mathf.Sign(turn) * turnSpeed * strength;
            turnRate = strength == 0f ? 0f : Mathf.MoveTowards(turnRate, target, turnSpeed * 10f * dt);
            if (turnRate != 0f) transform.RotateAround(head.position, Vector3.up, turnRate * dt);
            if (!loggedTurn && Mathf.Abs(turnRate) > 5f)
            {
                loggedTurn = true;
                Debug.Log("[KitchenXR] Smooth turn active.");
            }

            Vector3 forward = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < .01f) forward = transform.forward;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            walk = walk.normalized * Mathf.InverseLerp(.1f, 1f, walk.magnitude);
            fallSpeed = body.isGrounded ? -1f : Mathf.Max(-10f, fallSpeed - 9.81f * dt);
            Vector3 velocity = (right * walk.x + forward * walk.y) * walkSpeed + Vector3.up * fallSpeed;
            body.Move(velocity * dt);
            if (!loggedWalk && walk.sqrMagnitude > .1f && new Vector2(body.velocity.x, body.velocity.z).magnitude > .1f)
            {
                loggedWalk = true;
                Debug.Log("[KitchenXR] Walk input and horizontal movement confirmed.");
            }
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
            stanceLocal = Vector3.ProjectOnPlane(transform.InverseTransformPoint(head.position), Vector3.up);
            body.center = stanceLocal + Vector3.up * (body.height * .5f + .016f);
            fallSpeed = 0f;
            turnRate = 0f;
            body.enabled = true;
            Physics.SyncTransforms();
        }
    }
}
