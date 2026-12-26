using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Transformers;

namespace Kitchen.Training
{
    // Build the per-hand attachment before XRI caches the grip. Never move a controller,
    // the cutting / burn sensors or the other hand, even when the item is cancelled.
    [DisallowMultipleComponent]
    internal sealed class KitchenGripPose : XRGeneralGrabTransformer
    {
        private Transform skin;
        private WesternDishRest plate;

        public override void Process(XRGrabInteractable item, UnityEngine.XR.Interaction.Toolkit.XRInteractionUpdateOrder.UpdatePhase phase,
            ref Pose pose, ref Vector3 scale)
        {
            base.Process(item,phase,ref pose,ref scale);
            if (plate) plate.Limit(ref pose);
        }
        private Pose rest;
        private Vector3 grip;
        private Quaternion handleFrame;
        private Quaternion fingerRotation;

        internal static void ConfigureRoom(Transform root)
        {
            foreach (var item in root.GetComponentsInChildren<XRGrabInteractable>(true))
            {
                if (item.GetComponent<KitchenGripPose>() || item.name is "BA_Dry oven mitt" or "Star cookie cutter") continue;
                item.useDynamicAttach = true;
                item.matchAttachRotation = true;
                item.matchAttachPosition = true;
                item.snapToColliderVolume = false;
                item.attachEaseInTime = .09f;
                // A velocity-driven blade can stop on the lettuce before the stroke registers.
                if (item.movementType == XRBaseInteractable.MovementType.VelocityTracking)
                    item.movementType = XRBaseInteractable.MovementType.Kinematic;
                var pose = item.gameObject.AddComponent<KitchenGripPose>();
                if (!pose) continue;
                if (item.GetComponent<WesternDishRest>()) item.ClearSingleGrabTransformers();
                item.MoveSingleGrabTransformerTo(pose,0);
                item.selectExited.AddListener(_ => pose.RestoreHand());
            }
        }

        public override void OnGrab(XRGrabInteractable item)
        {
            plate=item.GetComponent<WesternDishRest>();
            var hand = item.firstInteractorSelecting as XRDirectInteractor;
            // The hot oven extraction uses a fixed handle with rotation locked.
            if (hand && item.trackRotation && item.matchAttachPosition)
            {
                Transform anchor = item.GetAttachTransform(hand);
                if (anchor && anchor != transform && anchor != item.attachTransform)
                {
                    Transform wrist = hand.GetAttachTransform(item);
                    if (TryHandle(item,wrist,out var center,out var forward,out var up))
                    {
                        grip = center;
                        handleFrame = Quaternion.LookRotation(forward,up);
                        skin = hand.transform.Find("Hand Visual");
                        bool left = hand.handedness == InteractorHandedness.Left ||
                            (hand.transform.parent && hand.transform.parent.parent && hand.transform.parent.parent.name.Contains("Left"));
                        float side = left ? 1f : -1f;
                        // Match the wider channel between the curled fingers for thick grips.
                        var offset = new Vector3(side*.036f,-.029f,.018f);
                        anchor.localRotation = handleFrame;
                        anchor.position = transform.TransformPoint(center) - anchor.rotation * offset;
                        if (skin)
                        {
                            rest = new Pose(skin.localPosition,skin.localRotation);
                            bool thick = item.name is "Training probe" or "BA_Rolling pin" or "BA_Butter knife"
                                or "Frying Pan" or "Saucepan" or "Clean Salad Tongs" or "Raw Poultry Tongs";
                            gap = thick ? new Vector3(side*.033f,0,.018f) : new Vector3(side*.036f,0,.025f);
                            fingerRotation = Quaternion.Euler(thick ? 65f : 72.8f,0,0);
                        }
                    }
                    else SetPalmClearance(item,anchor,wrist);
                }
            }
            base.OnGrab(item);
        }

