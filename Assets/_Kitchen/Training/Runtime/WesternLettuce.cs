using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Kitchen.Training
{
    // The imported meshes share the original head's origin. The root stays a single
    // food item for hand selection, knife/blood contact, waste, scoring and tongs.
    internal sealed class WesternLettuce
    {
        private readonly Transform root;
        private readonly BoxCollider hit;
        private readonly Transform[][] stages = {
            new Transform[1], new Transform[2], new Transform[4], new Transform[16] };
        private readonly Vector3[] start = new Vector3[16];
        private readonly Quaternion[] spin = new Quaternion[16];
        private readonly Vector3[] finish = new Vector3[16];
        private readonly Quaternion[] turn = new Quaternion[16];
        private readonly Vector3[] biteScale = new Vector3[16];
        private readonly float[] thickness = new float[16];
        private readonly Vector3[] centers = new Vector3[16];
        private int stage;
        private float splitTime;
        private Vector3 lip, origin;
        private Quaternion boardRotation;
        private float pourTime;
        private bool inBowl;
        internal bool Pouring { get; private set; }
        internal float HalfHeight => hit.size.y * .5f;
        internal Vector3 BoardPoint(Transform board) => board.TransformPoint(0f, .032f + HalfHeight, 0f);
        internal Vector3 HeapPoint(Transform bowl) => bowl.TransformPoint(0f, .038f, 0f);

        internal WesternLettuce(GameObject food)
        {
            root = food.transform;
            hit = food.GetComponent<BoxCollider>();
            var asset = Object.Instantiate(Resources.Load<GameObject>("WesternLettuce/Iceberg"), root, false);
            foreach (var mesh in asset.GetComponentsInChildren<MeshFilter>(true))
            {
                string id = mesh.name;
                int level = id == "Head" ? 0 : id.StartsWith("Half") ? 1 : id.StartsWith("Quarter") ? 2 : 3;
                int index = level == 0 ? 0 : int.Parse(id.Substring(level == 2 ? 7 : 4));
                stages[level][index] = mesh.transform;
                if (level == 3)
                {
                    centers[index] = mesh.sharedMesh.bounds.center;
                    thickness[index] = mesh.sharedMesh.bounds.extents.y;
                }
            }
            Reset();
        }

        internal void Reset()
        {
            Pouring = inBowl = false;
            stage = 0;
            splitTime = 1f;
            foreach (var group in stages)
                foreach (var piece in group)
                    piece.gameObject.SetActive(group == stages[0]);
            stages[0][0].localPosition = Vector3.down * .067f;
            hit.size = new Vector3(.168f, .134f, .168f);
        }

        internal void Slice(int count)
        {
            if (count != stage+1 || count > 3) return;
            foreach (var old in stages[stage]) old.gameObject.SetActive(false);
            float priorHeight = HalfHeight;
            stage = count;
            splitTime = 0f;
            hit.size = stage == 1 ? new Vector3(.235f,.132f,.17f)
                : stage == 2 ? new Vector3(.226f,.132f,.221f) : new Vector3(.26f,.056f,.227f);
            for (int i=0; i<stages[stage].Length; i++)
            {
                Transform t = stages[stage][i];
                t.gameObject.SetActive(true);
                var previous = stages[stage-1][stage == 3 ? i/4 : i/2];
                start[i] = previous.localPosition + Vector3.up * (priorHeight-HalfHeight);
                spin[i] = previous.localRotation;
                t.localScale = Vector3.one;
                if (stage == 3)
                {
                    // Break each quarter into four smaller pieces. Keep the scatter
                    // repeatable, within the board, and independent of frame rate.
                    Scatter(i);
                }
                else
                {
                    var c = t.GetComponent<MeshFilter>().sharedMesh.bounds.center;
                    float x = Mathf.Sign(c.x), z = Mathf.Sign(c.z);
                    float tilt = stage == 1 ? 20f : 14f;
                    turn[i] = Quaternion.Euler(stage == 1 ? 0f : z*tilt,0,-x*tilt);
                    finish[i] = new Vector3(x*.011f, -HalfHeight + .0067f,
                        stage == 1 ? 0 : z*.01f);
                }
            }
            AnimateCut(0);
        }

        private void Scatter(int i)
        {
            // Spread on two offset rings, leaving space to grip the board.
            int row = i % 4;
            bool inner = row == 1;
            float angle = (i/4)*Mathf.PI*.5f + (inner ? .72f : row == 0 ? .12f : row==2 ? .62f : 1.14f);
            float height = .28f+.13f*Mathf.Abs(Mathf.Sin(i*2.1f));
            var center = new Vector3(
                Mathf.Sin(angle)*(inner ? .039f : .099f)+.005f*Mathf.Cos(i*11),
                -HalfHeight + thickness[i]*height,
                Mathf.Cos(angle)*(inner ? .033f : .084f)+.005f*Mathf.Sin(i*17));
            SetBite(i,center,137.5f*i+20f,.92f,height);
        }

        private void SetBite(int i, Vector3 center, float yaw, float width, float height)
        {
            turn[i] = Quaternion.Euler(0,yaw,0);
            var scale = new Vector3(width,height,width);
            biteScale[i] = scale;
            stages[3][i].localScale = scale;
            finish[i] = center - turn[i]*Vector3.Scale(centers[i],scale);
        }

        internal void AnimateCut(float dt)
        {
            if (splitTime >= 1f || Pouring || inBowl) return;
            splitTime = Mathf.Min(1f,splitTime+dt/.21f);
            float t = 1f - (1f-splitTime)*(1f-splitTime);
            for (int i=0; i<stages[stage].Length; i++)
            {
                var item = stages[stage][i];
                if(stage==3) item.localScale=Vector3.Lerp(Vector3.one,biteScale[i],t);
                item.SetLocalPositionAndRotation(Vector3.Lerp(start[i],finish[i],t) +
                    Vector3.up*(.007f*Mathf.Sin(Mathf.PI*splitTime)),Quaternion.Slerp(spin[i],turn[i],t));
            }
        }

        // The board is 45 x 30 cm. Project gravity into its plane, intersect the
        // bottom edge and test that edge against the 29 cm bowl, not the player's wrist.
        internal static bool PourEdge(Transform board, Transform bowl, out Vector3 edge, float rim = .052f)
        {
            edge = default;
            float upright = Vector3.Dot(board.up,Vector3.up);
            if (upright > .88295f || upright < -.16f || Vector3.Dot(bowl.up,Vector3.up)<.84f) return false;
            Vector3 down = board.InverseTransformDirection(Vector3.down);
            down.y=0;
            float divisor = Mathf.Max(Mathf.Abs(down.x)/.225f,Mathf.Abs(down.z)/.15f);
            edge = board.TransformPoint(down/divisor + Vector3.up*.032f);
            Vector3 delta = edge-bowl.TransformPoint(0,rim,0);
            if (delta.y<-.045f || delta.y>.39f || Vector3.ProjectOnPlane(delta, Vector3.up).sqrMagnitude>.215f*.215f)
                return false;
            // A player can center the board over the rim and tilt either way.
            Vector3 toBowl = Vector3.ProjectOnPlane(bowl.position-board.position, Vector3.up);
            return toBowl.sqrMagnitude<.12f*.12f || Vector3.Dot(toBowl.normalized,
                Vector3.ProjectOnPlane(board.up,Vector3.up).normalized)>.1f;
        }

        internal void Gather()
        {
            // Use the same compact pile for a hand transfer and for the end of a slide.
            if (!Pouring) BeginPour(root.position);
            EndPour(true);
        }

        internal void BeginPour(Vector3 edge)
        {
            if (stage!=3 || inBowl || Pouring) return;
            Pouring = true;
            pourTime = 0f;
            lip = edge;
            origin = root.position;
            boardRotation = root.rotation;
            for (int i=0;i<16;i++)
            {
                var t = stages[3][i];
                start[i] = t.TransformPoint(centers[i]);
                spin[i] = t.rotation;
                float a=i*2.39996f;
                float r=.02f*Mathf.Sqrt(i+.45f);
                SetBite(i,new Vector3(Mathf.Cos(a)*r,.012f-i*.0015f,Mathf.Sin(a)*r),i*137.5f,.89f,.33f);
            }
        }

        internal bool AnimatePour(float dt, Transform bowl, bool plate = false)
        {
            pourTime += dt;
            for (int i=0;i<16;i++)
            {
                Transform piece=stages[3][i];
                float t=Mathf.Clamp01((pourTime-((i*7)%16)*.013f)/.53f);
                Vector3 offset=finish[i]+turn[i]*Vector3.Scale(centers[i],piece.localScale);
                Vector3 target=plate ? bowl.TransformPoint(new Vector3(.061f,.025f,0)+offset*.63f)
                    : HeapPoint(bowl)+bowl.rotation*offset;
                Vector3 slide=lip+boardRotation*Vector3.up*.021f;
                Vector3 p;
                if(t<.48f)
                {
                    float f=t/.48f;
                    p=Vector3.Lerp(start[i],slide,f*f);
                }
                else
                {
                    float f=(t-.48f)/.52f;
                    p=Vector3.Lerp(slide,target,f) + Vector3.up*((.044f+Mathf.Max(0,slide.y-target.y))*f*(1f-f));
                }
                var q=Quaternion.Slerp(spin[i],bowl.rotation*turn[i],Mathf.SmoothStep(0,1,t))
                    * Quaternion.Euler(Mathf.Sin(t*Mathf.PI)*(i%2==0?55:-55),0,0);
                piece.SetPositionAndRotation(p-q*Vector3.Scale(centers[i],piece.localScale),q);
            }
            return pourTime >= .73f;
        }

        internal void EndPour(bool success)
        {
            Pouring=false;
            inBowl=success;
            splitTime=1f;
            hit.size=success?new Vector3(.204f,.059f,.204f):new Vector3(.26f,.056f,.227f);
            for(int i=0;i<16;i++)
            {
                if(!success) Scatter(i);
                stages[3][i].SetLocalPositionAndRotation(finish[i],turn[i]);
            }
        }

        internal Vector3 PourCenter(Transform bowl) => Vector3.Lerp(origin,HeapPoint(bowl),Mathf.Clamp01(pourTime/.73f));
    }

    public sealed partial class WesternKitchenTraining
    {
        private WesternLettuce lettuce;
        private XRGrabInteractable boardGrab;
        private AudioClip chop;
        private float tiltTime, spillTime;

        private void FollowLettuce()
        {
            lettuce.AnimateCut(Time.deltaTime);
            PositionLeaves();
        }

        private void PositionLeaves()
        {
            if (salad.Where!=Location.Prep || salad.Grab.isSelected) return;
            if (round.SaladInBowl)
                SetFoodPosition(salad,lettuce.HeapPoint(saladBowl),saladBowl.rotation);
            else if (!lettuce.Pouring)
                SetFoodPosition(salad,lettuce.BoardPoint(saladBoard),saladBoard.rotation);
        }

        private void TrackPour()
        {
            if (lettuce.Pouring)
            {
                SetFoodPosition(salad,lettuce.PourCenter(PourTarget),saladBoard.rotation);
                bool blocked = round.IsUnsafe(WesternItem.Salad) || round.FirstAid!=WesternFirstAid.None
                    || round.Recovery!=WesternRecovery.None || salad.Where!=Location.Prep;
                if (!blocked && !lettuce.AnimatePour(Time.deltaTime,PourTarget,pourPlate != null)) return;
                if (blocked || !FinishLeaves(pourPlate))
                {
                    lettuce.EndPour(false);
                    PositionLeaves();
                    if (salad.Where == Location.Prep) SetFoodSelectable(salad,true);
                }
                pourPlate = null;
                if (!boardGrab.isSelected) SetDownBoard(boardGrab);
                return;
            }
            if (boardGrab.isSelected && salad.Where==Location.Prep && !round.SaladInBowl &&
                !salad.Grab.isSelected && saladBoard.up.y < .30f && !Near(saladBoard.position,BowlPoint,.42f) &&
                !NearestDish(saladBoard.position,.46f))
            {
                // Do not glue food to an overturned board. A spill uses the same
                // dropped-food rules as a hand release, including the fridge reset.
                spillTime += Time.deltaTime;
                if (spillTime >= .4f)
                {
                    spillTime=0;
                    Vector3 downhill = Vector3.ProjectOnPlane(Vector3.down,saladBoard.up).normalized;
                    Drop(salad,salad.Transform.position + downhill*.13f);
                    salad.Body.linearVelocity = downhill*.44f;
                }
            }
            else spillTime=0;
            if (round.Step!=WesternStep.Bowl || !boardGrab.isSelected || salad.Where!=Location.Prep ||
                round.UnsafeFood || round.FirstAid!=WesternFirstAid.None || round.Recovery!=WesternRecovery.None ||
                salad.Grab.isSelected || !FindPourTarget(out var edge))
            {
                tiltTime=0;
                return;
            }
            tiltTime+=Time.deltaTime;
            if (tiltTime<.09f) return;
            tiltTime=0;
            lettuce.BeginPour(edge);
            if (lettuce.Pouring) SetFoodSelectable(salad,false);
        }

        private void ConfirmCut()
        {
            int before=round.VegetableStrokes;
            round.CutVegetables();
            if(round.VegetableStrokes==before)return;
            lettuce.Slice(round.VegetableStrokes);
            FollowLettuce();
            // Only lock the leaves during the slide, never while waiting for a choice.
            if (round.SaladCut) SetFoodSelectable(salad,true);
            if (!chop)
            {
                const int rate=22050;
                var data=new float[3308];
                var random=new System.Random(314);
                for(int i=0;i<data.Length;i++)
                {
                    float t=i/(float)rate;
                    float rustle=(float)(random.NextDouble()*2-1)*Mathf.Exp(-32*t);
                    float wood=Mathf.Sin(2*Mathf.PI*240*t)*Mathf.Exp(-65*t);
                    data[i]=.62f*rustle+.34f*wood;
                }
                chop=AudioClip.Create("Lettuce slice",data.Length,1,rate,false);
                chop.SetData(data,0);
            }
            sound.PlayOneShot(chop,2.8f);
            if(knife.firstInteractorSelecting is XRBaseInputInteractor controller)
                controller.SendHapticImpulse(.32f,.055f);
        }
    }
}
