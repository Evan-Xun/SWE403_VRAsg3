using System.Collections.Generic;
using Kitchen.Western;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.UI;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Kitchen.Training
{
    // Run before the XR interaction manager so it sees the desktop hand poses and buttons.
    [DefaultExecutionOrder(-120)]
    [DisallowMultipleComponent]
    internal sealed class PlazaDesktopInput : MonoBehaviour
    {
        private const float Reach = 3.5f;
        private const float TurnSpeed = 100f;
        private const float HandMoveSpeed = 5f;
        private readonly List<XRDisplaySubsystem> displays = new();
        private readonly List<RaycastResult> uiHits = new();
        private readonly List<Hand> hands = new();
        private Camera view;
        private TrackedPoseDriver headTracking;
        private CharacterController body;
        private int activeHand = 1;
        private float pitch;
        private bool initialized;
        private bool simulatorActive;
        private PlazaLocomotion locomotion;

        public bool Active { get; private set; }

        private void Start()
        {
            view = GetComponentInChildren<Camera>();
            body = GetComponent<CharacterController>();
            locomotion = GetComponent<PlazaLocomotion>();
            if (!view || !view.TryGetComponent(out headTracking)) return;

            foreach (string name in new[] { "Left Controller", "Right Controller" })
            {
                Transform controller = view.transform.parent.Find(name);
                if (!controller || !controller.TryGetComponent<PlazaControllerInput>(out var tracking)) return;
                var direct = controller.GetComponentInChildren<XRDirectInteractor>(true);
                if (!direct) return;
                hands.Add(new Hand(controller, tracking, direct));
            }
            initialized = true;
        }

        private void Update()
        {
            if (!initialized) return;
            bool desktop = !simulatorActive && !HasHeadset();
            if (desktop != Active)
            {
                if (desktop) EnableDesktop();
                else DisableDesktop();
            }
            if (!Active || (locomotion && !locomotion.ControlsEnabled)) return;

            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            if (keyboard == null || mouse == null || !Application.isFocused) return;

            // Keep the desktop eye at standing height even when the XR origin changes its floor offset.
            Transform head = view.transform;
            head.localPosition = head.parent.InverseTransformPoint(transform.TransformPoint(Vector3.up * 1.65f));
            if (mouse.rightButton.isPressed)
            {
                Vector2 delta = mouse.delta.ReadValue() * .16f;
                transform.RotateAround(head.position, Vector3.up, delta.x);
                pitch = Mathf.Clamp(pitch - delta.y, -85f, 85f);
            }
            head.localRotation = Quaternion.Euler(pitch, 0f, 0f);

            foreach (var hand in hands)
                hand.RefreshSelection();

            Ray ray = view.ScreenPointToRay(mouse.position.ReadValue());
            if (keyboard.tabKey.wasPressedThisFrame)
            {
                Hand previous = hands[activeHand];
                previous.SetActivate(false);
                if (previous.ClickOnly && previous.Direct.hasSelection) previous.Release();
                if (!previous.Direct.hasSelection && !previous.Pinned) previous.Park(view, activeHand);
                activeHand = 1 - activeHand;
                hands[activeHand].Resume(view, ray);
            }

            Hand current = hands[activeHand];
            if (keyboard.escapeKey.wasPressedThisFrame)
            {
                foreach (var hand in hands) hand.Release();
                return;
            }

            // Right mouse moves the camera. Keep a selected object in the hand during the turn.
            if (mouse.rightButton.isPressed) return;

            if (current.Direct.hasSelection)
            {
                current.MoveHeld(view, ray, mouse.scroll.ReadValue().y, keyboard);
                current.SetActivate(keyboard.spaceKey.isPressed);
                if (current.ClickOnly ? !mouse.leftButton.isPressed : mouse.leftButton.wasPressedThisFrame)
                    current.Release();
                return;
            }

            current.SetActivate(false);
            if (keyboard.hKey.wasPressedThisFrame) current.TogglePin();
            bool overUi = mouse.leftButton.isPressed && PointerOverUi(mouse.position.ReadValue());
            current.SetSelect(mouse.leftButton.isPressed && !overUi);
            XRBaseInteractable target = Aim(ray, out Vector3 point);
            bool freeHand = keyboard.leftAltKey.isPressed || keyboard.rightAltKey.isPressed;
            if (!current.Pinned) current.MoveFree(view, ray, point, freeHand, mouse.scroll.ReadValue().y);
            if (!mouse.leftButton.wasPressedThisFrame || !target || overUi || freeHand) return;

            current.Select(target, view, ray, point);
        }

        internal void SetSimulatorActive(bool active)
        {
            simulatorActive = active;
            if (active && Active) DisableDesktop();
        }

        private bool HasHeadset()
        {
            SubsystemManager.GetSubsystems(displays);
            foreach (var display in displays)
                if (display.running) return true;
            var headset = InputSystem.GetDevice<XRHMD>();
            return headset != null && headset.isTracked.isPressed;
        }

        private void EnableDesktop()
        {
            headTracking.enabled = false;
            pitch = 0f;
            view.transform.localRotation = Quaternion.identity;
            view.transform.localPosition = view.transform.parent.InverseTransformPoint(transform.TransformPoint(Vector3.up * 1.65f));
            for (int i = 0; i < hands.Count; i++)
            {
                hands[i].Enable();
                hands[i].Park(view, i);
            }
            Active = true;
        }

        private void DisableDesktop()
        {
            foreach (var hand in hands) hand.Disable();
            if (headTracking) headTracking.enabled = true;
            Active = false;
        }

        private void OnDisable()
        {
            if (Active) DisableDesktop();
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused && Active)
                foreach (var hand in hands) hand.Release();
        }

        private XRBaseInteractable Aim(Ray ray, out Vector3 point)
        {
            var hits = Physics.RaycastAll(ray, Reach, ~0, QueryTriggerInteraction.Collide);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            var manager = hands[activeHand].Direct.interactionManager;
            foreach (var hit in hits)
            {
                Collider collider = hit.collider;
                if (collider == body || collider.transform.IsChildOf(transform)) continue;
                if (manager.TryGetInteractableForCollider(collider, out var interactable) &&
                    interactable is XRBaseInteractable target && target.isActiveAndEnabled)
                {
                    point = hit.point;
                    return target;
                }
                if (collider.isTrigger) continue;
                point = hit.point;
                return null;
            }
            point = ray.GetPoint(.8f);
            return null;
        }

        private bool PointerOverUi(Vector2 position)
        {
            if (!EventSystem.current) return false;
            var pointer = new PointerEventData(EventSystem.current) { position = position };
            EventSystem.current.RaycastAll(pointer, uiHits);
            foreach (var hit in uiHits)
                if (hit.module is GraphicRaycaster) return true;
            return false;
        }

        private void OnGUI()
        {
            if (!Active) return;
            var hand = hands[activeHand];
            string side = activeHand == 0 ? "Left" : "Right";
            string held = hand.Direct.hasSelection ? " - holding " + hand.Direct.interactablesSelected[0].transform.name : hand.Pinned ? " - hand pinned" : "";
            GUI.Box(new Rect(10, 10, Mathf.Min(685, Screen.width - 20), 84),
                $"Desktop | {side} hand{held}\nWASD move   Q/E turn   Right mouse look   Left click grab / drop / press\n" +
                "Scroll reach   R/F T/G Z/X rotate   Space use tool   Tab switch hand   Esc release\n" +
                "Alt + mouse / scroll: position an empty hand freely   H pin / unpin empty hand   F8 XR simulator");
        }

        private sealed class Hand : IXRSelectFilter
        {
            private readonly PlazaControllerInput tracking;
            private readonly TrackedPoseDriver[] poseDrivers;
            private readonly XRInputButtonReader.InputSourceMode selectMode, activateMode;
            private readonly XRBaseInputInteractor.InputTriggerType triggerMode;
            private readonly bool allowSelect;
            private float depth = .8f;
            private Vector3 gripOffset;
            private XRGrabInteractable desktopGrab;
            private IXRSelectInteractable clickedTarget;
            private XRBaseInteractable.MovementType originalMovement;
            private bool originalThrow;

            public XRDirectInteractor Direct { get; }
            public bool ClickOnly { get; private set; }
            public bool Pinned { get; private set; }
            public bool canProcess => true;

            public bool Process(IXRSelectInteractor interactor, IXRSelectInteractable interactable) =>
                interactable == clickedTarget;

            public Hand(Transform controller, PlazaControllerInput tracking, XRDirectInteractor direct)
            {
                this.tracking = tracking;
                Direct = direct;
                poseDrivers = controller.GetComponentsInChildren<TrackedPoseDriver>(true);
                selectMode = direct.selectInput.inputSourceMode;
                activateMode = direct.activateInput.inputSourceMode;
                triggerMode = direct.selectActionTrigger;
                allowSelect = direct.allowSelect;
            }

            public void Enable()
            {
                tracking.enabled = false;
                foreach (var driver in poseDrivers) driver.enabled = false;
                Direct.selectInput.inputSourceMode = XRInputButtonReader.InputSourceMode.ManualValue;
                Direct.activateInput.inputSourceMode = XRInputButtonReader.InputSourceMode.ManualValue;
                Direct.selectActionTrigger = XRBaseInputInteractor.InputTriggerType.State;
                Direct.allowSelect = false;
                Direct.selectFilters.Add(this);
                Direct.selectExited.AddListener(OnSelectionExited);
                Direct.gameObject.SetActive(true);
            }

            public void Disable()
            {
                Release();
                Direct.selectExited.RemoveListener(OnSelectionExited);
                Direct.selectFilters.Remove(this);
                Direct.gameObject.SetActive(false);
                Direct.selectInput.inputSourceMode = selectMode;
                Direct.activateInput.inputSourceMode = activateMode;
                Direct.selectActionTrigger = triggerMode;
                Direct.allowSelect = allowSelect;
                foreach (var driver in poseDrivers) if (driver) driver.enabled = true;
                if (tracking) tracking.enabled = true;
            }

            public void TogglePin() => Pinned = !Pinned;

            public void Park(Camera camera, int side)
            {
                Pinned = false;
                Vector3 offset = new Vector3(side == 0 ? -.28f : .28f, -.48f, .35f);
                Direct.transform.SetPositionAndRotation(camera.transform.TransformPoint(offset), camera.transform.rotation);
                SetSelect(false);
            }

            public void RefreshSelection()
            {
                if (Direct.hasSelection) return;
                clickedTarget = null;
                RestoreGrabSettings();
                Direct.allowSelect = false;
                SetSelect(false);
                SetActivate(false);
            }

            public void Resume(Camera camera, Ray ray)
            {
                if (!Direct.hasSelection) return;
                depth = Mathf.Clamp(Vector3.Dot(Direct.transform.position - ray.origin, ray.direction), .12f, Reach);
                gripOffset = camera.transform.InverseTransformVector(Direct.transform.position - ray.GetPoint(depth));
            }

            public void MoveFree(Camera camera, Ray ray, Vector3 point, bool free, float scroll)
            {
                if (free)
                {
                    ChangeDepth(scroll);
                    point = ray.GetPoint(depth);
                }
                else
                    depth = Mathf.Clamp(Vector3.Dot(point - ray.origin, ray.direction), .12f, Reach);
                Direct.transform.SetPositionAndRotation(point, camera.transform.rotation);
            }

            public void Select(XRBaseInteractable target, Camera camera, Ray ray, Vector3 point)
            {
                var manager = Direct.interactionManager;
                if (target.isSelected && target.selectMode == InteractableSelectMode.Single) return;
                clickedTarget = target;
                if (!manager.IsSelectPossible(Direct, target))
                {
                    clickedTarget = null;
                    return;
                }

                Pinned = false;
                Transform attach = target.GetAttachTransform(Direct);
                Quaternion rotation = attach.rotation;
                Vector3 position = target is XRGrabInteractable grab && grab.useDynamicAttach ? point : attach.position;
                Direct.transform.SetPositionAndRotation(position, rotation);
                depth = Mathf.Clamp(Vector3.Dot(point - ray.origin, ray.direction), .12f, Reach);
                gripOffset = camera.transform.InverseTransformVector(position - ray.GetPoint(depth));
                ClickOnly = target is XRSimpleInteractable;
                if (target is XRGrabInteractable item)
                {
                    // A mouse can change its target position much faster than a real controller.
                    // Follow the pointer via the rigidbody, then restore the authored VR settings on release.
                    desktopGrab = item;
                    originalMovement = item.movementType;
                    originalThrow = item.throwOnDetach;
                    item.movementType = XRBaseInteractable.MovementType.Kinematic;
                    item.throwOnDetach = false;
                }
                Direct.allowSelect = true;
                SetSelect(true);
                manager.SelectEnter((IXRSelectInteractor)Direct, target);
                if (!Direct.hasSelection) RefreshSelection();
            }

            private void OnSelectionExited(SelectExitEventArgs args)
            {
                // The clicked button can disappear and reveal another target during the same XR frame.
                // End the desktop selection immediately so one mouse click cannot select both.
                if (!Direct.hasSelection) RefreshSelection();
            }

            public void MoveHeld(Camera camera, Ray ray, float scroll, Keyboard keyboard)
            {
                ChangeDepth(scroll);
                Vector3 desired = ray.GetPoint(depth) + camera.transform.TransformVector(gripOffset);
                Direct.transform.position = Vector3.MoveTowards(Direct.transform.position, desired, HandMoveSpeed * Time.deltaTime);
                float speed = TurnSpeed * Time.deltaTime;
                float tilt = Axis(keyboard.rKey.isPressed, keyboard.fKey.isPressed);
                float yaw = Axis(keyboard.tKey.isPressed, keyboard.gKey.isPressed);
                float roll = Axis(keyboard.zKey.isPressed, keyboard.xKey.isPressed);
                Vector3 rotationAxis = camera.transform.forward;
                if (Direct.interactablesSelected[0] is KitchenHinge hinge)
                    rotationAxis = hinge.transform.TransformDirection(hinge.Axis);
                Direct.transform.rotation = Quaternion.AngleAxis(roll * speed, rotationAxis) *
                    Quaternion.AngleAxis(yaw * speed, Vector3.up) *
                    Quaternion.AngleAxis(tilt * speed, camera.transform.right) * Direct.transform.rotation;
            }

            private void ChangeDepth(float scroll)
            {
                if (Mathf.Approximately(scroll, 0f)) return;
                float steps = Mathf.Abs(scroll) > 10f ? scroll / 120f : scroll;
                depth = Mathf.Clamp(depth + Mathf.Clamp(steps, -2f, 2f) * .12f, .12f, Reach);
            }

            public void Release()
            {
                if (!Direct) return;
                SetActivate(false);
                SetSelect(false);
                Direct.allowSelect = false;
                var manager = Direct.interactionManager;
                if (Direct.hasSelection && manager)
                    manager.SelectExit(Direct, Direct.interactablesSelected[0]);
                clickedTarget = null;
                Pinned = false;
                ClickOnly = false;
                RestoreGrabSettings();
            }

            private void RestoreGrabSettings()
            {
                if (desktopGrab)
                {
                    desktopGrab.movementType = originalMovement;
                    desktopGrab.throwOnDetach = originalThrow;
                }
                desktopGrab = null;
            }

            public void SetSelect(bool value) => SetButton(Direct.selectInput, value);
            public void SetActivate(bool value) => SetButton(Direct.activateInput, value);

            private static void SetButton(XRInputButtonReader button, bool value)
            {
                if (button.manualPerformed == value) return;
                button.manualPerformed = value;
                button.manualValue = value ? 1f : 0f;
                if (value) button.manualFramePerformed = Time.frameCount;
                else button.manualFrameCompleted = Time.frameCount;
            }

            private static float Axis(bool positive, bool negative) => (positive ? 1f : 0f) - (negative ? 1f : 0f);
        }
    }
}
