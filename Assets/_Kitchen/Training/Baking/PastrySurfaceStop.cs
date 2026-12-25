using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Transformers;

namespace Kitchen.Training
{
    // Resolve the tracked target before XRI writes the pose, including its
    // final on-before-render pass. A collider alone cannot stop a tracked hand.
    public sealed class PastrySurfaceStop : XRBaseGrabTransformer
    {
        internal BakingTraining kitchen;
        public override void Process(XRGrabInteractable item, XRInteractionUpdateOrder.UpdatePhase phase,
            ref Pose targetPose, ref Vector3 localScale)
        {
            if (!kitchen) return;
            kitchen.AlignHandle(ref targetPose);
            kitchen.StopCutter(ref targetPose);
        }
    }
}
