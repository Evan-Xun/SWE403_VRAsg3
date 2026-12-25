using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Transformers;

namespace Kitchen.Training
{
    public sealed partial class BakingTraining
    {
        private Mesh cutterMesh, pastryMesh;
        private MeshFilter pastry;
        private Material yellow;
        private BoxCollider boardSurface;
        private readonly List<Vector2[]> holes=new();
        private readonly List<Vector2> stamps=new();
        private Transform nextStamp;
        private int falling=-1;
        private float flightTime;
        private Vector3 dropStart;
        private Quaternion dropRotation;


        private void ShapeCookies()
        {
            var board=rolledDough.transform.parent.Find("Maple rolling board");
            boardSurface=board.GetComponent<BoxCollider>();
            if (!boardSurface)
            {
                var bounds=board.GetComponent<MeshFilter>().sharedMesh.bounds;
                boardSurface=board.gameObject.AddComponent<BoxCollider>();
                boardSurface.center=bounds.center;
                boardSurface.size=bounds.size;
            }

            var steel=cutter.transform.Find("Star Cookie Cutter");
            cutterMesh=StarPastry.Cutter();
            steel.GetComponent<MeshFilter>().sharedMesh=cutterMesh;
            steel.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
            float inverse=1f/cutter.transform.lossyScale.x;
            steel.localScale=Vector3.one*inverse;
            var hit=cutter.GetComponent<BoxCollider>();
            hit.center=Vector3.up*(StarPastry.RimHeight*.5f*inverse);
            hit.size=new Vector3(.144f,StarPastry.RimHeight,.142f)*inverse;
            cutter.throwOnDetach=false;
            cutter.GetComponent<Rigidbody>().collisionDetectionMode=CollisionDetectionMode.ContinuousSpeculative;
            var grip=new GameObject("Star handle grip").transform;
            grip.SetParent(cutter.transform,false);
            grip.localPosition=new Vector3(0,.053f,-.182f)*inverse;
            cutter.useDynamicAttach=false;
            cutter.matchAttachPosition=false;
            cutter.attachEaseInTime=.11f;
            var handle=Visual(cutter.transform,"Walnut grip",PrimitiveType.Capsule,
                new Vector3(0,.053f,-.161f)*inverse,new Vector3(.035f,.075f,.035f)*inverse,new Color(.36f,.143f,.052f));
            handle.transform.localRotation=Quaternion.Euler(90,0,0);
            Visual(cutter.transform,"Brass neck",PrimitiveType.Cube,
                new Vector3(0,.044f,-.067f)*inverse,new Vector3(.021f,.018f,.078f)*inverse,new Color(.87f,.55f,.17f));
            // Re-register both shapes with XRI, including on already active prefabs.
            cutter.enabled=false;
            if (!cutter.colliders.Contains(hit)) cutter.colliders.Add(hit);
            var handleHit=cutter.gameObject.AddComponent<BoxCollider>();
            handleHit.center=handle.transform.localPosition;
            handleHit.size=new Vector3(.046f,.045f,.154f)*inverse;
            if (!cutter.colliders.Contains(handleHit)) cutter.colliders.Add(handleHit);
            cutter.enabled=true;
            cutter.attachTransform=grip;

            star=StarPastry.Biscuit();
            yellow=new Material(rawCookie) {name="Butter yellow dough"};
            yellow.SetColor("_BaseColor",new Color(1f,.72f,.12f));
            yellow.SetColor("_Color",new Color(1f,.72f,.12f));
            foreach (var cookie in cookies.Append(cutPreview))
            {
                var root=cookie.transform;
                var sample=root.Find("Cookie");
                sample.GetComponent<MeshFilter>().sharedMesh=star;
                sample.GetComponent<Renderer>().sharedMaterial=yellow;
                sample.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
                sample.localScale=Vector3.one/root.lossyScale.x;
                if(cookie==cutPreview) root.SetLocalPositionAndRotation(Vector3.up*(.001f*inverse),Quaternion.identity);
                else
                {
                    var slot=slots[System.Array.IndexOf(cookies,cookie)];
                    root.SetPositionAndRotation(slot.position,slot.rotation);
                }
                foreach(Transform child in root)
                    if(child.name=="Press mark") child.gameObject.SetActive(false);
            }

            pastry=new GameObject("Rolled pastry with cutouts").AddComponent<MeshFilter>();
            pastry.transform.SetParent(rolledDough.transform.parent,false);
            pastry.transform.SetPositionAndRotation(rolledDough.transform.position,rolledDough.transform.rotation);
            var p=pastry.transform.position;
            p.y=boardSurface.bounds.max.y+.0007f;
            pastry.transform.position=p;
            pastryMesh=new Mesh { name="Pastry sheet" };
            pastry.sharedMesh=pastryMesh;
            pastry.gameObject.AddComponent<MeshRenderer>().sharedMaterial=rawCookie;
            pastry.gameObject.SetActive(false);
            nextStamp=new GameObject("Free dough").transform;
            nextStamp.SetParent(pastry.transform,false);

            // Keep XRI's normal hand tracking first and apply the stop last.
            var hand=cutter.GetComponent<XRGeneralGrabTransformer>();
            if (!hand) hand=cutter.gameObject.AddComponent<XRGeneralGrabTransformer>();
            if (cutter.singleGrabTransformersCount==0) cutter.AddSingleGrabTransformer(hand);
            var stop=cutter.gameObject.AddComponent<PastrySurfaceStop>();
            stop.kitchen=this;
            cutter.AddSingleGrabTransformer(stop);
        }

