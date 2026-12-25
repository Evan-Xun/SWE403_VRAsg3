using System.Collections.Generic;
using UnityEngine;

namespace Kitchen.Training
{
    public sealed partial class BakingTraining
    {
        // World-space metres. Reserve the complete bob and the rounded line caps,
        // so the arrow never has to jump to another position during one cycle.
        private const float Shaft = .18f, Wing = .058f, Travel = .066f;
        private readonly List<MeshRenderer> guideModels = new(640);
        private readonly List<MeshRenderer> targetModels = new(24);
        private readonly List<Collider> targetShapes = new(8);
        private readonly List<Bounds> nearby = new(100);
        private Transform guideAnchor, guideOwner;
        private MeshRenderer lead;
        private float refreshModels;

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

        private Bounds MeasureGuideTarget(Transform target)
        {
            Transform owner = GuideOwner(target);
            if (guideAnchor != target || guideOwner != owner || Time.unscaledTime >= refreshModels)
            {
                guideAnchor = target;
                guideOwner = owner;
                refreshModels = Time.unscaledTime + .5f;
                owner.GetComponentsInChildren(true, targetModels);
                owner.GetComponentsInChildren(true, targetShapes);
                GetComponentsInChildren(true, guideModels);
                if (!lead && powerFrame)
                {
                    var line = powerFrame.Find("Flexible rubber power lead");
                    if (line) lead = line.GetComponent<MeshRenderer>();
                }
            }
            Bounds bounds = new Bounds(target.position, Vector3.zero);
            foreach (var model in targetModels)
                if (model && model.enabled && model.gameObject.activeInHierarchy)
                    bounds.Encapsulate(model.bounds);
            foreach (var shape in targetShapes)
                if (shape && shape.enabled && !shape.isTrigger && shape.gameObject.activeInHierarchy)
                    bounds.Encapsulate(shape.bounds);
            return bounds;
        }

        private void NearbySurfaces(Vector3 point, float radius = .9f)
        {
            nearby.Clear();
            float range = radius*radius;
            // Knobs, trim, the lid and the clear mixer guard can have no physical collider.
            // Read live bounds after docking and control animations, not prefab dimensions.
            foreach (var model in guideModels)
            {
                if (!model || model == lead || !model.enabled || !model.gameObject.activeInHierarchy) continue;
                var bounds = model.bounds;
                if (bounds.SqrDistance(point) < range) nearby.Add(bounds);
            }
            // A single box around the entire curved cord would fill the space over the mixer.
            if (!lead || !lead.enabled || lead.bounds.SqrDistance(point) >= range) return;
            var previousPoint = powerFrame.TransformPoint(cord[0]);
            for (int i=1; i<=Links; i++)
            {
                var end = powerFrame.TransformPoint(cord[i]);
                Bounds link = new Bounds(previousPoint, Vector3.zero);
                link.Encapsulate(end);
                link.Expand(.012f);
                nearby.Add(link);
                previousPoint = end;
            }
        }

        private bool ClearGuide(Bounds sweep)
        {
            foreach (var obstacle in nearby)
                if (sweep.Intersects(obstacle)) return false;
            return true;
        }

        private static float Stroke(float size) => Mathf.Max(.012f, .02f*size);

        private bool FitsGuide(Vector3 bottom, Vector3 right, float size)
        {
            Vector3 side = right * (Wing*size);
            float padding = .014f + Stroke(size)*.5f;
            // Tight separate boxes for the stem and head allow space beside switches.
            float full = (Shaft+Travel)*size;
            Bounds stem = new Bounds(bottom+Vector3.up*(full*.5f), Vector3.up*full);
            stem.Expand(2f*padding);
            if (!ClearGuide(stem)) return false;
            Bounds wings = new Bounds(bottom, Vector3.zero);
            Vector3 high = bottom+Vector3.up*((.072f+Travel)*size);
            wings.Encapsulate(high+side);
            wings.Encapsulate(high-side);
            wings.Expand(2f*padding);
            return ClearGuide(wings);
        }

