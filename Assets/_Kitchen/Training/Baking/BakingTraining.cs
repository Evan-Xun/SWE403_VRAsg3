using System;
using System.Collections.Generic;
using System.Linq;
using Kitchen.Western;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Kitchen.Training
{
    public enum BakingStage { Ingredients, MixReady, Mixing, MixerSafety, MixerStopped, MoveDough,
        Forming, LoadOven, Baking, BurntStop, TakeBurnt,
        Discard = 12, BurnAid, AidQuestion, // Keep later stage IDs stable after removing the burnt cooldown.
        TakeGood, CoolGood, Deliver, Complete, HandWash, Connect, WetQuiz, DryHands, Unplug }

    [DisallowMultipleComponent]
    public sealed partial class BakingTraining : MonoBehaviour, IXRSelectFilter
    {
        [SerializeField] private XRGrabInteractable flour, sugar, cup, bowl;
        [SerializeField] private XRGrabInteractable[] butter, eggs;
        [SerializeField] private Transform flourLid, sugarLid, flourMouth, sugarMouth, cupMouth;
        [SerializeField] private GameObject flourFilling, sugarFilling, cupFilling, bowlFilling;
        [SerializeField] private BakingScale scale;
        [SerializeField] private Transform ingredientTarget, bowlSeat;
        [SerializeField] private KitchenHinge guard;
        [SerializeField] private Transform attachment, movingZone;
        [SerializeField] private XRSimpleInteractable mixerStart, mixerStop;
        [SerializeField] private TextMesh mixerDisplay;
        [SerializeField] private Transform formingTarget;
        [SerializeField] private GameObject rolledDough, cutPreview;
        [SerializeField] private XRGrabInteractable cutter, tray;
        [SerializeField] private Transform[] slots;
        [SerializeField] private GameObject[] cookies;
        [SerializeField] private Material rawCookie, bakedCookie, burntCookie;
        [SerializeField] private KitchenHinge door, faucet;
        [SerializeField] private Transform oven, ovenSlot, ovenSide, coolingSlot, discardTarget, deliverySlot, sinkStand, waterTarget;
        [SerializeField] private XRSimpleInteractable ovenTemp, ovenTime, ovenStart, ovenStop;
        [SerializeField] private TextMesh ovenDisplay;
        [SerializeField] private GameObject heatLight, smoke, water;
        [SerializeField] private XRGrabInteractable[] mitts;
        [SerializeField] private GameObject[] wornMittTemplates;
        [SerializeField, Min(.5f)] private float mixingSeconds = 5f, bakingSeconds = 12f, coolingSeconds = 6f, aidSeconds = 12f;

        private const int Flour = 1, Sugar = 2, Butter = 4, Egg = 8, All = 15;
        private enum Dock { None, Oven, Cooling, Delivery }
        private readonly Dictionary<XRGrabInteractable, Pose> origins = new();
        private readonly HashSet<XRGrabInteractable> consumedSolids = new();
        private readonly List<Action> unsubscribe = new();
        private readonly Queue<(XRGrabInteractable mitt, int hand)> equipQueue = new();
        private readonly bool[] protectedHands = new bool[2];
        private readonly GameObject[] wornMitts = new GameObject[2];
        private readonly XRGrabInteractable[] wornSources = new XRGrabInteractable[2];
        private XRDirectInteractor[] hands;
        private MeshRenderer[] skin;
        private PlazaLevelRouter router;
        private Camera head;
        private TrainingRoundPanel panel;
        private AudioSource feedbackAudio;
        private AudioClip chime;
        private TrainingRoundScore score;
        private int ingredients, cupIngredient, portions, temperature = 150, minutes = 8;
        private float cupBaseMass, mixElapsed, bakeElapsed, spinDown, coolElapsed, aidElapsed;
        private bool onScale, mixerRunning, heating, hot, burnt, cutLoaded, bowlDocked, c1, c2, c3, active, aidAnswerCorrect;
        private Dock dock, lastDock;
        private BakingStage stage;
        private string feedback = "";
        private float feedbackUntil;
        private bool trayWasHeld, bowlWasHeld;
        private MaterialPropertyBlock skinTint;
        private Renderer[] cookieRenderers;
        private KitchenArrow guide;

        public BakingStage Stage => stage;
        public bool Active => active;
        public bool IsHot => hot;
        public bool IsHeating => heating;
        public bool IsMixerRunning => mixerRunning || spinDown > 0f;
        public bool C1Completed => c1;
        public bool C2Completed => c2;
        public bool C3Completed => c3;
        public float AidProgress => Mathf.Clamp01(aidElapsed / aidSeconds);
        public int IngredientMask => ingredients;
        public int CookieCount => portions;
        public TrainingRoundScore Score => score;
        public bool canProcess => active;

        private void Awake()
        {
            SetupPreparation();
            SetupControls();
            SetupRecovery();
            SetupHotSurfaces();
            SetupWash();
            SetupPower();
            foreach (var item in GetComponentsInChildren<XRGrabInteractable>(true))
                origins[item] = new Pose(item.transform.localPosition, item.transform.localRotation);
            KitchenGripPose.ConfigureRoom(transform);
            trayWorktop = new GameObject("Tray worktop guide").transform;
            trayWorktop.SetParent(transform,false);
            trayWorktop.SetPositionAndRotation(tray.transform.position, tray.transform.rotation);
            cupBaseMass = cup.GetComponent<Rigidbody>().mass;
            tray.throwOnDetach = false; bowl.throwOnDetach = false;
            cookieRenderers = cookies.SelectMany(cookie => cookie.GetComponentsInChildren<Renderer>(true)).ToArray();
            foreach (var cookie in cookies) cookie.SetActive(false);
            cupFilling.SetActive(false); bowlFilling.SetActive(false);
            rolledDough.SetActive(false); cutPreview.SetActive(false);
            heatLight.SetActive(false); smoke.SetActive(false); water.SetActive(false);
            mixerDisplay.text = ""; ovenDisplay.text = "150 C / 8 MIN\nOVEN OFF";
        }

        public void Begin(PlazaLevelRouter levelRouter)
        {
            if (active) return;
            head = levelRouter.PlayerHead.GetComponent<Camera>();
            var rig = head.GetComponentInParent<XROrigin>();
            var space = rig.CameraFloorOffsetObject.transform;
            hands = new[] { FindDirectHand(space, "Left Controller"), FindDirectHand(space, "Right Controller") };
            skin = hands.Select(hand => hand ? hand.transform.Find("Hand Visual")?.GetComponent<MeshRenderer>() : null).ToArray();
            if (skin.Any(renderer => !renderer))
            {
                Debug.LogError("Bakery requires the plaza XR origin's two direct hands and Hand Visual renderers.", this);
                return;
            }
            router = levelRouter;
            skinTint = new MaterialPropertyBlock();
            active = true; score = new TrainingRoundScore();
            bowlDocked = Near(bowl.transform, bowlSeat, .16f);
            bowlWasHeld = bowl.isSelected; trayWasHeld = tray.isSelected;
            bowlBody=bowl.GetComponent<Rigidbody>();
            emptyBowlMass=bowlBody.mass;
            scale.Tared += OnTare; unsubscribe.Add(() => scale.Tared -= OnTare);
            Bind(mixerStart, StartMixer); Bind(mixerStop, StopMixer);
            Bind(ovenTemp, ChangeTemperature); Bind(ovenTime, ChangeTime);
            Bind(ovenStart, StartOven); Bind(ovenStop, StopOven);
            BindPreparation();
            SetupHandEffects();
            foreach (var mitt in mitts)
            {
                UnityEngine.Events.UnityAction<SelectEnterEventArgs> callback = args =>
                {
                    int side = Side(args.interactorObject);
                    if (CanTrain && side >= 0) equipQueue.Enqueue((mitt, side));
                };
                mitt.selectEntered.AddListener(callback);
                unsubscribe.Add(() => mitt.selectEntered.RemoveListener(callback));
            }
            foreach (var item in new XRBaseInteractable[] { guard, door, plug }.Concat(towels).Concat(mitts).Concat(touchTargets).Distinct())
            {
                item.selectFilters.Add(this);
                unsubscribe.Add(() => item.selectFilters.Remove(this));
            }
            var panelObject = new GameObject("Shared round UI");
            panelObject.transform.SetParent(transform, false);
            panel = panelObject.AddComponent<TrainingRoundPanel>();
            panel.Initialize(head,3);
            router.ScreenChanged += OnScreenChanged;
            unsubscribe.Add(() => router.ScreenChanged -= OnScreenChanged);
            guide = new KitchenArrow(transform, transform, head, new Color(1f, .76f, .16f), false);
            guide.SetCable(powerFrame, cord);
            feedbackAudio = gameObject.AddComponent<AudioSource>();
            feedbackAudio.playOnAwake = false; feedbackAudio.spatialBlend = 0;
            chime = AudioClip.Create("Training chime", 6480, 1, 24000, false);
            var samples = new float[6480];
            for (int i = 0; i < samples.Length; i++)
                samples[i] = Mathf.Sin(2 * Mathf.PI * 740 * i / 24000f) * (1f - i / (float)samples.Length) * .18f;
            chime.SetData(samples, 0);
            Transition(BakingStage.Ingredients);
        }

        public void End()
        {
            if (!active) return;
            FinishAutoCarry();
            active = false;
            foreach (var remove in unsubscribe) remove();
            unsubscribe.Clear(); equipQueue.Clear();
            SetHandRed(0); ReturnMitts();
            ClearHandEffects();
            if (panel) Destroy(panel.gameObject);
            guide?.Dispose();
            guide = null;
            if (feedbackAudio) { feedbackAudio.Stop(); Destroy(feedbackAudio); }
            if (chime) Destroy(chime);
            if (sizzle) Destroy(sizzle);
            heating = false; mixerRunning = false; spinDown = 0f;
            heatLight.SetActive(false); smoke.SetActive(false); water.SetActive(false);
        }

        private void OnDisable() => End();

        private void Bind(XRSimpleInteractable item, Action action)
        {
            UnityEngine.Events.UnityAction<SelectEnterEventArgs> callback = args => { if (CanTrain) { Actuate(item,args); action(); } };
            item.selectEntered.AddListener(callback);
            unsubscribe.Add(() => item.selectEntered.RemoveListener(callback));
        }

        private void BindSolid(XRGrabInteractable item, int ingredient)
        {
            UnityEngine.Events.UnityAction<SelectExitEventArgs> callback = args =>
            {
                if (args.isCanceled || !CanTrain || stage != BakingStage.Ingredients || (ingredients & ingredient) != 0 ||
                    !sliced || !OverBowl(item.transform.position)) return;
                if (!BowlAccessible()) { Error("covered-bowl", TrainingScoreItem.Sequence, "Open the splash guard first."); return; }
                consumedSolids.Add(item); AddIngredient(ingredient);
            };
            item.selectExited.AddListener(callback);
            unsubscribe.Add(() => item.selectExited.RemoveListener(callback));
        }

        private void Update()
        {
            if (!CanTrain) return;
            if (equipQueue.Count == 0) CheckMittRemoval();
            while (equipQueue.Count > 0)
            {
                var request = equipQueue.Dequeue(); Equip(request.mitt, request.hand);
            }
            foreach (var item in consumedSolids)
                if (item.gameObject.activeSelf && !item.isSelected) item.gameObject.SetActive(false);

            UpdateBowl();
            UpdateHygiene();
            UpdatePower();
            if (stage == BakingStage.Ingredients) UpdateIngredients();
            else if(stage!=BakingStage.HandWash) UpdateJars();
            if (IsMixerRunning || stage == BakingStage.MixerStopped) UpdateMixer(Time.deltaTime);
            if (stage == BakingStage.MoveDough) TransferDough();
            if (stage == BakingStage.Forming) UpdateForming();
            CheckHotContact();
            UpdateTray();
            if (stage == BakingStage.LoadOven && door.Angle <= 7f && temperature == 170 && minutes == 12 && warmup < 4f)
            {
                warmup += Time.deltaTime;
                heatLight.SetActive(warmup < 4f);
                if (warmup >= 4f) { PlayTone(); Notice("Preheated. Open middle oven door."); }
            }
            if (stage == BakingStage.Baking)
            {
                bakeElapsed += Time.deltaTime;
                if (bakeElapsed >= bakingSeconds) FinishBake();
            }
            if (stage == BakingStage.CoolGood && dock == Dock.Cooling)
            {
                coolElapsed += Time.deltaTime;
                if (coolElapsed >= coolingSeconds)
                {
                    hot = false;
                    c1 = true; // Safe unloading also satisfies C1.
                    Transition(BakingStage.Deliver);
                }
            }
            MoveControls(Time.deltaTime);
            if (stage == BakingStage.Discard) UpdateDiscard(Time.deltaTime);

            if (stage == BakingStage.BurnAid && tapOn && InStream)
            {
                aidElapsed += Time.deltaTime;
                SetHandRed(Mathf.Lerp(1f, .25f, AidProgress));
                if (aidElapsed >= aidSeconds) Transition(BakingStage.AidQuestion);
            }
            if (stage == BakingStage.AidQuestion && aidAnswerCorrect && !tapOn)
            {
                FinishAid();
            }
            if (stage != BakingStage.Complete && !InFirstAid) DetectUnsafeAttempt();
            UpdateDisplays(); UpdateControls();
            ShowRecipe();
        }

        private void LateUpdate()
        {
            if (!CanTrain) return;
            if (bowlDocked && !bowl.isSelected) SetDocked(bowl, bowlSeat, true);
            if (dock != Dock.None && !tray.isSelected) SetDocked(tray, Marker(dock), true);
            if (stage == BakingStage.MoveDough) PresentDough();
            if (plugged && !pulling) SeatPlug();
            DrawCord();
            UpdateGuide();
        }

        private bool CanTrain => active && router && router.ActiveLevelId == 3 && !router.IsGameplayBlocked;

        private void OnScreenChanged(PlazaScreen screen)
        {
            bool visible = screen == PlazaScreen.Exploring;
            if (panel) panel.SetVisible(visible);
            if (visible) return;
            ReturnAutoTray();
            trayWasHeld = false;
            bowlWasHeld = false;
            guide?.Hide();
        }

        private static XRDirectInteractor FindDirectHand(Transform space, string name)
        {
            var controller = space.Find(name);
            return controller ? controller.GetComponentInChildren<XRDirectInteractor>(true) : null;
        }

        private static bool Near(Transform item, Transform target, float distance) =>
            (item.position - target.position).sqrMagnitude <= distance * distance;
        private static bool Tilted(Transform item) => Vector3.Dot(item.up, Vector3.up) < .65f;
        private bool BowlAccessible() => !bowlDocked || guard.Angle >= 25f;
        private bool Tracked(int hand) => hands[hand] && hands[hand].isActiveAndEnabled;
        private bool BothMitts => protectedHands[0] && protectedHands[1];
        private bool HotAccess => stage == BakingStage.TakeBurnt || stage == BakingStage.TakeGood ||
            stage == BakingStage.Discard || stage == BakingStage.CoolGood;

        private Rigidbody bowlBody;
        private float emptyBowlMass;
        private const int FlourGrams = 120, SugarGrams = 50;
        private bool NeedPowder => (ingredients & (Flour|Sugar)) != (Flour|Sugar);
        private bool Weighing => onScale && !bowl.isSelected;
        private void OnTare()
        {
            if (!CanTrain || stage != BakingStage.Ingredients) return;
            Notice(Weighing ? "The scale resets for each ingredient." : "Put the mixer bowl on the scale first.");
        }

        private void ReadRecipeWeight()
        {
            int flourWeight=(ingredients & Flour)!=0 ? FlourGrams : 0;
            int sugarWeight=(ingredients & Sugar)!=0 ? SugarGrams : 0;
            bowlBody.mass=emptyBowlMass+(flourWeight+sugarWeight)*.001f;
            bool weighingSugar=cupIngredient==Sugar || sugarWeight>0;
            scale.WeighBowl(bowlBody,emptyBowlMass+(weighingSugar?flourWeight*.001f:0));
        }

        private void SeatOnScale()
        {
            onScale=true;
            bowlDocked=false;
            bowlBody.isKinematic=true;
            bowlBody.useGravity=false;
            var t=bowl.transform;
            t.rotation=bowlSeat.rotation;
            var offset=t.TransformVector(bowlHit.center-Vector3.up*bowlHit.size.y*.5f);
            // Keep the rim clear of the front LCD. The flat base still sits on the pan.
            t.position=scale.Top-offset-scale.Platform.forward*.042f;
            bowlBody.position=t.position;
            bowlBody.rotation=t.rotation;
            ReadRecipeWeight();
            PlayTone();
            Notice(ingredients==0 && cupIngredient==0 ? "Bowl ready! 0 g. Scoop 120 g of flour." : "Bowl back on the scale.");
        }

        private void AddIngredient(int ingredient)
        {
            if ((ingredients & ingredient) != 0) return;
            ingredients |= ingredient;
            ShowPortion(ingredient);
            Debug.Log($"[Bakery] Added {ingredient}, mask {ingredients}");
            if (ingredients == All) foreach (var stream in streams) stream.SetActive(false);
            bowlFilling.SetActive(true);
            float level = .55f + .12f * new[] { Flour, Sugar, Butter, Egg }.Count(bit => (ingredients & bit) != 0);
            bowlFilling.transform.localScale = new Vector3(.15f, .035f * level, .15f);
            PlayTone(); Notice("");
            if (ingredient==Flour || ingredient==Sugar)
            {
                ReadRecipeWeight();
                Notice(ingredient==Flour ? "Flour: 120 g. Now scoop the sugar." : "Sugar: 50 g. Perfect! Cut the butter next.");
            }
            if (ingredient == Egg) BeginWash();
            else if (ingredients == All && washed) Transition(BakingStage.Connect);
        }

        private void UpdateBowl()
        {
            if (bowl.isSelected)
            {
                bowlDocked=false;
                if (onScale)
                {
                    onScale=false;
                    scale.WeighBowl(null,0);
                    if (NeedPowder) Notice("Put the bowl back on the scale.");
                }
            }
            else if (bowlWasHeld)
            {
                Vector3 delta=bowl.transform.position-scale.Top;
                if (stage==BakingStage.Ingredients && Mathf.Abs(delta.y)<.29f &&
                    Vector3.ProjectOnPlane(delta,Vector3.up).sqrMagnitude<.24f*.24f)
                    SeatOnScale();
                else
                {
                    bowlDocked=Near(bowl.transform,bowlSeat,.19f);
                    if (!bowlDocked) Undock(bowl);
                }
            }
            bowlWasHeld = bowl.isSelected;
        }

        private void StartMixer()
        {
            if(!plugged || !washed || !powerPassed)
            {
                Notice("Prepare ingredients and connect the mixer first.");
                return;
            }
            if (stage != BakingStage.MixReady || ingredients != All || !bowlDocked || bowl.isSelected || guard.isSelected || guard.Angle > 6f || spinDown > 0)
            { Error("mixer-start", TrainingScoreItem.Sequence, "All four portions, seated bowl and closed guard are required."); return; }
            // A released measuring cup can come to rest on the solid bowl collider.
            // Clear the opening before the head spins, without taking a held cup.
            if (Near(cup.transform, ingredientTarget, .22f))
            {
                if (cup.isSelected) { Notice("Move the measuring cup away first."); return; }
                ResetProp(cup);
            }
            mixerRunning = true; Transition(BakingStage.Mixing);
        }

        private void StopMixer()
        {
            if (!mixerRunning) return;
            mixerRunning = false; spinDown = .9f;
            if (stage == BakingStage.Mixing) Notice("Mixer stopping. Restart when ready to finish mixing.");
            else if (stage == BakingStage.MixerSafety) Notice("Wait for the attachment to become fully stationary.");
        }

        private void UpdateMixer(float delta)
        {
            if (mixerRunning)
            {
                bowlFilling.transform.Rotate(Vector3.up,delta*150f,Space.Self);
                attachment.Rotate(Vector3.up, delta * 520f, Space.Self);
                if (stage == BakingStage.Mixing)
                {
                    mixElapsed += delta;
                    Blend();
                    if (mixElapsed >= mixingSeconds) Transition(BakingStage.MixerSafety);
                }
            }
            else if (spinDown > 0)
            {
                attachment.Rotate(Vector3.up, delta * 320f * spinDown / .9f, Space.Self);
                spinDown = Mathf.Max(0, spinDown - delta);
                if (spinDown == 0)
                {
                    if (stage == BakingStage.MixerSafety) Transition(BakingStage.Unplug);
                    else if (stage == BakingStage.Mixing) Transition(BakingStage.MixReady);
                }
            }
            if (stage == BakingStage.MixerStopped && !plugged && guard.Angle >= 25f)
            {
                Transition(BakingStage.MoveDough);
                PresentDough();
            }
        }

        private Transform trayWorktop;
        // Suggest the worktop only when the next star needs a tray. Nearby flat
        // surfaces work too. Unmould continues to use the actual tray slots.
        private bool FetchTray => c3 && Rolled && portions == 0 && falling < 0 &&
            (tray.transform.up.y < .8f || !Near(tray.transform,trayWorktop,.68f));

        private void UpdateForming()
        {
            ClearStampArea();
            if (!Rolled) { Roll(); return; }
            if (falling>=0) { DropStar(Time.deltaTime); return; }
            if (cutLoaded) { Unmould(); return; }
            if (cutter.isSelected && rolledDough.activeSelf) Stamp();
        }

        private void ChangeTemperature()
        {
            if (stage != BakingStage.LoadOven || heating) { Notice("Set temperature before starting the oven."); return; }
            warmup = 0; heatLight.SetActive(false);
            temperature = temperature >= 200 ? 150 : temperature + 10;
        }

        private void ChangeTime()
        {
            if (stage != BakingStage.LoadOven || heating) { Notice("Set time before starting the oven."); return; }
            warmup = 0; heatLight.SetActive(false);
            minutes = minutes >= 16 ? 8 : minutes + 2;
        }

        private void StartOven()
        {
            if (stage != BakingStage.LoadOven || dock != Dock.Oven || tray.isSelected || door.Angle > 7f || portions != slots.Length ||
                temperature != 170 || minutes != 12)
            { Error("oven-start", TrainingScoreItem.Sequence, "Load the full tray, close the middle door, and set 170 C / 12 MIN."); return; }
            if (warmup < 4f) { Notice("Wait for READY before starting."); return; }
            heating = true; bakeElapsed = 0f; hot = true; heatLight.SetActive(true);
            Transition(BakingStage.Baking);
        }

        private void StopOven()
        {
            if (!heating)
            {
                if (stage == BakingStage.LoadOven && warmup>0 && warmup<4f)
                {
                    warmup=0; minutes=8; heatLight.SetActive(false);
                    Notice("Preheat off. Set time to restart.");
                }
                else Notice("Oven heating is off.");
                return;
            }
            heating = false; heatLight.SetActive(false);
            if (stage == BakingStage.BurntStop) Transition(BakingStage.TakeBurnt);
            else if (stage == BakingStage.Baking)
            {
                Transition(BakingStage.LoadOven);
                Notice("Heating stopped. Restart with the tray and door in place.");
            }
        }

        private void FinishBake()
        {
            if (!c3)
            {
                burnt = true; ApplyCookieMaterial(burntCookie); smoke.SetActive(true);
                Transition(BakingStage.BurntStop);
            }
            else
            {
                burnt = false; ApplyCookieMaterial(bakedCookie);
                heating = false; heatLight.SetActive(false); smoke.SetActive(false);
                Transition(BakingStage.TakeGood);
            }
        }

        private XRDirectInteractor trayHand;
        private bool oldTrackRotation, oldMatchPosition;
        private Transform trayGrip;

        // Relative to the centre of the middle shelf, whose front lip is at -39 cm.
        private bool InOvenOpening(Vector3 point)
        {
            var p = oven.InverseTransformPoint(point) - oven.InverseTransformPoint(ovenSlot.position);
            return Mathf.Abs(p.x) <= .61f && p.y >= -.085f && p.y <= .37f && p.z >= -.455f && p.z <= .43f;
        }

        private void FinishAutoCarry()
        {
            if (!trayHand) return;
            if (trayHand.isPerformingManualInteraction) trayHand.EndManualInteraction();
            trayHand = null;
            tray.trackRotation = oldTrackRotation;
            tray.matchAttachPosition = oldMatchPosition;
            tray.attachTransform = null;
        }

        private void ReturnAutoTray()
        {
            if (!trayHand) return;
            FinishAutoCarry();
            // Losing tracking or pausing must not send a discarded batch back to the oven.
            if (stage == BakingStage.Discard || !hot)
            {
                trayWasHeld = false;
                dock = lastDock = Dock.None;
                Undock(tray);
                return;
            }
            dock = lastDock = Dock.Oven;
            trayWasHeld = false;
            SetDocked(tray,ovenSlot,true);
        }

        private void SnapTray(Dock target)
        {
            FinishAutoCarry();
            if (tray.isSelected) Release(tray);
            trayWasHeld = false;
            dock = lastDock = target;
            SetDocked(tray,Marker(target),true);
            if (target == Dock.Oven) Notice("Tray seated. Close the middle oven door.");
            else if (hot) Transition(BakingStage.CoolGood);
            Debug.Log("[Bakery] Tray seated: "+target);
        }

        private void TryTakeTray()
        {
            if (dock != Dock.Oven || tray.isSelected || heating || !hot || (!c3 && !BothMitts) ||
                door.Angle < 30f || (stage != BakingStage.TakeBurnt && stage != BakingStage.TakeGood)) return;
            for (int i=0;i<hands.Length;i++)
            {
                var hand = hands[i];
                if (!Tracked(i) || !protectedHands[i] || hand.hasSelection || hand.isPerformingManualInteraction ||
                    !InOvenOpening(hand.transform.position) || !hand.interactionManager ||
                    !hand.interactionManager.IsSelectPossible(hand,tray)) continue;
                if (!trayGrip)
                {
                    trayGrip = new GameObject("Oven tray front lip").transform;
                    trayGrip.SetParent(tray.transform,false);
                    trayGrip.localPosition = new Vector3(0,.115f,-.205f);
                }
                trayHand = hand;
                oldTrackRotation = tray.trackRotation;
                oldMatchPosition = tray.matchAttachPosition;
                // The first tray must follow a wrist tilt over the bin.
                tray.trackRotation = burnt;
                tray.matchAttachPosition = false;
                tray.attachTransform = trayGrip;
                hand.StartManualInteraction((IXRSelectInteractable)tray);
                if (!hand.IsSelecting(tray)) { FinishAutoCarry(); continue; }
                if (!burnt) Notice("Tray in hand. Bring it to the cooling rack to set it down.");
                Debug.Log("[Bakery] Mitt picked up hot tray");
                break;
            }
        }

        private void UpdateTray()
        {
            if (tipping) return;
            if (trayHand && (!trayHand.isActiveAndEnabled || !trayHand.IsSelecting(tray)))
            {
                ReturnAutoTray();
                return;
            }
            // An assisted pickup starts without Grip. Let a squeeze and release
            // put the emptied tray down wherever the player is standing.
            if (trayHand && !hot && trayHand.selectInput.ReadWasCompletedThisFrame())
                FinishAutoCarry();
            TryTakeTray();
            if (stage == BakingStage.TakeBurnt && tray.isSelected)
            {
                smoke.SetActive(false);
                Transition(BakingStage.Discard);
            }
            if (tray.isSelected || trayWasHeld)
            {
                var hand = tray.isSelected ? tray.firstInteractorSelecting.transform : null;
                if (stage == BakingStage.LoadOven && !heating && !hot && portions == slots.Length && door.Angle >= 30f &&
                    (InOvenOpening(tray.transform.position) || (hand && InOvenOpening(hand.position))))
                {
                    SnapTray(Dock.Oven);
                    return;
                }
                if (!burnt && HotAccess && (Near(tray.transform,coolingSlot,.41f) || (hand && Near(hand,coolingSlot,.43f))))
                {
                    SnapTray(Dock.Cooling);
                    return;
                }
            }
            if (tray.isSelected)
            {
                if (!trayWasHeld) lastDock = dock;
                dock = Dock.None;
            }
            else if (trayWasHeld)
            {
                if (stage == BakingStage.Deliver && Near(tray.transform, deliverySlot, .24f))
                {
                    if (c1 && c2 && c3 && washed && powerPassed && !plugged && !hot && !heating && !IsMixerRunning && !burnt && portions == slots.Length)
                    { dock = Dock.Delivery; lastDock = dock; Transition(BakingStage.Complete); }
                    else Error("unsafe-delivery", TrainingScoreItem.Habits, "Resolve all safety events and cool the tray before delivery.");
                }
                else if (Near(tray.transform, deliverySlot, .24f))
                {
                    if (hot || burnt) Error("unsafe-delivery", TrainingScoreItem.Habits, "A hot or burned tray cannot be served.");
                    else Error("incomplete-delivery", TrainingScoreItem.Quality, "Complete the recipe and all safety drills before delivery.");
                }
                else if (Near(tray.transform, ovenSlot, .24f) && stage != BakingStage.LoadOven)
                    Error("early-oven", TrainingScoreItem.Sequence, "Fill all three tray positions before baking.");
                if (dock == Dock.None) Undock(tray);
            }
            trayWasHeld = tray.isSelected;
        }

        private void AnswerAid(bool correct)
        {
            if (stage != BakingStage.AidQuestion || aidAnswerCorrect) return;
            if (!correct)
            { Error("aid-answer", TrainingScoreItem.Response, "Severe burns need urgent medical help. Never apply ice, butter or toothpaste."); return; }
            aidAnswerCorrect = true;
            panel.SetActions();
            Notice("Correct. Turn off the tap to finish.");
        }

        private void SetHandRed(float value)
        {
            if (injuredHand < 0 || skin == null || !skin[injuredHand]) return;
            var renderer = skin[injuredHand];
            renderer.GetPropertyBlock(skinTint);
            var original = renderer.sharedMaterial.GetColor("_BaseColor");
            var tint = original * Color.Lerp(Color.white, new Color(1f, .28f, .22f), value);
            skinTint.SetColor("_BaseColor", tint); skinTint.SetColor("_Color", tint);
            renderer.SetPropertyBlock(skinTint);
        }

        private int Side(IXRInteractor interactor)
        {
            if (hands == null) return -1;
            for (int i = 0; i < hands.Length; i++) if (interactor == (IXRInteractor)hands[i]) return i;
            return -1;
        }

        private void Equip(XRGrabInteractable mitt, int hand)
        {
            if (!mitt.gameObject.activeSelf || protectedHands[hand]) return;
            if (stage == BakingStage.BurnAid || stage == BakingStage.AidQuestion)
            { Notice("Leave the injured hand uncovered during cooling."); return; }
            Release(mitt); mitt.gameObject.SetActive(false);
            protectedHands[hand] = true; wornSources[hand] = mitt;
            wornMitts[hand] = Instantiate(wornMittTemplates[hand], hands[hand].transform, false);
            FitMitt(hand);
            wornMitts[hand].SetActive(true);
            skin[hand].enabled = false;
            Notice(BothMitts ? "Both dry oven mitts equipped." :
                c3 ? (hand == 0 ? "Left mitt on." : "Right mitt on.") : "Equip the other oven mitt.");
            PlayTone();
        }

        private void CheckMittRemoval()
        {
            if (!Tracked(0) || !Tracked(1) || tipping || (!protectedHands[0] && !protectedHands[1])) return;
            for (int grabbing = 0; grabbing < 2; grabbing++)
            {
                int other = 1 - grabbing;
                var hand = hands[grabbing];
                if (!protectedHands[other] || !wornMitts[other] || hand.hasSelection ||
                    !hand.selectInput.ReadWasPerformedThisFrame() ||
                    !Near(hand.transform, wornMitts[other].transform, .18f)) continue;
                // The teaching batch requires both mitts while carried. Never
                // strip the hand supporting a hot tray, even in the second batch.
                if (hot && tray.isSelected && (!c3 || hands[other].IsSelecting(tray)))
                {
                    Notice("Put the hot tray down before taking off a mitt.");
                    return;
                }
                RemoveMitt(other);
                Notice(other == 0 ? "Left mitt off." : "Right mitt off.");
                PlayTone();
                return;
            }
        }

        private void RemoveMitt(int side)
        {
            if (wornMitts[side])
            {
                wornMitts[side].SetActive(false);
                Destroy(wornMitts[side]);
                wornMitts[side] = null;
            }
            if (wornSources[side])
            {
                wornSources[side].gameObject.SetActive(true);
                ResetProp(wornSources[side]);
                wornSources[side] = null;
            }
            protectedHands[side] = false;
            if (skin != null && skin[side]) skin[side].enabled = true;
        }

        private void ReturnMitts()
        {
            RemoveMitt(0);
            RemoveMitt(1);
        }

        public bool Process(IXRSelectInteractor interactor, IXRSelectInteractable target)
        {
            if (!active) return true;
            int side = Side(interactor);
            if (side < 0) return false;
            if (stage==BakingStage.HandWash && dirtyTool && target!=(IXRSelectInteractable)dirtyTool)
                foreach(var surface in touchTargets)
                    if(target==(IXRSelectInteractable)surface) return false;
            if (target == (IXRSelectInteractable)plug)
                return side>=0 && !HoldingPaper && !IsMixerRunning &&
                    (stage==BakingStage.Connect && !plugged || stage==BakingStage.Unplug && plugged);
            foreach(var towel in towels)
                if(target==(IXRSelectInteractable)towel)
                    return side>=0 && !plug.isSelected && (towel!=fresh || feed>=1f);
            if (stage==BakingStage.HandWash || stage==BakingStage.DryHands || stage==BakingStage.WetQuiz || stage==BakingStage.Connect)
                foreach(var mitt in mitts) if(target==(IXRSelectInteractable)mitt) return false;
            if (target == (IXRSelectInteractable)bowl || target == (IXRSelectInteractable)guard)
                return !IsMixerRunning && (!plugged || stage==BakingStage.MixReady);
            if (target == (IXRSelectInteractable)door)
            {
                if (heating) return false;
                if (hot && HotAccess) return side >= 0 && (c3 || BothMitts) && SafeSide();
                return stage != BakingStage.BurnAid && stage != BakingStage.AidQuestion;
            }
            if (target == (IXRSelectInteractable)tray)
            {
                // A grip near the carrying hand must not steal the hot tray from it.
                if (hot && tray.isSelected && !hands[side].IsSelecting(tray)) return false;
                if (dock == Dock.Oven && stage == BakingStage.LoadOven) return false;
                if (heating || stage == BakingStage.BurnAid || stage == BakingStage.AidQuestion || stage == BakingStage.Complete) return false;
                if (hot) return side >= 0 && protectedHands[side] && (c3 || BothMitts) && HotAccess &&
                    (dock != Dock.Oven || door.Angle >= 30f);
            }
            return true;
        }

        private bool SafeSide()
        {
            var position = oven.InverseTransformPoint(head.transform.position);
            return Mathf.Abs(position.x - ovenSlot.localPosition.x) >= .32f && position.z < -.23f;
        }

        private void DetectUnsafeAttempt()
        {
            foreach (var hand in hands)
            {
                if (!hand || !hand.isActiveAndEnabled) continue;
                if(stage==BakingStage.Unplug && hand.selectInput.ReadIsPerformed() &&
                    (Near(hand.transform,guard.GetAttachTransform(null),.12f) || Near(hand.transform,bowl.transform,.13f)))
                    Notice("Unplug the mixer before lifting the head.");
                if (IsMixerRunning && (Near(hand.transform, movingZone, .12f) ||
                    Near(hand.transform, guard.GetAttachTransform(null), .12f) || Near(hand.transform, bowl.transform, .13f)))
                {
                    if (hand.selectInput.ReadIsPerformed())
                        Error("moving-parts", TrainingScoreItem.Recognition, "Stop the mixer and wait for the attachment to become stationary.");
                    else Notice("Warning: moving attachment. Keep hands clear.");
                }
                if (!hand.selectInput.ReadIsPerformed()) continue;
                if (!c3 && hot && Near(hand.transform, tray.transform, .30f) && !BothMitts)
                    Error("bare-hot-tray", TrainingScoreItem.Habits, "Use both dry oven mitts before touching the hot tray.");
                if (Near(hand.transform, door.GetAttachTransform(null), .21f))
                {
                    if (heating) Error("door-heating", TrainingScoreItem.Recognition, "Stop heating before opening the oven.");
                    else if (!c3 && hot && HotAccess && !BothMitts) Error("bare-hot-tray", TrainingScoreItem.Habits, "Wear both dry oven mitts.");
                    else if (hot && HotAccess && !SafeSide()) Error("hot-door-front", TrainingScoreItem.Habits, "Stand to the side before opening the hot oven.");
                }
            }
        }

        private void ResetProp(XRGrabInteractable item)
        {
            if (!origins.TryGetValue(item, out var pose)) return;
            item.transform.SetLocalPositionAndRotation(pose.position, pose.rotation);
            var body = item.GetComponent<Rigidbody>();
            body.isKinematic = false; body.useGravity = true;
            body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero;
            Physics.SyncTransforms();
        }

        private static void Release(XRGrabInteractable item)
        {
            foreach (var selecting in item.interactorsSelecting.ToArray())
                item.interactionManager.SelectExit(selecting, item);
        }

        private Transform Marker(Dock target) => target == Dock.Oven ? ovenSlot : target == Dock.Cooling ? coolingSlot : deliverySlot;

        private void SetDocked(XRGrabInteractable item, Transform marker, bool alignRotation)
        {
            var body = item.GetComponent<Rigidbody>();
            body.isKinematic = true; body.useGravity = false;
            item.transform.position = marker.position;
            if (alignRotation) item.transform.rotation = marker.rotation;
        }

        private static void Undock(XRGrabInteractable item)
        {
            var body = item.GetComponent<Rigidbody>();
            body.isKinematic = false; body.useGravity = true;
        }

        private void ApplyCookieMaterial(Material material)
        {
            foreach (var renderer in cookieRenderers)
                renderer.sharedMaterials = renderer.sharedMaterials.Select(_ => material).ToArray();
        }

        private void Error(string code, TrainingScoreItem item, string message)
        {
            if (!practicing && stage != BakingStage.Complete && score.Record(stage.ToString(), code, item, message)) PlayTone();
            Notice(message);
        }

        private void Notice(string message)
        {
            feedback = message; feedbackUntil = Time.unscaledTime + 3.5f;
        }

        private void PlayTone()
        {
            if (feedbackAudio && chime) feedbackAudio.PlayOneShot(chime, .72f);
        }

        private void Transition(BakingStage next)
        {
            Debug.Log("[Bakery] Stage " + next);
            stage = next; feedback = ""; feedbackUntil = 0;
            if (stage == BakingStage.BurnAid && !practicing && feedbackAudio)
                feedbackAudio.PlayOneShot(sizzle, .85f);
            else PlayTone();
            if (!panel) return;
            switch (stage)
            {
                case BakingStage.WetQuiz:
                    panel.SetQuestion(1, correct => { if (correct) DryAnswer(); else WrongAnswer(); },
                        "Plug in quickly", "Use a dry hand", "Wipe on clothes");
                    break;
                case BakingStage.BurnAid when practicing:
                    panel.SetActions(("End practice", EndPractice)); break;
                case BakingStage.AidQuestion:
                    panel.SetQuestion(0, AnswerAid, "Get help now", "Wait only", "Use ice");
                    break;
                case BakingStage.Complete:
                    panel.Finish(score,Badges,burnedThisRound?"You completed first aid.":"You kept both hands safe!",ChoosePracticeHand);
                    break;
                default: panel.SetActions(); break;
            }
        }

        private void UpdateDisplays()
        {
            mixerDisplay.text = !plugged ? "" : mixerRunning ? $"MIXING {Mathf.CeilToInt(Mathf.Max(0, mixingSeconds - mixElapsed))} s" :
                spinDown > 0 ? "STOPPING..." : "MIXER OFF";
            string readout = stage==BakingStage.LoadOven && temperature==170 && minutes==12 ?
                (warmup>=4 ? "READY" : door.Angle>7f ? "CLOSE DOOR" : $"PREHEAT {Mathf.RoundToInt(Mathf.Lerp(22,170,warmup/4))} C") :
                heating ? $"HEATING {Mathf.CeilToInt(Mathf.Max(0, bakingSeconds - bakeElapsed))} s" :
                hot ? "OFF / TRAY HOT" : "OVEN OFF";
            ovenDisplay.text = $"{temperature} C / {minutes} MIN\n{readout}";
        }

        private void UpdateGuide()
        {
            if (guide == null) return;
            Transform target = stage switch
            {
                BakingStage.HandWash => WashGuide(),
                BakingStage.Connect => plug.isSelected ? outlet : plug.transform,
                BakingStage.WetQuiz => panel.ActionRow,
                BakingStage.DryHands => TowelGuide(),
                BakingStage.Unplug => plug.transform,
                BakingStage.Ingredients => IngredientGuide(),
                BakingStage.MixReady => !bowlDocked ? bowlSeat : guard.Angle > 6f ? guard.GetAttachTransform(null) : mixerStart.transform,
                BakingStage.MixerSafety => mixerStop.transform,
                BakingStage.MixerStopped => guard.GetAttachTransform(null),
                BakingStage.MoveDough => dough.isSelected || bowl.isSelected ? formingTarget :
                    BowlAccessible() ? dough.transform : guard.GetAttachTransform(null),
                BakingStage.Forming when FetchTray => tray.isSelected ? trayWorktop : tray.transform,
                BakingStage.Forming when falling>=0 => null,
                BakingStage.Forming => !Rolled ? pin.isSelected ? rolledDough.transform : pin.transform : !cutter.isSelected ? cutter.transform : cutLoaded
                    ? slots.FirstOrDefault(slot => !cookies[System.Array.IndexOf(slots, slot)].activeSelf) : nextStamp,
                BakingStage.LoadOven when temperature != 170 => ovenTemp.transform,
                BakingStage.LoadOven when minutes != 12 => ovenTime.transform,
                BakingStage.LoadOven when warmup < 4f => door.Angle > 7f ? door.GetAttachTransform(null) : ovenDisplay.transform,
                BakingStage.LoadOven => dock != Dock.Oven ? door.Angle < 30f ? door.GetAttachTransform(null) : tray.isSelected ? ovenSlot : tray.transform :
                    door.Angle > 7f ? door.GetAttachTransform(null) : ovenStart.transform,
                BakingStage.BurntStop => ovenStop.transform,
                BakingStage.TakeBurnt or BakingStage.TakeGood => (!c3 || burnedThisRound) && !BothMitts ? mitts.FirstOrDefault(m => m.gameObject.activeSelf)?.transform :
                    door.Angle < 30f && dock == Dock.Oven ? door.GetAttachTransform(null) : stage == BakingStage.TakeGood && tray.isSelected ? coolingSlot : tray.transform,
                BakingStage.CoolGood => coolingSlot,
                BakingStage.Discard when !BothMitts => mitts.FirstOrDefault(m => m.gameObject.activeSelf)?.transform,
                BakingStage.Discard when !LidOpen => binHandle,
                BakingStage.Discard => tray.isSelected || tipping ? discardTarget : tray.transform,
                BakingStage.BurnAid => tapOn ? waterTarget : waterAim,
                BakingStage.AidQuestion => aidAnswerCorrect ? waterAim : panel.ActionRow,
                BakingStage.Deliver => tray.isSelected ? deliverySlot : tray.transform,
                _ => null
            };
            if (!target) { guide.Hide(); return; }
            DrawGuide(target);
        }

        private Transform IngredientGuide()
        {
            if (NeedPowder && !Weighing) return bowl.isSelected ? scale.Platform : bowl.transform;
            if (cupIngredient != 0) return cup.isSelected ? ingredientTarget : cup.transform;
            if ((ingredients & (Flour | Sugar)) != (Flour | Sugar))
            {
                bool first = (ingredients & Flour)==0;
                var lid = first ? flourLid : sugarLid;
                var mouth = first ? flourMouth : sugarMouth;
                if (Near(lid,mouth,.061f)) return lid;
                if (cup.isSelected) return mouth;
                return cup.transform;
            }
            if ((ingredients & Butter)==0 && !sliced) return knife.isSelected ? block.transform : knife.transform;
            if (!BowlAccessible()) return guard.GetAttachTransform(null);
            var solid=(ingredients & Butter)==0 ? pat : eggs.FirstOrDefault(e=>e.isSelected) ?? eggs.FirstOrDefault(e=>e.gameObject.activeSelf);
            return solid && !solid.isSelected ? solid.transform : ingredientTarget;
        }

        private string PrepStep()
        {
            if (NeedPowder && !Weighing) return bowl.isSelected ? "Set the bowl on the scale. It will reset to 0 g." :
                "Take the mixing bowl to the scale first.";
            if (cupIngredient!=0) return cupIngredient==Flour ? "Tip the cup into the bowl for 120 g of flour." :
                "Tip the cup into the bowl for 50 g of sugar.";
            if (NeedPowder)
            {
                bool first=(ingredients & Flour)==0;
                var lid=first ? flourLid : sugarLid;
                var mouth=first ? flourMouth : sugarMouth;
                string name=first ? "flour" : "sugar";
                if (Near(lid,mouth,.061f)) return $"Open the {name} jar.";
                return first ? "Scoop flour once with the cup (120 g)." : "Scoop sugar once with the cup (50 g).";
            }
            if ((ingredients & Butter)==0 && !sliced) return "Grip the small knife. Cut the butter.";
            if (!BowlAccessible()) return "Lift mixer head or remove bowl.";
            if ((ingredients & Butter)==0) return "Drop cut slice into open bowl.";
            return "Tap the egg on the bowl rim or press the trigger above it.";
        }

        private int Badges => (c1?1:0)|(c2?2:0)|(c3?4:0)|(washed?8:0)|(powerPassed?16:0);

        private void ShowRecipe()
        {
            if (!panel || stage==BakingStage.Complete) return;
            Pic food=(ingredients&Flour)==0?Pic.Flour:(ingredients&Sugar)==0?Pic.Sugar:
                (ingredients&Butter)==0?sliced?Pic.Butter:Pic.Knife:Pic.Egg;
            (string title,int step,Pic art,bool alert)=stage switch
            {
                BakingStage.Ingredients when NeedPowder && !Weighing => ("Weigh the ingredients",1,Pic.Mixer,false),
                BakingStage.Ingredients => ("Let's make cookies!",1,food,false),
                BakingStage.HandWash => ("Sticky hands!",1,wash==WashStep.CleanTool && ReplaceButter?Pic.Bin:Pic.Wash,true),
                BakingStage.Connect => ("Power up",2,Pic.Plug,false),
                BakingStage.WetQuiz => ("Wet hands!",2,Pic.Bolt,true),
                BakingStage.DryHands => ("Time to dry",2,used?Pic.Bin:Pic.Towel,false),
                BakingStage.Unplug => ("Power off",2,Pic.Plug,true),
                BakingStage.MixerSafety => ("Watch the mixer!",2,Pic.Mixer,true),
                BakingStage.MixReady or BakingStage.Mixing or BakingStage.MixerStopped => ("Mix the dough",2,Pic.Mixer,false),
                BakingStage.MoveDough => ("To the board",3,Pic.Roll,false),
                BakingStage.Forming => (Rolled?"Make cookie stars":"Roll a circle",3,Rolled?Pic.Star:Pic.Roll,false),
                BakingStage.LoadOven or BakingStage.Baking => ("Time to bake",4,Pic.Oven,false),
                BakingStage.BurntStop => ("Burnt cookies!",4,Pic.Warning,true),
                BakingStage.TakeBurnt => ("Hot tray!",5,Pic.Mitt,true),
                BakingStage.Discard => ("Empty the hot tray",5,Pic.Bin,true),
                BakingStage.BurnAid or BakingStage.AidQuestion => (practicing?"First aid practice":"Ouch! A burn!",5,Pic.Heart,true),
                BakingStage.TakeGood => ("Cookies are ready!",5,Pic.Tray,false),
                BakingStage.CoolGood => ("Let it cool",5,Pic.Clock,false),
                _ => ("Serve your cookies",6,Pic.Cookie,false)
            };
            string tip=Time.unscaledTime<feedbackUntil?feedback:"";
            if(string.IsNullOrEmpty(tip))
            {
                if(stage==BakingStage.Connect) tip=wetMask!=0?"Use a dry hand. Tissues are left of the sink.":"Use a dry hand.";
                if(stage==BakingStage.BurnAid && tapOn) tip="Real first aid: 20 minutes. Ask an adult for help.";
                if(stage==BakingStage.Forming && (protectedHands[0] || protectedHands[1]))
                    tip=trayHand ? "Squeeze and release Grip to set the tray down." : "Grip the other hand's mitt to take it off.";
                if(stage==BakingStage.LoadOven) tip="Butter cookies   /   170 °C   /   12 min";
            }
            panel.Task(title,step,art,Instruction(),tip,alert,practicing?0:Badges,stage==BakingStage.Ingredients?ingredients:-1);
        }

        private string Instruction() => stage switch
        {
            BakingStage.HandWash => WashPrompt(),
            BakingStage.Connect => plug.isSelected ? "Line up the plug with the socket." : "Find the plug by the mixer.",
            BakingStage.WetQuiz => "Your "+HandLabel(wetPlugHand)+" hand is wet. How can you plug in safely?",
            BakingStage.DryHands => DryPrompt(),
            BakingStage.Unplug => "All still! Grip the plug and pull it out.",
            BakingStage.Ingredients => PrepStep(),
            BakingStage.MixReady => !bowlDocked ? "Place bowl back under mixer and release." : guard.Angle>6f ? "Lower the mixer head to close the guard." : "Press green START on the mixer.",
            BakingStage.Mixing => "The mixer is spinning. Keep hands away!",
            BakingStage.MixerSafety => "Press red STOP. Wait for the mixer to stop.",
            BakingStage.MixerStopped => "Grip the clear tab and lift the mixer head.",
            BakingStage.MoveDough when dough.isSelected => "Lower the dough onto the wooden board to snap it in place.",
            BakingStage.MoveDough when bowl.isSelected => "Tilt the bowl over the wooden board to tip out the dough.",
            BakingStage.MoveDough => BowlAccessible() ? "Take the dough to the board or tip the bowl over it." : "Grip the clear tab and lift the mixer head.",
            BakingStage.Forming when FetchTray => tray.isSelected ? "Set the tray flat beside the dough." : "Find your empty tray. Bring it back for the next stars.",
            BakingStage.Forming when !Rolled => $"Grip rolling pin. Roll back and forth over dough. {Mathf.RoundToInt(travel/.42f*100)}%",
            BakingStage.Forming => cutLoaded ? "Lift the filled star over the tray. It releases automatically." : $"Press into fresh dough, clear of the holes.  {portions}/{slots.Length}",
            BakingStage.LoadOven when temperature!=170 || minutes!=12 => "Set TEMP to 170 and TIME to 12.",
            BakingStage.LoadOven when warmup<4f => door.Angle>7f ? "Close the middle door to preheat." : $"Warming up! Wait {Mathf.CeilToInt(4f-warmup)} s for READY.",
            BakingStage.LoadOven when dock!=Dock.Oven => "Open the middle door. Carry the full tray to the opening. It snaps onto the rack.",
            BakingStage.LoadOven => "Close the middle oven door and press START on the oven.",
            BakingStage.Baking => $"Baking (accelerated)  {Mathf.CeilToInt(Mathf.Max(0, bakingSeconds - bakeElapsed))} seconds.",
            BakingStage.BurntStop => "The cookies burnt! Press STOP on the oven.",
            BakingStage.TakeBurnt when BothMitts => door.Angle<30f?"Stand to the side. Open the oven.":"Reach inside and take the tray.",
            BakingStage.TakeBurnt => "Put on both mitts. Open the door from the side.",
            BakingStage.Discard => DiscardInstruction(),
            BakingStage.BurnAid => AidInstruction(),
            BakingStage.AidQuestion => aidAnswerCorrect ? "Correct. Turn off the tap to finish the first-aid exercise." :
                "What should you do for a bad burn?",
            BakingStage.TakeGood when tray.isSelected => "Set the hot tray on the cooling rack.",
            BakingStage.TakeGood when burnedThisRound && !BothMitts => "First aid complete. Put on both mitts, then take the tray to the cooling rack.",
            BakingStage.TakeGood => "Open from the side. Take the tray to the cooling rack.",
            BakingStage.CoolGood => $"Keep the tray on the cooling rack until cool. {Mathf.CeilToInt(Mathf.Max(0, coolingSeconds - coolElapsed))} s.",
            BakingStage.Deliver => "Carry your cool cookies to the serving table!",
            _ => ""
        };
    }
}
