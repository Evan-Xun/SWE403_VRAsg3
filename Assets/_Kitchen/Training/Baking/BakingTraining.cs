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
        Forming, LoadOven, Baking, BurntStop, TakeBurnt, CoolBurnt, Discard, BurnAid, AidQuestion,
        TakeGood, CoolGood, Deliver, Complete }

    [DisallowMultipleComponent]
    public sealed class BakingTraining : MonoBehaviour, IXRSelectFilter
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
        private PlazaLocomotion locomotion;
        private TrainingRoundPanel panel;
        private AudioSource audio;
        private AudioClip chime;
        private TrainingRoundScore score;
        private int ingredients, cupIngredient, portions, temperature = 150, minutes = 8;
        private float cupBaseMass, mixElapsed, bakeElapsed, spinDown, coolElapsed, aidElapsed;
        private bool tared, mixerRunning, heating, hot, burnt, cutLoaded, bowlDocked, c1, c2, c3, active, aidAnswerCorrect;
        private Dock dock, lastDock;
        private BakingStage stage;
        private string feedback = "";
        private float feedbackUntil;
        private bool trayWasHeld, bowlWasHeld;
        private MaterialPropertyBlock skinTint;
        private Renderer[] cookieRenderers;
        private LineRenderer guide;
        private Material guideMaterial;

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
            foreach (var item in GetComponentsInChildren<XRGrabInteractable>(true))
                origins[item] = new Pose(item.transform.localPosition, item.transform.localRotation);
            cupBaseMass = cup.GetComponent<Rigidbody>().mass;
            tray.throwOnDetach = false; bowl.throwOnDetach = false;
            cookieRenderers = cookies.SelectMany(cookie => cookie.GetComponentsInChildren<Renderer>(true)).ToArray();
            foreach (var cookie in cookies) cookie.SetActive(false);
            cupFilling.SetActive(false); bowlFilling.SetActive(false);
            rolledDough.SetActive(false); cutPreview.SetActive(false);
            heatLight.SetActive(false); smoke.SetActive(false); water.SetActive(false);
            mixerDisplay.text = "MIXER OFF"; ovenDisplay.text = "150 C / 8 MIN\nOVEN OFF";
        }

        public void Begin(PlazaLevelRouter levelRouter)
        {
            if (active) return;
            head = levelRouter.PlayerHead.GetComponent<Camera>();
            var rig = head.GetComponentInParent<XROrigin>();
            locomotion = rig.GetComponent<PlazaLocomotion>();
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
            scale.Tared += OnTare; unsubscribe.Add(() => scale.Tared -= OnTare);
            Bind(mixerStart, StartMixer); Bind(mixerStop, StopMixer);
            Bind(ovenTemp, ChangeTemperature); Bind(ovenTime, ChangeTime);
            Bind(ovenStart, StartOven); Bind(ovenStop, StopOven);
            foreach (var solid in butter) BindSolid(solid, Butter);
            foreach (var solid in eggs) BindSolid(solid, Egg);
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
            foreach (var item in new XRBaseInteractable[] { tray, bowl, guard, door })
            {
                item.selectFilters.Add(this);
                unsubscribe.Add(() => item.selectFilters.Remove(this));
            }
            var panelObject = new GameObject("Shared round UI");
            panelObject.transform.SetParent(transform, false);
            panel = panelObject.AddComponent<TrainingRoundPanel>();
            panel.Initialize(head, () => Notice(Instruction()), ReturnProps, () => router.RetryCurrent(),
                router.ReturnToPlaza);
            router.ScreenChanged += OnScreenChanged;
            unsubscribe.Add(() => router.ScreenChanged -= OnScreenChanged);
            var guideObject = new GameObject("Current action pointer");
            guideObject.transform.SetParent(transform, false);
            guide = guideObject.AddComponent<LineRenderer>();
            guideMaterial = new Material(Shader.Find("Sprites/Default"));
            guide.sharedMaterial = guideMaterial;
            guide.useWorldSpace = true; guide.positionCount = 5; guide.startWidth = .008f; guide.endWidth = .008f;
            guide.startColor = guide.endColor = new Color(1f, .76f, .16f);
            guide.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            audio = gameObject.AddComponent<AudioSource>();
            audio.playOnAwake = false; audio.spatialBlend = 0;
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
            active = false;
            foreach (var remove in unsubscribe) remove();
            unsubscribe.Clear(); equipQueue.Clear();
            SetHandRed(0); ReturnMitts();
            if (panel) Destroy(panel.gameObject);
            if (guide) Destroy(guide.gameObject);
            if (guideMaterial) Destroy(guideMaterial);
            if (audio) { audio.Stop(); Destroy(audio); }
            if (chime) Destroy(chime);
            heating = false; mixerRunning = false; spinDown = 0f;
            heatLight.SetActive(false); smoke.SetActive(false); water.SetActive(false);
        }

        private void OnDisable() => End();

        private void Bind(XRSimpleInteractable item, Action action)
        {
            UnityEngine.Events.UnityAction<SelectEnterEventArgs> callback = _ => { if (CanTrain) action(); };
            item.selectEntered.AddListener(callback);
            unsubscribe.Add(() => item.selectEntered.RemoveListener(callback));
        }

        private void BindSolid(XRGrabInteractable item, int ingredient)
        {
            UnityEngine.Events.UnityAction<SelectExitEventArgs> callback = args =>
            {
                if (args.isCanceled || !CanTrain || stage != BakingStage.Ingredients || (ingredients & ingredient) != 0 ||
                    Vector3.Distance(item.transform.position, ingredientTarget.position) > .22f) return;
                if (!BowlAccessible()) { Error("covered-bowl", TrainingScoreItem.Sequence, "Open the splash guard first."); return; }
                consumedSolids.Add(item); AddIngredient(ingredient);
            };
            item.selectExited.AddListener(callback);
            unsubscribe.Add(() => item.selectExited.RemoveListener(callback));
        }

        private void Update()
        {
            if (!CanTrain) return;
            while (equipQueue.Count > 0)
            {
                var request = equipQueue.Dequeue(); Equip(request.mitt, request.hand);
            }
            foreach (var item in consumedSolids)
                if (item.gameObject.activeSelf && !item.isSelected) item.gameObject.SetActive(false);

            UpdateBowl();
            if (stage == BakingStage.Ingredients) UpdateIngredients();
            if (IsMixerRunning || stage == BakingStage.MixerStopped) UpdateMixer(Time.deltaTime);
            if (stage == BakingStage.MoveDough && bowl.isSelected && Near(bowl.transform, formingTarget, .33f) && Tilted(bowl.transform))
            {
                bowlFilling.SetActive(false); rolledDough.SetActive(true);
                Transition(BakingStage.Forming);
            }
            if (stage == BakingStage.Forming) UpdateForming();
            UpdateTray();
            if (stage == BakingStage.Baking)
            {
                bakeElapsed += Time.deltaTime;
                if (bakeElapsed >= bakingSeconds) FinishBake();
            }
            if ((stage == BakingStage.CoolBurnt || stage == BakingStage.CoolGood) && dock == Dock.Cooling)
            {
                coolElapsed += Time.deltaTime;
                if (coolElapsed >= coolingSeconds)
                {
                    hot = false;
                    Transition(burnt ? BakingStage.Discard : BakingStage.Deliver);
                }
            }
            if (stage == BakingStage.Discard && tray.isSelected && Near(tray.transform, discardTarget, .42f) && Tilted(tray.transform))
                DiscardBurnt();

            bool faucetOn = faucet.Angle > Mathf.Lerp(faucet.Limits.x, faucet.Limits.y, .22f);
            water.SetActive(faucetOn);
            if (stage == BakingStage.BurnAid && faucetOn && Tracked(1) && Near(hands[1].transform, waterTarget, .125f))
            {
                aidElapsed += Time.deltaTime;
                SetHandRed(Mathf.Lerp(1f, .25f, AidProgress));
                if (aidElapsed >= aidSeconds) Transition(BakingStage.AidQuestion);
            }
            if (stage == BakingStage.AidQuestion && aidAnswerCorrect && !faucetOn)
            {
                c1 = true; SetHandRed(0);
                Transition(BakingStage.TakeGood);
            }
            DetectUnsafeAttempt(); UpdateDisplays();
            if (panel) panel.Show(Title(), $"Safety drills  {(c2 ? "C2 ✓" : "C2 -")}   {(c3 ? "C3 ✓" : "C3 -")}   {(c1 ? "C1 ✓" : "C1 -")}",
                Instruction(), Time.unscaledTime < feedbackUntil ? feedback : string.Empty,
                stage is BakingStage.MixerSafety or BakingStage.BurntStop or BakingStage.TakeBurnt or
                    BakingStage.CoolBurnt or BakingStage.Discard or BakingStage.BurnAid or BakingStage.AidQuestion);
        }

        private void LateUpdate()
        {
            if (!CanTrain) return;
            if (bowlDocked && !bowl.isSelected) SetDocked(bowl, bowlSeat, true);
            if (dock != Dock.None && !tray.isSelected) SetDocked(tray, Marker(dock), true);
            UpdateGuide();
        }

        private bool CanTrain => active && router && router.ActiveLevelId == 3 && !router.IsGameplayBlocked;

        private void OnScreenChanged(PlazaScreen screen)
        {
            bool visible = screen == PlazaScreen.Exploring;
            if (panel) panel.SetVisible(visible);
            if (visible) return;
            trayWasHeld = false;
            bowlWasHeld = false;
            if (guide) guide.enabled = false;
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
            stage == BakingStage.CoolBurnt || stage == BakingStage.CoolGood;

        private void OnTare()
        {
            if (!CanTrain || stage != BakingStage.Ingredients) return;
            if (cupIngredient == 0 && scale.IsSupported(cup.GetComponent<Rigidbody>()))
            { tared = true; Notice("Cup zeroed. Add one powder portion."); }
            else Notice("Place the empty measuring cup on the scale and zero it.");
        }

        private void UpdateIngredients()
        {
            if (cupIngredient == 0)
            {
                if (flour.isSelected && Tilted(flour.transform) && Near(flourMouth, cupMouth, .20f)) TryFillCup(Flour, flourLid, flourMouth);
                if (sugar.isSelected && Tilted(sugar.transform) && Near(sugarMouth, cupMouth, .20f)) TryFillCup(Sugar, sugarLid, sugarMouth);
            }
            else if (cup.isSelected && Tilted(cup.transform) && Near(cupMouth, ingredientTarget, .24f))
            {
                if (!BowlAccessible()) { Error("covered-bowl", TrainingScoreItem.Sequence, "Open the splash guard before pouring."); return; }
                int ingredient = cupIngredient;
                cupIngredient = 0; tared = false;
                cup.GetComponent<Rigidbody>().mass = cupBaseMass;
                cupFilling.SetActive(false);
                AddIngredient(ingredient);
            }
        }

        private void TryFillCup(int ingredient, Transform lid, Transform mouth)
        {
            if ((ingredients & ingredient) != 0) { Notice("This portion has already been added."); return; }
            if (Near(lid, mouth, .055f))
            { Error("closed-jar", TrainingScoreItem.Sequence, "Remove the jar lid before pouring."); return; }
            if (!tared || !scale.IsSupported(cup.GetComponent<Rigidbody>()))
            { Error("unweighed", TrainingScoreItem.Sequence, "Put the empty cup on the scale and press TARE / ZERO."); return; }
            cupIngredient = ingredient;
            int grams = ingredient == Flour ? 120 : 50;
            cup.GetComponent<Rigidbody>().mass = cupBaseMass + grams / 1000f;
            cupFilling.SetActive(true);
            var fill = ingredient == Flour ? flourFilling : sugarFilling;
            var shape = fill.transform.localScale; shape.y *= .72f; fill.transform.localScale = shape;
            Notice($"Measured {grams} g. Lift the cup and pour into the open mixing bowl.");
            PlayTone();
        }

        private void AddIngredient(int ingredient)
        {
            if ((ingredients & ingredient) != 0) return;
            ingredients |= ingredient;
            bowlFilling.SetActive(true);
            float level = .55f + .12f * new[] { Flour, Sugar, Butter, Egg }.Count(bit => (ingredients & bit) != 0);
            bowlFilling.transform.localScale = new Vector3(.15f, .035f * level, .15f);
            PlayTone(); Notice("Ingredient added.");
            if (ingredients == All) Transition(BakingStage.MixReady);
        }

        private void UpdateBowl()
        {
            if (bowl.isSelected) bowlDocked = false;
            if (!bowl.isSelected && bowlWasHeld)
            {
                bowlDocked = Near(bowl.transform, bowlSeat, .16f);
                if (!bowlDocked) Undock(bowl);
            }
            bowlWasHeld = bowl.isSelected;
        }

        private void StartMixer()
        {
            if (stage != BakingStage.MixReady || ingredients != All || !bowlDocked || bowl.isSelected || guard.Angle > 6f || spinDown > 0)
            { Error("mixer-start", TrainingScoreItem.Sequence, "All four portions, seated bowl and closed guard are required."); return; }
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
                attachment.Rotate(Vector3.up, delta * 520f, Space.Self);
                if (stage == BakingStage.Mixing)
                {
                    mixElapsed += delta;
                    if (mixElapsed >= mixingSeconds) Transition(BakingStage.MixerSafety);
                }
            }
            else if (spinDown > 0)
            {
                attachment.Rotate(Vector3.up, delta * 320f * spinDown / .9f, Space.Self);
                spinDown = Mathf.Max(0, spinDown - delta);
                if (spinDown == 0)
                {
                    if (stage == BakingStage.MixerSafety) { c2 = true; Transition(BakingStage.MixerStopped); }
                    else if (stage == BakingStage.Mixing) Transition(BakingStage.MixReady);
                }
            }
            if (stage == BakingStage.MixerStopped && guard.Angle >= 25f) Transition(BakingStage.MoveDough);
        }

        private void UpdateForming()
        {
            if (!cutter.isSelected) return;
            if (!cutLoaded && rolledDough.activeSelf && Near(cutter.transform, formingTarget, .15f))
            {
                cutLoaded = true; cutPreview.SetActive(true); PlayTone();
                Notice("Cookie shape ready. Move the cutter to an empty tray slot.");
            }
            if (!cutLoaded) return;
            for (int i = 0; i < slots.Length; i++)
            {
                if (cookies[i].activeSelf || !Near(cutter.transform, slots[i], .095f)) continue;
                cookies[i].SetActive(true); cutLoaded = false; cutPreview.SetActive(false);
                portions++; PlayTone();
                if (portions == slots.Length) { rolledDough.SetActive(false); Transition(BakingStage.LoadOven); }
                break;
            }
        }

        private void ChangeTemperature()
        {
            if (stage != BakingStage.LoadOven || heating) { Notice("Set temperature before starting the oven."); return; }
            temperature = temperature >= 200 ? 150 : temperature + 10;
        }

        private void ChangeTime()
        {
            if (stage != BakingStage.LoadOven || heating) { Notice("Set time before starting the oven."); return; }
            minutes = minutes >= 16 ? 8 : minutes + 2;
        }

        private void StartOven()
        {
            if (stage != BakingStage.LoadOven || dock != Dock.Oven || tray.isSelected || door.Angle > 7f || portions != slots.Length ||
                temperature != 170 || minutes != 12)
            { Error("oven-start", TrainingScoreItem.Sequence, "Load the full tray, close the middle door, and set 170 C / 12 MIN."); return; }
            heating = true; bakeElapsed = 0f; hot = true; heatLight.SetActive(true);
            Transition(BakingStage.Baking);
        }

        private void StopOven()
        {
            if (!heating) { Notice("Oven heating is off."); return; }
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
                if (!c1)
                {
                    ReturnMitts(); SetHandRed(1);
                    var device = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
                    if (device.TryGetHapticCapabilities(out var capability) && capability.supportsImpulse)
                        device.SendHapticImpulse(0, .45f, .3f);
                    Transition(BakingStage.BurnAid);
                }
                else Transition(BakingStage.TakeGood);
            }
        }

        private void UpdateTray()
        {
            if (tray.isSelected)
            {
                if (!trayWasHeld) lastDock = dock;
                dock = Dock.None;
            }
            else if (trayWasHeld)
            {
                if (stage == BakingStage.LoadOven && portions == slots.Length && door.Angle >= 30f && Near(tray.transform, ovenSlot, .24f))
                {
                    dock = Dock.Oven; lastDock = dock; Notice("Tray inserted. Close the middle oven door.");
                }
                else if (HotAccess && Near(tray.transform, coolingSlot, .24f))
                {
                    dock = Dock.Cooling; lastDock = dock;
                    if (hot) Transition(burnt ? BakingStage.CoolBurnt : BakingStage.CoolGood);
                }
                else if (stage == BakingStage.Deliver && Near(tray.transform, deliverySlot, .24f))
                {
                    if (c1 && c2 && c3 && !hot && !heating && !IsMixerRunning && !burnt && portions == slots.Length)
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

        private void DiscardBurnt()
        {
            if (!burnt || heating || hot) return;
            Release(tray);
            foreach (var cookie in cookies) cookie.SetActive(false);
            ApplyCookieMaterial(rawCookie);
            portions = 0; coolElapsed = 0; bakeElapsed = 0;
            c3 = true; burnt = false; smoke.SetActive(false);
            dock = Dock.None; lastDock = Dock.None; trayWasHeld = false;
            ResetProp(tray); ReturnMitts(); rolledDough.SetActive(true);
            Transition(BakingStage.Forming);
        }

        private void AnswerAid(bool correct)
        {
            if (stage != BakingStage.AidQuestion) return;
            if (!correct)
            { Error("aid-answer", TrainingScoreItem.Response, "Severe burns need urgent medical help. Never apply ice, butter or toothpaste."); return; }
            aidAnswerCorrect = true;
            panel.SetActions();
            Notice("Correct. Close the tap before returning to the baking station.");
        }

        private void SetHandRed(float value)
        {
            if (skin == null || !skin[1]) return;
            var renderer = skin[1];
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
            wornMitts[hand].SetActive(true);
            skin[hand].enabled = false;
            Notice(BothMitts ? "Both dry oven mitts equipped." : "Equip the other oven mitt.");
            PlayTone();
        }

        private void ReturnMitts()
        {
            for (int i = 0; i < 2; i++)
            {
                if (wornMitts[i]) Destroy(wornMitts[i]);
                wornMitts[i] = null;
                if (wornSources[i])
                {
                    wornSources[i].gameObject.SetActive(true);
                    ResetProp(wornSources[i]);
                }
                wornSources[i] = null; protectedHands[i] = false;
                if (skin != null && skin[i]) skin[i].enabled = true;
            }
        }

        public bool Process(IXRSelectInteractor interactor, IXRSelectInteractable target)
        {
            if (!active) return true;
            int side = Side(interactor);
            if (target == (IXRSelectInteractable)bowl || target == (IXRSelectInteractable)guard)
                return !IsMixerRunning;
            if (target == (IXRSelectInteractable)door)
            {
                if (heating) return false;
                if (hot && HotAccess) return side >= 0 && BothMitts && SafeSide();
                return stage != BakingStage.BurnAid && stage != BakingStage.AidQuestion;
            }
            if (target == (IXRSelectInteractable)tray)
            {
                if (heating || stage == BakingStage.BurnAid || stage == BakingStage.AidQuestion || stage == BakingStage.Complete) return false;
                if (hot) return side >= 0 && protectedHands[side] && BothMitts && HotAccess &&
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
                if (IsMixerRunning && (Near(hand.transform, movingZone, .12f) ||
                    Near(hand.transform, guard.GetAttachTransform(null), .12f) || Near(hand.transform, bowl.transform, .13f)))
                {
                    if (hand.selectInput.ReadIsPerformed())
                        Error("moving-parts", TrainingScoreItem.Recognition, "Stop the mixer and wait for the attachment to become stationary.");
                    else Notice("Warning: moving attachment. Keep hands clear.");
                }
                if (!hand.selectInput.ReadIsPerformed()) continue;
                if (hot && Near(hand.transform, tray.transform, .30f) && !BothMitts)
                    Error("bare-hot-tray", TrainingScoreItem.Habits, "Use both dry oven mitts before touching the hot tray.");
                if (Near(hand.transform, door.GetAttachTransform(null), .21f))
                {
                    if (heating) Error("door-heating", TrainingScoreItem.Recognition, "Stop heating before opening the oven.");
                    else if (hot && HotAccess && !BothMitts) Error("bare-hot-tray", TrainingScoreItem.Habits, "Wear both dry oven mitts.");
                    else if (hot && HotAccess && !SafeSide()) Error("hot-door-front", TrainingScoreItem.Habits, "Stand to the side before opening the hot oven.");
                }
            }
        }

        private void ReturnProps()
        {
            if (!active || stage == BakingStage.Complete) return;
            foreach (var item in origins.Keys)
            {
                if (!item || item.isSelected || consumedSolids.Contains(item) || wornSources.Contains(item) ||
                    item == tray || item == bowl || item.TryGetComponent<BakingJarLid>(out _)) continue;
                ResetProp(item);
            }
            foreach (var lid in GetComponentsInChildren<BakingJarLid>(true)) lid.ReturnToSeat();
            if (!tray.isSelected && dock == Dock.None)
            {
                if (lastDock != Dock.None) dock = lastDock;
                else if (!hot) ResetProp(tray);
            }
            if (!bowl.isSelected && !bowlDocked) { bowlDocked = true; SetDocked(bowl, bowlSeat, true); }
            if (!hot && !tray.isSelected) ReturnMitts();
            Notice("Loose props returned. Food and safety states are preserved.");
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
            if (score.Record(stage.ToString(), code, item, message)) PlayTone();
            Notice(message);
        }

        private void Notice(string message)
        {
            feedback = message; feedbackUntil = Time.unscaledTime + 3.5f;
        }

        private void PlayTone()
        {
            if (audio && chime) audio.PlayOneShot(chime, .72f);
        }

        private void Transition(BakingStage next)
        {
            stage = next; feedback = ""; feedbackUntil = 0;
            PlayTone();
            if (!panel) return;
            switch (stage)
            {
                case BakingStage.BurnAid:
                    panel.SetActions(("Go to sink", () => locomotion.PlaceAt(sinkStand))); break;
                case BakingStage.AidQuestion:
                    panel.SetActions(("Seek urgent help", () => AnswerAid(true)), ("Wait only", () => AnswerAid(false)), ("Use ice", () => AnswerAid(false))); break;
                case BakingStage.TakeGood:
                case BakingStage.TakeBurnt:
                    panel.SetActions(("Oven side", () => locomotion.PlaceAt(ovenSide))); break;
                case BakingStage.Complete:
                    panel.SetActions(); panel.Results(true); break;
                default: panel.SetActions(); break;
            }
        }

        private void UpdateDisplays()
        {
            mixerDisplay.text = mixerRunning ? $"MIXING {Mathf.CeilToInt(Mathf.Max(0, mixingSeconds - mixElapsed))} s" :
                spinDown > 0 ? "STOPPING..." : "MIXER OFF";
            string readout = heating ? $"HEATING {Mathf.CeilToInt(Mathf.Max(0, bakingSeconds - bakeElapsed))} s" :
                hot ? "OFF / TRAY HOT" : "OVEN OFF";
            ovenDisplay.text = $"{temperature} C / {minutes} MIN\n{readout}";
        }

        private void UpdateGuide()
        {
            if (!guide) return;
            Transform target = stage switch
            {
                BakingStage.Ingredients => IngredientGuide(),
                BakingStage.MixReady => !bowlDocked ? bowlSeat : guard.Angle > 6f ? guard.GetAttachTransform(null) : mixerStart.transform,
                BakingStage.MixerSafety => mixerStop.transform,
                BakingStage.MixerStopped => guard.GetAttachTransform(null),
                BakingStage.MoveDough => bowl.isSelected ? formingTarget : bowl.transform,
                BakingStage.Forming => !cutter.isSelected ? cutter.transform : cutLoaded
                    ? slots.FirstOrDefault(slot => !cookies[System.Array.IndexOf(slots, slot)].activeSelf) : formingTarget,
                BakingStage.LoadOven => dock != Dock.Oven ? door.Angle < 30f ? door.GetAttachTransform(null) : tray.isSelected ? ovenSlot : tray.transform :
                    door.Angle > 7f ? door.GetAttachTransform(null) : temperature != 170 ? ovenTemp.transform : minutes != 12 ? ovenTime.transform : ovenStart.transform,
                BakingStage.BurntStop => ovenStop.transform,
                BakingStage.TakeBurnt or BakingStage.TakeGood => !BothMitts ? mitts.FirstOrDefault(m => m.gameObject.activeSelf)?.transform :
                    door.Angle < 30f && dock == Dock.Oven ? door.GetAttachTransform(null) : tray.isSelected ? coolingSlot : tray.transform,
                BakingStage.CoolBurnt or BakingStage.CoolGood => coolingSlot,
                BakingStage.Discard => tray.isSelected ? discardTarget : tray.transform,
                BakingStage.BurnAid => faucet.Angle <= Mathf.Lerp(faucet.Limits.x, faucet.Limits.y, .22f) ? faucet.GetAttachTransform(null) : waterTarget,
                BakingStage.AidQuestion when aidAnswerCorrect => faucet.GetAttachTransform(null),
                BakingStage.Deliver => tray.isSelected ? deliverySlot : tray.transform,
                _ => null
            };
            guide.enabled = target != null;
            if (!target) return;
            Vector3 tip = target.position + Vector3.up * .06f;
            Vector3 horizontal = head.transform.right * .043f;
            guide.SetPosition(0, tip + Vector3.up * .15f);
            guide.SetPosition(1, tip);
            guide.SetPosition(2, tip + Vector3.up * .056f - horizontal);
            guide.SetPosition(3, tip);
            guide.SetPosition(4, tip + Vector3.up * .056f + horizontal);
        }

        private Transform IngredientGuide()
        {
            if (cupIngredient != 0) return BowlAccessible() ? cup.isSelected ? ingredientTarget : cup.transform : guard.GetAttachTransform(null);
            if ((ingredients & (Flour | Sugar)) != (Flour | Sugar))
            {
                if (!tared) return cup.isSelected ? scale.transform : cup.transform;
                bool useFlour = (ingredients & Flour) == 0;
                Transform lid = useFlour ? flourLid : sugarLid;
                Transform mouth = useFlour ? flourMouth : sugarMouth;
                var jar = useFlour ? flour : sugar;
                if (Near(lid, mouth, .055f)) return lid;
                return jar.isSelected ? cupMouth : jar.transform;
            }
            if (!BowlAccessible()) return guard.GetAttachTransform(null);
            var solid = (ingredients & Butter) == 0 ? butter.FirstOrDefault(item => item.gameObject.activeSelf) :
                eggs.FirstOrDefault(item => item.gameObject.activeSelf);
            return solid && solid.isSelected ? ingredientTarget : solid ? solid.transform : ingredientTarget;
        }

        private string Title() => stage switch
        {
            BakingStage.Ingredients => "01  INGREDIENTS",
            BakingStage.MixReady or BakingStage.Mixing or BakingStage.MixerStopped => "02  MIX",
            BakingStage.MixerSafety => "C2  MOVING PARTS",
            BakingStage.MoveDough or BakingStage.Forming => "03  SHAPE COOKIES",
            BakingStage.LoadOven or BakingStage.Baking => "04  BAKE",
            BakingStage.BurntStop or BakingStage.TakeBurnt or BakingStage.CoolBurnt or BakingStage.Discard => "C3  BURNED COOKIES",
            BakingStage.BurnAid or BakingStage.AidQuestion => "C1  BURN FIRST AID",
            BakingStage.TakeGood or BakingStage.CoolGood => "05  SAFE UNLOADING",
            BakingStage.Deliver => "06  SERVICE",
            _ => $"LEVEL 3 COMPLETED  |  {score.Stars} STAR{(score.Stars == 1 ? "" : "S")}"
        };

        private string Instruction() => stage switch
        {
            BakingStage.Ingredients => $"Add four portions to the mixing bowl.\nFlour 120 g {Mark(Flour)}   Sugar 50 g {Mark(Sugar)}\nButter {Mark(Butter)}   Egg {Mark(Egg)}\n" +
                (cupIngredient != 0 ? "Pour the measured cup into the bowl." : tared ? "Open a jar and tilt it over the cup." : "Place empty cup on the scale and press TARE / ZERO."),
            BakingStage.MixReady => "Seat the bowl and close the splash guard. Reach for START and press the trigger.",
            BakingStage.Mixing => "The attachment is rotating. Keep hands clear.",
            BakingStage.MixerSafety => "Safety drill: attachment still moving. Stop the mixer and wait until it is completely stationary.",
            BakingStage.MixerStopped => "C2 complete. Open the splash guard.",
            BakingStage.MoveDough => "Grip the bowl, carry it to the forming island and tilt it above the dough board.",
            BakingStage.Forming => $"Press the star cutter into the dough, then move it onto an empty tray position.  {portions}/{slots.Length}",
            BakingStage.LoadOven => "Open the middle oven door. Insert the full tray, close the door, set 170 C / 12 MIN and press START.",
            BakingStage.Baking => $"Baking (accelerated)  {Mathf.CeilToInt(Mathf.Max(0, bakingSeconds - bakeElapsed))} seconds.",
            BakingStage.BurntStop => "Simulated fault: cookies have burned. Stop oven heating.",
            BakingStage.TakeBurnt => "Equip both dry mitts. Stand to the side, open the middle door and place the hot tray on the cooling rack.",
            BakingStage.CoolBurnt => $"Keep the burned tray on the rack until cool. {Mathf.CeilToInt(Mathf.Max(0, coolingSeconds - coolElapsed))} s.",
            BakingStage.Discard => "Grip the cooled tray and tip the burned cookies into the waste bin.",
            BakingStage.BurnAid => $"Simulated right-hand minor burn. Open the tap with the other hand and hold the injured hand in cool running water.\nReal first aid: 20 min. Training {Mathf.RoundToInt(AidProgress * 100)}%. Seek urgent help immediately for severe burns.",
            BakingStage.AidQuestion => aidAnswerCorrect ? "Correct. Turn off the tap to finish the first-aid exercise." :
                "Cooling demonstration complete. Remove nearby loose jewellery. Avoid ice, butter and toothpaste. What should you do for a severe burn?",
            BakingStage.TakeGood => "C1 complete. Equip both dry mitts. Stand to the side, open the middle door and place the hot tray on the cooling rack.",
            BakingStage.CoolGood => $"Keep the tray on the cooling rack until cool. {Mathf.CeilToInt(Mathf.Max(0, coolingSeconds - coolElapsed))} s.",
            BakingStage.Deliver => "Deliver the cooled, golden cookies to the service counter.",
            _ => score.Details() + "\n" + (score.Corrections.Count == 0 ? "All three safety drills passed." :
                $"Review ({score.Corrections.Count}): " + string.Join(" / ", score.Corrections.Take(2)))
        };

        private string Mark(int bit) => (ingredients & bit) != 0 ? "✓" : "-";
    }
}
