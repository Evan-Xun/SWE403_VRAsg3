using System;
using System.Collections.Generic;
using Kitchen.Western;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Kitchen.Training
{
    [DisallowMultipleComponent]
    public sealed class WesternPastaLesson : MonoBehaviour
    {
        private enum Step
        {
            Uncover, Fill, CloseTap, SetPot, Heat, Boil, AddPasta, Stir, Cook, HeatOff,
            Drain, SetForSauce, Sauce, Mix, Plate, Serve, Complete
        }

        private static readonly Color Ivory = new(.98f, .94f, .83f);
        private static readonly Color Navy = new(.085f, .16f, .20f);
        private static readonly Color Water = new(.34f, .70f, .80f);
        private static readonly Color Pasta = new(.95f, .72f, .29f);
        private static readonly Color Tomato = new(.72f, .23f, .10f);

        private KitchenLevel level;
        private Transform room;
        private KitchenHinge faucet, burner;
        private Transform basin, burnerSpot, pass;
        private XRGrabInteractable pot, lid, plate, dryBowl, spoon, sauceCup;
        private GameObject tapStream, waterInPot, boilBubbles, potPasta, platedPasta, serve, next, guide;
        private GameObject burnerMark, prepMark;
        private Transform potFood;
        private TrainingRoundPanel roundPanel;
        private Material surface;
        private MaterialPropertyBlock tint;
        private Step step;
        private float timeAtStation, stirTravel;
        private Vector3 previousStirPoint;
        private bool spoonInPot, initialized;
        private string serviceFeedback;
        private readonly Dictionary<XRGrabInteractable, Pose> toolHomes = new();

        private Vector3 SinkPoint => basin.position + room.up * .08f;
        private Vector3 DrainPoint => basin.position + room.right * .20f + room.up * .13f;
        private Vector3 MixPoint => room.TransformPoint(-1.60f, .907f, 3.25f);
        private Vector3 PotCentre => pot.transform.TransformPoint(0f, .132f, 0f);
        private bool TapOpen => Mathf.Abs(faucet.Angle) >= 10f;
        private bool HeatOn => Mathf.Abs(burner.Angle) >= 12f;
        private bool PotOnBurner => !pot.isSelected && Upright(pot.transform) &&
            Near(pot.transform.position, burnerSpot.position, .16f);
        private bool PotOnPrep => !pot.isSelected && Upright(pot.transform) &&
            Near(pot.transform.position, MixPoint, .22f);

        private void Start()
        {
            level = GetComponentInParent<KitchenLevel>();
            if (!level.Router || level.Router.SelectedWesternLesson != WesternLesson.TomatoPasta)
                return;

            room = level.Room;
            basin = Find("Wash Basin Position");
            pass = Find("Finished Plate Placement");
            pot = Find("Saucepan").GetComponent<XRGrabInteractable>();
            lid = Find("Saucepan Lid").GetComponent<XRGrabInteractable>();
            plate = Find("Serving Plate").GetComponent<XRGrabInteractable>();
            faucet = Find("Faucet Lever Hinge").GetComponent<KitchenHinge>();
            burner = Find("Burner 4 Dial").GetComponent<KitchenHinge>();
            burnerSpot = new GameObject("Pasta burner 4 placement").transform;
            burnerSpot.SetParent(transform, false);
            var fryingPan = Find("Pan Placement");
            burnerSpot.position = fryingPan.position + room.right * .525f + room.up * .045f;
            pot.selectExited.AddListener(OnPotReleased);

            surface = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            tint = new MaterialPropertyBlock();
            BuildIngredients();
            foreach (var tool in new[] { pot, lid, plate, dryBowl, spoon, sauceCup })
                toolHomes.Add(tool, new Pose(tool.transform.position, tool.transform.rotation));
            BuildGuide();
            var start = new GameObject("Pasta lesson start").transform;
            start.SetParent(transform, false);
            start.localPosition = new Vector3(.48f, 0f, -1.91f);
            level.Router.PlaceWesternLessonPlayer(start);
            initialized = true;
        }

        private void OnDisable()
        {
            if (pot) pot.selectExited.RemoveListener(OnPotReleased);
        }

        private void OnDestroy()
        {
            if (surface) Destroy(surface);
        }

        private void OnPotReleased(UnityEngine.XR.Interaction.Toolkit.SelectExitEventArgs args)
        {
            var body = pot.GetComponent<Rigidbody>();
            bool onBurner = step >= Step.SetPot && step <= Step.HeatOff &&
                Near(pot.transform.position, burnerSpot.position, .16f);
            bool onPrep = step >= Step.SetForSauce && step <= Step.Mix &&
                Near(pot.transform.position, MixPoint, .22f);
            if (args.isCanceled || !Upright(pot.transform) || (!onBurner && !onPrep))
            {
                body.isKinematic = false;
                return;
            }

            // Hold a correctly placed saucepan steady while pouring and stirring ingredients.
            Vector3 destination = onBurner ? burnerSpot.position : MixPoint;
            Quaternion rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(pot.transform.forward, room.up), room.up);
            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            body.isKinematic = true;
            body.position = destination;
            body.rotation = rotation;
            pot.transform.SetPositionAndRotation(destination, rotation);
        }

        private Transform Find(string objectName)
        {
            foreach (var item in room.GetComponentsInChildren<Transform>(true))
                if (item.name == objectName)
                    return item;
            throw new InvalidOperationException("Western room is missing " + objectName);
        }

        private void Update()
        {
            if (!initialized || (level.Router && level.Router.IsGameplayBlocked))
                return;

            RestoreDroppedTools();
            UpdateRecipe(Time.deltaTime);
            RefreshVisuals();
        }

        private void UpdateRecipe(float seconds)
        {
            switch (step)
            {
                case Step.Uncover:
                    if (!lid.isSelected && !Near(lid.transform.position, pot.transform.position, .20f))
                        Advance(Step.Fill);
                    break;
                case Step.Fill:
                    WaitAt(TapOpen && pot.isSelected && Upright(pot.transform) &&
                        Near(pot.transform.position, SinkPoint, .29f), seconds, .85f, Step.CloseTap);
                    break;
                case Step.CloseTap:
                    if (!TapOpen) Advance(Step.SetPot);
                    break;
                case Step.SetPot:
                    if (PotOnBurner) Advance(Step.Heat);
                    break;
                case Step.Heat:
                    if (PotOnBurner && HeatOn) Advance(Step.Boil);
                    break;
                case Step.Boil:
                    WaitAt(PotOnBurner && HeatOn, seconds, 2.5f, Step.AddPasta);
                    break;
                case Step.AddPasta:
                    if (PotOnBurner && HeatOn && IsPouring(dryBowl, PotCentre, .27f))
                    {
                        dryBowl.gameObject.SetActive(false);
                        Advance(Step.Stir);
                    }
                    break;
                case Step.Stir:
                    if (PotOnBurner && HeatOn && StirredEnough()) Advance(Step.Cook);
                    break;
                case Step.Cook:
                    WaitAt(PotOnBurner && HeatOn, seconds, 4f, Step.HeatOff);
                    break;
                case Step.HeatOff:
                    if (!HeatOn) Advance(Step.Drain);
                    break;
                case Step.Drain:
                    if (!HeatOn && IsPouring(pot, DrainPoint, .33f))
                        Advance(Step.SetForSauce);
                    break;
                case Step.SetForSauce:
                    if (PotOnPrep) Advance(Step.Sauce);
                    break;
                case Step.Sauce:
                    if (PotOnPrep && IsPouring(sauceCup, PotCentre, .28f))
                    {
                        sauceCup.gameObject.SetActive(false);
                        foreach (var renderer in potPasta.GetComponentsInChildren<Renderer>(true))
                            Paint(renderer, Tomato);
                        Advance(Step.Mix);
                    }
                    break;
                case Step.Mix:
                    if (PotOnPrep && StirredEnough()) Advance(Step.Plate);
                    break;
                case Step.Plate:
                    if (!HeatOn && IsPouring(pot, plate.transform.position + room.up * .10f, .30f))
                        Advance(Step.Serve);
                    break;
            }
        }

        private void WaitAt(bool ready, float seconds, float duration, Step nextStep)
        {
            if (!ready)
                return;

            timeAtStation += seconds;
            if (timeAtStation >= duration)
                Advance(nextStep);
        }

        private void Advance(Step nextStep)
        {
            step = nextStep;
            timeAtStation = 0f;
            stirTravel = 0f;
            spoonInPot = false;
            serviceFeedback = null;
        }

        private static bool Upright(Transform item) => Vector3.Dot(item.up, Vector3.up) > .83f;
        private static bool Near(Vector3 a, Vector3 b, float radius) => (a - b).sqrMagnitude < radius * radius;

        private static bool IsPouring(XRGrabInteractable item, Vector3 destination, float radius) =>
            item.isSelected && Vector3.Dot(item.transform.up, Vector3.up) < .62f &&
            Near(item.transform.position, destination, radius);

        private void RestoreDroppedTools()
        {
            foreach (var entry in toolHomes)
            {
                var tool = entry.Key;
                if (!tool.isActiveAndEnabled || tool.isSelected)
                    continue;

                Vector3 local = room.InverseTransformPoint(tool.transform.position);
                bool recipeProp = tool == dryBowl || tool == spoon || tool == sauceCup;
                bool inaccessible = recipeProp && (local.y < .72f || Mathf.Abs(local.x) > 4.4f ||
                    local.z < -4.7f || local.z > 3.6f);
                if (local.y > .16f && !inaccessible)
                    continue;

                Pose pose = entry.Value;
                if (step > Step.Uncover && tool == lid)
                    pose.position += room.right * .25f;
                var body = tool.GetComponent<Rigidbody>();
                body.position = pose.position;
                body.rotation = pose.rotation;
                tool.transform.SetPositionAndRotation(pose.position, pose.rotation);
                if (!body.isKinematic)
                {
                    body.linearVelocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                }
                // Restored recipe props stay at their stations until picked up again.
                if (recipeProp) body.isKinematic = true;
            }
        }

        private bool StirredEnough()
        {
            Vector3 tip = spoon.transform.TransformPoint(0, 0, .116f);
            bool near = spoon.isSelected && Near(tip, PotCentre, .19f);
            if (near && spoonInPot)
                stirTravel += Mathf.Min(Vector3.ProjectOnPlane(tip - previousStirPoint, room.up).magnitude, .06f);
            previousStirPoint = tip;
            spoonInPot = near;
            return stirTravel >= .28f;
        }

        private void BuildIngredients()
        {
            var dry = Utensil("Dry pasta bowl", new Vector3(.48f, .973f, 3.10f), new Vector3(.23f, .090f, .23f));
            Shape(dry.transform, "Pasta bowl", PrimitiveType.Cylinder, Vector3.zero,
                new Vector3(.214f, .033f, .214f), Ivory);
            AddNoodles(dry.transform, Pasta);
            dryBowl = Grab(dry);

            var sauce = Utensil("Tomato sauce cup", new Vector3(-1.35f, .995f, 3.21f), new Vector3(.15f, .14f, .15f));
            Shape(sauce.transform, "Ceramic sauce cup", PrimitiveType.Cylinder, Vector3.zero,
                new Vector3(.14f, .065f, .14f), Ivory);
            Shape(sauce.transform, "Tomato sauce", PrimitiveType.Cylinder, Vector3.up * .066f,
                new Vector3(.114f, .008f, .114f), Tomato);
            sauceCup = Grab(sauce);

            var stirrer = Utensil("Pasta spoon", new Vector3(.13f, .945f, 3.11f), new Vector3(.076f, .041f, .29f));
            var wood = new Color(.58f, .36f, .22f);
            Shape(stirrer.transform, "Spoon handle", PrimitiveType.Cube, Vector3.back * .052f,
                new Vector3(.029f, .028f, .19f), wood);
            Shape(stirrer.transform, "Spoon head", PrimitiveType.Sphere, Vector3.forward * .11f,
                new Vector3(.069f, .032f, .104f), wood);
            spoon = Grab(stirrer);

            var drain = Shape(transform, "Colander", PrimitiveType.Cylinder, transform.InverseTransformPoint(DrainPoint - room.up * .11f),
                new Vector3(.27f, .051f, .27f), new Color(.62f, .68f, .69f));
            for (int i = 0; i < 9; i++)
            {
                float angle = i * 2.39996f;
                Shape(drain.transform.parent, "Colander perforation", PrimitiveType.Sphere,
                    drain.transform.localPosition + new Vector3(Mathf.Cos(angle), .39f, Mathf.Sin(angle)) * .086f +
                    Vector3.up * .018f, Vector3.one * .015f, Navy);
            }

            tapStream = Shape(transform, "Running tap water", PrimitiveType.Cylinder,
                transform.InverseTransformPoint(SinkPoint + room.up * .12f + room.forward * .035f),
                new Vector3(.028f, .15f, .028f), Water);
            potFood = new GameObject("Saucepan contents").transform;
            potFood.SetParent(transform, false);
            waterInPot = Shape(potFood, "Water surface", PrimitiveType.Cylinder, Vector3.down * .039f,
                new Vector3(.186f, .009f, .186f), Water);
            boilBubbles = new GameObject("Boiling bubbles");
            boilBubbles.transform.SetParent(potFood, false);
            for (int i = 0; i < 7; i++)
            {
                float angle = i * 2.39996f;
                Shape(boilBubbles.transform, "Bubble", PrimitiveType.Sphere,
                    new Vector3(Mathf.Cos(angle) * .06f, -.024f, Mathf.Sin(angle) * .06f),
                    Vector3.one * (.016f + i % 3 * .008f), Ivory);
            }
            potPasta = new GameObject("Pasta in saucepan");
            potPasta.transform.SetParent(potFood, false);
            AddNoodles(potPasta.transform, Pasta);
            platedPasta = new GameObject("Plated tomato pasta");
            platedPasta.transform.SetParent(transform, false);
            AddNoodles(platedPasta.transform, Tomato);
            Shape(platedPasta.transform, "Basil", PrimitiveType.Sphere, Vector3.up * .038f,
                new Vector3(.065f, .013f, .044f), new Color(.25f, .52f, .19f));
            burnerMark = Shape(transform, "Burner 4 marker", PrimitiveType.Cylinder,
                transform.InverseTransformPoint(burnerSpot.position + room.up * .04f),
                new Vector3(.22f, .003f, .22f), Tomato);
            prepMark = Shape(transform, "Sauce station marker", PrimitiveType.Cylinder,
                transform.InverseTransformPoint(MixPoint + room.up * .01f), new Vector3(.29f, .003f, .29f), Water);
        }

        private GameObject Utensil(string name, Vector3 point, Vector3 size)
        {
            var item = new GameObject(name);
            item.SetActive(false);
            item.transform.SetParent(transform, false);
            item.transform.localPosition = point;
            item.AddComponent<BoxCollider>().size = size;
            var body = item.AddComponent<Rigidbody>();
            body.mass = .18f;
            return item;
        }

        private static XRGrabInteractable Grab(GameObject item)
        {
            var grab = item.AddComponent<XRGrabInteractable>();
            grab.colliders.Add(item.GetComponent<BoxCollider>());
            grab.retainTransformParent = true;
            grab.throwOnDetach = false;
            // Unused ingredients and utensils should stay on the counter when a pan passes nearby.
            // XR Grab switches the body to its configured movement mode while selected.
            var body = item.GetComponent<Rigidbody>();
            body.isKinematic = true;
            grab.selectExited.AddListener(_ =>
            {
                if (item.activeInHierarchy && !grab.isSelected) body.isKinematic = false;
            });
            item.SetActive(true);
            return grab;
        }

        private void AddNoodles(Transform parent, Color color)
        {
            for (int i = 0; i < 15; i++)
            {
                float angle = i * 2.39996f;
                float radius = .067f * Mathf.Sqrt(i / 15f);
                var strand = Shape(parent, "Pasta strand", PrimitiveType.Capsule,
                    new Vector3(Mathf.Cos(angle) * radius, .014f + (i % 3) * .011f, Mathf.Sin(angle) * radius),
                    new Vector3(.020f, .038f, .020f), color);
                strand.transform.localRotation = Quaternion.Euler(90f, angle * Mathf.Rad2Deg, 0f);
            }
        }

        private void BuildGuide()
        {
            guide = Shape(transform, "Pasta step marker", PrimitiveType.Sphere,
                Vector3.zero, Vector3.one * .045f, Ivory);
            if (Camera.main)
            {
                roundPanel = gameObject.AddComponent<TrainingRoundPanel>();
                roundPanel.Initialize(Camera.main, null, null, () => level.Router?.RetryCurrent());
            }
            var controls = GetComponent<WesternTrainingControls>();
            serve = controls.CreateButton(transform, new Vector3(1.42f, 1.31f, -.21f), "Serve pasta", "prep", Serve);
            next = controls.AddNextButton();
            serve.SetActive(false);
            next.SetActive(false);
        }

        private void Serve()
        {
            if (step != Step.Serve)
                return;
            if (HeatOn || TapOpen)
                serviceFeedback = "Turn off burner 4 and close the tap.";
            else if (plate.isSelected || !Near(plate.transform.position, pass.position, .24f))
                serviceFeedback = "Release the pasta plate at the service pass.";
            else
                Advance(Step.Complete);
        }

        private void RefreshVisuals()
        {
            tapStream.SetActive(TapOpen);
            potFood.SetPositionAndRotation(PotCentre, pot.transform.rotation);
            waterInPot.SetActive(step >= Step.CloseTap && step <= Step.Drain);
            boilBubbles.SetActive(step >= Step.AddPasta && step <= Step.HeatOff && HeatOn && PotOnBurner);
            if (boilBubbles.activeSelf)
                boilBubbles.transform.localPosition = Vector3.up * (.013f * (1f + Mathf.Sin(Time.time * 10f)));
            potPasta.SetActive(step >= Step.Stir && step <= Step.Plate);

            platedPasta.SetActive(step >= Step.Serve);
            if (platedPasta.activeSelf)
                platedPasta.transform.SetPositionAndRotation(plate.transform.position + plate.transform.up * .020f,
                    plate.transform.rotation);

            serve.SetActive(step == Step.Serve);
            burnerMark.SetActive(step >= Step.SetPot && step <= Step.HeatOff);
            prepMark.SetActive(step >= Step.SetForSauce && step <= Step.Mix);
            next.SetActive(step == Step.Complete && level.Router.CanAdvance);
            var cue = CurrentCue();
            guide.SetActive(step != Step.Complete);
            guide.transform.position = cue.point + room.up * .15f;
            if (roundPanel)
            {
                bool complete = step == Step.Complete;
                roundPanel.Results(complete);
                string progress = complete ? "Lesson complete" : $"Step {(int)step + 1} of {(int)Step.Complete}";
                roundPanel.Show(cue.title, progress, cue.details, serviceFeedback ?? string.Empty);
            }
        }

        private (Vector3 point, string title, string details) CurrentCue()
        {
            if (step >= Step.Heat && step <= Step.Cook && !PotOnBurner)
                return (burnerSpot.position, "POT OFF THE BURNER", "Set the saucepan upright on the marked burner.");
            if (step >= Step.AddPasta && step <= Step.Cook && !HeatOn)
                return (burner.transform.position, "BURNER OFF", "Turn burner 4 back on to finish cooking.");
            if (step is Step.Sauce or Step.Mix && !PotOnPrep)
                return (MixPoint, "RETURN TO THE PREP COUNTER", "Set the drained pot upright beside the sink.");

            switch (step)
            {
                case Step.Uncover:
                    return (pot.transform.position, "TOMATO PASTA", "Lift the saucepan lid and set it\naside on the worktop.");
                case Step.Fill:
                    return (basin.position, "FILL THE SAUCEPAN", "Turn on the tap. Hold the saucepan\nupright under the running water.");
                case Step.CloseTap:
                    return (faucet.transform.position, "WATER READY", "Close the tap before moving to the stove.");
                case Step.SetPot:
                    return (burnerSpot.position, "SET POT ON BURNER 4", "Put the saucepan on the marked burner.");
                case Step.Heat:
                    return (burner.transform.position, "HEAT THE WATER", "Turn on burner 4.");
                case Step.Boil:
                    return (burnerSpot.position, "WAIT FOR BOILING", HeatOn ?
                        "Look for bubbles. Cooking time is simulated." : "Set the pot on burner 4 and keep the heat on.");
                case Step.AddPasta:
                    return (dryBowl.isSelected ? PotCentre : dryBowl.transform.position, "ADD DRY PASTA", "Hold the pasta bowl over the pot and tilt it.");
                case Step.Stir:
                    return (spoon.isSelected ? PotCentre : spoon.transform.position, "STIR THE PASTA", "Move the spoon through the pot\nto separate the strands.");
                case Step.Cook:
                    return (burnerSpot.position, "COOK THE PASTA", "Keep the pot on the hot burner.");
                case Step.HeatOff:
                    return (burner.transform.position, "TURN OFF THE HEAT", "Switch off burner 4 before draining.");
                case Step.Drain:
                    return HeatOn ? (burner.transform.position, "HEAT IS STILL ON", "Turn off burner 4 before draining.")
                        : (DrainPoint, "DRAIN INTO THE COLANDER", "Grip the saucepan handle and tilt\nit over the colander in the sink.");
                case Step.SetForSauce:
                    return (MixPoint, "MOVE TO THE PREP COUNTER", "Set the drained pot upright beside the sink.");
                case Step.Sauce:
                    return (sauceCup.isSelected ? PotCentre : sauceCup.transform.position, "ADD TOMATO SAUCE", "Tilt the sauce cup over the drained pasta.");
                case Step.Mix:
                    return (spoon.isSelected ? PotCentre : spoon.transform.position, "COAT THE PASTA", "Move the spoon through the pasta\nto mix in the tomato sauce.");
                case Step.Plate:
                    return (plate.transform.position, "PLATE THE PASTA", "Tilt the pot over the serving plate.");
                case Step.Serve:
                    return (pass.position, "SERVE TOMATO PASTA",
                        "Release the dish at the service pass,\nthen select Serve pasta.");
                default:
                    return (pass.position, "TOMATO PASTA SERVED", "You cooked, drained with the heat off,\nand coated the pasta before serving.");
            }
        }

        private GameObject Shape(Transform parent, string name, PrimitiveType kind, Vector3 at, Vector3 size, Color color)
        {
            var item = GameObject.CreatePrimitive(kind);
            item.name = name;
            item.transform.SetParent(parent, false);
            item.transform.localPosition = at;
            item.transform.localScale = size;
            if (item.TryGetComponent(out Collider hit)) hit.enabled = false;
            var renderer = item.GetComponent<Renderer>();
            renderer.sharedMaterial = surface;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            Paint(renderer, color);
            return item;
        }

        private void Paint(Renderer renderer, Color color)
        {
            tint.SetColor("_BaseColor", color);
            renderer.SetPropertyBlock(tint);
        }
    }
}