        private Vector3 gap;
        private void LateUpdate()
        {
            if (!skin) return;
            var rotation = transform.rotation * handleFrame * fingerRotation;
            skin.SetPositionAndRotation(transform.TransformPoint(grip)-rotation*gap,rotation);
        }

        private void RestoreHand()
        {
            if (skin) skin.SetLocalPositionAndRotation(rest.position,rest.rotation);
            skin = null;
        }

        private bool TryHandle(XRGrabInteractable item, Transform wrist, out Vector3 point, out Vector3 axis, out Vector3 up)
        {
            point = item.attachTransform ? transform.InverseTransformPoint(item.attachTransform.position) : Vector3.zero;
            up = Vector3.up;
            axis = Vector3.forward;
            switch (item.name)
            {
                case "Chef Knife": case "Green vegetable knife":
                    axis = Vector3.left; up = Vector3.back; return true;
                case "Training probe":
                    point = Vector3.left*.047f; axis = Vector3.right; return true;
                case "Cooking Spatula": case "Frying Pan": case "Saucepan":
                    axis = Vector3.right; return true;
                case "BA_Butter knife": case "Clean Salad Tongs": case "Raw Poultry Tongs":
                    return true;
                case "BA_Rolling pin":
                    float side = Mathf.Sign(transform.InverseTransformPoint(wrist.position).x);
                    point = Vector3.right * side * (item.GetComponent<BoxCollider>().size.x*.5f-.05f);
                    axis = Vector3.left * side; return true;
                case "BA_Measuring cup": case "Table fork": case "Table knife":
                case "Whisk in utensil tray": case "Serving ladle":
                    foreach (var model in item.GetComponentsInChildren<MeshRenderer>())
                    {
                        if (!model.name.ToLowerInvariant().Contains("handle")) continue;
                        point = transform.InverseTransformPoint(model.bounds.center);
                        axis = Mathf.Abs(point.x)>Mathf.Abs(point.z) ? -Mathf.Sign(point.x)*Vector3.right :
                            -Mathf.Sign(point.z)*Vector3.forward;
                        return true;
                    }
                    break;
            }
            return false;
        }

        private static void SetPalmClearance(XRGrabInteractable item, Transform anchor, Transform wrist)
        {
            Transform root = item.transform;
            // Include only visible parts, not the generous proximity triggers or hidden food stages.
            var bounds = WesternTabletop.ModelBounds(root, true);
            if (bounds.size.sqrMagnitude < .000001f) return;
            Vector3 size = Vector3.Scale(bounds.size, root.lossyScale);
            var local = bounds.center;
            if (Mathf.Max(size.x,size.z) > .225f && item.name != "Iceberg lettuce")
            {
                Vector3 hit = root.InverseTransformPoint(wrist.position)-bounds.center;
                float x = hit.x / Mathf.Max(.001f,bounds.extents.x);
                float z = hit.z / Mathf.Max(.001f,bounds.extents.z);
                if (Mathf.Abs(x)>Mathf.Abs(z)) local.x += Mathf.Sign(x)*bounds.extents.x*.93f;
                else local.z += (z>.05f ? 1 : -1)*bounds.extents.z*.93f;
            }
            local.y = bounds.max.y;
            var visual = item.firstInteractorSelecting.transform.Find("Hand Visual");
            anchor.position = root.TransformPoint(local) + root.up * PalmClearance(visual,root.up);
        }

        internal static float PalmClearance(Transform visual, Vector3 normal)
        {
            if (!visual || !visual.TryGetComponent<MeshRenderer>(out var mesh)) return .058f;
            // Project the actual half-grip bounds so a rolled wrist also clears the rim.
            var b = mesh.localBounds;
            Vector3 n = visual.InverseTransformDirection(normal);
            float reach = Vector3.Dot(new Vector3(Mathf.Abs(n.x),Mathf.Abs(n.y),Mathf.Abs(n.z)),b.extents)
                - Vector3.Dot(n,b.center);
            return Mathf.Max(.058f,reach+.004f);
        }
    }
}
