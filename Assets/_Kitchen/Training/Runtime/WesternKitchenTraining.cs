using System;
using System.Collections.Generic;
using Kitchen.Western;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using Unity.XR.CoreUtils;

namespace Kitchen.Training
{
    [RequireComponent(typeof(WesternTrainingControls))]
    [DisallowMultipleComponent]
    public sealed partial class WesternKitchenTraining : MonoBehaviour
    {
        private enum Location { Hidden, Shelf, Free, Prep, Pan, HeldByTongs, OnSpatula, Plate, Waste }

        private sealed class Food
        {
            public WesternItem Item;
            public XRGrabInteractable Grab;
            public Rigidbody Body;
            public Location Where;
            public float wasteUntil;
            public Vector3 Shelf;
            public XRGrabInteractable Carrier;
            public MeshRenderer[] Visuals;
            public Transform Transform => Grab.transform;
        }

        private sealed class Tool
        {
            public XRGrabInteractable Grab;
            public Vector3 Home;
            public Quaternion Rotation;
            public Vector3 LastFloorPoint;
            public KitchenTongs Tongs;
            public bool WasClosed;
            public bool RestoreAfterDock;
            public bool HomeDocked;
        }

        private readonly WesternRound round = new();
        private readonly Dictionary<WesternItem, Tool> tools = new();
        private readonly Dictionary<WesternItem,float> rinsing = new();
        private readonly List<Material> materials = new();
        private KitchenLevel level;
        private Transform room;
        private Transform rawZone, saladBoard, saladBowl, saladStation, panZone, washZone, wasteZone, passZone;
        private KitchenHinge leftDoor, rightDoor, burner, faucet;
        private XRGrabInteractable pan, spatula, shaker, knife;
        private Food chicken, salad;
        private WesternCookingEffects effects;
        private Renderer displayHandle, displayStem;
        private GameObject cloth;
        private bool probeInside, started;
        private MeshRenderer knifeBlade;
        private Bounds bladeBounds;
        private XRDirectInteractor[] cuttingHands = Array.Empty<XRDirectInteractor>();
        private readonly Collider[] bladeHits = new Collider[24];
        private bool chopArmed;
        private float previousBladeHeight;
        private GameObject cutBlood;
        private readonly GameObject[] bloodDrops = new GameObject[3];
        private AudioSource sound;
        private AudioClip cue;

        private void Start()
        {
            level = GetComponentInParent<KitchenLevel>();
            room = level.Room;
            if (!room)
                return;
            propertyBlock = new MaterialPropertyBlock();

            tabletop = WesternTabletop.Prepare(room);
            rawZone = Find("Raw Prep Cutting Board");
            saladBoard = Find("Salad Cutting Board");
            boardGrab = saladBoard.GetComponent<XRGrabInteractable>();
            saladBowl = Find("Salad Bowl");
            saladStation = Find("Salad Bowl Placement");
            knife = Find("Chef Knife").GetComponent<XRGrabInteractable>();
            panZone = Find("Pan Placement");
            washZone = Find("Wash Basin Position");
            wasteZone = Find("Waste Drop Position");
            passZone = Find("Service Tray");
            leftDoor = Find("Cold Door L Hinge").GetComponent<KitchenHinge>();
            rightDoor = Find("Cold Door R Hinge").GetComponent<KitchenHinge>();
            burner = Find("Burner 1 Dial").GetComponent<KitchenHinge>();
            faucet = Find("Faucet Lever Hinge").GetComponent<KitchenHinge>();
            pan = Find("Frying Pan").GetComponent<XRGrabInteractable>();
            spatula = Find("Cooking Spatula").GetComponent<XRGrabInteractable>();

            chicken = CreateFood(WesternItem.Chicken, new Vector3(-4.23f, 1.12f, 2.48f));
            salad = CreateFood(WesternItem.Salad, new Vector3(-4.23f, 1.4145f, 3.05f));
            Supply(chicken, chicken.Shelf);
            Supply(salad, salad.Shelf);
            RegisterTool(WesternItem.RawTongs, Find("Raw Poultry Tongs").GetComponent<XRGrabInteractable>());
            RegisterTool(WesternItem.CleanTongs, Find("Clean Salad Tongs").GetComponent<XRGrabInteractable>());
            RegisterTool(WesternItem.Plate, Find("Serving Plate").GetComponent<XRGrabInteractable>());
            RegisterTool(WesternItem.Probe, CreateProbe());
            shaker = CreateShaker();
            effects = new WesternCookingEffects(transform, chicken.Transform, panZone.position - room.up * .019f, Outlet);
            PrepareKnives();
            SetupPrep();
            foreach (var dish in tabletop.Plates)
            {
                dishHomes[dish] = new Pose(dish.transform.position, dish.transform.rotation);
                dish.selectEntered.AddListener(PickedDish);
            }
            KitchenGripPose.ConfigureRoom(room);
            KitchenGripPose.ConfigureRoom(transform);
            pan.selectExited.AddListener(OnFryingPanReleased);
            if (PanReady) DockFryingPan();
            spatula.activated.AddListener(Flip);
            ConfigureCutting();

            BuildGuide();
            BuildStationProps();
            started = true;
        }