        // Keep the cutouts visible once the rolling pin and mixing bowl are
        // released. Never move a prop the player is still holding.
        private void ClearStampArea()
        {
            if (!bowl.isSelected && !bowlDocked && OverBoard(bowl.transform.position))
            {
                bowlDocked=true;
                SetDocked(bowl,bowlSeat,true);
            }
            if (!Rolled || pin.isSelected) return;
            var p=pastry.transform.InverseTransformPoint(pin.transform.position);
            if (Mathf.Abs(p.x)>.52f || Mathf.Abs(p.z)>.325f || p.y<-.08f || p.y>.32f) return;
            var rest=pastry.transform.TransformPoint(0,.047f,.445f);
            rest.y=boardSurface.bounds.min.y+pin.GetComponent<BoxCollider>().size.y*.5f+.006f;
            var body=pin.GetComponent<Rigidbody>();
            body.isKinematic=false;
            body.useGravity=true;
            body.linearVelocity=Vector3.zero;
            body.angularVelocity=Vector3.zero;
            pin.transform.SetPositionAndRotation(rest,pastry.transform.rotation);
        }

        private void FreshPastry()
        {
            holes.Clear();
            stamps.Clear();
            falling=-1;
            cutLoaded=false;
            cutPreview.SetActive(false);
            rolledDough.GetComponent<Renderer>().enabled=false;
            pastry.gameObject.SetActive(false);
            StarPastry.Sheet(pastryMesh,holes);
            nextStamp.localPosition=Vector3.up*StarPastry.Thickness;
        }

        private bool FreeSpot(Vector2 point)
        {
            const float limit=StarPastry.SheetRadius-.078f;
            if(point.sqrMagnitude>limit*limit) return false;
            foreach(var stamp in stamps)
                if((stamp-point).sqrMagnitude<.144f*.144f) return false;
            return true;
        }

        private void SuggestSpot()
        {
            // The arrow suggests fresh dough, but users can cut anywhere that fits.
            for(int i=0;i<=12;i++)
            {
                float a=i*Mathf.PI/6f;
                var p=i==12 ? Vector2.zero : new Vector2(Mathf.Sin(a),Mathf.Cos(a))*.166f;
                if(!FreeSpot(p)) continue;
                nextStamp.localPosition=new Vector3(p.x,StarPastry.Thickness,p.y);
                return;
            }
        }

        internal void AlignHandle(ref Pose pose)
        {
            if (!head || !cutter.isSelected) return;
            var palm=cutter.firstInteractorSelecting.GetAttachTransform(cutter).position;
            var away=Vector3.ProjectOnPlane(palm-head.transform.position,Vector3.up);
            if (away.sqrMagnitude<.015f) away=Vector3.ProjectOnPlane(head.transform.forward,Vector3.up);
            if (away.sqrMagnitude<.001f) away=Vector3.forward;
            pose.rotation=Quaternion.LookRotation(away,Vector3.up);
            pose.position=palm-pose.rotation*Vector3.Scale(cutter.attachTransform.localPosition,cutter.transform.lossyScale);
        }

