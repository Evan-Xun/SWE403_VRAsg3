using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Kitchen.Training
{
    [DisallowMultipleComponent]
    public sealed class WesternTrainingControls : MonoBehaviour
    {

        private readonly List<GrabPose> grabPoses = new();
        private Western.KitchenHinge[] hinges = Array.Empty<Western.KitchenHinge>();
        private KitchenLevel level;
        private bool quitting;
        private void Awake() => level = GetComponentInParent<KitchenLevel>();

        private void OnEnable()
        {
            // The authored appliances and utensils live in Restaurant, outside the additive module.
            if (!level || !level.Room)
                return;

            WesternTabletop.Prepare(level.Room);
            foreach (var grab in level.Room.GetComponentsInChildren<XRGrabInteractable>())
                grabPoses.Add(new GrabPose(grab));

            hinges = level.Room.GetComponentsInChildren<Western.KitchenHinge>();
        }

        private void OnDisable()
        {
            if (quitting)
                return;

            foreach (var pose in grabPoses)
                pose.Restore();
            grabPoses.Clear();

            foreach (var hinge in hinges)
                if (hinge) hinge.ResetPose();
            hinges = Array.Empty<Western.KitchenHinge>();
        }

        private void OnApplicationQuit() => quitting = true;

        private readonly struct GrabPose
        {
            private readonly XRGrabInteractable grab;
            private readonly Rigidbody body;
            private readonly Transform parent;
            private readonly Vector3 position;
            private readonly Quaternion rotation;
            private readonly Vector3 scale;
            private readonly bool kinematic, gravity;

            public GrabPose(XRGrabInteractable grab)
            {
                this.grab = grab;
                body = grab.GetComponent<Rigidbody>();
                kinematic = body.isKinematic;
                gravity = body.useGravity;
                var item = grab.transform;
                parent = item.parent;
                position = item.localPosition;
                rotation = item.localRotation;
                scale = item.localScale;
            }

            public void Restore()
            {
                if (!grab || !body || !parent)
                    return;

                if (grab.isSelected)
                    grab.interactionManager.CancelInteractableSelection((IXRSelectInteractable)grab);

                var item = grab.transform;
                if (item.parent != parent)
                    item.SetParent(parent, false);
                item.SetLocalPositionAndRotation(position, rotation);
                item.localScale = scale;
                body.position = item.position;
                body.rotation = item.rotation;
                body.isKinematic = kinematic;
                body.useGravity = gravity;
                if (!body.isKinematic)
                {
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                }
            }
        }
    }
}