        private void OnDisable()
        {
            if (spatula)
                spatula.activated.RemoveListener(Flip);
            ClearTreatment();
            if (meatHandle) meatHandle.SetPropertyBlock(originalHandle);
            if (pan)
                pan.selectExited.RemoveListener(OnFryingPanReleased);
            if (tabletop)
                foreach (var dish in tabletop.Plates) if (dish) dish.selectEntered.RemoveListener(PickedDish);
            RestoreSigns();
            foreach (var unbind in toolUnbind.Values)
                unbind();
            toolUnbind.Clear();
        }

        private void OnDestroy()
        {
            effects?.Dispose();
            if (displayHandle) displayHandle.enabled = true;
            if (displayStem) displayStem.enabled = true;
            pointer?.Dispose();
            foreach (var material in materials)
                Destroy(material);
            if (chop) Destroy(chop);
            if (cue)
                Destroy(cue);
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
            if (level && level.Router && level.Router.IsGameplayBlocked) return;
            if (started && !round.Completed)
            {
                AutoWaste(chicken);
                AutoWaste(salad);
            }
            if (!started || round.Completed || round.DecisionPending)
            {
                if (started) RefreshGuide();
                return;
            }

            FollowLettuce();
            UpdateCutBlood();
            float dial = Mathf.Abs(burner.Angle);
            round.SetHeat(dial >= 12f);
            effects.Burner(dial, PanReady, Time.time);
            effects.Faucet(TapOn || round.FirstAid == WesternFirstAid.Rinse, Time.time);
            round.AdvanceHeat(Time.deltaTime, PanReady);
            TrackFood(chicken);
            TrackFood(salad);
            TrackCutting();
            TrackPour();
            TrackStationWork();
            if (round.FirstAid != WesternFirstAid.None)
            {
                TrackFloors();
                RefreshGuide();
                return;
            }
            TrackTongs(WesternItem.RawTongs);
            TrackTongs(WesternItem.CleanTongs);
            TrackProbe();
            TrackScoop();
            TrackFloors();
            bool seasonable = round.Step == WesternStep.Season && round.Recovery == WesternRecovery.None &&
                !round.IsUnsafe(WesternItem.Chicken) && chicken.Where is Location.Prep or Location.Free;
            if (effects.Pour(shaker.transform, shaker.isSelected, seasonable, Time.deltaTime) && seasonable)
                round.Season();

            RefreshGuide();
        }

        private bool PanReady => !pan.isSelected && Near(pan.transform.position, panZone.position, .19f);
        private Vector3 PanFoodPoint => pan.transform.position + room.up * .046f;
        private Vector3 CutPoint => saladBoard.position + room.up * .055f;
        private Vector3 BowlPoint => saladBowl.position + room.up * .055f;
        private Vector3 Waste => wasteZone.position + room.up * .10f;
        private Vector3 WipePoint => injuredBoard ? injuredBoard.position+room.up*.055f : CutPoint;
        private static bool Near(Vector3 a, Vector3 b, float radius) => (a - b).sqrMagnitude < radius * radius;

        private void BuildStationProps()
        {
            cloth=Shape(transform,PrimitiveType.Cube,Vector3.zero,new Vector3(.14f,.021f,.095f),new Color(.2f,.82f,.74f));
            cloth.name="Cleaning pad";
            cloth.SetActive(false);
        }