        private bool PlaceGuide(ref Vector3 bottom, Vector3 right, Vector3 outward, ref float size)
        {
            // Try the exact spot first. For shelves, move out toward the open side
            // instead of lifting the pointer onto the next shelf.
            float original = size;
            for (int pass=0; pass<2; pass++)
            {
                size = pass==0 ? original : original*.63f;
                for (int step=0; step<=8; step++)
                {
                    var p = bottom + outward*(step*.035f);
                    if (FitsGuide(p,right,size)) { bottom=p; return true; }
                    if (step>2) continue;
                    var raised = p + Vector3.up*.059f;
                    if (FitsGuide(raised,right,size)) { bottom=raised; return true; }
                }
            }
            return false;
        }

        private void DrawGuide(Transform target)
        {
            Transform eye = head.transform;
            float wave = .5f*(1f+Mathf.Sin(Time.time*5f));
            var bounds = MeasureGuideTarget(target);
            if (target is RectTransform)
            {
                // Point beside the row, never at a particular quiz answer.
                float unit = target.lossyScale.x;
                Vector3 anchor = target.TransformPoint(-338,0,-10);
                DrawViewCue(anchor,-target.right,target.up,unit*52,unit*8,unit*13,wave);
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
                DrawViewCue(eye.position+eye.forward*.44f+arrow*.19f,-arrow,
                    Vector3.Cross(eye.forward,arrow),.075f,.009f,.021f,wave);
                return;
            }

            Vector3 right = Vector3.ProjectOnPlane(eye.right,Vector3.up).normalized;
            if (right.sqrMagnitude<.5f) right=transform.right;
            NearbySurfaces(bottom);
            if (!PlaceGuide(ref bottom,right,outward,ref size))
            {
                // A fully enclosed target still gets a pointer in free space along
                // the same sight line. Its apparent size and point of aim stay fixed.
                DrawViewCue(bottom,Vector3.up,right,Shaft*size,Stroke(size),Travel*size,wave);
                return;
            }
            WriteGuide(bottom+Vector3.up*(Travel*size*wave),Vector3.up,right,Shaft*size,Stroke(size));
        }

        private void DrawViewCue(Vector3 point, Vector3 axis, Vector3 side, float length, float width, float travel, float wave)
        {
            var from = head.transform.position;
            // Test all depths on the sight line, including the off-screen direction cue.
            Vector3 delta = point-from;
            float distance = delta.magnitude;
            Vector3 wing = side*(length*(Wing/Shaft));
            NearbySurfaces(from+delta*.5f, distance*.5f+length+travel+width+.02f);
            for (int i=0;i<10;i++)
            {
                float scale = 1f-i*.1f;
                if (distance*scale < head.nearClipPlane+.045f) break;
                var p=from+delta*scale;
                var sweep=new Bounds(p,Vector3.zero);
                sweep.Encapsulate(p+axis*((length+travel)*scale));
                sweep.Encapsulate(p+(axis*(length*.4f+travel)+wing)*scale);
                sweep.Encapsulate(p+(axis*(length*.4f+travel)-wing)*scale);
                sweep.Expand(.016f+width*scale);
                if (!ClearGuide(sweep)) continue;
                WriteGuide(p+axis*(travel*wave*scale),axis,side,length*scale,width*scale);
                return;
            }
            guide.enabled=false;
        }

        private void WriteGuide(Vector3 tip,Vector3 axis,Vector3 side,float length,float width)
        {
            Vector3 shoulder=tip+axis*(length*.4f);
            Vector3 wing=side*(length*(Wing/Shaft));
            guide.startWidth=guide.endWidth=width;
            guide.SetPosition(0,tip+axis*length);
            guide.SetPosition(1,tip);
            guide.SetPosition(2,shoulder-wing);
            guide.SetPosition(3,tip);
            guide.SetPosition(4,shoulder+wing);
        }
    }
}

