using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Kitchen.Western
{
    /// <summary>Closes the jaw while the holder presses Activate.</summary>
    [RequireComponent(typeof(XRGrabInteractable))]
    [DisallowMultipleComponent]
    public sealed class KitchenTongs : MonoBehaviour
    {
        [SerializeField] private Transform jawPivot;
        [SerializeField] private Vector3 axis = Vector3.right;
        [SerializeField] private float closedAngle = 8f;
        [SerializeField] private Vector3 closedOffset;

        private XRGrabInteractable grab;
        private Transform pinchPoint;
        private Vector3 openPosition;
        private Quaternion openRotation;
        private float progress;
        private bool closing;

        public bool IsClosing => closing;
        internal Vector3 TipPosition => pinchPoint ? pinchPoint.position : transform.TransformPoint(0, .020f, .123f);

        public void Configure(Transform pivot, Vector3 rotationAxis, float angle, Vector3 travel)
        {
            jawPivot = pivot;
            axis = rotationAxis.normalized;
            closedAngle = angle;
            closedOffset = travel;
        }

        private void Awake()
        {
            grab = GetComponent<XRGrabInteractable>();
            pinchPoint = transform.Find("Food Pinch Point");
            openPosition = jawPivot.localPosition;
            openRotation = jawPivot.localRotation;
        }

        private void OnEnable()
        {
            grab.activated.AddListener(Close);
            grab.deactivated.AddListener(Open);
            grab.selectExited.AddListener(Release);
        }

        private void OnDisable()
        {
            grab.activated.RemoveListener(Close);
            grab.deactivated.RemoveListener(Open);
            grab.selectExited.RemoveListener(Release);
            closing = false;
            progress = 0f;
            jawPivot.SetLocalPositionAndRotation(openPosition, openRotation);
        }

        private void Update()
        {
            progress = Mathf.MoveTowards(progress, closing ? 1f : 0f, 12f * Time.deltaTime);
            jawPivot.SetLocalPositionAndRotation(
                openPosition + progress * closedOffset,
                openRotation * Quaternion.AngleAxis(progress * closedAngle, axis));
        }

        private void Close(ActivateEventArgs _) => closing = true;
        private void Open(DeactivateEventArgs _) => closing = false;
        private void Release(SelectExitEventArgs _) => closing = false;
    }
}
