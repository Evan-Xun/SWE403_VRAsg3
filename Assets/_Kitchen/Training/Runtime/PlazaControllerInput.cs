using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

namespace Kitchen.Training
{
    [DisallowMultipleComponent]
    public sealed class PlazaControllerInput : MonoBehaviour
    {
        [SerializeField] private InputActionProperty trackingState;
        [SerializeField] private GameObject directInteraction;
        [SerializeField] private GameObject rayInteraction;

        private const InputTrackingState RequiredTracking = InputTrackingState.Position | InputTrackingState.Rotation;

        private void OnEnable()
        {
            var action = trackingState.action;
            action.performed += OnTrackingChanged;
            action.canceled += OnTrackingChanged;
            action.Enable();
            UpdateTracking(action.ReadValue<int>());
        }

        private void OnDisable()
        {
            var action = trackingState.action;
            action.performed -= OnTrackingChanged;
            action.canceled -= OnTrackingChanged;
            action.Disable();
            UpdateTracking(0);
        }

        private void OnTrackingChanged(InputAction.CallbackContext context) =>
            UpdateTracking(context.canceled ? 0 : context.ReadValue<int>());

        private void UpdateTracking(int tracking)
        {
            bool tracked = ((InputTrackingState)tracking & RequiredTracking) == RequiredTracking;
            directInteraction.SetActive(tracked);
            rayInteraction.SetActive(tracked);
        }
    }
}
