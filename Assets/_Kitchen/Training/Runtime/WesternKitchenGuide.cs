using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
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

        private TextMesh thermometer;
        private TrainingRoundPanel roundPanel;
        private TextMesh rawTrace, toolTrace, saladTrace;
        private TextMesh wasteMarker, probeDisplay;
        private LineRenderer rawOutline, toolOutline, saladOutline;
        private KitchenArrow pointer;
        private Transform pointerOwner;
        private Vector3 pointerPoint, pointerOffset;
        private bool compactPointer;
        private bool answering;
        private string notice;
        private float noticeUntil;
        private int feedbackVersion;
        private WesternStep lastStep;
        private WesternRecovery lastRecovery;
        private WesternFirstAid lastFirstAid;
        private bool hallWasCompleted;
        private Material shapeMaterial;
        private MaterialPropertyBlock propertyBlock;

        private void BuildGuide()
        {
            pointer = new KitchenArrow(transform, room, Camera.main, new Color32(54,139,255,255));
            pointer.UseWallSections("Mist blue wall");
            thermometer = Label("Temperature", new Vector3(1.275f, .984f, 3.366f), .0038f);
            if (Camera.main)
            {
                roundPanel = gameObject.AddComponent<TrainingRoundPanel>();
                roundPanel.Initialize(Camera.main,2);
            }
            rawTrace = Label("Trace raw chicken", Vector3.zero, .014f);
            toolTrace = Label("Trace tongs", Vector3.zero, .014f);
            saladTrace = Label("Trace salad", Vector3.zero, .014f);
            var lineMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit")) { color = Pollution };
            materials.Add(lineMaterial);
            rawOutline = Outline("Chicken teaching outline", .15f, .10f, lineMaterial);
            toolOutline = Outline("Tool teaching outline", .19f, .16f, lineMaterial);
            saladOutline = Outline("Salad teaching outline", .149f, .125f, lineMaterial);
            HideTraces();

            var panel = Shape(transform,PrimitiveType.Cube,new Vector3(-3.981f,.36f,-.55f),
                new Vector3(.012f,.133f,.392f),Navy);
            panel.name="Waste bin plaque";
            wasteMarker = Label("Food waste",new Vector3(-3.973f,.36f,-.55f),.008f);
            wasteMarker.transform.localRotation=Quaternion.Euler(0,-90,0);
            wasteMarker.text="FOOD WASTE";
            Shape(transform, PrimitiveType.Cylinder, room.InverseTransformPoint(Waste - room.up * .065f),
                new Vector3(.18f, .026f, .18f), Navy);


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
                roundPanel.SetActions();
            if (round.FeedbackVersion != feedbackVersion)
            {
                feedbackVersion = round.FeedbackVersion;
                Notice(round.Feedback);
            }
            if (changed)
                sound.PlayOneShot(cue);

            var head = Camera.main;
            bool showTrainingGuide = !round.DecisionPending && !round.Completed;
            if (!showTrainingGuide) pointer.Hide();
            SetActive(thermometer.gameObject, showTrainingGuide);
            SetActive(wasteMarker.gameObject, !round.DecisionPending);
            if (!showTrainingGuide)
            {
                HideTraces();
                SetActive(cloth, false);
            }

            if (round.DecisionPending)
            {
                if(!answering && roundPanel)
                {
                    answering=true;
                    bool quiz=round.QuizPending;
                    string question=quiz ? "Raw tongs touched an empty plate. The salad is clean. What now?" :
                        round.SourceWasOnFloor ? "Dropped tongs touched the salad. What should we do?" :
                        "Raw chicken tongs touched the salad. What should we do?";
                    roundPanel.Task("Chef quiz",0,Pic.Salad,question,"",true);
                    string[] choices=quiz ? new[]{"Swap tongs","Toss the salad","Clean plate + tongs"} :
                        new[]{"Swap tongs","Discard + clean","Serve it"};
                    int key=quiz?(int)WesternRound.CorrectQuiz:(int)WesternRound.CorrectResponse;
                    roundPanel.Ask(key,choice=>
                    {
                        answering=false;
                        roundPanel.SetActions();
                        if(quiz) round.AnswerQuiz((WesternQuizChoice)choice);
                        else round.AnswerContamination((WesternContaminationChoice)choice);
                    },choices);
                }
                return;
            }

            if (round.Completed)
            {
                if (!hallWasCompleted && roundPanel)
                {
                    hallWasCompleted=true;
                    string response=round.FirstContaminationAnswerCorrect is bool right ? (right?"Correct":"Review") : "No incident";
                    string report="Salad safety: "+response+"    Chef quiz: "+(round.QuizAnswerCorrect?"Correct":"Review");
                    roundPanel.Finish(round.Score,15|(round.QuizAnswerCorrect?16:0),report);
                }
                return;
            }

            UpdateTraces(head);
            bool recovery = round.Recovery != WesternRecovery.None;
            thermometer.text = round.Reading is int reading ? reading + " °C" : "";
            probeDisplay.text = round.Reading is int value ? value+" C" : "-- C";

            var (target, instruction, alert) = CurrentInstruction();
            pointerPoint = target;
            pointerOwner = PointerOwner(target);
            pointerOffset = pointerOwner ? target-pointerOwner.position : Vector3.zero;
            compactPointer = target==burner.transform.position || target==faucet.transform.position ||
                target==leftDoor.GetAttachTransform(null).position || target==rightDoor.GetAttachTransform(null).position;
            if (!roundPanel) return;
            bool injury=round.FirstAid!=WesternFirstAid.None;
            int phase = round.Step switch
            {
                WesternStep.ScoreMeat or WesternStep.Season => 1,
                WesternStep.Prep => round.MeatReady ? 2 : 1,
                WesternStep.Cut or WesternStep.FetchDish or WesternStep.Bowl => 2,
                WesternStep.Pan or WesternStep.Sear or WesternStep.Flip or WesternStep.Cook => 3,
                WesternStep.Probe or WesternStep.HeatOff or WesternStep.Scoop => 4,
                WesternStep.Wash or WesternStep.Toss => 5, _ => 6
            };
            var icon=round.Step switch {
                WesternStep.ScoreMeat or WesternStep.Cut=>Pic.Knife, WesternStep.Probe=>Pic.Thermometer,
                WesternStep.Wash=>Pic.Wash, WesternStep.Plate or WesternStep.Serve=>Pic.Tray,
                WesternStep.Bowl or WesternStep.Toss or WesternStep.Prep=>Pic.Salad, _=>Pic.Pan };
            if(alert) icon=injury?Pic.Bandage:target==Waste?Pic.Bin:
                target==Basin || target==WashTarget?Pic.Wash:Pic.Warning;
            int earned=(round.SaladCut?1:0)|(round.Verified?2:0)|(round.HandsClean && round.Verified?4:0)|(round.SaladTossed?8:0);
            roundPanel.Task(injury?"First aid":recovery?"Keep food clean":alert?"Watch out!":"Chicken & salad",
                phase,icon,instruction,Time.unscaledTime<noticeUntil?notice:"",alert,earned);
        }

        private (Vector3 target, string instruction, bool alert) CurrentInstruction()
        {
            if ((round.FirstAid is WesternFirstAid.None or WesternFirstAid.Discard) &&
                (chicken.Where == Location.Waste || salad.Where == Location.Waste))
            {
                Food dropped = chicken.Where == Location.Waste ? chicken : salad;
                return (dropped.Transform.position, "Oops! " + dropped.Item +
                    " fell. Get a new one from the fridge in 2 seconds.", true);
            }
            switch (round.FirstAid)
            {
                case WesternFirstAid.Pressure:
                    return (CutPoint, "Put both knives down. Hold still.", true);
                case WesternFirstAid.Rinse:
                    return (Basin, "Take your hurt hand to the sink for a rinse.", true);
                case WesternFirstAid.Clean:
                    return (Basin, "Keep your hand at the sink. Clean around the cut, away from the wound.", true);
                case WesternFirstAid.Dry:
                    return (Basin, "Keep your hand over the sink to dry it.", true);
                case WesternFirstAid.Dress:
                    return (Basin, "Hold still at the sink while the dressing wraps around the cut.", true);
                case WesternFirstAid.Glove:
                    return (Basin, "Keep your hand at the sink while the protective glove goes on.", true);
                case WesternFirstAid.Discard:
                    return (Waste, "Discard all purple-marked food at Food Waste. Fresh portions appear in the fridge.", true);
                case WesternFirstAid.CleanBoard:
                    return (WipePoint, "Move an empty hand back and forth over the board to wipe it.", true);
            }

            switch (round.Recovery)
            {
                case WesternRecovery.Review:
                    return (salad.Transform.position, "Hold an empty hand over the salad to see what touched it.", true);
                case WesternRecovery.Discard:
                    return (Waste, "Grab the purple-marked salad and release it at Food Waste.", true);
                case WesternRecovery.Isolate:
                    return RinseGuide(round.SourceTool);
                case WesternRecovery.FirstWash:
                    return (WashTarget, "Open the faucet and hold an empty hand under it.", true);
                case WesternRecovery.Counter:
                    return (CutPoint, "Move an empty hand back and forth over the board to wipe it.", true);
                case WesternRecovery.FinalWash:
                    return (WashTarget, "Run water over your hand again before collecting fresh vegetables.", true);
            }

            if (round.IsUnsafe(WesternItem.Salad) || round.IsUnsafe(WesternItem.Chicken))
                return (Waste, "Discard the unsafe food at Food Waste. A fresh portion will be supplied.", true);
            foreach (var entry in tools)
            {
                if (!round.HasFallen(entry.Key) && (entry.Key == WesternItem.RawTongs || !round.IsContaminated(entry.Key)))
                    continue;
                return RinseGuide(entry.Key);
            }

            switch (round.Step)
            {
                case WesternStep.Prep:
                    var food = !round.ChickenStaged ? chicken : salad;
                    bool meat = food==chicken;
                    var prepBoard = meat ? rawZone : saladBoard;
                    if (!BoardReady(prepBoard))
                    {
                        var grip = prepBoard.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>();
                        if (grip.isSelected) return (BoardSpot(meat),"Put the board flat between the matching stripes.",false);
                        return (prepBoard.position,meat ? "Take the RED board for chicken." : "Switch to the GREEN board for lettuce.",false);
                    }
                    if (OnOriginalFridgeShelf(food) && !IsFoodDoorOpen(food))
                    {
                        var door = food == chicken ? leftDoor : rightDoor;
                        return (door.GetAttachTransform(null).position,
                            food == chicken ? "Open the refrigerator door to get the raw chicken." : "Open the other fridge door for the lettuce.", false);
                    }
                    if (!food.Grab.isSelected)
                        return (food.Transform.position, food == chicken ? "Pick up the raw chicken from the refrigerator." : "Pick up the whole lettuce.", false);
                    return meat ? (RawPoint, "Put chicken on the RED board.", false)
                        : (CutPoint, "Put lettuce on the GREEN board.", false);
                case WesternStep.ScoreMeat:
                    if (!BoardReady(rawZone)) return (BoardSpot(true),"Lay the red board flat.",false);
                    if (chicken.Where!=Location.Prep) return chicken.Grab.isSelected ?
                        (RawPoint,"Put chicken back on the RED board.",false) : (chicken.Transform.position,"Pick up your chicken.",false);
                    if (!meatKnife.isSelected) return (meatKnife.transform.position,"Pick up the RED knife for chicken.",false);
                    return (chicken.Transform.position,$"Make 3 shallow cuts. Lift the blade between cuts. {round.MeatStrokes}/3",false);
                case WesternStep.Cut:
                    if (salad.Where!=Location.Prep)
                        return salad.Grab.isSelected ? (CutPoint,"Put lettuce back on the GREEN board.",false) :
                            (salad.Transform.position,"Pick up the lettuce.",false);
                    if (!knife.isSelected) return (knife.transform.position,"Change knives! Take the GREEN knife.",false);
                    if (boardGrab.isSelected)
                        return (CutPoint, "Let go of the board before cutting.", false);
                    return (salad.Transform.position,
                        $"Lift the GREEN knife and cut the lettuce.\n{round.VegetableStrokes} of {WesternRound.VegetableStrokesRequired} cuts", false);
                case WesternStep.FetchDish:
                    return (tools[WesternItem.Plate].Grab.transform.position,"Get a clean plate from the stack on the middle table.",false);
                case WesternStep.Bowl:
                    if (tools[WesternItem.Plate].Grab.isSelected)
                        return (room.TransformPoint(-4.10f,.902f,.921f),"Set the plate on a clear worktop beside the boards.",false);
                    if (lettuce.Pouring) return (PourTarget.position, "Here come the leaves!", false);
                    if (boardGrab.isSelected && salad.Where == Location.Prep)
                        return (BowlPoint, "Tilt the board over the bowl or a clean plate.", false);
                    if (salad.Grab.isSelected)
                        return (tools[WesternItem.Plate].Grab.transform.position, "Let go over a clean plate or the salad bowl.", false);
                    return (salad.Transform.position, "Grab the leaves, or lift the board by its edge. Use a plate or bowl.", false);
                case WesternStep.Season:
                    return shaker.isSelected
                        ? (chicken.Transform.position, "Tip the lid DOWN over the chicken. Sprinkle until you see red specks.", false)
                        : (shaker.transform.position, "Pick up the red spice jar next to the chicken.", false);
                case WesternStep.Pan:
                    if (!PanReady) return (panZone.position, "Place the empty frying pan on burner 1 and release Grip.", false);
                    if (!round.Heat) return (burner.transform.position, "Turn on burner 1 with the dial.", false);
                    if (chicken.Where == Location.HeldByTongs)
                        return (PanFoodPoint, "Over the pan, let go of the trigger. Keep holding Grip.", false);
                    var rawGrip = tools[WesternItem.RawTongs].Grab;
                    return rawGrip.isSelected
                        ? (chicken.Transform.position, "Put the tips on the chicken. Squeeze and hold the trigger to carry it.", false)
                        : (rawGrip.transform.position, "Heat is on! Grip the tongs by the raw chicken.", false);
                case WesternStep.Sear:
                case WesternStep.Cook:
                    if (!PanReady || !round.Heat)
                        return (panZone.position, "Return the pan to burner 1. Keep the burner on.", false);
                    return !round.Flipped
                        ? (PanFoodPoint, $"Leave the chicken in the pan. Flip in {Mathf.Max(0f, 2.5f-round.FirstSide):F1} s. Pick up the spatula with Grip.", false)
                        : (PanFoodPoint, $"Cook the second side. Keep the heat on. Check the centre in {Mathf.Max(0f, 3.84f-round.SecondSide):F1} s.", false);
                case WesternStep.Flip:
                    if (!round.Heat || !PanReady)
                        return (panZone.position, "Keep burner 1 on and release the pan on it before flipping.", false);
                    return spatula.isSelected
                        ? (PanFoodPoint, "Move the spatula next to the chicken and squeeze the index trigger once to flip.", false)
                        : (spatula.transform.position, "Time to flip. Release the tongs. Hold the spatula with the side Grip.", false);
                case WesternStep.Probe:
                    if (!PanReady || (!round.Heat && round.SimulatedTemperature < WesternRound.SafeTemperature))
                        return (burner.transform.position, "Put the pan on burner 1 and turn it on to finish cooking.", true);
                    if (round.SimulatedTemperature < WesternRound.SafeTemperature)
                        return (PanFoodPoint, $"Keep heating for {Mathf.Max(0f,3.84f-round.SecondSide):F1} s. Wait before inserting the probe.", false);
                    var probe = tools[WesternItem.Probe].Grab;
                    return probe.isSelected
                        ? (PanFoodPoint, "Insert the probe tip into the centre of the chicken. Wait for a 74 C or higher reading.", false)
                        : (probe.transform.position, "Use the clean thermometer to check the middle of the chicken.", false);
                case WesternStep.HeatOff:
                    return (burner.transform.position, "Temperature passed. Turn burner 1 off.", false);
                case WesternStep.Scoop:
                    if (chicken.Where==Location.OnSpatula)
                        return (tools[WesternItem.Plate].Grab.transform.position,"Carry the chicken over your plate to slide it off.",false);
                    return spatula.isSelected ? (chicken.Transform.position,"Slide the spatula under the chicken now.",false)
                        : (spatula.transform.position,"Pick up the spatula to serve the cooked chicken now.",false);
                case WesternStep.Wash:
                    return (WashTarget, "Open the faucet. Hold an empty hand under it before salad prep.", false);
                case WesternStep.Toss:
                    if (!tools[WesternItem.CleanTongs].Grab.isSelected)
                        return (tools[WesternItem.CleanTongs].Grab.transform.position,"Pick up the clean salad tongs.",false);
                    return (salad.Transform.position, "Toss with the clean tongs. Close and release the trigger twice.", false);
                case WesternStep.Plate:
                    if (chicken.Where == Location.HeldByTongs || salad.Where == Location.HeldByTongs)
                        return (tools[WesternItem.Plate].Grab.transform.position, "Release the trigger above the clean plate.", false);
                    var cleanGrip = tools[WesternItem.CleanTongs].Grab;
                    if (!cleanGrip.isSelected) return (cleanGrip.transform.position, "Pick up the clean tongs.", false);
                    return (salad.Transform.position, "Hold the trigger to carry the salad to your plate.", false);
                default:
                    if (!IsTrayOnCounter())
                        return (passZone.position,"Put the serving tray flat on a worktop.",false);
                    var dish = tools[WesternItem.Plate].Grab;
                    return dish.isSelected ? (PassPoint, "Set the plate on the serving tray and let go.", false)
                        : (dish.transform.position, "Pick up the full plate by its edge.", false);
            }
        }

        private Transform PointerOwner(Vector3 at)
        {
            if (at==shaker.transform.position) return shaker.transform;
            if (at==chicken.Transform.position) return chicken.Transform;
            if (at==salad.Transform.position) return salad.Transform;
            if (at==BowlPoint) return saladBowl;
            if (at==CutPoint && round.Step==WesternStep.Bowl && salad.Where==Location.Prep && !round.UnsafeFood) return salad.Transform;
            if (at==CutPoint) return saladBoard;
            if (at==PanFoodPoint) return pan.transform;
            if (at==spatula.transform.position) return spatula.transform;
            if (at==burner.transform.position) return burner.transform;
            if (at==faucet.transform.position) return faucet.transform;
            foreach (var entry in tools)
                if (at==entry.Value.Grab.transform.position) return entry.Value.Grab.transform;
            if (at==leftDoor.GetAttachTransform(null).position) return leftDoor.GetAttachTransform(null);
            if (at==rightDoor.GetAttachTransform(null).position) return rightDoor.GetAttachTransform(null);
            return null; // Placement markers are fixed world points, not the entire appliance.
        }

        private void LateUpdate()
        {
            if (started)
            {
                if (chicken.Where == Location.Plate) FollowDish(chicken);
                if (salad.Where == Location.Plate) FollowDish(salad);
                if (salad.Where == Location.Prep && !lettuce.Pouring) PositionLeaves();
            }
            if (pointer == null) return;
            if (!started || !level || !level.Router || level.Router.IsGameplayBlocked || round.DecisionPending || round.Completed)
            {
                pointer.Hide();
                return;
            }
            if (chicken.Carrier && chicken.Where == Location.HeldByTongs) FollowTongs(chicken);
            Vector3 at = pointerOwner ? pointerOwner.position + pointerOffset : pointerPoint;
            pointer.PointAt(at, pointerOwner, compactPointer);
        }

        private Vector3 WashTarget => !TapOn
            ? faucet.transform.position : Basin;

        private void UpdateTraces(Camera head)
        {
            if (round.Recovery == WesternRecovery.None)
            {
                SetActive(toolOutline.gameObject, false);
                SetActive(toolTrace.gameObject, false);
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
            Trace(rawTrace, origin, round.SourceWasOnFloor ? "1  FLOOR CONTACT" : "1  RAW CHICKEN", head);
            Trace(toolTrace, tongs, "2  " + ItemName(round.SourceTool).ToUpperInvariant(), head);
            Trace(saladTrace, greens, round.SaladStaged ? "3  CONTAMINATED SALAD" : "3  SALAD DISCARDED", head);
            Mark(rawOutline, source);
            Mark(toolOutline, tools[round.SourceTool].Grab.transform.position);
            if (round.IsUnsafe(WesternItem.Salad))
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
            Trace(label, food.Transform.position + room.up * .14f, food.Where == Location.Waste ? "WASTE" : "UNSAFE FOOD", head);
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

        private (Vector3,string,bool) RinseGuide(WesternItem item)
        {
            var tool=tools[item].Grab;
            if (!tool.isSelected) return (tool.transform.position,"Pick up the dirty "+ItemName(item)+".",true);
            if (!TapOn) return (WashTarget,"Open the faucet with your free hand.",true);
            return (Basin,"Hold the tool in the water until it is clean.",true);
        }

        private static string ItemName(WesternItem item) => item switch
        {
            WesternItem.RawTongs => "raw tongs",
            WesternItem.CleanTongs => "clean tongs",
            WesternItem.Plate => "plate",
            WesternItem.Probe => "probe",
            WesternItem.MeatKnife => "red meat knife",
            WesternItem.VegetableKnife => "green vegetable knife",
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
