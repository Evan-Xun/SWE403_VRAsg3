using UnityEngine;

namespace Kitchen.Training
{
    public sealed partial class BakingTraining
    {
        private Transform GuideOwner(Transform target)
        {
            // These anchors have no geometry of their own.
            if (target == flourMouth) return flour.transform;
            if (target == sugarMouth) return sugar.transform;
            if (target == cupMouth) return cup.transform;
            if (target == ingredientTarget) return bowl.transform;
            if (target == waterAim) return lever;
            if (target == guard.GetAttachTransform(null)) return target.parent;
            if (target == nextStamp || target == rolledDough.transform) return pastry.transform;
            if (target == coolingSlot && dock == Dock.Cooling) return tray.transform;
            foreach (var slot in slots)
                if (target == slot) return tray.transform;
            return target;
        }

        private void DrawGuide(Transform target)
        {
            Transform eye = head.transform;
            float wave = KitchenArrow.Wave;
            var bounds = guide.Measure(GuideOwner(target),target.position);
            if (target is RectTransform)
            {
                // Point beside the row, never at a particular quiz answer.
                float unit = target.lossyScale.x;
                Vector3 anchor = target.TransformPoint(-338,0,-10);
                guide.DrawViewCue(anchor,-target.right,target.up,unit*52,unit*8,unit*13,wave);
                return;
            }

            bool control = target == ovenTemp.transform || target == ovenTime.transform ||
                target == ovenStart.transform || target == ovenStop.transform ||
                target == mixerStart.transform || target == mixerStop.transform || target == ovenDisplay.transform;
            bool ovenMouth = target == ovenSlot || (target == tray.transform && dock == Dock.Oven);
            Vector3 bottom = target.position;
            Vector3 outward = Vector3.ProjectOnPlane(eye.position-bottom,Vector3.up).normalized;
            if (outward.sqrMagnitude<.5f) outward = -transform.forward;
            float size = control ? .48f : 1f;
            bottom.y = bounds.max.y + (control ? .027f : .046f);
            if (control || target == outlet)
            {
                // All appliance faces point along local -Z. Project the full depth of
                // the moving key, dial or tilted mixer panel onto its horizontal normal.
                outward = Vector3.ProjectOnPlane(-target.parent.forward,Vector3.up).normalized;
                if (target==outlet) outward = -powerFrame.forward;
                var e = bounds.extents;
                float face = Vector3.Dot(bounds.center-bottom,outward) +
                    Mathf.Abs(outward.x)*e.x + Mathf.Abs(outward.z)*e.z;
                bottom += outward*(Mathf.Max(0,face)+.042f);
            }
            else if (ovenMouth || target == door.GetAttachTransform(null))
            {
                outward = -oven.forward;
                // The shelf marker is deep inside the chamber. Use the outside edge
                // of the control fascia as the minimum depth of the pointer.
                float front = Vector3.Dot(ovenStart.transform.position-bottom,outward)+.075f;
                bottom += outward*Mathf.Max(0,front);
                size = .68f;
            }
            else if (target == waterTarget)
            {
                outward = -lever.parent.forward;
                bottom += outward*.085f;
                size = .62f;
            }

            var local = eye.InverseTransformPoint(bottom);
            if ((HandLesson || stage is BakingStage.BurnAid or BakingStage.AidQuestion or BakingStage.Discard)
                && (local.z<.12f || Mathf.Abs(local.x)>local.z*.77f || Mathf.Abs(local.y)>local.z*.82f))
            {
                Vector3 dir = local.z<0 ? new Vector3(local.x<0 ? -1:1,0,0) : new Vector3(local.x,local.y,0).normalized;
                if (dir.sqrMagnitude<.5f) dir=Vector3.down;
                var arrow=eye.TransformDirection(dir);
                guide.DrawViewCue(eye.position+eye.forward*.44f+arrow*.19f,-arrow,
                    Vector3.Cross(eye.forward,arrow),.075f,.009f,.021f,wave);
                return;
            }

            guide.DrawWorld(bottom,outward,size);
        }
    }
}
