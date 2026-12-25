#if UNITY_EDITOR
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Layouts;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.Utilities;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace Kitchen.Training
{
    [StructLayout(LayoutKind.Explicit, Size = 88)]
    internal struct PlazaDesktopControllerState : IInputStateTypeInfo
    {
        public FourCC format => new FourCC('P', 'D', 'X', 'R');
        [FieldOffset(0), InputControl(name = "trackingState", layout = "Integer")] public int Tracking;
        [FieldOffset(4), InputControl(name = "isTracked", layout = "Button", format = "FLT")] public float Tracked;
        [FieldOffset(8), InputControl(name = "devicePosition", layout = "Vector3")] public Vector3 Position;
        [FieldOffset(20), InputControl(name = "deviceRotation", layout = "Quaternion")] public Quaternion Rotation;
        [FieldOffset(36), InputControl(name = "pointerPosition", layout = "Vector3")] public Vector3 Pointer;
        [FieldOffset(48), InputControl(name = "pointerRotation", layout = "Quaternion")] public Quaternion PointerRotation;
        [FieldOffset(64), InputControl(name = "gripPressed", layout = "Button", format = "FLT")] public float GripPressed;
        [FieldOffset(68), InputControl(name = "grip", layout = "Axis")] public float Grip;
        [FieldOffset(72), InputControl(name = "triggerPressed", layout = "Button", format = "FLT")] public float TriggerPressed;
        [FieldOffset(76), InputControl(name = "trigger", layout = "Axis")] public float Trigger;
        [FieldOffset(80), InputControl(name = "primary2DAxis", layout = "Vector2")] public Vector2 Stick;
    }

    [InputControlLayout(stateType = typeof(PlazaDesktopControllerState), displayName = "Kitchen desktop XR controller")]
    internal sealed class PlazaDesktopController : XRController { }

    /// <summary>Keyboard and mouse source for the same XR actions used by the real controllers.</summary>
    [DefaultExecutionOrder(-200)]
    internal sealed class PlazaDesktopXr : MonoBehaviour
    {
        private const int TrackedPose = (int)(InputTrackingState.Position | InputTrackingState.Rotation);
        internal const float MaxReach = 1.35f;
        private const float MinReach = .22f, DefaultReach = .57f;
        private readonly PlazaDesktopController[] controllers = new PlazaDesktopController[2];
        private readonly Vector3[] gripPositions = new Vector3[2];
        private readonly Quaternion[] gripRotations = new Quaternion[2];
        private readonly Vector3[] wristAngles = new Vector3[2];
        private readonly float[] reach = { DefaultReach, DefaultReach };
        private readonly XRDirectInteractor[] directInteractors = new XRDirectInteractor[2];
        private readonly PlazaControllerInput[] handInputs = new PlazaControllerInput[2];
        private readonly XRBaseInputInteractor.InputTriggerType[] originalGripTriggers = new XRBaseInputInteractor.InputTriggerType[2];
        private readonly List<XRDisplaySubsystem> displays = new();
        private readonly RaycastHit[] nearby = new RaycastHit[24];
        private Camera view;
        private Transform trackingSpace;
        private PlazaLevelRouter router;
        private XRSimulatedHMD headset;
        private PlazaDesktopInput directDesktop;
        private XRUIInputModule uiModule;
        private Vector3 eyePosition;
        private Quaternion originalEyeRotation;
        private float yaw, pitch;
        private int activeHand = 1;
        private int triggerHand = 1;
        private bool wantsDesktop = false, looking, showGuide = true, oldMouseInput, triggerHeld;
        private CursorLockMode oldCursorLock;
        private bool oldCursorVisible;
        private GUIStyle guideStyle;

        internal bool IsSimulating => headset != null;

        internal void Initialize(PlazaLevelRouter levelRouter, XROrigin rig)
        {
            router = levelRouter;
            directDesktop = rig.GetComponent<PlazaDesktopInput>();
            view = rig.Camera;
            trackingSpace = rig.CameraFloorOffsetObject.transform;
            directInteractors[0] = trackingSpace.Find("Left Controller")?.GetComponentInChildren<XRDirectInteractor>(true);
            directInteractors[1] = trackingSpace.Find("Right Controller")?.GetComponentInChildren<XRDirectInteractor>(true);
            for (int hand = 0; hand < 2; hand++)
                handInputs[hand] = directInteractors[hand]?.GetComponentInParent<PlazaControllerInput>();
            uiModule = FindFirstObjectByType<XRUIInputModule>();
            if (wantsDesktop && !HasRealTracking()) StartSimulation();
        }

        private void Update()
        {
            if (!view) return;
            var keys = Keyboard.current;
            var mouse = Mouse.current;
            if (keys != null && keys.f8Key.wasPressedThisFrame) wantsDesktop = !wantsDesktop;
            bool shouldRun = wantsDesktop && !HasRealTracking();
            if (shouldRun && !IsSimulating) StartSimulation();
            if (!shouldRun && IsSimulating) StopSimulation();
            if (!IsSimulating || keys == null || mouse == null) return;

            if (keys.f1Key.wasPressedThisFrame) showGuide = !showGuide;
            if (!triggerHeld)
            {
                if (keys.tabKey.wasPressedThisFrame) activeHand = 1 - activeHand;
                if (keys.digit1Key.wasPressedThisFrame) activeHand = 0;
                if (keys.digit2Key.wasPressedThisFrame) activeHand = 1;
            }
            if (keys.fKey.wasPressedThisFrame) { wristAngles[activeHand] = Vector3.zero; reach[activeHand] = DefaultReach; }

            bool worldInput = !router.IsGameplayBlocked;
            bool turnView = mouse.rightButton.isPressed && !keys.escapeKey.isPressed;
            if (Application.isFocused && !Application.isBatchMode) SetPointerLock(turnView);
            else SetPointerLock(false);
            Vector2 delta = mouse.delta.ReadValue();
            if (turnView)
            {
                yaw += delta.x * .14f;
                pitch = Mathf.Clamp(pitch - delta.y * .14f, -76f, 76f);
            }

            bool twist = keys.rKey.isPressed && !turnView;
            if (twist)
            {
                wristAngles[activeHand].x -= delta.y * .55f;
                wristAngles[activeHand].y += delta.x * .55f;
            }
            wristAngles[activeHand].z += Axis(keys.cKey.isPressed, keys.zKey.isPressed) * 145f * Time.unscaledDeltaTime;
            float wheel = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(wheel) > 8f) wheel /= 120f;
            reach[activeHand] = Mathf.Clamp(reach[activeHand] + wheel * .08f, MinReach, MaxReach);

            Quaternion eyeRotation = originalEyeRotation * Quaternion.Euler(pitch, yaw, 0);
            Vector3 screen = mouse.position.ReadValue();
            if (turnView) screen = view.pixelRect.center;
            var viewDirection = Quaternion.Inverse(view.transform.rotation) * view.ScreenPointToRay(screen).direction;
            var aim = eyeRotation * viewDirection;
            bool leftGrip = worldInput && keys.qKey.isPressed;
            bool rightGrip = worldInput && keys.eKey.isPressed;
            bool engage = worldInput && (activeHand == 0 ? keys.qKey.wasPressedThisFrame : keys.eKey.wasPressedThisFrame);
            if (engage && !twist) MatchReach(aim);
            if (!twist) gripPositions[activeHand] = eyePosition + aim * reach[activeHand];
            gripRotations[activeHand] = eyeRotation * Quaternion.Euler(wristAngles[activeHand]);

            bool pressed = !turnView && mouse.leftButton.isPressed;
            if (pressed && !triggerHeld) triggerHand = activeHand;
            triggerHeld = pressed;
            var walk = new Vector2(Axis(keys.dKey.isPressed, keys.aKey.isPressed), Axis(keys.wKey.isPressed, keys.sKey.isPressed));
            PublishHead(eyeRotation);
            PublishHand(0, leftGrip, pressed && triggerHand == 0, walk, aim);
            PublishHand(1, rightGrip, pressed && triggerHand == 1, Vector2.zero, aim);
        }

        private static int Axis(bool positive, bool negative) => (positive ? 1 : 0) - (negative ? 1 : 0);

        private void MatchReach(Vector3 aim)
        {
            Vector3 from = trackingSpace.TransformPoint(eyePosition);
            Vector3 direction = trackingSpace.TransformDirection(aim);
            int count = Physics.RaycastNonAlloc(from, direction, nearby, MaxReach, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float closest = MaxReach + 1f;
            Collider collider = null;
            for (int i = 0; i < count; i++)
            {
                if (nearby[i].distance >= closest) continue;
                closest = nearby[i].distance;
                collider = nearby[i].collider;
            }
            if (collider && collider.GetComponentInParent<XRBaseInteractable>() is IXRSelectInteractable selectable &&
                selectable is not XRSimpleInteractable)
                reach[activeHand] = Mathf.Clamp(closest - .035f, MinReach, MaxReach);
        }

        private bool HasRealTracking()
        {
            SubsystemManager.GetSubsystems(displays);
            foreach (var display in displays) if (display.running) return true;
            foreach (var device in InputSystem.devices)
            {
                if (device is XRHMD realHead && realHead != headset && realHead.isTracked.isPressed) return true;
                if (device is XRController realHand && realHand is not PlazaDesktopController && realHand.isTracked.isPressed)
                    return true;
            }
            return false;
        }

        private void StartSimulation()
        {
            directDesktop?.SetSimulatorActive(true);
            eyePosition = trackingSpace.InverseTransformPoint(view.transform.position);
            originalEyeRotation = Quaternion.Inverse(trackingSpace.rotation) * view.transform.rotation;
            yaw = pitch = 0;
            InputSystem.RegisterLayout<PlazaDesktopController>();
            headset = InputSystem.AddDevice<XRSimulatedHMD>();
            controllers[0] = InputSystem.AddDevice<PlazaDesktopController>();
            controllers[1] = InputSystem.AddDevice<PlazaDesktopController>();
            InputSystem.SetDeviceUsage(controllers[0], UnityEngine.InputSystem.CommonUsages.LeftHand);
            InputSystem.SetDeviceUsage(controllers[1], UnityEngine.InputSystem.CommonUsages.RightHand);
            if (uiModule)
            {
                oldMouseInput = uiModule.enableMouseInput;
                uiModule.enableMouseInput = false;
            }
            PublishHead(originalEyeRotation);
            for (int hand = 0; hand < 2; hand++)
            {
                var direct = directInteractors[hand];
                if (direct)
                {
                    originalGripTriggers[hand] = direct.selectActionTrigger;
                    // A desktop hand can reach its new pose between the press and the next physics step.
                    direct.selectActionTrigger = XRBaseInputInteractor.InputTriggerType.State;
                }
                reach[hand] = DefaultReach;
                wristAngles[hand] = Vector3.zero;
                gripPositions[hand] = eyePosition + originalEyeRotation * new Vector3(hand == 0 ? -.25f : .25f, -.22f, DefaultReach);
                gripRotations[hand] = originalEyeRotation;
                PublishHand(hand, false, false, Vector2.zero, originalEyeRotation * Vector3.forward);
            }
        }

        private void PublishHead(Quaternion rotation)
        {
            InputSystem.QueueStateEvent(headset, new XRSimulatedHMDState
            {
                trackingState = TrackedPose, isTracked = true, centerEyePosition = eyePosition, centerEyeRotation = rotation,
                leftEyePosition = eyePosition, rightEyePosition = eyePosition, leftEyeRotation = rotation, rightEyeRotation = rotation,
                devicePosition = eyePosition, deviceRotation = rotation
            });
        }

        private void PublishHand(int hand, bool grip, bool trigger, Vector2 stick, Vector3 aim)
        {
            bool aims = hand == (triggerHeld ? triggerHand : activeHand);
            handInputs[hand]?.SetDesktopPointer(true, aims);
            Vector3 direction = aims ? aim : (gripRotations[hand] * Vector3.forward + Vector3.down * .65f).normalized;
            var state = new PlazaDesktopControllerState
            {
                Tracking = TrackedPose, Tracked = 1,
                Position = gripPositions[hand], Rotation = gripRotations[hand],
                Pointer = aims ? eyePosition + aim * .06f : gripPositions[hand],
                PointerRotation = Quaternion.LookRotation(direction, Vector3.up),
                GripPressed = grip ? 1 : 0, Grip = grip ? 1 : 0,
                TriggerPressed = trigger ? 1 : 0, Trigger = trigger ? 1 : 0, Stick = stick
            };
            InputSystem.QueueStateEvent(controllers[hand], state);
        }

        private void SetPointerLock(bool locked)
        {
            if (looking == locked) return;
            looking = locked;
            if (locked)
            {
                oldCursorLock = Cursor.lockState; oldCursorVisible = Cursor.visible;
                Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
            }
            else { Cursor.lockState = oldCursorLock; Cursor.visible = oldCursorVisible; }
        }

        private void StopSimulation()
        {
            SetPointerLock(false);
            if (!IsSimulating) return;
            if (uiModule) uiModule.enableMouseInput = oldMouseInput;
            foreach (var controller in controllers) if (controller != null && controller.added) InputSystem.RemoveDevice(controller);
            for (int hand = 0; hand < 2; hand++)
            {
                handInputs[hand]?.SetDesktopPointer(false, false);
                if (directInteractors[hand]) directInteractors[hand].selectActionTrigger = originalGripTriggers[hand];
            }
            if (headset.added) InputSystem.RemoveDevice(headset);
            headset = null;
            triggerHeld = false;
            directDesktop?.SetSimulatorActive(false);
        }

        private void OnDisable() => StopSimulation();
        private void OnApplicationFocus(bool focused) { if (!focused) SetPointerLock(false); }

        private void OnGUI()
        {
            if (!IsSimulating || Application.isBatchMode) return;
            guideStyle ??= new GUIStyle(GUI.skin.box)
            {
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(12, 8, 4, 5),
                fontSize = 13
            };
            string hand = activeHand == 0 ? "LEFT" : "RIGHT";
            string text = showGuide
                ? $"PC controls  |  Active hand: {hand}  |  F1 Hide  ·  F8 Toggle\nWASD Walk  ·  Hold RMB Look  ·  LMB Trigger  ·  Tab Switch hand\nQ Left grip  ·  E Right grip  ·  Wheel Reach  ·  Hold R Rotate  ·  Z/C Roll  ·  F Reset"
                : $"PC controls  |  {hand}  ·  F1 Help  ·  F8 Toggle";
            GUI.Box(new Rect(12, Screen.height - (showGuide ? 76 : 36), showGuide ? 548 : 282, showGuide ? 64 : 24), text, guideStyle);
        }
    }
}
#endif
