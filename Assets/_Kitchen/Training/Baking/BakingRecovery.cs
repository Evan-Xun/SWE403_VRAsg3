using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Kitchen.Training
{
    public sealed partial class BakingTraining
    {
        [SerializeField] private Transform lidPivot, binHandle, lever, waterAim;
        [SerializeField] private XRSimpleInteractable lidSwitch, tapSwitch;
        private bool wantOpen, tapOn, tipping;
        private float lidTravel, tapTravel, pourTime;
        private Pose[] pourStarts;
        private bool LidOpen => wantOpen && lidTravel >= .85f;
        private AudioClip sizzle;
        private int injuredHand = -1;
        private bool burnedThisRound, practicing;
        private BoxCollider hotTray, middleShelf;
        private readonly SphereCollider[] palmVolumes = new SphereCollider[2];
        private bool InFirstAid => stage is BakingStage.BurnAid or BakingStage.AidQuestion;
        private bool InStream => injuredHand >= 0 && Tracked(injuredHand) && InWater(hands[injuredHand].transform.position);

        private void SetupHotSurfaces()
        {
            var samples = new float[4800];
            var noise = new System.Random(184);
            for (int i = 0; i < samples.Length; i++)
                samples[i] = ((float)noise.NextDouble() - .5f) * Mathf.Exp(-4f * i / samples.Length);
            sizzle = AudioClip.Create("Hot metal contact", samples.Length, 1, 24000, false);
            sizzle.SetData(samples, 0);
            hotTray = tray.GetComponent<BoxCollider>();
            middleShelf = oven.Find("Chambers/Deck 2 shelf")?.GetComponent<BoxCollider>();
        }

        // The large oven reach assist is for picking up the tray only.
        // Burns require the palm to overlap the metal, even without a Grip press.
        private void CheckHotContact()
        {
            if (!c3 || !hot || heating || stage is not (BakingStage.TakeGood or BakingStage.CoolGood)) return;
            bool open = door.Angle >= 30f;
            bool trayExposed = dock != Dock.Oven || open;
            if (!trayExposed) return;
            for (int side = 0; side < hands.Length; side++)
            {
                if (!Tracked(side) || protectedHands[side] || hands[side].IsSelecting(door)) continue;
                if (!palmVolumes[side]) palmVolumes[side] = hands[side].GetComponent<SphereCollider>();
                var volume = palmVolumes[side];
                Vector3 palm = volume ? volume.transform.TransformPoint(volume.center) : hands[side].transform.position;
                float radius = volume ? Mathf.Min(.045f, volume.radius * volume.transform.lossyScale.x) : .04f;
                bool Touching(BoxCollider surface) => surface && surface.enabled &&
                    (surface.ClosestPoint(palm) - palm).sqrMagnitude <= radius * radius;
                if (!Touching(hotTray) && !(open && Touching(middleShelf))) continue;

                // Keep a carried tray out of the player's hands during the drill.
                // A tray already on the cooling rack stays there with its elapsed time.
                if (dock != Dock.Cooling || tray.isSelected)
                {
                    FinishAutoCarry();
                    if (tray.isSelected) Release(tray);
                    trayWasHeld = false;
                    dock = lastDock = Dock.Oven;
                    SetDocked(tray, ovenSlot, true);
                }
                burnedThisRound = true;
                c1 = false;
                score.Record("TakeGood", "hot-metal", TrainingScoreItem.Habits, "Bare hand touched hot metal.");
                BeginAid(side, false);
                return;
            }
        }

        private void BeginAid(int side, bool practice)
        {
            panel.ResumeTask();
            practicing = practice;
            injuredHand = side;
            aidElapsed = 0;
            aidAnswerCorrect = false;
            if (practice) ReturnMitts();
            SetHandRed(1f);
            if (!practice)
            {
                var device = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(
                    side == 0 ? UnityEngine.XR.XRNode.LeftHand : UnityEngine.XR.XRNode.RightHand);
                if (device.TryGetHapticCapabilities(out var caps) && caps.supportsImpulse)
                    device.SendHapticImpulse(0, .65f, .28f);
            }
            Transition(BakingStage.BurnAid);
        }

        private void ChoosePracticeHand()
        {
            if (stage != BakingStage.Complete) return;
            panel.ResumeTask();
            panel.Task("First aid practice",0,Pic.Bandage,"Which hand should we help? Your score stays the same.");
            panel.SetActions(("Left hand", () => BeginAid(0, true)), ("Right hand", () => BeginAid(1, true)),
                ("Back", () => Transition(BakingStage.Complete)));
        }

        private void EndPractice()
        {
            if (!practicing) return;
            if (tapOn) ToggleTap();
            SetHandRed(0);
            injuredHand = -1;
            practicing = false;
            Transition(BakingStage.Complete);
        }

        private void FinishAid()
        {
            if (practicing)
            {
                EndPractice();
                Notice("Practice complete. Your score is unchanged.");
                return;
            }
            SetHandRed(0);
            injuredHand = -1;
            c1 = true;
            Transition(dock == Dock.Cooling ? BakingStage.CoolGood : BakingStage.TakeGood);
        }

        private void FitMitt(int side)
        {
            var glove=wornMitts[side].transform;
            var palm=skin[side].transform;
            // The two imported templates have opposite cuff-to-tip axes.
            // Match the half-grip wrist and thumb, then inherit tracking from the hand.
            float sign=side==0 ? 1f : -1f;
            var fingers=new Vector3(sign*.35f,.015f,1f).normalized;
            var thumb=new Vector3(sign*.65f,.76f,-.22f);
            var up=fingers*sign;
            var forward=Vector3.Cross(thumb*sign,up).normalized;
            glove.SetPositionAndRotation(palm.TransformPoint(fingers*.009f+thumb*.015f),
                palm.rotation*Quaternion.LookRotation(forward,up));
        }

        private Vector3[] spillEdges;

        private void SetupRecovery()
        {
            spillEdges = new Vector3[cookies.Length];
            pourStarts = new Pose[cookies.Length];
            lidSwitch.selectEntered.AddListener(_ => { if (CanTrain) ToggleBin(); });
            tapSwitch.selectEntered.AddListener(_ => { if (CanTrain) ToggleTap(); });
        }

        private void ToggleBin()
        {
            if (tipping) return;
            wantOpen=!wantOpen;
            feedback="";
            PlayTone();
            Debug.Log("[Bakery] Bin opening: "+wantOpen);
        }

        private void ToggleTap()
        {
            tapOn=!tapOn;
            water.SetActive(tapOn);
            feedback="";
            PlayTone();
            Debug.Log("[Bakery] Water on: "+tapOn);
        }

        private void MoveControls(float dt)
        {
            lidTravel=Mathf.MoveTowards(lidTravel,wantOpen ? 1:0,dt/.36f);
            lidPivot.localRotation=Quaternion.Euler(Mathf.SmoothStep(0,101,lidTravel),0,0);
            tapTravel=Mathf.MoveTowards(tapTravel,tapOn ? 1:0,dt/.16f);
            lever.localRotation=Quaternion.Euler(0,180,0)*Quaternion.Euler(Mathf.SmoothStep(0,-32,tapTravel),0,0);
        }

        private bool InWater(Vector3 position)
        {
            var delta=position-waterTarget.position;
            return Mathf.Abs(delta.y)<.19f && delta.x*delta.x+delta.z*delta.z<.145f*.145f;
        }

        private string AidInstruction()
        {
            string hurt = injuredHand == 0 ? "LEFT" : "RIGHT";
            string other = injuredHand == 0 ? "right" : "left";
            if (!tapOn) return $"{hurt} hand burned. At the sink, grip the blue lever with your {other} hand.";
            if (!InStream) return $"Hold your {hurt} hand in the blue stream. Cooling paused at {Mathf.RoundToInt(AidProgress*100)}%.";
            return $"Keep your {hurt} hand under water. {Mathf.CeilToInt(aidSeconds-aidElapsed)} s left.";
        }

        private bool OverMouth()
        {
            // Project the open mouth onto the tray. Let a low edge enter even
            // when the user's wrist is outside the opening.
            var centre=discardTarget.position;
            var local=tray.transform.InverseTransformPoint(centre);
            var edge=tray.transform.TransformPoint(Mathf.Clamp(local.x,-.30f,.30f),.03f,Mathf.Clamp(local.z,-.21f,.21f));
            var d=edge-centre;
            float height=tray.transform.position.y-centre.y;
            return height>=-.045f && height<=.7f && d.x*d.x+d.z*d.z<=.205f*.205f;
        }

        private void UpdateDiscard(float dt)
        {
            if (!burnt || heating) return;
            if (!tipping)
            {
                if (!tray.isSelected || (hot && !BothMitts) || !LidOpen || !Tilted(tray.transform) || !OverMouth()) return;
                tipping=true;
                for(int i=0;i<cookies.Length;i++)
                {
                    var piece=cookies[i].transform;
                    pourStarts[i]=new Pose(piece.position,piece.rotation);
                    var down=tray.transform.InverseTransformDirection(Vector3.down);
                    var offset=tray.transform.InverseTransformPoint(piece.position);
                    if (down.y>0)
                        spillEdges[i]=piece.position+Vector3.down*.035f;
                    else
                    {
                        // Slide to the lowest lip of the inclined sheet.
                        float dx=(.344f-Mathf.Sign(down.x)*offset.x)/Mathf.Max(.001f,Mathf.Abs(down.x));
                        float dz=(.252f-Mathf.Sign(down.z)*offset.z)/Mathf.Max(.001f,Mathf.Abs(down.z));
                        offset+=new Vector3(down.x,0,down.z)*Mathf.Min(dx,dz);
                        offset.y+=.04f;
                        spillEdges[i]=tray.transform.TransformPoint(offset);
                    }
                    spillEdges[i].y=Mathf.Max(discardTarget.position.y+.015f,spillEdges[i].y);
                }
                Debug.Log("[Bakery] Discarding cookies through open lid");
            }
            pourTime+=dt;
            bool done=true;
            const float slide=.235f;
            for(int i=0;i<cookies.Length;i++)
            {
                var start=pourStarts[i];
                var lip=spillEdges[i];
                var end=discardTarget.TransformPoint((i-1)*.043f,-.33f,.02f);
                float elapsed=pourTime-i*.072f;
                float duration=Mathf.Clamp(Mathf.Sqrt(2f*(lip.y-end.y)/9.81f),.22f,.5f);
                float u=Mathf.Clamp01((elapsed-slide)/duration);
                if (u>=1) { cookies[i].SetActive(false); continue; }
                done=false;
                float s=Mathf.Clamp01(elapsed/slide);
                var point=Vector3.Lerp(start.position,lip,s*s);
                if (s>=1f)
                {
                    // Centre each star before it crosses the rim, then drop it
                    // below the rim with gravity, leaving the tray selected.
                    float rim=Mathf.Max(.05f,lip.y-discardTarget.position.y+.055f);
                    float entry=Mathf.Clamp(Mathf.Sqrt(rim/(lip.y-end.y)),.18f,1f);
                    point=Vector3.Lerp(lip,end,Mathf.Clamp01(u/entry));
                    point.y=Mathf.Lerp(lip.y,end.y,u*u);
                }
                cookies[i].transform.SetPositionAndRotation(point,start.rotation*Quaternion.Euler(118*u,32*u,65*u));
            }
            if (!done) return;
            for(int i=0;i<cookies.Length;i++)
                cookies[i].transform.SetPositionAndRotation(slots[i].position,slots[i].rotation);
            tipping=false;
            ApplyCookieMaterial(yellow);
            portions=0;
            coolElapsed=bakeElapsed=0;
            smoke.SetActive(false);
            dock=lastDock=Dock.None;
            // The player owns the empty tray. A release during the cookie animation
            // also needs gravity, since UpdateTray was suspended while tipping.
            trayWasHeld=tray.isSelected;
            if (!trayWasHeld) Undock(tray);
            c3=true;
            burnt=hot=false;
            pourTime=0;
            BeginSheet();
            PlayTone();
        }

        private string DiscardInstruction()
        {
            if (tipping) return "Let the burned cookies fall into the open bin.";
            if (!BothMitts) return "Put both mitts on before picking up the hot tray.";
            if (!LidOpen) return "Grip the bin lid by the sink with your free hand.";
            if (!tray.isSelected) return "Pick up the hot tray with your mitts. Take it to the bin.";
            return OverMouth() ? "Tilt the tray to pour the cookies into the bin." : "Hold the edge of the tray above the open bin.";
        }
    }
}
