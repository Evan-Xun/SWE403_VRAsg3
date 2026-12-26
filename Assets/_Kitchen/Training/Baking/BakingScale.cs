using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Kitchen.Training
{
    [DisallowMultipleComponent]
    public sealed class BakingScale : MonoBehaviour
    {
        [SerializeField] private BoxCollider platform;
        [SerializeField] private TextMesh display;
        [SerializeField] private XRSimpleInteractable tareButton;
        [SerializeField, Min(.1f)] private float sensingHeight = .4f;

        private readonly Collider[] overlaps = new Collider[64];
        private readonly RaycastHit[] supportHits = new RaycastHit[16];
        private readonly List<Collider> candidates = new();
        private readonly HashSet<Rigidbody> supported = new();
        private float tareGrams;
        private int displayedGrams = int.MinValue;
        private Rigidbody recipeBowl;
        private float recipeZero;
        internal Transform Platform => platform.transform;
        internal Vector3 Top => platform.transform.TransformPoint(platform.center+Vector3.up*(platform.size.y*.5f));

        // The mixing bowl is snapped and kinematic on the weighing pan. Count it
        // once, excluding hands and the measuring cup touching the rim.
        internal void WeighBowl(Rigidbody body, float zeroKilograms)
        {
            recipeBowl = body;
            recipeZero = zeroKilograms*1000f;
            tareGrams = 0;
            RefreshWeight();
        }

        public float GrossGrams { get; private set; }
        public int NetGrams => Mathf.RoundToInt(GrossGrams - tareGrams);
        public event System.Action Tared;
        public bool IsSupported(Rigidbody body) => body && supported.Contains(body);

        private void OnEnable()
        {
            if (tareButton) tareButton.selectEntered.AddListener(OnTareSelected);
            RefreshWeight();
        }

        private void OnDisable()
        {
            if (tareButton) tareButton.selectEntered.RemoveListener(OnTareSelected);
        }

        private void FixedUpdate() => RefreshWeight();

        private void OnTareSelected(SelectEnterEventArgs args) => Tare();

        public void Tare()
        {
            RefreshWeight();
            tareGrams = recipeBowl ? recipeZero : GrossGrams;
            UpdateDisplay();
            Tared?.Invoke();
        }

        public void RefreshWeight()
        {
            if (!platform || !display) return;

            if (recipeBowl)
            {
                supported.Clear();
                supported.Add(recipeBowl);
                GrossGrams=recipeBowl.mass*1000f;
                tareGrams=recipeZero;
                UpdateDisplay();
                return;
            }
            Transform frame = platform.transform;
            Vector3 halfExtents = Vector3.Scale(platform.size * .5f, frame.lossyScale);
            Vector3 surface = frame.TransformPoint(platform.center + Vector3.up * (platform.size.y * .5f));
            Vector3 center = surface + frame.up * (sensingHeight * .5f);
            halfExtents.y = sensingHeight * .5f + .01f;
            int count = Physics.OverlapBoxNonAlloc(center, halfExtents, overlaps, frame.rotation,
                Physics.AllLayers, QueryTriggerInteraction.Ignore);

            candidates.Clear();
            supported.Clear();
            for (int i = 0; i < count; i++)
            {
                Collider candidate = overlaps[i];
                Rigidbody body = candidate.attachedRigidbody;
                if (!body || !body.TryGetComponent<XRGrabInteractable>(out var grab) || grab.isSelected)
                    continue;
                if (!body.isKinematic && body.linearVelocity.sqrMagnitude > .04f)
                    continue;

                Vector3 localCenter = frame.InverseTransformPoint(body.worldCenterOfMass) - platform.center;
                if (Mathf.Abs(localCenter.x) > platform.size.x * .5f ||
                    Mathf.Abs(localCenter.z) > platform.size.z * .5f)
                    continue;
                candidates.Add(candidate);
            }

            // Include loads supported by the weighing plate, then objects resting on those loads.
            // Each rigidbody contributes its mass once, even when it has a compound collider.
            bool added;
            do
            {
                added = false;
                foreach (Collider candidate in candidates)
                {
                    Rigidbody body = candidate.attachedRigidbody;
                    if (supported.Contains(body) || !HasSupport(candidate, body)) continue;
                    supported.Add(body);
                    added = true;
                }
            } while (added);

            GrossGrams = 0f;
            foreach (Rigidbody body in supported)
                GrossGrams += body.mass * 1000f;
            UpdateDisplay();
        }

        private bool HasSupport(Collider candidate, Rigidbody body)
        {
            const float probeOffset = .012f;
            const float contactTolerance = .005f;
            Bounds bounds = candidate.bounds;
            Vector3 start = new Vector3(bounds.center.x, bounds.min.y + probeOffset, bounds.center.z);
            int count = Physics.RaycastNonAlloc(start, Vector3.down, supportHits, probeOffset + contactTolerance,
                Physics.AllLayers, QueryTriggerInteraction.Ignore);
            RaycastHit nearest = default;
            float distance = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = supportHits[i];
                if (hit.rigidbody == body || hit.distance >= distance || Vector3.Dot(hit.normal, Vector3.up) < .5f)
                    continue;
                nearest = hit;
                distance = hit.distance;
            }
            return nearest.collider == platform || (nearest.rigidbody && supported.Contains(nearest.rigidbody));
        }

        private void UpdateDisplay()
        {
            int grams = NetGrams;
            if (!display || displayedGrams == grams) return;
            displayedGrams = grams;
            display.text = $"{grams} g";
        }
    }
}
