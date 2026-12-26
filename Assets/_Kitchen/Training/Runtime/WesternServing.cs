using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Kitchen.Training
{
    public sealed partial class WesternKitchenTraining
    {
        private WesternTabletop tabletop;
        private readonly Dictionary<XRGrabInteractable, Pose> dishHomes = new();
        private XRGrabInteractable pourPlate;
        private Transform PourTarget => pourPlate ? pourPlate.transform : saladBowl;
        private Vector3 RawPoint => rawZone.TransformPoint(0,.068f,0);
        private Vector3 PassPoint => passZone.TransformPoint(0,.009f,0);

        private bool IsTrayOnCounter()
        {
            var p=room.InverseTransformPoint(passZone.position);
            return passZone.up.y>.94f && p.y>.88f && p.y<.96f && WesternDishRest.OnWorktop(p,.11f);
        }

        private bool Available(XRGrabInteractable dish)
        {
            if (!dish || !dish.isActiveAndEnabled || !dish.GetComponent<WesternDishRest>().Top() || dish.transform.up.y < .84f ||
                room.InverseTransformPoint(dish.transform.position).y < .2f) return false;
            // Once food or a contamination event has identified the dish, never switch it silently.
            return dish == tools[WesternItem.Plate].Grab || (!round.ChickenPlated && !round.SaladPlated &&
                !round.IsUnsafe(WesternItem.Plate));
        }

        private XRGrabInteractable NearestDish(Vector3 point, float range)
        {
            XRGrabInteractable best = null;
            foreach (var dish in tabletop.Plates)
            {
                if (!Available(dish)) continue;
                var delta = point - dish.transform.position;
                if (delta.y < -.065f || delta.magnitude >= range) continue;
                best = dish;
                range = delta.magnitude;
            }
            return best;
        }

        private void UseDish(XRGrabInteractable dish)
        {
            const WesternItem id = WesternItem.Plate;
            if (tools[id].Grab == dish) return;
            toolUnbind[id]();
            tools.Remove(id);
            RegisterTool(id, dish, false);
            tools[id].Home = dishHomes[dish].position;
            tools[id].Rotation = dishHomes[dish].rotation;
        }

        private void PlateFood(Food food)
        {
            food.Transform.localScale = Vector3.one * (food == salad ? .63f : .85f);
            Pin(food, Location.Plate, food.Transform.position, food.Transform.rotation);
            FollowDish(food);
        }

        private void FollowDish(Food food)
        {
            Transform dish = tools[WesternItem.Plate].Grab.transform;
            bool meat = food == chicken;
            SetFoodPosition(food, dish.TransformPoint(meat ? -.056f : .061f, meat ? .036f : .025f, 0),
                meat ? dish.rotation * Quaternion.Euler(0,90,0) : dish.rotation);
        }

        private bool PlaceLeavesByHand(Vector3 point)
        {
            var dish = NearestDish(point, .245f);
            bool bowl = saladBowl.up.y > .84f && Near(point, BowlPoint, .24f) &&
                (!dish || (point-BowlPoint).sqrMagnitude < (point-dish.transform.position).sqrMagnitude);
            if (!bowl && !dish) return false;
            return FinishLeaves(bowl ? null : dish);
        }

        private bool FinishLeaves(XRGrabInteractable dish)
        {
            if (dish ? !Available(dish) || !round.PutSaladOnPlate() : !round.PutSaladInBowl()) return false;
            lettuce.Gather();
            if (dish)
            {
                UseDish(dish);
                PlateFood(salad);
            }
            else
            {
                Pin(salad, Location.Prep, lettuce.HeapPoint(saladBowl), saladBowl.rotation);
                SetFoodSelectable(salad, false);
            }
            return true;
        }

        private bool FindPourTarget(out Vector3 edge)
        {
            pourPlate = null;
            bool found = WesternLettuce.PourEdge(saladBoard, saladBowl, out edge);
            float best = found ? (edge - BowlPoint).sqrMagnitude : float.MaxValue;
            foreach (var dish in tabletop.Plates)
            {
                if (!Available(dish) || !WesternLettuce.PourEdge(saladBoard,dish.transform,out var lip,.015f)) continue;
                float distance = (lip-dish.transform.position).sqrMagnitude;
                if (distance >= best) continue;
                edge = lip;
                best = distance;
                pourPlate = dish;
                found = true;
            }
            return found;
        }
    }
}
