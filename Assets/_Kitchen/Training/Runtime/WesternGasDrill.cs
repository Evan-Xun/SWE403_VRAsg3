using System;
using Kitchen.Western;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Kitchen.Training
{
    [DisallowMultipleComponent]
    public sealed class WesternGasDrill : MonoBehaviour
    {
        private enum Outcome { Active, Reported, Ignited }

        private static readonly Vector3 ReportPosition = new(1.20f, 1.23f, -8.40f);
        private static readonly Color Slate = new(.085f, .16f, .20f);
        private static readonly Color Teal = new(.12f, .33f, .34f);
        private static readonly Color Amber = new(.99f, .60f, .24f);
        private static readonly Color Ivory = new(.98f, .94f, .83f);

        private PlazaLevelRouter router;
        private Outcome outcome;
        private KitchenHinge vent, burner;
        private XRSimpleInteractable lightSwitch, extractor, staff, phone;
        private GameObject flash, veil;
        private Transform flashCore;
        private readonly Transform[] sparks = new Transform[8];
        private TrainingRoundPanel safetyCard;
        private bool endingShown;
        private AudioSource leakAudio, effectsAudio;
        private AudioClip hiss, burst;
        private Material drillMaterial, textMaterial;
        private MaterialPropertyBlock surfaces;
        private bool ventOpened, staffWarned, initialized;
        private float outcomeTime;
        private string ignitionAction;

        // The scene component schedules one interruption. A short-lived child owns
        // its switches and effects so returning to the recipe preserves the round.
        private bool interrupt, scheduled;
        private float remaining, initialDial;
        private WesternKitchenTraining chicken;
        private TrainingRoundPanel recipe;
        private readonly System.Collections.Generic.List<Behaviour> suspended = new();

        private void TickSchedule()
        {
            if (!scheduled || !router || router.IsGameplayBlocked || router.IsWesternGasDrill) return;
            if (!chicken || !chicken.CanInterrupt) return;
            remaining -= Time.deltaTime;
            if (remaining > 0) return;
            foreach (var hand in router.PlayerHead.GetComponentInParent<Unity.XR.CoreUtils.XROrigin>()
                .GetComponentsInChildren<UnityEngine.XR.Interaction.Toolkit.Interactors.XRDirectInteractor>())
                if (hand.hasSelection) return;

            scheduled = false;
            router.SetGasEmergency(true);
            var incident = new GameObject("Mid-service gas emergency");
            incident.transform.SetParent(transform, false);
            var drill = incident.AddComponent<WesternGasDrill>();
            drill.interrupt = true;
            drill.recipe = GetComponent<TrainingRoundPanel>();
            if (drill.recipe) drill.recipe.SetVisible(false);
            drill.SuspendTools(transform);
            drill.SuspendTools(router.ActiveLevel.Room);
            Debug.Log("[KitchenXR] Gas emergency during " + router.SelectedWesternLesson);
        }

        private void SuspendTools(Transform root)
        {
            foreach (var item in root.GetComponentsInChildren<XRBaseInteractable>())
            {
                if (!item.enabled || item is KitchenHinge) continue;
                suspended.Add(item);
                item.enabled = false;
            }
        }

        private void RestoreTools()
        {
            foreach (var item in suspended) if (item) item.enabled = true;
            suspended.Clear();
        }

        private void OnDisable() => RestoreTools();

        private void FinishIncident()
        {
            if (!interrupt || outcome != Outcome.Reported)
            {
                router.RetryCurrent();
                return;
            }
            RestoreTools();
            if (recipe) recipe.SetVisible(true);
            router.SetGasEmergency(false);
            Debug.Log("[KitchenXR] Simulated all-clear. Recipe resumed.");
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        private void Start()
        {
            router = GetComponentInParent<KitchenLevel>().Router;
            if (!router) return;
            if (!router.IsWesternGasDrill)
            {
                chicken = GetComponent<WesternKitchenTraining>();
                remaining = UnityEngine.Random.Range(45f, 100f);
                scheduled = true;
                return;
            }

            surfaces = new MaterialPropertyBlock();
            drillMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            textMaterial = WesternLessonUi.MakeTextMaterial();
            foreach (var switchgear in router.ActiveLevel.Room.GetComponentsInChildren<KitchenHinge>())
                if (switchgear.name == "Burner 1 Dial")
                    burner = switchgear;

            initialDial = burner ? burner.Angle : 0f;
            BuildControls();
            BuildEffects();
            if (interrupt)
            {
                initialized = true;
                return;
            }
            var start = new GameObject("Opening shift start").transform;
            start.SetParent(transform, false);
            start.localPosition = new Vector3(-.48f, 0f, -1.93f);
            router.PlaceWesternLessonPlayer(start);
            initialized = true;
        }

        private void Update()
        {
            if (scheduled) { TickSchedule(); return; }
            if (!initialized || !router || router.IsGameplayBlocked)
                return;

            if (outcome != Outcome.Active)
            {
                UpdateEnding();
                return;
            }

            if (burner && Mathf.Abs(burner.Angle - initialDial) >= 12f)
            {
                TriggerIgnitionEnding("You operated the stove ignition.");
                return;
            }

            ventOpened |= Mathf.Abs(vent.Angle) >= 44f;
            bool outside = IsAtReportPoint();
            phone.enabled = outside;
            safetyCard.Task(outside?"Call for help":"Smell gas?",0,outside?Pic.Phone:Pic.Warning,
                outside?"Use the practice phone outside.":"Leave the kitchen. Find the blue-green spot outside.",
                outside?"You are at the meeting spot.":staffWarned?"You warned the team. Stay outside.":ventOpened?
                "Gas may still be leaking. Stay away from switches.":"Do not touch switches or appliances.",true);
        }

        private void LateUpdate()
        {
            if (!initialized || !veil.activeSelf || !router.PlayerHead)
                return;

            var head = router.PlayerHead;
            veil.transform.SetPositionAndRotation(head.position + head.forward * .34f, head.rotation);
        }

        private void OnDestroy()
        {
            if (drillMaterial) Destroy(drillMaterial);
            if (textMaterial) Destroy(textMaterial);
            if (hiss) Destroy(hiss);
            if (burst) Destroy(burst);
        }

        private void BuildControls()
        {
            safetyCard=gameObject.AddComponent<TrainingRoundPanel>();
            safetyCard.Initialize(Camera.main,0);

            lightSwitch = ActionPlate("Light switch", "LIGHT SWITCH", new Vector3(1.56f, 1.26f, -2.90f), 180f,
                Slate, () => TriggerIgnitionEnding("You operated an electrical light switch."));
            extractor = ActionPlate("Powered extractor switch", "EXTRACTOR FAN", new Vector3(-1.32f, 1.27f, 2.63f), 0f,
                Slate, () => TriggerIgnitionEnding("You switched on powered ventilation."));
            staff = ActionPlate("Warn staff", "CALL OUT TO STAFF", new Vector3(-.94f, 1.22f, -3.02f), 180f,
                Teal, () => staffWarned = true);
            BuildManualVent();

            var sign = Panel("Outdoor assembly point", new Vector3(1.20f, 1.64f, -8.51f),
                Quaternion.Euler(0, 180, 0), new Vector3(.97f, .27f, .033f), Teal);
            AddText(sign.transform, "Outdoor report point label", "OUTDOOR REPORT POINT",
                new Vector3(0, 0, -.022f), .010f, Ivory);
            Block(transform, "Safe area floor marker", PrimitiveType.Cube, new Vector3(1.20f, -.058f, -8.03f),
                new Vector3(1.60f, .012f, 1.30f), Teal);
            phone = ActionPlate("Outdoor simulated report", "SIMULATE REPORT", ReportPosition, 180f, Teal, Report);
            phone.enabled = false;

        }

        private void BuildManualVent()
        {
            var housing = Panel("Manual exterior vent housing", new Vector3(.93f, 1.34f, -3.06f),
                Quaternion.identity, new Vector3(.52f, .44f, .046f), Slate);
            AddText(housing.transform, "Vent label", "MANUAL VENT",
                new Vector3(0f, .30f, .041f), .008f, Ivory)
                .transform.localRotation = Quaternion.Euler(0, 180, 0);
            AddText(housing.transform, "Vent interaction", "Grip and turn the handle",
                new Vector3(0f, -.272f, .041f), .0062f, Ivory)
                .transform.localRotation = Quaternion.Euler(0, 180, 0);

            var pivot = new GameObject("Manual vent sash");
            pivot.SetActive(false);
            pivot.transform.SetParent(housing.transform, false);
            pivot.transform.localPosition = new Vector3(-.202f, 0f, .043f);
            Block(pivot.transform, "Vent sash", PrimitiveType.Cube, new Vector3(.204f, 0f, 0f),
                new Vector3(.41f, .33f, .034f), Teal);
            for (int i = -1; i <= 1; i++)
                Block(pivot.transform, "Vent louver", PrimitiveType.Cube, new Vector3(.200f, i * .080f, .027f),
                    new Vector3(.34f, .023f, .031f), Ivory);
            var handle = Block(pivot.transform, "Vent turn handle", PrimitiveType.Cube, new Vector3(.377f, 0f, .063f),
                new Vector3(.059f, .092f, .069f), Amber);
            var contact = handle.GetComponent<BoxCollider>();
            contact.isTrigger = true;
            contact.enabled = true;
            vent = pivot.AddComponent<KitchenHinge>();
            vent.Configure(handle.transform, Vector3.up, new Vector2(-88f, 0f), true);
            vent.colliders.Add(contact);
            pivot.SetActive(true);
        }

        private void BuildEffects()
        {
            Vector3 center = burner ? transform.InverseTransformPoint(burner.transform.position) + new Vector3(0, .36f, .20f)
                : new Vector3(-.96f, 1.1f, 3f);
            flash = new GameObject("Scripted ignition burst");
            flash.transform.SetParent(transform, false);
            flash.transform.localPosition = center;
            flashCore = Block(flash.transform, "Brief ignition glow", PrimitiveType.Sphere, Vector3.zero,
                new Vector3(.43f, .54f, .43f), Amber).transform;
            for (int i = 0; i < sparks.Length; i++)
                sparks[i] = Block(flash.transform, "Ignition spark", PrimitiveType.Sphere, Vector3.zero,
                    Vector3.one * .04f, i % 2 == 0 ? Ivory : Amber).transform;
            flash.SetActive(false);
            veil = Block(transform, "Brief fade", PrimitiveType.Quad, Vector3.zero,
                new Vector3(1.76f, 1.76f, 1f), new Color(.12f, .08f, .065f));
            veil.SetActive(false);

            var audioPoint = new GameObject("Simulated leak audio");
            audioPoint.transform.SetParent(transform, false);
            audioPoint.transform.localPosition = center;
            leakAudio = audioPoint.AddComponent<AudioSource>();
            hiss = MakeSound("Drill hiss", 1.1f, false);
            leakAudio.clip = hiss;
            leakAudio.loop = true;
            leakAudio.volume = .09f;
            leakAudio.spatialBlend = 1f;
            leakAudio.maxDistance = 8f;
            leakAudio.Play();
            effectsAudio = gameObject.AddComponent<AudioSource>();
            effectsAudio.volume = .23f;
            burst = MakeSound("Drill ignition cue", .36f, true);
        }

        private bool IsAtReportPoint()
        {
            var head = router.PlayerHead;
            if (!head) return false;
            Vector3 position = transform.InverseTransformPoint(head.position);
            return position.z < -7.65f && Mathf.Abs(position.x - ReportPosition.x) < 1.05f &&
                Mathf.Abs(position.z - ReportPosition.z) < 1.12f;
        }

        private void Report()
        {
            if (outcome != Outcome.Active || !IsAtReportPoint())
                return;
            outcome = Outcome.Reported;
        }

        private void TriggerIgnitionEnding(string action)
        {
            if (outcome != Outcome.Active)
                return;

            outcome = Outcome.Ignited;
            ignitionAction = action;
            outcomeTime = Time.unscaledTime;
            effectsAudio.PlayOneShot(burst);
        }

        private void UpdateEnding()
        {
            if (endingShown || !router.PlayerHead)
                return;
            leakAudio.Stop();
            phone.enabled = false;
            staff.enabled = false;
            lightSwitch.enabled = false;
            extractor.enabled = false;
            vent.enabled = false;

            if (outcome == Outcome.Ignited)
            {
                float elapsed = Time.unscaledTime - outcomeTime;
                UpdateIgnitionEffect(elapsed);
                veil.SetActive(elapsed >= .16f && elapsed < .68f);
                if (elapsed < .68f)
                    return;
                safetyCard.Task("Try again",0,Pic.Warning,ignitionAction+" Leave without touching switches.","",true);
            }
            else
            {
                safetyCard.Task("Great job!",0,Pic.Check,interrupt?
                    "You called from outside! The team says it is safe to go back.":
                    "You called from outside! Wait for the team to say it is safe.");
            }
            endingShown=true;
            safetyCard.SetActions((interrupt && outcome==Outcome.Reported?"Keep cooking":"Try again",FinishIncident),
                ("Plaza",router.ReturnToPlaza));
        }

        private void UpdateIgnitionEffect(float elapsed)
        {
            const float burstDuration = .26f;
            flash.SetActive(elapsed < burstDuration);
            if (!flash.activeSelf)
                return;

            float progress = Mathf.Clamp01(elapsed / burstDuration);
            flashCore.localScale = new Vector3(.65f, .85f, .65f) * Mathf.Lerp(.36f, 1f, progress);
            for (int i = 0; i < sparks.Length; i++)
            {
                float angle = i * 2.39996f;
                var direction = new Vector3(Mathf.Cos(angle), .55f + (i % 3) * .20f, Mathf.Sin(angle));
                sparks[i].localPosition = direction * Mathf.Lerp(.13f, .66f, progress);
                sparks[i].localScale = new Vector3(.055f, .10f, .055f) * (1f - progress * .72f);
            }
        }

        private static AudioClip MakeSound(string title, float seconds, bool impact)
        {
            const int rate = 22050;
            var samples = new float[Mathf.RoundToInt(seconds * rate)];
            var random = new System.Random(42);
            float filtered = 0f;
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / (float)rate;
                float noise = (float)(random.NextDouble() * 2d - 1d);
                filtered = Mathf.Lerp(filtered, noise, impact ? .12f : .25f);
                samples[i] = impact
                    ? (filtered * .51f + Mathf.Sin(t * 155f) * .26f) * Mathf.Exp(-13f * t)
                    : filtered * .55f * Mathf.Min(1f, Mathf.Min(t, seconds - t) * 70f);
            }
            var clip = AudioClip.Create(title, samples.Length, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private GameObject Panel(string title, Vector3 at, Quaternion rotation, Vector3 size, Color color)
        {
            var root = new GameObject(title);
            root.transform.SetParent(transform, false);
            root.transform.SetLocalPositionAndRotation(at, rotation);
            WesternLessonUi.RaySurface(Block(root.transform, title + " face", PrimitiveType.Cube, Vector3.zero, size, color));
            return root;
        }

        private XRSimpleInteractable ActionPlate(string title, string label, Vector3 point, float yaw, Color color, Action action)
        {
            var anchor = new GameObject(title + " mount").transform;
            anchor.SetParent(transform, false);
            anchor.SetLocalPositionAndRotation(point, Quaternion.Euler(0, yaw, 0));
            return PanelAction(anchor, title, label, Vector3.zero, color, action);
        }

        private XRSimpleInteractable PanelAction(Transform parent, string title, string label, Vector3 point,
            Color color, Action action)
        {
            var button = Block(parent, title, PrimitiveType.Cube, point, new Vector3(.51f, .142f, .043f), color);
            AddText(parent, title + " caption", label, point + Vector3.back * .026f, .0067f, Ivory);
            return WesternLessonUi.BindAction(button, action);
        }

        private GameObject Block(Transform parent, string title, PrimitiveType shape, Vector3 at, Vector3 size, Color color)
        {
            var item = GameObject.CreatePrimitive(shape);
            item.name = title;
            item.transform.SetParent(parent, false);
            item.transform.localPosition = at;
            item.transform.localScale = size;
            item.GetComponent<Collider>().enabled = false;
            var renderer = item.GetComponent<Renderer>();
            renderer.sharedMaterial = drillMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            surfaces.SetColor("_BaseColor", color);
            renderer.SetPropertyBlock(surfaces);
            return item;
        }

        private TextMesh AddText(Transform parent, string title, string text, Vector3 at, float size, Color color) =>
            WesternLessonUi.AddText(parent, title, text, at, size, color, textMaterial);
    }
}
