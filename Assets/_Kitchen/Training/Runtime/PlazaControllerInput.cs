using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Kitchen.Training
{
    [DisallowMultipleComponent]
    public sealed class PlazaControllerInput : MonoBehaviour, IXRHoverFilter, IXRSelectFilter
    {
        [SerializeField] private InputActionProperty trackingState;
        [SerializeField] private GameObject directInteraction;
        [SerializeField] private GameObject rayInteraction;

        private const InputTrackingState RequiredTracking = InputTrackingState.Position | InputTrackingState.Rotation;
        private bool worldInteractionEnabled = true;
        private XRDirectInteractor directInteractor;

        public bool canProcess => isActiveAndEnabled;

        public void Configure(InputActionProperty tracking, GameObject direct, GameObject ray)
        {
            trackingState = tracking;
            directInteraction = direct;
            rayInteraction = ray;
        }

        private void OnEnable()
        {
            directInteractor = directInteraction.GetComponent<XRDirectInteractor>();
            directInteractor.enabled = worldInteractionEnabled;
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

        // Reserve the trigger ray for world controls. Held props and hinged handles use the grip interactor.
        public bool Process(IXRHoverInteractor interactor, IXRHoverInteractable target) =>
            worldInteractionEnabled && target is XRSimpleInteractable;
        public bool Process(IXRSelectInteractor interactor, IXRSelectInteractable target) =>
            worldInteractionEnabled && target is XRSimpleInteractable;

        internal void SetWorldInteractionEnabled(bool allowed)
        {
            worldInteractionEnabled = allowed;
            if (directInteractor) directInteractor.enabled = allowed;
        }
    }
}