        private void Flip(UnityEngine.XR.Interaction.Toolkit.ActivateEventArgs _)
        {
            if (started && round.Step!=WesternStep.Scoop && !round.IsUnsafe(WesternItem.Spatula) && !level.Router.IsGameplayBlocked && Near(spatula.transform.position, PanFoodPoint, .36f))
                round.Flip(PanReady);
        }

        private void ConfigureCutting()
        {
            foreach (var mesh in knife.GetComponentsInChildren<MeshFilter>())
                if (mesh.name == "GYU_Blade" && mesh.sharedMesh)
                {
                    knifeBlade = mesh.GetComponent<MeshRenderer>();
                    bladeBounds = mesh.sharedMesh.bounds;
                    break;
                }

            var rig = Camera.main ? Camera.main.GetComponentInParent<XROrigin>() : null;
            if (rig)
                cuttingHands = rig.GetComponentsInChildren<XRDirectInteractor>(true);
        }

        private void TrackCutting()
        {
            TrackBlade(meatKnife, meatBlade, WesternItem.MeatKnife);
            TrackBlade(knife, knifeBlade, WesternItem.VegetableKnife);
            bool meat = round.Step == WesternStep.ScoreMeat;
            var bladeMesh = meat ? meatBlade : knifeBlade;
            var cutter = meat ? meatKnife : knife;
            var food = meat ? chicken : salad;
            var board = meat ? rawZone : saladBoard;
            if (!bladeMesh || !cutter.isSelected || !BoardReady(board) ||
                (!meat && round.Step != WesternStep.Cut) || round.FirstAid != WesternFirstAid.None ||
                food.Where != Location.Prep || !Near(food.Transform.position,board.position,.21f))
            {
                chopArmed = false;
                previousBladeHeight = float.PositiveInfinity;
                return;
            }

            Transform blade = bladeMesh.transform;
            float height = bladeMesh.bounds.min.y;
            var vegetables = food.Grab.GetComponent<BoxCollider>();
            if (!vegetables) return;
            float top = vegetables.bounds.max.y;
            if (height >= top + .032f) chopArmed = true;

            if (chopArmed && height <= previousBladeHeight - .001f && height <= top + .008f)
            {
                Vector3 scale = blade.lossyScale;
                Vector3 extents = Vector3.Scale(bladeBounds.extents,
                    new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
                int hits = Physics.OverlapBoxNonAlloc(blade.TransformPoint(bladeBounds.center),
                    extents + Vector3.one * .006f, bladeHits, blade.rotation, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < hits; i++)
                    if (bladeHits[i] == vegetables)
                    {
                        chopArmed = false;
                        if (meat) ScoreChicken(); else ConfirmCut();
                        break;
                    }
            }
            previousBladeHeight = height;
        }

        private void CleanPrepSurface()
        {
            if (round.FirstAid == WesternFirstAid.CleanBoard)
            {
                round.AdvanceFirstAid(WesternFirstAid.CleanBoard);
                ClearTreatment();
            }
            else
                round.CleanCounter();
        }

        private float washTime, reviewTime, scrubDistance;
        private Vector3 lastWipe;
        private XRDirectInteractor wipingHand;

        private XRDirectInteractor FreeHandNear(Vector3 point,float radius)
        {
            foreach(var hand in cuttingHands)
                if(hand && hand.isActiveAndEnabled && !hand.hasSelection && Near(hand.transform.position,point,radius))
                    return hand;
            return null;
        }

        private void TrackStationWork()
        {
            bool cleaning=round.FirstAid==WesternFirstAid.CleanBoard || round.Recovery==WesternRecovery.Counter;
            var hand=cleaning ? FreeHandNear(WipePoint,.28f) : null;
            cloth.SetActive(hand);
            if(hand)
            {
                var offset=Vector3.ClampMagnitude(Vector3.ProjectOnPlane(hand.transform.position-WipePoint,room.up),.17f);
                cloth.transform.SetPositionAndRotation(WipePoint+offset,room.rotation);
                if(wipingHand==hand)
                    scrubDistance+=Mathf.Min((offset-lastWipe).magnitude,Time.deltaTime*.75f);
                lastWipe=offset;
                if(scrubDistance>=.26f) { CleanPrepSurface(); scrubDistance=0; }
            }
            else if(!cleaning) scrubDistance=0;
            wipingHand=hand;
            if(round.FirstAid!=WesternFirstAid.None) return;

            if(round.Recovery==WesternRecovery.Review)
            {
                reviewTime=FreeHandNear(salad.Transform.position,.30f) ? reviewTime+Time.deltaTime : 0;
                if(reviewTime>.6f) { round.ReviewContacts(); reviewTime=0; }
                return;
            }
            bool washNow=round.Recovery is WesternRecovery.FirstWash or WesternRecovery.FinalWash ||
                (round.Recovery==WesternRecovery.None && round.Step==WesternStep.Wash);
            washTime=washNow && TapOn && FreeHandNear(Basin,.21f) ? washTime+Time.deltaTime : 0;
            if(washTime>=.7f) { round.WashHands(); washTime=0; return; }

            RinseTools();
        }

        private void RegisterTool(WesternItem item, XRGrabInteractable grab, bool dock = true)
        {
            tools.Add(item, new Tool
            {
                Grab = grab,
                Home = grab.transform.position,
                Rotation = grab.transform.rotation,
                Tongs = grab.GetComponent<KitchenTongs>()
            });
            if (dock) DockToolHome(tools[item]);
            UnityEngine.Events.UnityAction<UnityEngine.XR.Interaction.Toolkit.SelectEnterEventArgs> enter = _ =>
            {
                var tool = tools[item];
                tool.RestoreAfterDock = tool.HomeDocked;
                tool.HomeDocked = false;
            };
            UnityEngine.Events.UnityAction<UnityEngine.XR.Interaction.Toolkit.SelectExitEventArgs>
                exit = args => TryDock(item, !args.isCanceled);
            grab.selectEntered.AddListener(enter);
            grab.selectExited.AddListener(exit);
            toolUnbind[item] = () =>
            {
                if (!grab) return;
                grab.selectEntered.RemoveListener(enter);
                grab.selectExited.RemoveListener(exit);
            };
        }

        private readonly Dictionary<WesternItem, Action> toolUnbind = new();

        private void TryDock(WesternItem item, bool released)
        {
            var tool = tools[item];
            if (tool.Tongs && started && isActiveAndEnabled && !level.Router.IsGameplayBlocked && !round.DecisionPending)
            {
                // Release at the hand before returning the tool to its dock.
                ReleaseCarry(chicken, item, tool.Grab);
                ReleaseCarry(salad, item, tool.Grab);
                tool.WasClosed = false;
            }
            if (tool.RestoreAfterDock && item != WesternItem.Plate)
            {
                tool.Grab.GetComponent<Rigidbody>().isKinematic = false;
                tool.RestoreAfterDock = false;
            }
            if (!started || !isActiveAndEnabled) return;
            if (released && item==WesternItem.Plate && !round.DecisionPending && round.Step==WesternStep.Serve &&
                !passZone.GetComponent<XRGrabInteractable>().isSelected && IsTrayOnCounter() &&
                !level.Router.IsGameplayBlocked &&
                Near(tool.Grab.transform.position,PassPoint,.29f) && round.Serve(true))
            {
                MoveTool(tool,PassPoint,passZone.rotation);
                tool.Grab.GetComponent<Rigidbody>().isKinematic=true;
                tool.HomeDocked=true;
                return;
            }
            if (item is WesternItem.Seasoning or WesternItem.Probe or WesternItem.RawTongs or WesternItem.CleanTongs or WesternItem.Spatula)
                RestOnCounter(tool.Grab);
            if (item is WesternItem.MeatKnife or WesternItem.VegetableKnife)
            {
                if (Near(tool.Grab.transform.position, tool.Home, .09f) && !round.IsUnsafe(item))
                    DockToolHome(tool);
                else RestOnCounter(tool.Grab);
            }
            if (item is WesternItem.RedBoard or WesternItem.GreenBoard)
            {
                if (item == WesternItem.GreenBoard && lettuce.Pouring)
                    tool.Grab.GetComponent<Rigidbody>().isKinematic = true;
                else SetDownBoard(tool.Grab);
            }
            if (item == WesternItem.Spatula && chicken.Where==Location.OnSpatula) UnloadSpatula();
        }

        private void OnFryingPanReleased(UnityEngine.XR.Interaction.Toolkit.SelectExitEventArgs args)
        {
            if (!args.isCanceled && PanReady)
                DockFryingPan();
            else
                pan.GetComponent<Rigidbody>().isKinematic = false;
        }

        private void DockFryingPan()
        {
            MoveGrab(pan, panZone.position, tools[WesternItem.Pan].Rotation);
            pan.GetComponent<Rigidbody>().isKinematic = true;
        }

        private static void DockToolHome(Tool tool)
        {
            MoveTool(tool, tool.Home, tool.Rotation);
            tool.Grab.GetComponent<Rigidbody>().isKinematic = true;
            tool.HomeDocked = true;
        }

        private static void MoveTool(Tool tool, Vector3 point, Quaternion rotation) =>
            MoveGrab(tool.Grab, point, rotation);

        private static void MoveGrab(XRGrabInteractable grab, Vector3 point, Quaternion rotation)
        {
            var body = grab.GetComponent<Rigidbody>();
            body.position = point;
            body.rotation = rotation;
            grab.transform.SetPositionAndRotation(point, rotation);
            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
        }

        private void TrackProbe()
        {
            var probe = tools[WesternItem.Probe].Grab;
            bool inside = chicken.Where == Location.Pan && probe.isSelected &&
                Near(probe.transform.TransformPoint(.115f, 0f, 0f), chicken.Transform.position + room.up * .020f, .068f);
            if (inside && !probeInside && PanReady && round.Step == WesternStep.Probe)
                round.Measure(round.SimulatedTemperature);
            probeInside = inside;
        }

        private void TrackFloors()
        {
            foreach (var item in tools)
            {
                var grab = item.Value.Grab;
                float height = room.InverseTransformPoint(grab.transform.position).y;
                if (!grab.isSelected && height < .125f)
                {
                    bool fell = round.Fall(item.Key);
                    if (fell) item.Value.LastFloorPoint = grab.transform.position;
                    if (height < -.24f) MoveTool(item.Value,room.TransformPoint(FloorRecoveryPoint(grab.transform.position)),grab.transform.rotation);
                }
            }

        }

        private Vector3 FloorRecoveryPoint(Vector3 point)
        {
            Vector3 local = room.InverseTransformPoint(point);
            return new Vector3(Mathf.Clamp(local.x, -4.4f, 4.4f), .075f, Mathf.Clamp(local.z, -4.7f, 3.3f));
        }

        private void AutoWaste(Food food)
        {
            if (food.Where == Location.Waste)
            {
                if (Time.time < food.wasteUntil || !round.Discard(food.Item)) return;
                Supply(food, food.Shelf);
                Notice("Fresh " + food.Item + " is in the refrigerator.");
                return;
            }
            if (food.Where != Location.Free || food.Grab.isSelected ||
                room.InverseTransformPoint(food.Transform.position).y >= .104f) return;

            round.Fall(food.Item);
            food.Carrier = null;
            food.wasteUntil = Time.time + 2f;
            Pin(food, Location.Waste, room.TransformPoint(FloorRecoveryPoint(food.Transform.position)), room.rotation);
            SetFoodSelectable(food, false);
            Debug.Log("[KitchenXR] Auto waste: " + food.Item);
        }

        private void TrackFood(Food food)
        {
            if (!food.Grab.gameObject.activeSelf)
                return;

            Vector3 point = food.Transform.position;
            switch (food.Where)
            {
                case Location.Shelf:
                    SetFoodSelectable(food, !OnOriginalFridgeShelf(food) || IsFoodDoorOpen(food));
                    break;
                case Location.Pan:
                    point = PanFoodPoint;
                    SetFoodPosition(food, point,
                        room.rotation * (round.Flipped ? Quaternion.Euler(180f, 0f, 0f) : Quaternion.identity));
                    SetFoodSelectable(food, round.IsUnsafe(food.Item));
                    break;
                case Location.Prep:
                    if (food == chicken) SetFoodPosition(food, RawPoint, rawZone.rotation);
                    break;
                case Location.Plate:
                    FollowDish(food);
                    SetFoodSelectable(food, round.IsUnsafe(food.Item));
                    break;
                case Location.OnSpatula:
                    SetFoodPosition(food,ScoopPoint,spatula.transform.rotation);
                    break;
                case Location.HeldByTongs:
                    FollowTongs(food);
                    break;
                case Location.Free:
                    if (!food.Grab.isSelected && round.IsUnsafe(food.Item) && Near(point, Waste, .28f) && round.Discard(food.Item))
                    {
                        Supply(food, food.Shelf);
                        Notice("Fresh portion in the refrigerator.");
                    }
                    break;
            }

            if (round.IsUnsafe(food.Item) && food.Where == Location.Prep && !food.Grab.enabled &&
                (food.Item != WesternItem.Salad || !lettuce.Pouring))
                SetFoodSelectable(food, true);
            if (food.Item == WesternItem.Chicken)
            {
                float cooked = Mathf.Clamp01((round.FirstSide + round.SecondSide) / 5.5f);
                foreach (var visual in food.Visuals)
                    Tint(visual, Color.Lerp(RawPink, Seared, cooked));
            }
        }

        private static void FollowTongs(Food food)
        {
            SetFoodPosition(food, TongTip(food.Carrier), food.Carrier.transform.rotation);
        }

        private bool OnChicken(Vector3 tip)
        {
            // Match the breast collider even while it is disabled in the pan.
            var p = chicken.Transform.InverseTransformPoint(tip);
            return Mathf.Abs(p.x) < .14f && Mathf.Abs(p.y) < .079f && Mathf.Abs(p.z) < .098f;
        }

        private void TrackTongs(WesternItem item)
        {
            var tool = tools[item];
            bool selected = tool.Grab.isSelected;
            bool closed = selected && tool.Tongs.IsClosing;
            Vector3 tip = TongTip(tool.Grab);
            if (selected)
            {
                if (chicken.Where is Location.Prep or Location.Free or Location.Pan &&
                    OnChicken(tip))
                {
                    if (round.Verified) round.TouchCookedChicken(item);
                    else round.TouchRawChicken(item);
                }
                if (salad.Where is Location.Prep or Location.Free or Location.Plate &&
                    Near(tip, salad.Transform.position, .18f))
                    round.TouchSalad(item);
                if (item == WesternItem.RawTongs && Near(tip, tools[WesternItem.Plate].Grab.transform.position, .14f))
                    round.TouchPlate(item);
            }

            if (closed)
            {
                if (OnChicken(tip))
                {
                    if (item == WesternItem.RawTongs && round.Step == WesternStep.Pan && chicken.Where is Location.Prep or Location.Free)
                        TryCarry(chicken, tool);
                }
                if (!tool.WasClosed && (salad.Where is Location.Prep or Location.Free ||
                    (salad.Where == Location.Plate && round.Step == WesternStep.Toss)) && Near(tip, salad.Transform.position, .19f))
                {
                    if (round.Step == WesternStep.Plate && item == WesternItem.CleanTongs)
                        TryCarry(salad, tool);
                    else if (round.Step == WesternStep.Toss)
                        round.Toss(item);
                }
            }

            if (!closed && tool.WasClosed)
            {
                ReleaseCarry(chicken, item, tool.Grab);
                ReleaseCarry(salad, item, tool.Grab);
            }
            tool.WasClosed = closed;
        }

        private static Vector3 TongTip(XRGrabInteractable grab) =>
            grab.GetComponent<KitchenTongs>().TipPosition;

        private void TryCarry(Food food, Tool tool)
        {
            if (food.Carrier || round.DecisionPending || food.Where == Location.Waste || round.FirstAid != WesternFirstAid.None ||
                round.Recovery != WesternRecovery.None || round.IsUnsafe(food.Item) ||
                round.HasFallen(tool == tools[WesternItem.RawTongs] ? WesternItem.RawTongs : WesternItem.CleanTongs) ||
                food.Grab.isSelected || chicken.Carrier == tool.Grab || salad.Carrier == tool.Grab)
                return;

            food.Carrier = tool.Grab;
            Pin(food, Location.HeldByTongs, TongTip(tool.Grab), tool.Grab.transform.rotation);
        }

        private void ReleaseCarry(Food food, WesternItem item, XRGrabInteractable carrier)
        {
            if (food.Carrier != carrier) return;
            food.Carrier = null;
            Vector3 tip = TongTip(carrier);
            if (item == WesternItem.RawTongs && food.Item == WesternItem.Chicken &&
                Near(tip, PanFoodPoint, .27f) && round.PutInPan(PanReady, item))
            {
                Pin(food, Location.Pan, PanFoodPoint, room.rotation);
                return;
            }
            if (item == WesternItem.CleanTongs && NearestDish(tip, .245f) is { } plate && round.Plate(food.Item, item))
            {
                UseDish(plate);
                PlateFood(food);
                return;
            }
            SetFoodPosition(food, tip, room.rotation);
            Drop(food, tip);
        }

        private void FoodReleased(Food food)
        {
            if (!started || !isActiveAndEnabled || round.DecisionPending || (level.Router && level.Router.IsGameplayBlocked)) return;
            Vector3 point = food.Transform.position;
            if (Near(point, Waste, .28f) && round.Discard(food.Item))
            {
                food.Carrier = null;
                Supply(food, food.Shelf);
                Notice("Fresh " + food.Item + " in the refrigerator.");
                return;
            }

            bool isSalad = food.Item == WesternItem.Salad;
            if (RejectWrongBoard(food,point)) return;
            if (isSalad && round.Step == WesternStep.Bowl && PlaceLeavesByHand(point)) return;
            if (isSalad && !round.IsUnsafe(food.Item) && Near(point, BowlPoint, .24f))
            {
                if (round.SaladInBowl)
                {
                    Pin(food, Location.Prep, lettuce.HeapPoint(saladBowl), saladBowl.rotation);
                    return;
                }
                if (round.Step is WesternStep.Prep or WesternStep.Cut)
                    Notice("Prepare the vegetables on the salad cutting board first.");
            }

            Vector3 prepPoint = isSalad ? lettuce.BoardPoint(saladBoard) : RawPoint;
            if (BoardReady(isSalad ? saladBoard : rawZone) && Near(point, prepPoint, .24f) && round.Stage(food.Item))
            {
                Pin(food, Location.Prep, prepPoint, isSalad ? saladBoard.rotation : rawZone.rotation);
                return;
            }

            bool wrongZone = isSalad ? Near(point, rawZone.position, .24f) :
                Near(point, CutPoint, .24f) || Near(point, BowlPoint, .24f);
            if (wrongZone)
                round.WrongZone(food.Item);
            Drop(food, point);
        }

        private void Supply(Food food, Vector3 localPosition)
        {
            food.Transform.localScale = Vector3.one;
            if (food.Item == WesternItem.Chicken)
            {
                effects?.FreshChicken();
                foreach(var mark in scores) if(mark) mark.SetActive(false);
            }
            if (food.Item == WesternItem.Salad)
            {
                lettuce.Reset();
                chopArmed = false;
                tiltTime = 0;
            }
            food.Grab.gameObject.SetActive(true);
            Pin(food, Location.Shelf, room.TransformPoint(localPosition), room.rotation);
            SetFoodSelectable(food, !OnOriginalFridgeShelf(food) || IsFoodDoorOpen(food));
        }

        private bool OnOriginalFridgeShelf(Food food) => food.Where == Location.Shelf &&
            Near(food.Transform.position, room.TransformPoint(food.Shelf), .12f);

        private bool IsFoodDoorOpen(Food food) => Mathf.Abs((food.Item == WesternItem.Chicken ? leftDoor : rightDoor).Angle) > 26f;

        private static void SetFoodPosition(Food food, Vector3 point, Quaternion rotation)
        {
            food.Transform.SetPositionAndRotation(point, rotation);
            food.Body.position = point;
            food.Body.rotation = rotation;
        }

        private void Pin(Food food, Location location, Vector3 point, Quaternion rotation)
        {
            food.Where = location;
            food.Body.isKinematic = true;
            SetFoodPosition(food, point, rotation);
            SetFoodSelectable(food, location is not (Location.Pan or Location.Plate or Location.HeldByTongs or Location.OnSpatula));
        }

        private static void SetFoodSelectable(Food food, bool selectable)
        {
            // Safe food is fixed to its carrier or cookware. Its collider must not mask the plate or pan from a mouse ray.
            foreach (var collider in food.Grab.colliders)
                if (collider) collider.enabled = selectable;
            food.Grab.enabled = selectable;
        }

        private static void Drop(Food food, Vector3 point)
        {
            food.Where = Location.Free;
            SetFoodSelectable(food, true);
            SetFoodPosition(food, point, food.Transform.rotation);
            food.Body.isKinematic = false;
            food.Body.linearVelocity = Vector3.zero;
        }

        private Food CreateFood(WesternItem item, Vector3 source)
        {
            bool poultry = item == WesternItem.Chicken;
            var root = ItemObject(poultry ? "Chicken breast" : "Iceberg lettuce", source,
                poultry ? new Vector3(.216f, .070f, .125f) : new Vector3(.168f, .134f, .168f));
            if (poultry)
            {
                Shape(root.transform, PrimitiveType.Sphere, Vector3.zero,
                    new Vector3(.201f, .068f, .120f), RawPink);
                Shape(root.transform, PrimitiveType.Sphere, new Vector3(.054f, -.008f, .009f),
                    new Vector3(.130f, .051f, .093f), RawPink);
            }
            else
            {
                lettuce = new WesternLettuce(root);
            }

            var grab = RegisterGrab(root);
            var food = new Food { Item = item, Grab = grab, Body = root.GetComponent<Rigidbody>(),
                Where = Location.Hidden, Shelf = source, Visuals = root.GetComponentsInChildren<MeshRenderer>() };
            grab.selectEntered.AddListener(_ => food.Where = Location.Free);
            grab.selectExited.AddListener(args => { if (!args.isCanceled) FoodReleased(food); });
            root.SetActive(false);
            return food;
        }

        private XRGrabInteractable CreateProbe()
        {
            // Replace the decorative probe with the working one, flat on the counter in front of its stand.
            displayHandle = Find("Probe handle").GetComponent<Renderer>();
            displayStem = Find("Probe stem").GetComponent<Renderer>();
            displayHandle.enabled = displayStem.enabled = false;
            var position = room.InverseTransformPoint(Find("Probe Rest Position").position);
            position.z = 3.047f;
            position.y = .900f + .0205f;
            var root = ItemObject("Training probe", position, new Vector3(.236f, .045f, .047f));
            root.GetComponent<BoxCollider>().center = Vector3.up * .002f;
            var shell = Instantiate(Resources.Load<GameObject>("WesternCooking/ProbeBody"),root.transform,false);
            shell.transform.localPosition = new Vector3(-.043f,0,0);
            shell.transform.localRotation = Quaternion.Euler(-90,0,0)*Quaternion.Euler(0,0,-90);
            shell.transform.localScale = new Vector3(.137f,.073f,.137f);
            Shape(root.transform,PrimitiveType.Cube,new Vector3(-.038f,.010f,0),
                new Vector3(.037f,.008f,.024f),Navy);
            probeDisplay=Label("Live probe",new Vector3(-.038f,.0146f,0),.00135f,root.transform);
            probeDisplay.transform.localRotation=Quaternion.Euler(90,0,0);
            var stem=Shape(root.transform,PrimitiveType.Cylinder,new Vector3(.069f,0,0),
                new Vector3(.006f,.049f,.006f),new Color(.74f,.79f,.85f));
            stem.transform.localRotation=Quaternion.Euler(0,0,90);
            var grab = RegisterGrab(root);
            return grab;
        }

        private XRGrabInteractable CreateShaker()
        {
            var root = ItemObject("Training seasoning", new Vector3(-4.613f, .969f, .142f), new Vector3(.065f, .133f, .065f));
            Instantiate(Resources.Load<GameObject>("WesternCooking/Paprika"), root.transform, false);
            var grab = RegisterGrab(root);
            return grab;
        }

        private GameObject ItemObject(string title, Vector3 localPosition, Vector3 size)
        {
            var item = new GameObject(title);
            item.transform.SetParent(transform, false);
            item.transform.localPosition = localPosition;
            item.AddComponent<BoxCollider>().size = size;
            var body = item.AddComponent<Rigidbody>();
            body.mass = .19f;
            body.isKinematic = true;
            return item;
        }

        private static XRGrabInteractable RegisterGrab(GameObject item)
        {
            item.SetActive(false);
            var grab = item.AddComponent<XRGrabInteractable>();
            grab.colliders.Add(item.GetComponent<Collider>());
            grab.throwOnDetach = false;
            grab.retainTransformParent = true;
            item.SetActive(true);
            return grab;
        }
    }
}