        internal void StopCutter(ref Pose pose)
        {
            var board=boardSurface.bounds;
            var p=pose.position;
            if(p.x>board.min.x-.055f && p.x<board.max.x+.055f &&
                p.z>board.min.z-.055f && p.z<board.max.z+.055f && p.y<board.max.y+.22f)
            {
                var relative=pastry.transform.InverseTransformPoint(p);
                float bottom=board.max.y+.001f;
                float reach=StarPastry.SheetRadius+StarPastry.Radius/pastry.transform.localScale.x;
                if (pastry.gameObject.activeSelf && relative.x*relative.x+relative.z*relative.z<reach*reach)
                {
                    if (!Rolled) bottom=pastry.GetComponent<Renderer>().bounds.max.y;
                    else if (cutLoaded && stamps.Count>0 &&
                        Vector2.Distance(stamps[stamps.Count-1],new Vector2(relative.x,relative.z))>.012f)
                        bottom+=StarPastry.Thickness;
                    else if(!cutLoaded && !FreeSpot(new Vector2(relative.x,relative.z))) bottom+=StarPastry.Thickness;
                }
                pose.position.y=Mathf.Max(p.y,bottom);
                pose.rotation=Quaternion.Euler(0,pose.rotation.eulerAngles.y,0);
            }
            var local=tray.transform.InverseTransformPoint(p);
            if(Mathf.Abs(local.x)<.38f && Mathf.Abs(local.z)<.29f && local.y<.32f)
            {
                local.y=Mathf.Max(local.y,.076f);
                pose.position=tray.transform.TransformPoint(local);
                pose.rotation=tray.transform.rotation*Quaternion.Euler(0,(Quaternion.Inverse(tray.transform.rotation)*pose.rotation).eulerAngles.y,0);
            }
        }

        private void Stamp()
        {
            var frame=pastry.transform;
            var tool=cutter.transform;
            var local=frame.InverseTransformPoint(tool.position);
            var centre=new Vector2(local.x,local.z);
            if(local.y>StarPastry.Thickness+.002f || local.y<-.04f || !FreeSpot(centre)) return;
            float yaw=(Quaternion.Inverse(frame.rotation)*tool.rotation).eulerAngles.y;
            // Seat the lower edge on the wood, leaving a raised, readable rim.
            tool.SetPositionAndRotation(frame.TransformPoint(local.x,.0005f,local.z),frame.rotation*Quaternion.Euler(0,yaw,0));
            stamps.Add(centre);
            holes.Add(StarPastry.Outline(StarPastry.Radius+.005f,centre,yaw));
            StarPastry.Sheet(pastryMesh,holes);
            cutLoaded=true;
            cutPreview.SetActive(true);
            SuggestSpot();
            PlayTone();
            Notice("Lift the filled star over the tray.");
            Debug.Log("[Bakery] Star cut "+stamps.Count);
        }

        private void Unmould()
        {
            var local=tray.transform.InverseTransformPoint(cutter.transform.position);
            if(Mathf.Abs(local.x)>.315f || Mathf.Abs(local.z)>.23f || local.y<.006f || local.y>.30f) return;
            int nearest=-1;
            float best=float.MaxValue;
            for(int i=0;i<slots.Length;i++)
            {
                if(cookies[i].activeSelf) continue;
                float d=(slots[i].position-cutter.transform.position).sqrMagnitude;
                if(d<best) { best=d; nearest=i; }
            }
            if(nearest<0) return;
            falling=nearest;
            var piece=cookies[nearest].transform;
            dropStart=tray.transform.InverseTransformPoint(cutPreview.transform.position);
            dropRotation=Quaternion.Inverse(tray.transform.rotation)*cutPreview.transform.rotation;
            flightTime=0;
            cutLoaded=false;
            cutPreview.SetActive(false);
            piece.gameObject.SetActive(true);
            DropStar(0);
        }

        private void DropStar(float delta)
        {
            int i=falling;
            if(i<0) return;
            flightTime+=delta;
            float t=Mathf.Clamp01(flightTime/.22f);
            var target=tray.transform.InverseTransformPoint(slots[i].position);
            var point=Vector3.Lerp(dropStart,target,Mathf.SmoothStep(0,1,t));
            point.y=Mathf.Lerp(dropStart.y,target.y,t*t);
            cookies[i].transform.SetPositionAndRotation(tray.transform.TransformPoint(point),
                Quaternion.Slerp(tray.transform.rotation*dropRotation,slots[i].rotation,t));
            if(t<1f) return;
            falling=-1;
            portions++;
            PlayTone();
            Debug.Log("[Bakery] Star released to tray "+portions);
            if(portions==slots.Length) Transition(BakingStage.LoadOven);
            else Notice("Star released. Cut fresh dough.");
        }
    }
}
