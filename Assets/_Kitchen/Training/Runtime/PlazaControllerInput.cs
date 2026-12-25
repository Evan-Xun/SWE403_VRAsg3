using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactors.Visuals;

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
        private PlazaLocomotion player;
        private LineRenderer beam;
        private bool reportedPanelHit;
        private Material normalRay;
        private LineRenderer ring;
        private LineRenderer outline;
        private LineRenderer centerDot;
        private bool desktop;
        private bool activePointer;

        private static readonly Color LeftColor = new Color(1f, .49f, .035f);
        private static readonly Color RightColor = new Color(.02f, .88f, 1f);
        private Color BeamColor => name == "Left Controller" ? LeftColor : RightColor;

        private static Gradient Beam(Color color, float alpha)
        {
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.Lerp(color, Color.white, .32f), 0f),
                new GradientColorKey(color, 1f) }, new[] { new GradientAlphaKey(alpha * .82f, 0f),
                new GradientAlphaKey(alpha, 1f) });
            return gradient;
        }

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
            player = GetComponentInParent<PlazaLocomotion>();
            beam = rayInteraction.GetComponent<LineRenderer>();
            if (eye && KitchenBoard.IsHeadset(eye.GetComponent<Camera>()))
                rayInteractor.maxRaycastDistance = 10f;
            if (!ring) CreateAimRing();
            Application.onBeforeRender += ClipBeam;
            directInteractor.enabled = worldInteractionEnabled;
            var action = trackingState.action;
            action.performed += OnTrackingChanged;
            action.canceled += OnTrackingChanged;
            action.Enable();
            UpdateTracking(action.ReadValue<int>());
        }

        private void OnDisable()
        {
            Application.onBeforeRender -= ClipBeam;
            if (beam && normalRay) SetPointerMaterial(normalRay);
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
            var material = normalRay = beam.sharedMaterial;
            if (rayInteraction.TryGetComponent<XRInteractorLineVisual>(out var visual))
            {
                visual.lineWidth = .009f;
                visual.setLineColorGradient = true;
                visual.validColorGradient = Beam(BeamColor, 1f);
                visual.invalidColorGradient = Beam(BeamColor, .85f);
                visual.blockedColorGradient = Beam(BeamColor, .78f);
                visual.stopLineAtFirstRaycastHit = true;
                visual.overrideInteractorLineLength = false;
            }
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
                // World-space kitchen canvases use sorting orders 20 through 31.
                stroke.sortingOrder = 40 + order;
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

        private void SetPointerMaterial(Material material)
        {
            if (!material || ring.sharedMaterial == material) return;
            beam.sharedMaterial = outline.sharedMaterial = ring.sharedMaterial = centerDot.sharedMaterial = material;
        }

        // XRI redraws its straight line just before rendering (order 101).
        // End both the rendered beam and the cursor at the same UI hit, even
        // if a longer physics ray continues to a wall behind the canvas.
        [BeforeRenderOrder(102)]
        private void ClipBeam()
        {
            if (!rayInteractor || !rayInteractor.isActiveAndEnabled || !beam.enabled || !eye) return;
            bool panel = rayInteractor.TryGetCurrentUIRaycastResult(out var ui) && ui.isValid;
            SetPointerMaterial(panel && KitchenBoard.Foreground ? KitchenBoard.Foreground : normalRay);
            if (!panel) return;
            Vector3 point = ui.worldPosition;
            if (beam.positionCount >= 2)
            {
                beam.positionCount = 2;
                beam.SetPosition(1, beam.useWorldSpace ? point : beam.transform.InverseTransformPoint(point));
                if (panel && !reportedPanelHit)
                {
                    reportedPanelHit = true;
                    Debug.Log($"[KitchenXR] {name} beam stopped on {ui.gameObject.name}.");
                }
            }
            var button = ui.gameObject.GetComponentInParent<Button>();
            DrawCursor(point, button && button.IsInteractable(), true);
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

            DrawCursor(point, ready, false);
        }

        private void DrawCursor(Vector3 point, bool ready, bool ui)
        {
            centerDot.enabled = ready;
            // The simulated hand can cover the cursor. Keep its marker on the same sight line,
            // in front of the hand, while tracked controllers retain the actual hit depth.
            Vector3 sight = point - eye.position;
            float distance = sight.magnitude;
            if (desktop && activePointer) distance = Mathf.Min(distance, .20f);
            else distance = Mathf.Max(.01f, distance - (ui ? .018f : .008f));
            point = eye.position + sight.normalized * distance;
            float scale = distance * (desktop && !activePointer ? .007f : .012f);
            Color color = ready ? new Color(.22f, 1f, .36f) : BeamColor;
            color.a = desktop && !activePointer ? .58f : 1f;
            if (!desktop) scale *= ui ? (ready ? 1.03f : .80f) : ready ? 1.35f : 1.15f;
            DrawRing(outline, point, scale, ready ? .68f : .56f, new Color(.055f, .035f, .02f, color.a));
            DrawRing(ring, point, scale, ready ? .40f : .28f, color);
            if (ready)
            {
                DrawRing(centerDot, point, scale, .70f, Color.white);
            }
        }

        // Near touches are processed by XRI before this late-frame fallback.
        // The same direct interactor owns the grip, so tools keep trigger actions,
        // their normal release behaviour and their left/right hand identity.
        private Vector3 extension;
        private readonly RaycastHit[] obstacles = new RaycastHit[16];

        internal static float ExtraReach(float reach)
        {
            // Continuous gain, with a low slope near the body for close work.
            float excess = Mathf.Max(0f, reach - .23f);
            return Mathf.Min(.98f, 2.65f * excess * excess / (excess + .070f));
        }

        private void Update()
        {
            if (desktop || !eye || Application.platform != RuntimePlatform.Android) return;
            // Move the grip child, not the tracked pose. Held tools, the hand mesh,
            // the grab sphere and the first aid target all use this same transform.
            Transform grip = directInteraction.transform;
            Vector3 origin = grip.parent.position;
            if (!worldInteractionEnabled || !directInteraction.activeInHierarchy)
            {
                grip.localPosition = Vector3.zero;
                extension = Vector3.zero;
                return;
            }
            Vector3 stance = player ? player.Stance : eye.position;
            float floor = player ? player.transform.position.y : transform.root.position.y;
            Vector3 offset = ReachOffset(origin - stance, origin.y - floor);
            extension = Vector3.MoveTowards(extension, offset, 4.5f * Time.deltaTime);
            // Never let smoothing carry the grip underneath the floor on a quick reach.
            extension.y = Mathf.Max(extension.y, floor + .045f - origin.y);
            float distance = extension.magnitude;
            if (distance > .001f)
            {
                var direction = extension / distance;
                int count = Physics.SphereCastNonAlloc(origin, .027f, direction, obstacles,
                    distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                {
                    var hit = obstacles[i];
                    if (hit.collider.GetComponentInParent<XRGrabInteractable>() ||
                        hit.collider is CharacterController) continue;
                    distance = Mathf.Min(distance, Mathf.Max(0, hit.distance - .005f));
                }
                extension = direction * distance;
            }
            grip.position = origin + extension;
        }

        internal static Vector3 ReachOffset(Vector3 fromStance, float handHeight)
        {
            // Transfer reach from horizontal to vertical below worktop height.
            // At full reach keep the palm inside the 9 cm direct grab radius of the floor.
            var flat = Vector3.ProjectOnPlane(fromStance, Vector3.up);
            float low = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.82f, .53f, handHeight));
            float extra = ExtraReach(flat.magnitude);
            float forward = Mathf.Lerp(extra, Mathf.Min(extra, .16f), low);
            return flat.normalized * forward + Vector3.down * (Mathf.Max(0, handHeight - .045f) * low);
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
            stroke.transform.localScale = Vector3.one;
            // Keep the width in world units instead of scaling it twice.
            for (int i = 0; i < stroke.positionCount; i++)
            {
                float angle = i * 2f * Mathf.PI / stroke.positionCount;
                stroke.SetPosition(i, new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f) *
                    (stroke == centerDot ? radius * .01f : radius));
            }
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

        // Canvas prompts use the UI module independently. Physical switches only
        // accept a trigger press within the same reach as the direct grip sphere.
        private bool CanPress(XRSimpleInteractable control)
        {
            if (!worldInteractionEnabled || !control || rayInteractor.TryGetCurrentUIRaycastResult(out _)) return false;
            if (desktop) return (control.transform.position - transform.position).sqrMagnitude <= 25f;
            if (!directInteractor.isActiveAndEnabled) return false;
            Vector3 hand = directInteractor.transform.position;
            foreach (var hit in control.colliders)
                if (hit && hit.enabled && (hit.ClosestPoint(hand) - hand).sqrMagnitude <= .09f * .09f) return true;
            return false;
        }

        public bool Process(IXRHoverInteractor interactor, IXRHoverInteractable target) =>
            CanPress(target as XRSimpleInteractable);
        public bool Process(IXRSelectInteractor interactor, IXRSelectInteractable target) =>
            CanPress(target as XRSimpleInteractable);

        internal void SetWorldInteractionEnabled(bool allowed)
        {
            worldInteractionEnabled = allowed;
            if (directInteractor) directInteractor.enabled = allowed;
        }
    }
}
