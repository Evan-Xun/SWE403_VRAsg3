using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Kitchen.Training
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody), typeof(XRGrabInteractable))]
    public sealed class BakingJarLid : MonoBehaviour
    {
        [SerializeField] private Transform seat;
        private Rigidbody body;
        private XRGrabInteractable grab;
        private bool docked = true;
        private bool released;

        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            grab = GetComponent<XRGrabInteractable>();
        }

        private void OnEnable()
        {
            grab.selectEntered.AddListener(OnGrabbed);
            grab.selectExited.AddListener(OnReleased);
        }

        private void OnDisable()
        {
            grab.selectEntered.RemoveListener(OnGrabbed);
            grab.selectExited.RemoveListener(OnReleased);
        }

        private void OnGrabbed(SelectEnterEventArgs args)
        {
            docked = false;
            released = false;
        }

        private void OnReleased(SelectExitEventArgs args) => released = true;

        public void ReturnToSeat()
        {
            if (!seat || grab.isSelected) return;
            released = false;
            docked = true;
            body.isKinematic = true;
            body.useGravity = false;
            transform.SetPositionAndRotation(seat.position, seat.rotation);
        }

        private void LateUpdate()
        {
            if (!seat || grab.isSelected)
                return;

            if (released)
            {
                released = false;
                docked = Vector3.Distance(transform.position, seat.position) < .075f;
                body.isKinematic = docked;
                body.useGravity = !docked;
            }

            if (docked)
                transform.SetPositionAndRotation(seat.position, seat.rotation);
        }
    }
}
