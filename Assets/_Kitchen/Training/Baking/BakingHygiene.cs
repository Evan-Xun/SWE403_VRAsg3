using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Kitchen.Training
{
    public sealed partial class BakingTraining
    {
        private enum WashStep { Rinse, CleanTool }
        private WashStep wash;
        private int eggHand, wetMask, wetPlugHand;
        private bool IsWetHand(int hand) => (hand==0 || hand==1) && (wetMask & (1 << hand)) != 0;
        private bool washed, powerPassed;
        private const float EggRinseSeconds = .65f;
        private float eggRinse, wipe;
        private readonly Transform[] residue = new Transform[2], drops = new Transform[2];
        private Vector3 lastGap;
        private bool rubbing;
        private XRGrabInteractable dirtyTool;
        private XRGrabInteractable[] touchTargets;
        private Transform stain;
        private bool ReplaceButter => dirtyTool==pat || dirtyTool==block;
        private bool HandLesson => stage == BakingStage.HandWash || stage == BakingStage.DryHands ||
            stage == BakingStage.WetQuiz || stage == BakingStage.Connect || stage == BakingStage.Unplug;
        private static string HandLabel(int hand) => hand == 0 ? "LEFT" : "RIGHT";
        private bool MayDry => washed && wetMask != 0 &&
            (stage == BakingStage.Connect || stage == BakingStage.DryHands || stage == BakingStage.Ingredients);
        private static Transform Child(Transform parent, string label, Vector3 position)
        {
            var part = new GameObject(label).transform;
            part.SetParent(parent, false);
            part.localPosition = position;
            return part;
        }

        // One sheet in the slot and up to one in each hand. Keep a spare
        // for the used sheet if it has been placed beside the sink.
        private readonly XRGrabInteractable[] towels = new XRGrabInteractable[4];
        private XRGrabInteractable fresh, used;
        private float feed;
        private Transform dispenser;
        private static readonly Vector3 Slot = Vector3.up*.08634f;
        private bool HoldingPaper
        {
            get { foreach(var towel in towels) if(towel.isSelected) return true; return false; }
        }

        private void SetupTowels()
        {
            dispenser=Child(waterTarget.parent,"Paper towel dispenser",new Vector3(-.595f,.909f,-.164f));
            var prefab=Resources.Load<GameObject>("BakeryTissues");
            MeshFilter box=null, sheet=null;
            if(prefab)
                foreach(var part in prefab.GetComponentsInChildren<MeshFilter>(true))
                {
                    if(!part.sharedMesh) continue;
                    if(part.sharedMesh.name=="Dispenser" || part.sharedMesh.bounds.size.x>.20f) box=part;
                    else sheet=part;
                }
            if(box && sheet)
                Instantiate(box.gameObject,dispenser,false).transform.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
            else
            {
                Debug.LogWarning("[Bakery] Missing tissue model. Using the spare dispenser.");
                Bevel(dispenser,"Case",Vector3.up*.044f,.263f,.088f,.135f,new Color(.21f,.45f,.43f));
                Visual(dispenser,"Slit",PrimitiveType.Cube,Vector3.up*.089f,new Vector3(.168f,.003f,.026f),Color.black);
            }
            for(int i=0;i<towels.Length;i++)
            {
                var root=Child(dispenser,"BA_Paper towel "+(i+1),Slot);
                root.gameObject.SetActive(false);
                if(sheet)
                    Instantiate(sheet.gameObject,root,false).transform.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
                else
                    Visual(root,"Fold",PrimitiveType.Cube,Vector3.up*.045f,new Vector3(.155f,.09f,.004f),Color.white);
                var item=Tool(root.gameObject,Vector3.up*.046f,new Vector3(.16f,.093f,.04f),new Vector3(-.042f,.064f,0));
                PinTool(item);
                item.GetComponent<Rigidbody>().mass=.004f;
                towels[i]=item;
            }
            FeedSheet();
            feed=1;
            fresh.transform.localScale=Vector3.one;
        }

        private void FeedSheet()
        {
            foreach(var towel in towels)
            {
                if(towel.gameObject.activeSelf || towel.isSelected) continue;
                fresh=towel;
                PinTool(fresh);
                var t=fresh.transform;
                t.SetParent(dispenser,false);
                t.SetLocalPositionAndRotation(Slot,Quaternion.identity);
                t.localScale=new Vector3(1,.04f,1);
                feed=0;
                fresh.gameObject.SetActive(true);
                return;
            }
        }

        private void SetupWash()
        {
            SetupTowels();
            touchTargets = new[] { pat, block, knife, cup, cutter, pin, bowl, flour, sugar, tray };
            stain = Child(transform, "Raw egg transfer", Vector3.zero);
            for(int i=0;i<5;i++)
                Visual(stain,"Contamination",PrimitiveType.Sphere,new Vector3((i%3-1)*.017f,.007f*(i%2),i*.007f),
                    Vector3.one*(.024f-.002f*i),new Color(.74f,.18f,.85f));
            stain.gameObject.SetActive(false);
        }

        private static void PinTool(XRGrabInteractable item)
        {
            var body = item.GetComponent<Rigidbody>();
            body.useGravity = false;
            body.isKinematic = true;
        }

        private void SetupHandEffects()
        {
            var random = new System.Random(54);
            for (int i=0;i<2;i++)
            {
                Transform Group(string name) => Child(hands[i].transform,name,Vector3.zero);
                residue[i]=Group("Egg on hand");
                drops[i]=Group("Water beads");
                for(int k=0;k<6;k++)
                {
                    float Next() => (float)random.NextDouble();
                    var p = new Vector3((Next()-.5f)*.082f, .039f+Next()*.012f, Next()*.077f-.025f);
                    if(k<4) Visual(residue[i],"Yolk",PrimitiveType.Sphere,p,
                        new Vector3(.018f,.01f,.023f),new Color(1,.63f,.08f));
                    if(k<6) Visual(drops[i],"Droplet",PrimitiveType.Sphere,p,
                        new Vector3(.009f,.012f,.01f),new Color(.24f,.75f,1f));
                }
                residue[i].gameObject.SetActive(false);
                drops[i].gameObject.SetActive(false);
            }
        }

        private void ClearHandEffects()
        {
            foreach(var group in new[] {residue,drops})
                foreach(var effect in group)
                    if(effect) { effect.gameObject.SetActive(false); Destroy(effect.gameObject); }
        }

        private void BeginWash()
        {
            ReturnMitts();
            foreach(var stream in streams) stream.SetActive(false);
            wash=WashStep.Rinse;
            wetMask=0;
            eggRinse=0;
            residue[eggHand].localScale=Vector3.one;
            rubbing=false;
            residue[eggHand].gameObject.SetActive(true);
            Transition(BakingStage.HandWash);
        }

        private void TrackTransfer()
        {
            if(dirtyTool || !Tracked(eggHand)) return;
            foreach(var item in touchTargets)
            {
                if(!item || !item.gameObject.activeInHierarchy) continue;
                bool held=item.isSelected && hands[eggHand].IsSelecting(item);
                // The block is stationary until sliced. A bare touch can soil it too.
                Vector3 palm=hands[eggHand].transform.position;
                bool butterTouch=(item==block || item==pat) && item.TryGetComponent<BoxCollider>(out var food) &&
                    food.enabled && (food.ClosestPoint(palm)-palm).sqrMagnitude<=.035f*.035f;
                if(!held && !butterTouch) continue;
                dirtyTool=item;
                stain.SetParent(item.transform,false);
                stain.position=(item==block || item==pat) ? item.transform.position+Vector3.up*.029f :
                    hands[eggHand].transform.position+Vector3.up*.047f;
                stain.gameObject.SetActive(true);
                Error("egg-transfer",TrainingScoreItem.Habits,"Raw egg transferred. Put the marked item down and wash first.");
                break;
            }
        }

        private bool InFlow(int i) => tapOn && Tracked(i) && InWater(hands[i].transform.position);

        // Measure relative travel, so moving both hands together or walking cannot count as rubbing.
        private float RubDistance(bool close)
        {
            var gap=hands[0].transform.position-hands[1].transform.position;
            bool together=close && Tracked(0) && Tracked(1) && gap.sqrMagnitude<.225f*.225f;
            float move=together && rubbing ? Mathf.Min((gap-lastGap).magnitude,Time.deltaTime*1.2f) : 0;
            lastGap=gap;
            rubbing=together;
            return move;
        }

        private float toolRinse;
        private bool butterHeld;

        private void UpdateTransfer()
        {
            if(!dirtyTool) return;
            if(ReplaceButter)
            {
                if(dirtyTool.isSelected) butterHeld=true;
                else if(butterHeld && OverOpenBin(dirtyTool.transform.position)) CleanTransfer();
                return;
            }
            bool rinsing=dirtyTool.isSelected && tapOn &&
                (InWater(dirtyTool.transform.position) || InWater(stain.position));
            toolRinse=rinsing ? toolRinse+Time.deltaTime : 0;
            if(toolRinse<.65f) return;
            Release(dirtyTool);
            ToggleTap();
            CleanTransfer();
        }

        private void UpdateWash()
        {
            if(wash==WashStep.CleanTool) { UpdateTransfer(); return; }
            TrackTransfer();
            if(!tapOn) return;
            if(!InFlow(eggHand)) return;
            wetMask |= 1 << eggHand;

            // Only the hand that cracked the egg needs to enter the stream.
            eggRinse=Mathf.Min(EggRinseSeconds,eggRinse+Time.deltaTime);
            residue[eggHand].localScale=Vector3.one*(1f-eggRinse/EggRinseSeconds);
            if(eggRinse<EggRinseSeconds) return;
            residue[eggHand].gameObject.SetActive(false);
            Debug.Log("[Bakery] Egg rinsed from "+HandLabel(eggHand)+" hand");
            ToggleTap();
            if(dirtyTool)
            {
                wash=WashStep.CleanTool;
                toolRinse=0;
                butterHeld=false;
                if(dirtyTool==block) block.enabled=true;
            }
            else FinishWash();
            Notice("Egg rinsed off. Your hand is still wet.");
        }

        private void CleanTransfer()
        {
            if(stage!=BakingStage.HandWash || wash!=WashStep.CleanTool || !dirtyTool) return;
            if(dirtyTool.isSelected) { Notice("Release the marked item first."); return; }
            bool replace=ReplaceButter;
            stain.gameObject.SetActive(false);
            stain.SetParent(transform,false);
            if(dirtyTool==bowl) { bowlDocked=true; SetDocked(bowl,bowlSeat,true); }
            else if(dirtyTool==pat) { ResetProp(pat); pat.transform.position+=Vector3.up*.025f; }
            else if(dirtyTool==block) { block.enabled=false; Home(block); }
            else ResetProp(dirtyTool);
            dirtyTool=null;
            FinishWash();
            Notice(replace ? "Contaminated butter discarded. A fresh portion is ready." : "Marked item rinsed. Continue the recipe.");
        }

        private void FinishWash()
        {
            washed=true;
            Transition(ingredients==All ? BakingStage.Connect : BakingStage.Ingredients);
        }

        private bool OverOpenBin(Vector3 position)
        {
            Vector3 d=position-discardTarget.position;
            return LidOpen && d.x*d.x+d.z*d.z<.28f*.28f && d.y>-.11f && d.y<.58f;
        }

        private void UpdatePaper()
        {
            if(!fresh) FeedSheet();
            if(fresh && feed<1)
            {
                feed=Mathf.MoveTowards(feed,1,Time.deltaTime/.23f);
                fresh.transform.localScale=new Vector3(1,Mathf.SmoothStep(.04f,1,feed),1);
            }
            if(fresh && fresh.isSelected)
            {
                // Gripping without pulling must not spawn another tissue inside the hand.
                if(Vector3.Distance(fresh.transform.position,dispenser.TransformPoint(Slot))>.06f)
                {
                    fresh.transform.localScale=new Vector3(1,1.6f,1);
                    fresh=null;
                    FeedSheet();
                }
            }
            else if(fresh) Home(fresh);

            XRGrabInteractable wiping=null;
            foreach(var towel in towels)
            {
                if(towel==fresh || !towel.gameObject.activeSelf) continue;
                if(towel.isSelected)
                {
                    if(!used && MayDry && !wiping) wiping=towel;
                    continue;
                }
                if(towel==used)
                {
                    if(!OverOpenBin(towel.transform.position))
                    {
                        PinTool(towel);
                        towel.transform.SetParent(dispenser,false);
                        towel.transform.SetLocalPositionAndRotation(new Vector3(.035f,.02f,-.16f),Quaternion.Euler(90,12,0));
                        continue;
                    }
                    used=null;
                    wantOpen=false;
                    if(wetMask==0)
                    {
                        Transition(ingredients==All ? BakingStage.Connect : BakingStage.Ingredients);
                        Notice("Dry hands. Towel discarded.");
                    }
                    else Notice("Your hands got wet again. Take a fresh towel.");
                }
                towel.gameObject.SetActive(false);
            }
            if(!wiping)
            {
                rubbing=false;
                wipe=0;
                return;
            }
            if(stage!=BakingStage.DryHands) Transition(BakingStage.DryHands);
            wipe+=RubDistance(true);
            if(wipe<.32f) return;
            used=wiping;
            wetMask=0;
            used.transform.localScale=new Vector3(.65f,.81f,.89f);
            PlayTone();
        }

        private Transform TowelGuide()
        {
            if(used) return !LidOpen ? binHandle : used.isSelected ? discardTarget : used.transform;
            return !HoldingPaper && fresh ? fresh.transform : null;
        }

        private void UpdateHygiene()
        {
            if(stage==BakingStage.HandWash) UpdateWash();
            if(washed && (stage==BakingStage.Ingredients || stage==BakingStage.Connect || stage==BakingStage.DryHands))
            {
                for(int i=0;i<2;i++)
                    if(InFlow(i) && (wetMask & (1<<i))==0)
                    {
                        wetMask|=1<<i;
                    }
            }
            UpdatePaper();
            for(int i=0;i<2;i++)
            {
                bool show=!powerPassed && IsWetHand(i);
                if(drops[i].gameObject.activeSelf!=show) drops[i].gameObject.SetActive(show);
                if(show) drops[i].localPosition=Vector3.down*(.006f*(1+Mathf.Sin(Time.time*5f)));
            }
        }

        private void Home(XRGrabInteractable item)
        {
            if(item.isSelected) return;
            var pose=origins[item];
            PinTool(item);
            item.transform.SetLocalPositionAndRotation(pose.position,pose.rotation);
        }

        private void WrongAnswer() => Error("electrical-answer",TrainingScoreItem.Response,"That would still leave moisture. Try again.");
        private void DryAnswer()
        {
            if(stage!=BakingStage.WetQuiz) return;
            if(IsWetHand(1-wetPlugHand)) Transition(BakingStage.DryHands);
            else
            {
                Transition(BakingStage.Connect);
                Notice("Use your dry "+HandLabel(1-wetPlugHand)+" hand or take a paper towel.");
            }
        }

        private string WashPrompt()
        {
            if(wash==WashStep.CleanTool)
                return ReplaceButter ? !LidOpen ? "Open the bin beside the sink." : "Release the purple butter over the open bin." :
                    !tapOn ? "Use the blue lever to turn the water on." : "Hold the purple item in the water until the mark clears.";
            if(!tapOn) return $"Turn on the tap and rinse your {HandLabel(eggHand)} hand.";
            return $"Rinse your {HandLabel(eggHand)} hand under the water.  {Mathf.RoundToInt(100f*eggRinse/EggRinseSeconds)}%";
        }

        private string DryPrompt() => used ? !LidOpen ? "Open the bin beside the sink." :
            used.isSelected ? "Release the used towel over the open bin." : "Pick up the used towel beside the box. Drop it in the open bin." :
            !HoldingPaper ? "Pull one tissue from the box by the sink." :
            $"Rub both hands with the tissue.  {Mathf.RoundToInt(wipe/.32f*100)}%";

        private Transform WashGuide()
        {
            if(wash==WashStep.CleanTool && dirtyTool)
            {
                if(ReplaceButter && !LidOpen) return binHandle;
                if(!ReplaceButter && !tapOn) return waterAim;
                if(!dirtyTool.isSelected) return dirtyTool.transform;
                return ReplaceButter ? discardTarget : waterTarget;
            }
            return tapOn ? waterTarget : waterAim;
        }
    }
}

