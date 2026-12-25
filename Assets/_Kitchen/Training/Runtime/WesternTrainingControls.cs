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
        [SerializeField] private Transform servicePass;

        private readonly List<GrabPose> grabPoses = new();
        private readonly List<Material> buttonMaterials = new();
        private Western.KitchenHinge[] hinges = Array.Empty<Western.KitchenHinge>();
        private KitchenLevel level;
        private bool quitting;
        private bool waitingForRetry;
        private float retryUntil;

        internal bool RetryConfirmation => waitingForRetry && Time.unscaledTime <= retryUntil;

        private void Awake()
        {
            level = GetComponentInParent<KitchenLevel>();
            if (level.Router && level.Router.IsWesternGasDrill)
                return;

            CreateButton(servicePass, new Vector3(-.17f, 1.31f, .22f), "Retry", "retry", Retry);
            CreateButton(servicePass, new Vector3(.17f, 1.31f, .22f), "Return to plaza", "home",
                () => ActiveRouter()?.ReturnToPlaza());
        }

        private void OnEnable()
        {
            // The authored appliances and utensils live in Restaurant, outside the additive module.
            if (!level || !level.Room)
                return;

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

        private void OnDestroy()
        {
            foreach (var material in buttonMaterials)
                Destroy(material);
        }

        private PlazaLevelRouter ActiveRouter() =>
            level.Router && level.Router.ActiveLevel == level ? level.Router : null;

        private void Retry()
        {
            var router = ActiveRouter();
            if (!router)
                return;
            if (RetryConfirmation)
            {
                waitingForRetry = false;
                router.RetryCurrent();
                return;
            }
            waitingForRetry = true;
            retryUntil = Time.unscaledTime + 5f;
        }

        internal GameObject AddNextButton() =>
            CreateButton(servicePass, new Vector3(.51f, 1.31f, .22f), "Next level", "next",
                () => ActiveRouter()?.GoToNextEntrance());

        internal GameObject CreateButton(Transform anchor, Vector3 position, string title, string icon, Action action)
        {
            var button = GameObject.CreatePrimitive(PrimitiveType.Cube);
            button.name = title;
            button.SetActive(false);
            button.transform.SetParent(anchor, false);
            button.transform.localPosition = position;
            button.transform.localScale = new Vector3(.18f, .18f, .036f);
            var touchVolume = button.GetComponent<BoxCollider>();
            touchVolume.isTrigger = true;

            var material = new Material(Resources.Load<Shader>("ChineseModels/GlazedSurface"))
                { mainTexture = Resources.Load<Texture2D>("KitchenIcons/" + icon) };
            buttonMaterials.Add(material);
            var renderer = button.GetComponent<Renderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;

            var interactable = button.AddComponent<XRSimpleInteractable>();
            interactable.colliders.Add(touchVolume);
            interactable.selectEntered.AddListener(_ => action());
            button.SetActive(true);

            var label = new GameObject(title + " label").AddComponent<TextMesh>();
            label.transform.SetParent(anchor, false);
            label.transform.localPosition = position + new Vector3(0f, -.106f, -.022f);
            label.text = title;
            label.anchor = TextAnchor.UpperCenter;
            label.alignment = TextAlignment.Center;
            label.fontSize = 52;
            label.characterSize = .012f;
            label.transform.SetParent(button.transform, true);
            return button;
        }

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
