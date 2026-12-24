using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Kitchen.Western
{
    /// <summary>Constrains a selected door, dial, or lever to its authored local axis.</summary>
    [DisallowMultipleComponent]
    public sealed class KitchenHinge : XRBaseInteractable
    {
        [SerializeField] private Transform grip;
        [SerializeField] private Vector3 axis = Vector3.up;
        [SerializeField] private Vector2 limits = new Vector2(0f, 105f);
        [SerializeField] private bool useWristRotation;

        private Quaternion rest;
        private float angle;
        private Vector3 previousDirection;
        private Quaternion previousHandRotation;

        public float Angle => angle;
        public Vector2 Limits => limits;
        public Vector3 Axis => axis;

        public void Configure(Transform grabPoint, Vector3 rotationAxis, Vector2 angleLimits, bool wristRotation)
        {
            grip = grabPoint;
            axis = rotationAxis.normalized;
            limits = angleLimits;
            useWristRotation = wristRotation;
        }

        protected override void Awake()
        {
            base.Awake();
            rest = transform.localRotation;
        }

        internal void ResetPose()
        {
            if (isSelected)
                interactionManager.CancelInteractableSelection((IXRSelectInteractable)this);

            angle = 0f;
            transform.localRotation = rest;
        }

        public override Transform GetAttachTransform(IXRInteractor interactor)
        {
            return grip != null ? grip : transform;
        }

        protected override void OnSelectEntered(SelectEnterEventArgs args)
        {
            base.OnSelectEntered(args);
            Transform hand = args.interactorObject.GetAttachTransform(this);
            previousDirection = HandDirection(hand);
            previousHandRotation = hand.rotation;
        }

        public override void ProcessInteractable(XRInteractionUpdateOrder.UpdatePhase updatePhase)
        {
            base.ProcessInteractable(updatePhase);
            if (updatePhase != XRInteractionUpdateOrder.UpdatePhase.Dynamic || !isSelected)
                return;

            Transform hand = interactorsSelecting[0].GetAttachTransform(this);
            Vector3 worldAxis = transform.TransformDirection(axis);
            float change;

            if (useWristRotation)
            {
                Quaternion rotation = hand.rotation * Quaternion.Inverse(previousHandRotation);
                rotation.ToAngleAxis(out float degrees, out Vector3 direction);
                change = Mathf.DeltaAngle(0f, degrees) * Vector3.Dot(direction, worldAxis);
                previousHandRotation = hand.rotation;
            }
            else
            {
                Vector3 current = HandDirection(hand);
                if (current.sqrMagnitude < .0001f)
                    return;

                change = previousDirection.sqrMagnitude < .0001f
                    ? 0f
                    : Vector3.SignedAngle(previousDirection, current, worldAxis);
                previousDirection = current;
            }

            angle = Mathf.Clamp(angle + change, limits.x, limits.y);
            transform.localRotation = rest * Quaternion.AngleAxis(angle, axis);
        }

        private Vector3 HandDirection(Transform hand)
        {
            return Vector3.ProjectOnPlane(hand.position - transform.position, transform.TransformDirection(axis));
        }
    }
}
