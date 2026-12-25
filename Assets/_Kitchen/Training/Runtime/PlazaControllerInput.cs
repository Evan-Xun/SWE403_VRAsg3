using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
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
        private XRRayInteractor rayInteractor;
        private Transform eye;
        private LineRenderer ring;
        private LineRenderer outline;
        private LineRenderer centerDot;
        private bool desktop;
        private bool activePointer;

        private static readonly Color LeftColor = new Color(1f, .73f, .32f);
        private static readonly Color RightColor = new Color(.36f, 1f, .84f);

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
            rayInteractor = rayInteraction.GetComponent<XRRayInteractor>();
            eye = GetComponentInParent<Unity.XR.CoreUtils.XROrigin>()?.Camera?.transform;
            if (!ring) CreateAimRing();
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

        internal void SetDesktopPointer(bool simulated, bool active)
        {
            desktop = simulated;
            activePointer = active;
        }

        private void CreateAimRing()
        {
            // Share the existing unlit ray material. Neither ring participates in physics or UI hits.
            var material = rayInteraction.GetComponent<LineRenderer>().sharedMaterial;
            var points = new Vector3[48];
            for (int i = 0; i < points.Length; i++)
            {
                float angle = i * (2f * Mathf.PI / points.Length);
                points[i] = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
            }

            LineRenderer Stroke(string label, int order)
            {
                var stroke = new GameObject(label).AddComponent<LineRenderer>();
                stroke.transform.SetParent(rayInteraction.transform, false);
                stroke.sharedMaterial = material;
                stroke.useWorldSpace = false;
                stroke.alignment = LineAlignment.TransformZ;
                stroke.loop = true;
                stroke.sortingOrder = order;
                stroke.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                stroke.positionCount = points.Length;
                stroke.SetPositions(points);
                return stroke;
            }

            outline = Stroke("Aim ring outline", 1);
            ring = Stroke("Aim ring", 2);
            centerDot = Stroke("Aim point", 3);
            centerDot.loop = false;
            centerDot.positionCount = 2;
            centerDot.SetPosition(0, Vector3.left * .01f);
            centerDot.SetPosition(1, Vector3.right * .01f);
            centerDot.numCapVertices = 8;
        }

        private void LateUpdate()
        {
            bool visible = rayInteractor.isActiveAndEnabled && eye;
            outline.enabled = ring.enabled = visible;
            centerDot.enabled = false;
            if (!visible) return;

            var origin = rayInteractor.rayOriginTransform;
            Vector3 point = origin.position + origin.forward * Mathf.Min(1.35f, rayInteractor.maxRaycastDistance);
            bool ready = false;
            if (rayInteractor.TryGetCurrentRaycast(out var hit, out _, out var ui, out _, out bool uiClosest))
            {
                if (uiClosest && ui.HasValue)
                {
                    point = ui.Value.worldPosition;
                    var button = ui.Value.gameObject?.GetComponentInParent<Selectable>();
                    ready = button && button.IsInteractable();
                }
                else if (hit.HasValue)
                {
                    point = hit.Value.point;
                    ready = rayInteractor.hasHover || CanGrab(hit.Value);
                }
            }

            // The simulated hand can cover the cursor. Keep its marker on the same sight line,
            // in front of the hand, while tracked controllers retain the actual hit depth.
            Vector3 sight = point - eye.position;
            float distance = sight.magnitude;
            if (desktop && activePointer) distance = Mathf.Min(distance, .20f);
            else distance = Mathf.Max(.01f, distance - .008f);
            point = eye.position + sight.normalized * distance;
            float scale = distance * (desktop && !activePointer ? .007f : .012f);
            Color color = name == "Left Controller" ? LeftColor : RightColor;
            color.a = desktop && !activePointer ? .58f : 1f;
            DrawRing(outline, point, scale, .48f, new Color(.16f, .08f, .05f, color.a * .9f));
            DrawRing(ring, point, scale, ready ? .32f : .18f, color);
            if (ready)
            {
                centerDot.enabled = true;
                DrawRing(centerDot, point, scale, .55f, color);
            }
        }

        private bool CanGrab(RaycastHit hit)
        {
            if (!directInteractor.isActiveAndEnabled || !hit.collider ||
                !directInteractor.interactionManager.TryGetInteractableForCollider(hit.collider, out var target))
                return false;
            if (target is IXRHoverInteractable hover && directInteractor.IsHovering(hover)) return true;
#if UNITY_EDITOR
            // The desktop grip moves to the aimed surface on press, before the next physics step.
            return desktop && activePointer && !directInteractor.hasSelection &&
                Vector3.Distance(eye.position, hit.point) <= PlazaDesktopXr.MaxReach &&
                target is IXRSelectInteractable selectable && target is not XRSimpleInteractable &&
                directInteractor.CanSelect(selectable) && selectable.IsSelectableBy(directInteractor);
#else
            return false;
#endif
        }

        private void DrawRing(LineRenderer stroke, Vector3 point, float radius, float width, Color color)
        {
            stroke.transform.SetPositionAndRotation(point, eye.rotation);
            stroke.transform.localScale = Vector3.one * radius;
            stroke.widthMultiplier = width * radius;
            stroke.startColor = stroke.endColor = color;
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
