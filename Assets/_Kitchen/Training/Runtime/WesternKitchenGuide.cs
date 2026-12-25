using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Kitchen.Training
{
    public sealed partial class WesternKitchenTraining
    {
        private static readonly Color RawPink = new(.83f, .47f, .40f);
        private static readonly Color Seared = new(.59f, .32f, .18f);
        private static readonly Color Pollution = new(.67f, .45f, .98f);
        private static readonly Color Cream = new(.99f, .93f, .79f);
        private static readonly Color Navy = new(.13f, .20f, .24f);

        private Transform roomAnchor => transform;
        private TextMesh thermometer;
        private TrainingRoundPanel roundPanel;
        private TextMesh rawTrace, toolTrace, saladTrace;
        private TextMesh wasteMarker, washMarker;
        private LineRenderer rawOutline, toolOutline, saladOutline;
        private GameObject cursor, demoTongs;
        private GameObject decisionPanel;
        private TextMesh decisionHeading, decisionPrompt, decisionFooter;
        private readonly TextMesh[] decisionChoices = new TextMesh[3];
        private Color cursorColor;
        private string notice;
        private float noticeUntil, demonstrationEnds;
        private int feedbackVersion;
        private WesternStep lastStep;
        private WesternRecovery lastRecovery;
        private WesternFirstAid lastFirstAid;
        private bool hallWasCompleted;
        private Material shapeMaterial;
        private MaterialPropertyBlock propertyBlock;

        private void BuildGuide()
        {
            cursor = Shape(transform, PrimitiveType.Sphere, Vector3.zero, Vector3.one * .050f, Cream);
            cursor.name = "Current station marker";
            thermometer = Label("Temperature", new Vector3(1.28f, 1.14f, 3.33f), .019f);
            if (Camera.main)
            {
                roundPanel = gameObject.AddComponent<TrainingRoundPanel>();
                roundPanel.Initialize(Camera.main, () => Notice(CurrentInstruction().instruction), ReturnTools,
                    () => level.Router?.RetryCurrent());
            }
            BuildDecisionPanel();
            rawTrace = Label("Trace raw chicken", Vector3.zero, .014f);
            toolTrace = Label("Trace tongs", Vector3.zero, .014f);
            saladTrace = Label("Trace salad", Vector3.zero, .014f);
            var lineMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = Pollution };
            materials.Add(lineMaterial);
            rawOutline = Outline("Chicken teaching outline", .15f, .10f, lineMaterial);
            toolOutline = Outline("Tool teaching outline", .19f, .16f, lineMaterial);
            saladOutline = Outline("Salad teaching outline", .149f, .125f, lineMaterial);
            HideTraces();

            wasteMarker = Label("Food waste", Vector3.zero, .015f);
            washMarker = Label("Tool wash tray", Vector3.zero, .015f);
            wasteMarker.transform.position = Waste + room.up * .25f;
            washMarker.transform.position = WashTray + room.up * .17f;
            wasteMarker.text = "FOOD WASTE";
            washMarker.text = "TOOLS TO SANITIZE";
            Shape(transform, PrimitiveType.Cube, room.InverseTransformPoint(WashTray - room.up * .055f),
                new Vector3(.22f, .025f, .18f), Navy);
            Shape(transform, PrimitiveType.Cylinder, room.InverseTransformPoint(Waste - room.up * .065f),
                new Vector3(.18f, .026f, .18f), Navy);

            demoTongs = new GameObject("Simulated contamination transfer");
            demoTongs.transform.SetParent(transform, false);
            for (int i = -1; i <= 1; i += 2)
                Shape(demoTongs.transform, PrimitiveType.Cube, new Vector3(i * .025f, 0f, 0f),
                    new Vector3(.023f, .022f, .28f), Pollution);
            demoTongs.SetActive(false);

            sound = gameObject.AddComponent<AudioSource>();
            sound.playOnAwake = false;
            sound.volume = .16f;
            cue = AudioClip.Create("Western station cue", 2200, 1, 22050, false);
            var samples = new float[2200];
            for (int i = 0; i < samples.Length; i++)
                samples[i] = Mathf.Sin(i * .21f) * (1f - i / (float)samples.Length) * .32f;
            cue.SetData(samples, 0);
        }

        private void RefreshGuide()
        {
            bool firstAidChanged = lastFirstAid != round.FirstAid;
            bool changed = lastStep != round.Step || lastRecovery != round.Recovery || firstAidChanged;
            lastStep = round.Step;
            lastRecovery = round.Recovery;
            lastFirstAid = round.FirstAid;
            if (firstAidChanged && roundPanel)
                SetFirstAidAction();
            if (round.FeedbackVersion != feedbackVersion)
            {
                feedbackVersion = round.FeedbackVersion;
                Notice(round.Feedback);
            }
            if (changed)
                sound.PlayOneShot(cue);

            var head = Camera.main;
            bool showTrainingGuide = !round.DecisionPending && !round.Completed;
            SetActive(cursor, showTrainingGuide);
            if (roundPanel) roundPanel.SetVisible(!round.DecisionPending);
            SetActive(thermometer.gameObject, showTrainingGuide);
            SetActive(serve, showTrainingGuide);
            SetActive(returnTools, showTrainingGuide);
            SetActive(decisionPanel, round.DecisionPending);
            SetActive(wasteMarker.gameObject, !round.DecisionPending);
            SetActive(washMarker.gameObject, !round.DecisionPending);
            if (!showTrainingGuide)
            {
                HideTraces();
                SetActive(wash, false);
                SetActive(sanitize, false);
                SetActive(cleanCounter, false);
                SetActive(review, false);
            }

            if (round.DecisionPending)
            {
                if (changed)
                    ConfigureDecision();
                decisionFooter.text = controls.RetryConfirmation ? "Select Retry again to reset the round." : string.Empty;
                return;
            }

            if (round.Completed)
            {
                if (!hallWasCompleted)
                {
                    hallWasCompleted = true;
                    SetActive(next, level.Router && level.Router.CanAdvance);
                    if (roundPanel)
                    {
                        roundPanel.Results(true);
                        var router = level.Router;
                        if (router)
                        {
                            var exit = ("Return to plaza", (System.Action)(() => roundPanel.Confirm("Leave this kitchen?", router.ReturnToPlaza)));
                            if (router.CanAdvance)
                                roundPanel.SetActions(("Next level", () => router.GoToNextEntrance()), exit);
                            else
                                roundPanel.SetActions(exit);
                        }
                    }
                }
                string decisions = $"B1 first response · {(round.FirstContaminationAnswerCorrect == true ? "Correct" : "Revisit")}   " +
                                   $"Knowledge check · {(round.QuizAnswerCorrect ? "Correct" : "Revisit")}";
                if (roundPanel)
                    roundPanel.Show("WESTERN KITCHEN COMPLETE", new string('★', round.Stars),
                        round.Score.Details() + "\n" + decisions,
                        controls.RetryConfirmation ? "Select Retry again to reset the round." :
                        round.Improvement ?? round.Feedback ?? string.Empty);
                return;
            }

            UpdateTraces(head);
            bool recovery = round.Recovery != WesternRecovery.None;
            SetActive(review, round.Recovery == WesternRecovery.Review && !demoTongs.activeSelf);
            SetActive(cleanCounter, round.Recovery == WesternRecovery.Counter || round.FirstAid == WesternFirstAid.CleanBoard);
            SetActive(wash, round.Recovery is WesternRecovery.FirstWash or WesternRecovery.FinalWash ||
                !recovery && round.Step == WesternStep.Wash);
            SetActive(sanitize, washTray.Count > 0 || round.Recovery == WesternRecovery.Sanitize);
            thermometer.text = round.Reading is int reading ? reading + " °C   /   74 °C" :
                round.Heat ? "BURNER ON" : "BURNER OFF";
            Face(thermometer.transform, head);

            var (target, instruction, alert) = CurrentInstruction();
            var tint = alert ? Pollution : Cream;
            if (cursorColor != tint)
            {
                cursorColor = tint;
                Tint(cursor.GetComponent<Renderer>(), tint);
            }
            cursor.transform.position = target + room.up * (.10f + Mathf.Sin(Time.time * 4f) * .015f);
            if (roundPanel)
                roundPanel.Show(round.FirstAid != WesternFirstAid.None ? "B2 · SIMULATED CUT" :
                    recovery ? "CROSS-CONTAMINATION DRILL" : "CHICKEN AND SALAD",
                    $"Cooking {round.CookingScore}/40   Safety {round.SafetyScore}/60", instruction,
                    controls.RetryConfirmation ? "Select Retry again to reset the round."
                    : Time.unscaledTime < noticeUntil ? notice : string.Empty, alert);
        }

        private void BuildDecisionPanel()
        {
            decisionPanel = new GameObject("Contamination decision panel");
            decisionPanel.transform.SetParent(transform, false);
            var panel = decisionPanel.transform;
            Shape(panel, PrimitiveType.Cube, Vector3.zero, new Vector3(1.04f, .71f, .035f), Navy);
            decisionHeading = Label("Question title", new Vector3(0f, .293f, -.026f), .009f, panel);
            decisionPrompt = Label("Question", new Vector3(-.456f, .241f, -.027f), .0065f, panel);
            decisionPrompt.anchor = TextAnchor.UpperLeft;
            decisionPrompt.alignment = TextAlignment.Left;
            decisionFooter = Label("Retry confirmation", new Vector3(0f, -.307f, -.028f), .0065f, panel);

            for (int index = 0; index < decisionChoices.Length; index++)
            {
                int choice = index;
                float y = .034f - index * .124f;
                var button = Shape(panel, PrimitiveType.Cube, new Vector3(0f, y, -.037f),
                    new Vector3(.925f, .103f, .033f), new Color(.22f, .32f, .37f));
                button.name = $"Answer {(char)('A' + index)}";
                button.SetActive(false);
                var contact = button.GetComponent<BoxCollider>();
                contact.isTrigger = true;
                contact.enabled = true;
                var target = button.AddComponent<XRSimpleInteractable>();
                target.colliders.Add(contact);
                target.selectEntered.AddListener(_ => ChooseAnswer(choice));
                button.SetActive(true);

                var label = Label(button.name + " text", new Vector3(-.428f, y, -.059f), .0065f, panel);
                label.anchor = TextAnchor.MiddleLeft;
                label.alignment = TextAlignment.Left;
                decisionChoices[index] = label;
            }
            decisionPanel.SetActive(false);
        }

        private void ConfigureDecision()
        {
            bool quiz = round.QuizPending;
            decisionPanel.transform.localPosition = quiz
                ? new Vector3(1.79f, 1.63f, -.13f)
                : new Vector3(-.79f, 1.65f, .19f);
            decisionHeading.text = quiz ? "KNOWLEDGE CHECK" : "B1  CHOOSE YOUR RESPONSE";
            if (quiz)
                decisionPrompt.text = "Raw-poultry tongs touched an empty plate.\nSalad in a separate bowl was untouched.\nWhat should you do before serving?";
            else if (round.SourceWasOnFloor)
                decisionPrompt.text = "Tongs that fell to the floor were\nfound in the ready-to-eat salad.\nWhat should you do before serving?";
            else
                decisionPrompt.text = "Tongs from the raw-chicken station\nwere found in the ready-to-eat salad.\nWhat should you do before serving?";
            decisionChoices[0].text = quiz
                ? "A   Change the tongs and keep the plate.\n      Serve the salad on that plate."
                : "A   Change the tongs for clean ones.\n      Serve the salad with the new tongs.";
            decisionChoices[1].text = quiz
                ? "B   Rinse the plate and tongs with water.\n      Discard the salad as a precaution."
                : "B   Discard the salad.\n      Clean and sanitize the affected items.";
            decisionChoices[2].text = quiz
                ? "C   Clean and sanitize the plate and tongs.\n      Keep the untouched salad."
                : "C   Check the salad for visible changes.\n      Serve it if everything looks fine.";
        }

        private void ChooseAnswer(int choice)
        {
            if (round.QuizPending)
                round.AnswerQuiz((WesternQuizChoice)choice);
            else
                round.AnswerContamination((WesternContaminationChoice)choice);
        }

        private void SetFirstAidAction()
        {
            WesternFirstAid current = round.FirstAid;
            string label = current switch
            {
                WesternFirstAid.Pressure => "Apply pressure",
                WesternFirstAid.Rinse => "Rinse cut",
                WesternFirstAid.Dry => "Dry hand",
                WesternFirstAid.Dress => "Cover cut",
                WesternFirstAid.Glove => "Put on glove",
                _ => null
            };
            if (label == null)
            {
                roundPanel.SetActions();
                return;
            }

            roundPanel.SetActions((label, () =>
            {
                if (knife.isSelected)
                {
                    Notice("Put down the knife before continuing the simulated first aid.");
                    return;
                }
                round.AdvanceFirstAid(current);
            }));
        }

        private (Vector3 target, string instruction, bool alert) CurrentInstruction()
        {
            switch (round.FirstAid)
            {
                case WesternFirstAid.Pressure:
                    return (CutPoint, "The blade cut your hand. Put down the knife and select Apply pressure.", true);
                case WesternFirstAid.Rinse:
                    return (WashTarget, "Select Rinse cut in the simulation.", true);
                case WesternFirstAid.Dry:
                    return (WashTarget, "Select Dry hand in the simulation.", true);
                case WesternFirstAid.Dress:
                    return (WashTarget, "Select Cover cut in the simulation.", true);
                case WesternFirstAid.Glove:
                    return (WashTarget, "Select Put on glove before handling food again.", true);
                case WesternFirstAid.Discard:
                    return (Waste, "Discard the affected vegetables at Food Waste.", true);
                case WesternFirstAid.CleanBoard:
                    return (cleanCounter.transform.position, "Select Clean prep surface before starting a fresh portion.", true);
            }

            switch (round.Recovery)
            {
                case WesternRecovery.Review:
                    return (review.transform.position, "B1 · Stop service and review the contact record.", true);
                case WesternRecovery.Discard:
                    return (Waste, "Grab the purple-marked salad and release it at Food Waste.", true);
                case WesternRecovery.Isolate:
                    return (WashTray, "Release the contaminated tongs in the wash tray.", true);
                case WesternRecovery.FirstWash:
                    return (WashTarget, "Open the faucet and select Wash hands.", true);
                case WesternRecovery.Counter:
                    return (cleanCounter.transform.position, "Clean and sanitize the affected prep surface.", true);
                case WesternRecovery.Sanitize:
                    return (sanitize.transform.position, "Sanitize the isolated tongs.", true);
                case WesternRecovery.FinalWash:
                    return (WashTarget, "Wash hands again before collecting fresh vegetables.", true);
            }

            if (round.IsUnsafe(WesternItem.Salad) || round.IsUnsafe(WesternItem.Chicken))
                return (Waste, "Discard the unsafe food at Food Waste. A fresh portion will be supplied.", true);
            foreach (var entry in tools)
            {
                if (!round.HasFallen(entry.Key) && (entry.Key == WesternItem.RawTongs || !round.IsContaminated(entry.Key)))
                    continue;
                return washTray.Contains(entry.Key)
                    ? (sanitize.transform.position, "Select Sanitize tool.", true)
                    : (WashTray, "Put the unsafe " + ItemName(entry.Key) + " in the tool wash tray.", true);
            }

            switch (round.Step)
            {
                case WesternStep.Prep:
                    var food = !round.ChickenStaged ? chicken : salad;
                    if (OnOriginalFridgeShelf(food) && !IsFoodDoorOpen(food))
                    {
                        var door = food == chicken ? leftDoor : rightDoor;
                        return (door.GetAttachTransform(null).position,
                            food == chicken ? "Open the refrigerator door to get the raw chicken." : "Open the other refrigerator door to get the vegetables.", false);
                    }
                    if (!food.Grab.isSelected)
                        return (food.Transform.position, food == chicken ? "Pick up the raw chicken from the refrigerator." : "Pick up the vegetables.", false);
                    return food == chicken ? (rawZone.position, "Release the chicken at the RAW POULTRY tray.", false)
                        : (CutPoint, "Release the vegetables on the salad cutting board.", false);
                case WesternStep.Cut:
                    return (CutPoint,
                        $"Lift and lower the knife through the vegetables. Keep the other hand clear.\n{round.VegetableStrokes}/{WesternRound.VegetableStrokesRequired} cuts",
                        false);
                case WesternStep.Bowl:
                    return (BowlPoint, "Lift the cut vegetables and release them in the salad bowl.", false);
                case WesternStep.Season:
                    return (chicken.Transform.position, "Hold the seasoning over the raw chicken and tilt it.", false);
                case WesternStep.Pan:
                    if (!PanReady) return (panZone.position, "Put the frying pan back over burner 1.", false);
                    if (!round.Heat) return (burner.transform.position, "Turn burner 1 on.", false);
                    return chicken.Where == Location.HeldByTongs
                        ? (PanFoodPoint, "Release the trigger over the hot pan.", false)
                        : (chicken.Transform.position, "Grip the raw tongs. Close them around the chicken with the trigger.", false);
                case WesternStep.Sear:
                case WesternStep.Cook:
                    return !PanReady || !round.Heat
                        ? (burner.transform.position, "Keep the pan on burner 1 with the heat on.", false)
                        : (PanFoodPoint, "Let this side sear.", false);
                case WesternStep.Flip:
                    return (PanFoodPoint, "Hold the spatula by the chicken and pull its trigger to flip.", false);
                case WesternStep.Probe:
                    if (!round.Heat && round.LowTemperature) return (burner.transform.position, "Turn the burner back on to finish cooking.", true);
                    if (round.LowTemperature && round.SimulatedTemperature < WesternRound.SafeTemperature)
                        return (PanFoodPoint, "Keep heating, then reinsert the sanitized probe.", true);
                    return (PanFoodPoint, "Use the clean probe in the thickest part of the chicken.", false);
                case WesternStep.HeatOff:
                    return (burner.transform.position, "Temperature passed. Turn burner 1 off.", false);
                case WesternStep.Wash:
                    return (WashTarget, "Open the faucet and select Wash hands before salad prep.", false);
                case WesternStep.Toss:
                    return (salad.Transform.position, "Toss with the clean tongs. Close and release the trigger twice.", false);
                case WesternStep.Plate:
                    if (chicken.Where == Location.HeldByTongs || salad.Where == Location.HeldByTongs)
                        return (tools[WesternItem.Plate].Grab.transform.position, "Release the trigger above the clean plate.", false);
                    return !round.ChickenPlated ? (PanFoodPoint, "Pick up the cooked chicken with the clean tongs.", false)
                        : (salad.Transform.position, "Pick up the clean salad with the clean tongs.", false);
                default:
                    return (passZone.position, "Bring the plate to the service pass and select Serve dish.", false);
            }
        }

        private Vector3 WashTarget => Mathf.Abs(faucet.Angle) < 10f
            ? faucet.transform.position : wash.transform.position;

        private void UpdateTraces(Camera head)
        {
            if (round.Recovery == WesternRecovery.None)
            {
                SetActive(toolOutline.gameObject, false);
                SetActive(toolTrace.gameObject, false);
                SetActive(demoTongs, false);
                ShowUnsafe(rawOutline, rawTrace, chicken, head);
                ShowUnsafe(saladOutline, saladTrace, salad, head);
                return;
            }

            Vector3 source = round.SourceWasOnFloor
                ? tools[round.SourceTool].LastFloorPoint
                : chicken.Transform.position;
            Vector3 origin = source + room.up * .16f;
            Vector3 greens = salad.Grab.gameObject.activeSelf ? salad.Transform.position + room.up * .16f
                : Waste + room.up * .18f;
            Vector3 tongs = tools[round.SourceTool].Grab.transform.position + room.up * .16f;
            if (round.ScriptedDrill && !contaminationDemonstrated)
            {
                contaminationDemonstrated = true;
                demonstrationEnds = Time.unscaledTime + 2.2f;
            }
            bool demonstrating = Time.unscaledTime < demonstrationEnds;
            SetActive(demoTongs, demonstrating);
            if (demonstrating)
            {
                float travel = 1f - (demonstrationEnds - Time.unscaledTime) / 2.2f;
                demoTongs.transform.position = travel < .4f
                    ? Vector3.Lerp(origin + room.right * .28f, origin, travel / .4f)
                    : Vector3.Lerp(origin, greens, (travel - .4f) / .6f) + room.up * .08f;
            }

            Trace(rawTrace, origin, round.SourceWasOnFloor ? "1  FLOOR CONTACT" : "1  RAW CHICKEN", head);
            Trace(toolTrace, tongs, "2  " + ItemName(round.SourceTool).ToUpperInvariant(), head);
            Trace(saladTrace, greens, round.SaladStaged ? "3  CONTAMINATED SALAD" : "3  SALAD DISCARDED", head);
            Mark(rawOutline, source);
            Mark(toolOutline, tools[round.SourceTool].Grab.transform.position);
            if (salad.Grab.gameObject.activeSelf)
                Mark(saladOutline, salad.Transform.position);
            else
                SetActive(saladOutline.gameObject, false);
            if (round.Recovery == WesternRecovery.Discard && Time.unscaledTime >= noticeUntil)
                Notice((round.SourceWasOnFloor ? "Floor" : "Raw chicken") +
                    " → tongs → salad. Purple marks are teaching aids; contamination is not visible.");
        }

        private void ShowUnsafe(LineRenderer ring, TextMesh label, Food food, Camera head)
        {
            if (!round.IsUnsafe(food.Item) || !food.Grab.gameObject.activeSelf)
            {
                SetActive(ring.gameObject, false);
                SetActive(label.gameObject, false);
                return;
            }
            Mark(ring, food.Transform.position);
            Trace(label, food.Transform.position + room.up * .14f, "UNSAFE FOOD", head);
        }

        private void Mark(LineRenderer ring, Vector3 point)
        {
            SetActive(ring.gameObject, true);
            ring.transform.SetPositionAndRotation(point + room.up * .025f, room.rotation);
        }

        private LineRenderer Outline(string title, float width, float depth, Material material)
        {
            var line = new GameObject(title).AddComponent<LineRenderer>();
            line.transform.SetParent(transform, false);
            line.useWorldSpace = false;
            line.loop = true;
            line.positionCount = 24;
            line.widthMultiplier = .009f;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.sharedMaterial = material;
            for (int point = 0; point < line.positionCount; point++)
            {
                float angle = (2f * Mathf.PI * point) / line.positionCount;
                line.SetPosition(point, new Vector3(Mathf.Cos(angle) * width, 0f, Mathf.Sin(angle) * depth));
            }
            return line;
        }

        private static string ItemName(WesternItem item) => item switch
        {
            WesternItem.RawTongs => "raw tongs",
            WesternItem.CleanTongs => "clean tongs",
            WesternItem.Plate => "plate",
            WesternItem.Probe => "probe",
            _ => item.ToString()
        };

        private static void Trace(TextMesh text, Vector3 point, string label, Camera head)
        {
            SetActive(text.gameObject, true);
            text.text = label;
            text.color = Pollution;
            text.transform.position = point;
            Face(text.transform, head);
        }

        private void HideTraces()
        {
            SetActive(rawTrace.gameObject, false);
            SetActive(toolTrace.gameObject, false);
            SetActive(saladTrace.gameObject, false);
            SetActive(rawOutline.gameObject, false);
            SetActive(toolOutline.gameObject, false);
            SetActive(saladOutline.gameObject, false);
            if (demoTongs) SetActive(demoTongs, false);
        }

        internal void Notice(string message)
        {
            notice = message;
            noticeUntil = Time.unscaledTime + 4.5f;
        }

        private static void Face(Transform target, Camera head)
        {
            if (!head) return;
            Vector3 direction = target.position - head.transform.position;
            if (direction.sqrMagnitude > .001f)
                target.rotation = Quaternion.LookRotation(direction, Vector3.up);
        }

        private static void SetActive(GameObject item, bool visible)
        {
            if (item.activeSelf != visible)
                item.SetActive(visible);
        }

        private TextMesh Label(string title, Vector3 position, float size, Transform parent = null)
        {
            var label = new GameObject(title).AddComponent<TextMesh>();
            label.transform.SetParent(parent ? parent : transform, false);
            label.transform.localPosition = position;
            label.anchor = TextAnchor.MiddleCenter;
            label.alignment = TextAlignment.Center;
            label.fontSize = 64;
            label.characterSize = size;
            label.color = Cream;
            return label;
        }

        private GameObject Shape(Transform parent, PrimitiveType type, Vector3 at, Vector3 size, Color color)
        {
            if (!shapeMaterial)
            {
                shapeMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                materials.Add(shapeMaterial);
            }

            var shape = GameObject.CreatePrimitive(type);
            shape.transform.SetParent(parent, false);
            shape.transform.localPosition = at;
            shape.transform.localScale = size;
            shape.GetComponent<Collider>().enabled = false;
            var renderer = shape.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = shapeMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            Tint(renderer, color);
            return shape;
        }

        private void Tint(Renderer renderer, Color color)
        {
            renderer.GetPropertyBlock(propertyBlock);
            propertyBlock.SetColor("_BaseColor", color);
            renderer.SetPropertyBlock(propertyBlock);
        }
    }
}
