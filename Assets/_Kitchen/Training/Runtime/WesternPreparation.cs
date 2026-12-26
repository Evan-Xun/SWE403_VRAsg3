using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Kitchen.Training
{
    public sealed partial class WesternKitchenTraining
    {
        private readonly GameObject[] scores = new GameObject[3];
        private readonly List<GameObject> hiddenSigns = new();
        private Transform injuredBoard;
        private Vector3 BoardSpot(bool meat) => room.TransformPoint(-4.106f,.902f,meat ? .49f : 1.352f);
        private Vector3 ScoopPoint => spatula.transform.TransformPoint(.109f,.042f,0);

        private void SetupPrep()
        {
            RegisterTool(WesternItem.RedBoard,rawZone.GetComponent<XRGrabInteractable>());
            RegisterTool(WesternItem.GreenBoard,boardGrab);
            RegisterTool(WesternItem.Pan,pan);
            RegisterTool(WesternItem.Spatula,spatula);
            RegisterTool(WesternItem.Seasoning,shaker);
            RegisterTool(WesternItem.Bowl,saladBowl.GetComponent<XRGrabInteractable>());
            var wood = new Color(.49f,.264f,.123f);
            var trim = new Color(.80f,.59f,.29f);
            var red = new Color(.85f,.075f,.06f);
            var green = new Color(.034f,.54f,.195f);
            GameObject Box(string name,float x,float y,float z,float w,float h,float d,Color color)
            {
                var part=Shape(transform,PrimitiveType.Cube,new Vector3(x,y,z),new Vector3(w,h,d),color);
                part.name=name;
                return part;
            }
            Box("Knife block",-4.408f,1.016f,.947f,.163f,.232f,.284f,wood);
            Box("Brass foot",-4.408f,.916f,.947f,.177f,.025f,.296f,trim);
            foreach(bool meat in new[]{true,false})
            {
                float z=meat?.49f:1.352f;
                var color=meat?red:green;
                float slot=meat?.877f:1.017f;
                Box("Knife socket",-4.408f,1.134f,slot,.076f,.005f,.026f,Navy);
                Box("Knife band",-4.325f,1.064f,slot,.005f,.036f,.108f,color);
                Box("Board stand",-4.545f,.908f,z,.145f,.016f,.50f,wood);
                foreach (int sign in new[]{-1,1})
                {
                    Box("Board slot",-4.545f+.035f*sign,.95f,z,.022f,.087f,.50f,wood);
                    Box("Board trim",-4.545f+.035f*sign,.994f,z,.022f,.006f,.50f,color);
                    Box("Prep guide",-4.106f,.901f,z+.239f*sign,.306f,.002f,.012f,color);
                }
            }
            // Replace the bilingual face only. The existing brass frames remain.
            foreach (var t in room.GetComponentsInChildren<Transform>())
            {
                if (t.name is not ("Raw Prep sign" or "Cook and Probe sign" or "Wash Station sign"
                    or "Salad Prep sign" or "Service Pass sign")) continue;
                var r=t.GetComponent<Renderer>();
                if (!r) continue;
                var p=r.bounds.center;
                var normal = t.name=="Raw Prep sign" ? room.right : -room.forward;
                var face=Box("Enamel",0,0,0,1.12f,.224f,.006f,Navy);
                face.transform.SetPositionAndRotation(p,Quaternion.LookRotation(-normal,room.up));
                var caption=Label("Station",Vector3.zero,.019f);
                caption.text=t.name.Replace(" sign","").ToUpperInvariant();
                caption.transform.SetPositionAndRotation(p+normal*.006f,face.transform.rotation);
                hiddenSigns.Add(t.gameObject);
                t.gameObject.SetActive(false);
            }
        }

        private void RestoreSigns()
        {
            foreach(var sign in hiddenSigns) if(sign) sign.SetActive(true);
            hiddenSigns.Clear();
        }

        private bool BoardReady(Transform board) => !board.GetComponent<XRGrabInteractable>().isSelected &&
            board.up.y>.92f && board.position.y-room.position.y>.7f;

        private void RestOnCounter(XRGrabInteractable item)
        {
            var t=item.transform;
            var p=room.InverseTransformPoint(t.position);
            var body=item.GetComponent<Rigidbody>();
            if (p.y < .79f || p.y>1.085f || !WesternDishRest.OnWorktop(p,.035f))
            {
                body.isKinematic=false;
                return;
            }
            float bottom = float.MaxValue;
            foreach (var m in item.GetComponentsInChildren<MeshRenderer>())
                if (m.enabled && !m.GetComponent<TextMesh>()) bottom=Mathf.Min(bottom,m.bounds.min.y);
            if (bottom==float.MaxValue) return;
            body.isKinematic=true;
            MoveGrab(item,t.position + Vector3.up*(room.position.y+.903f-bottom),t.rotation);
        }

        private void SetDownBoard(XRGrabInteractable grab)
        {
            var p=grab.transform.position;
            var spot=BoardSpot(grab.transform==rawZone);
            Vector3 local=room.InverseTransformPoint(p);
            // Only assist a nearby drop. Never recall a tool from the sink or floor.
            if (Near(p,spot,.32f)) p=spot;
            else if (local.y>.73f && local.y<1.18f &&
                ((Mathf.Abs(local.x)<1.36f && Mathf.Abs(local.z-.7f)<.42f) ||
                (local.x>-.09f && local.x<2.19f && Mathf.Abs(local.z-3.313f)<.2f)))
                p.y=room.position.y+.902f;
            else
            {
                grab.GetComponent<Rigidbody>().isKinematic=false;
                return;
            }
            MoveGrab(grab,p,room.rotation*Quaternion.Euler(0,270,0));
            grab.GetComponent<Rigidbody>().isKinematic=true;
        }

        private bool RejectWrongBoard(Food food, Vector3 point)
        {
            bool meat=food==chicken;
            if (round.IsUnsafe(food.Item)) return false;
            var wrong=meat?saladBoard:rawZone;
            if (BoardReady(wrong) && Near(point,wrong.position+room.up*.06f,.235f))
            {
                round.WrongBoard(food.Item);
                Drop(food,point);
                return true;
            }
            if (!meat && !round.MeatReady)
            {
                Notice("Score and season the chicken first.");
                Drop(food,point);
                return true;
            }
            return false;
        }

        private void ScoreChicken()
        {
            int i=round.MeatStrokes;
            round.ScoreMeat();
            if (i==round.MeatStrokes) return;
            if (!scores[i])
            {
                float x=(i-1)*.045f;
                var line=Shape(chicken.Transform,PrimitiveType.Sphere,new Vector3(x,i==1?.033f:.030f,0),
                    new Vector3(.009f,.007f,.065f),new Color(.59f,.22f,.16f));
                line.transform.localRotation=Quaternion.Euler(0,-17,0);
                scores[i]=line;
            }
            scores[i].SetActive(true);
            sound.PlayOneShot(cue);
        }

        private void PickedDish(SelectEnterEventArgs args)
        {
            if (!started || args.interactableObject is not XRGrabInteractable dish || !Available(dish)) return;
            if (!round.SaladCut) return;
            UseDish(dish);
            round.PickDish();
        }

        private void RinseTools()
        {
            foreach (var pair in tools)
            {
                var id=pair.Key;
                var item=pair.Value.Grab;
                if (!round.IsUnsafe(id)) continue;
                if (!TapOn || !item.isSelected || (id==WesternItem.Plate && (round.SaladPlated || round.ChickenPlated)) ||
                    !(Near(item.transform.position,Basin,.21f) || Near(item.transform.position,Outlet,.15f)))
                {
                    rinsing[id]=0;
                    continue;
                }
                rinsing.TryGetValue(id,out float time);
                rinsing[id]=time+Time.deltaTime;
                if (rinsing[id]>=.55f && round.Rinse(id)) rinsing[id]=0;
            }
        }

        private void TrackScoop()
        {
            if (chicken.Where==Location.OnSpatula)
            {
                var dish=NearestDish(ScoopPoint,.212f);
                if (dish && round.Scoop())
                {
                    UseDish(dish);
                    PlateFood(chicken);
                }
                else if (!spatula.isSelected) UnloadSpatula();
                return;
            }
            if (round.Step==WesternStep.Scoop && !round.IsUnsafe(WesternItem.Spatula) && spatula.isSelected &&
                chicken.Where==Location.Pan && Near(ScoopPoint,chicken.Transform.position,.13f))
                Pin(chicken,Location.OnSpatula,ScoopPoint,spatula.transform.rotation);
        }

        private void UnloadSpatula()
        {
            var dish=NearestDish(ScoopPoint,.245f);
            if (dish && round.Scoop()) { UseDish(dish); PlateFood(chicken); }
            else Pin(chicken,Location.Pan,PanFoodPoint,room.rotation);
        }
    }
}
