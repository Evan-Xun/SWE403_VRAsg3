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
        private enum Location { Hidden, Shelf, Free, Prep, Pan, HeldByTongs, Plate, Waste }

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
        private readonly Dictionary<XRGrabInteractable, Pose> cookingToolHomes = new();
        private readonly HashSet<WesternItem> isolatedTools = new();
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

            rawZone = Find("Raw Chicken Placement");
            saladBoard = Find("Salad Cutting Board");
            boardGrab = saladBoard.GetComponent<XRGrabInteractable>();
            saladBowl = Find("Salad Bowl");
            saladStation = Find("Salad Bowl Placement");
            knife = Find("Chef Knife").GetComponent<XRGrabInteractable>();
            panZone = Find("Pan Placement");
            washZone = Find("Wash Basin Position");
            var board = Find("SNK_Drainboard").GetComponent<MeshRenderer>().bounds;
            toolWashPoint = new Vector3(board.center.x, board.max.y+.005f, board.center.z);
            wasteZone = Find("Waste Drop Position");
            passZone = Find("Finished Plate Placement");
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
            foreach (var tool in new[] { pan, spatula, shaker })
                cookingToolHomes.Add(tool, new Pose(tool.transform.position, tool.transform.rotation));
            pan.selectExited.AddListener(OnFryingPanReleased);
            if (PanReady) DockFryingPan();
            foreach (var station in new[] { saladBoard, saladBowl })
            {
                var grab = station.GetComponent<XRGrabInteractable>();
                cookingToolHomes.Add(grab, new Pose(station.position, station.rotation));
                DockPreparationStation(grab);
                grab.selectExited.AddListener(OnPreparationStationReleased);
            }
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
            foreach (var station in new[] { saladBoard, saladBowl })
                if (station && station.TryGetComponent<XRGrabInteractable>(out var grab))
                    grab.selectExited.RemoveListener(OnPreparationStationReleased);

            // Authored tools retain their listeners between visits to the restaurant.
            foreach (var entry in tools)
                if (entry.Value.Grab && (entry.Value.RestoreAfterDock || entry.Value.HomeDocked || isolatedTools.Contains(entry.Key)))
                    entry.Value.Grab.GetComponent<Rigidbody>().isKinematic = false;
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
        private Vector3 toolWashPoint;
        private static bool Near(Vector3 a, Vector3 b, float radius) => (a - b).sqrMagnitude < radius * radius;

        private void BuildStationProps()
        {
            cloth=Shape(transform,PrimitiveType.Cube,Vector3.zero,new Vector3(.14f,.021f,.095f),new Color(.2f,.82f,.74f));
            cloth.name="Cleaning pad";
            cloth.SetActive(false);
        }

        private void Flip(UnityEngine.XR.Interaction.Toolkit.ActivateEventArgs _)
        {
            if (started && !level.Router.IsGameplayBlocked && Near(spatula.transform.position, PanFoodPoint, .36f))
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
            if (!knifeBlade || !knife.isSelected || boardGrab.isSelected || round.Step != WesternStep.Cut ||
                round.FirstAid != WesternFirstAid.None || salad.Where != Location.Prep ||
                !Near(salad.Transform.position, CutPoint, .24f))
            {
                chopArmed = false;
                previousBladeHeight = float.PositiveInfinity;
                return;
            }

            Transform blade = knifeBlade.transform;
            float height = knifeBlade.bounds.min.y;
            var vegetables = salad.Grab.GetComponent<BoxCollider>();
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
                        ConfirmCut();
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

        private float washTime, reviewTime, sanitizeTime, scrubDistance;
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
            var hand=cleaning ? FreeHandNear(CutPoint,.28f) : null;
            cloth.SetActive(hand);
            if(hand)
            {
                var offset=Vector3.ClampMagnitude(Vector3.ProjectOnPlane(hand.transform.position-CutPoint,room.up),.17f);
                cloth.transform.SetPositionAndRotation(CutPoint+offset,room.rotation);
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
                reviewTime=FreeHandNear(BowlPoint,.30f) ? reviewTime+Time.deltaTime : 0;
                if(reviewTime>.6f) { round.ReviewContacts(); reviewTime=0; }
                return;
            }
            bool washNow=round.Recovery is WesternRecovery.FirstWash or WesternRecovery.FinalWash ||
                (round.Recovery==WesternRecovery.None && round.Step==WesternStep.Wash);
            washTime=washNow && TapOn && FreeHandNear(Basin,.21f) ? washTime+Time.deltaTime : 0;
            if(washTime>=.7f) { round.WashHands(); washTime=0; return; }

            // The isolated tool must still be on the drainboard. Keep this gesture
            // separate from rinsing a hand under the adjacent faucet.
            bool canSanitize=round.Recovery is WesternRecovery.None or WesternRecovery.Sanitize;
            sanitizeTime=canSanitize && isolatedTools.Count>0 && FreeHandNear(toolWashPoint+room.up*.09f,.17f) ? sanitizeTime+Time.deltaTime : 0;
            if(sanitizeTime>=.7f) { Sanitize(); sanitizeTime=0; }
        }

        private void Sanitize()
        {
            foreach (var entry in tools)
            {
                WesternItem item = entry.Key;
                if (!isolatedTools.Contains(item) || (round.Recovery != WesternRecovery.None && item != round.SourceTool))
                    continue;
                if (item == WesternItem.Plate && (round.ChickenPlated || round.SaladPlated))
                {
                    Notice("Discard the unsafe food before sanitizing the plate.");
                    return;
                }
                if (!round.Sanitize(item))
                    return;

                isolatedTools.Remove(item);
                entry.Value.Grab.GetComponent<Rigidbody>().isKinematic = false;
                DockToolHome(entry.Value);
                return;
            }
            Notice("Let go of the marked tool by the sink first.");
        }

        private void RegisterTool(WesternItem item, XRGrabInteractable grab)
        {
            tools.Add(item, new Tool
            {
                Grab = grab,
                Home = grab.transform.position,
                Rotation = grab.transform.rotation,
                Tongs = grab.GetComponent<KitchenTongs>()
            });
            DockToolHome(tools[item]);
            UnityEngine.Events.UnityAction<UnityEngine.XR.Interaction.Toolkit.SelectEnterEventArgs> enter = _ =>
            {
                var tool = tools[item];
                tool.RestoreAfterDock = isolatedTools.Remove(item) || tool.HomeDocked;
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
            if (tool.RestoreAfterDock)
            {
                tool.Grab.GetComponent<Rigidbody>().isKinematic = false;
                tool.RestoreAfterDock = false;
            }
            if (!started || !isActiveAndEnabled) return;
            if (released && item==WesternItem.Plate && !round.DecisionPending && round.Step==WesternStep.Serve &&
                !level.Router.IsGameplayBlocked &&
                Near(tool.Grab.transform.position,passZone.position,.32f) && round.Serve(true))
            {
                MoveTool(tool,passZone.position,tool.Rotation);
                tool.Grab.GetComponent<Rigidbody>().isKinematic=true;
                tool.HomeDocked=true;
                return;
            }
            if (Near(tool.Grab.transform.position, tool.Home, .14f))
            {
                DockToolHome(tool);
                return;
            }
            bool reDock = item==round.SourceTool && (round.Recovery is WesternRecovery.FirstWash or WesternRecovery.Counter or WesternRecovery.Sanitize);
            if (round.DecisionPending || !Near(tool.Grab.transform.position, toolWashPoint, .29f) || (!reDock && !round.Isolate(item)))
                return;

            isolatedTools.Add(item);
            tool.Grab.GetComponent<Rigidbody>().isKinematic = true;
            // Rest the physical model on the existing drainer, accounting for offset pivots.
            Vector3 point = toolWashPoint + room.forward * SlotOffset(item);
            MoveTool(tool, point, tool.Rotation);
            float minY = float.PositiveInfinity;
            foreach (var model in tool.Grab.GetComponentsInChildren<MeshRenderer>())
                if (model.enabled && !model.GetComponent<TextMesh>())
                    minY = Mathf.Min(minY, model.bounds.min.y);
            if (!float.IsInfinity(minY))
                MoveTool(tool, point + room.up*(point.y-minY), tool.Rotation);
        }

        private float SlotOffset(WesternItem item)
        {
            // Allocate the nearest free strip so removing one tool does not reuse another's spot.
            for (int i = 0; i < tools.Count; i++)
            {
                float offset = (i%2==0 ? -1 : 1)*((i+1)/2)*.065f;
                bool free = true;
                foreach (var other in isolatedTools)
                    if (other!=item && Mathf.Abs(Vector3.Dot(tools[other].Grab.transform.position-toolWashPoint,room.forward)-offset)<.03f)
                        free = false;
                if (free) return offset;
            }
            return 0f;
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
            MoveGrab(pan, panZone.position, cookingToolHomes[pan].rotation);
            pan.GetComponent<Rigidbody>().isKinematic = true;
        }

        private void OnPreparationStationReleased(UnityEngine.XR.Interaction.Toolkit.SelectExitEventArgs args)
        {
            if (!args.isCanceled && args.interactableObject is XRGrabInteractable grab)
            {
                if (grab==boardGrab && lettuce.Pouring)
                {
                    grab.GetComponent<Rigidbody>().isKinematic=true;
                    return;
                }
                DockPreparationStation(grab);
                if (started) FollowLettuce();
            }
        }

        private void DockPreparationStation(XRGrabInteractable grab)
        {
            Pose home = cookingToolHomes[grab];
            MoveGrab(grab, home.position, home.rotation);
            grab.GetComponent<Rigidbody>().isKinematic = true;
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
                    if (fell || height < -.24f)
                    {
                        Vector3 recoveryPoint = room.TransformPoint(FloorRecoveryPoint(grab.transform.position));
                        if (fell)
                            item.Value.LastFloorPoint = recoveryPoint;
                        MoveTool(item.Value, recoveryPoint, item.Value.Rotation);
                    }
                }
            }

            // Cooking implements outside the hygiene-tracked tool set must remain retrievable.
            foreach (var entry in cookingToolHomes)
            {
                var grab = entry.Key;
                if (!grab || grab.isSelected) continue;
                Vector3 local = room.InverseTransformPoint(grab.transform.position);
                if (local.y < -.24f || Mathf.Abs(local.x) > 4.6f || local.z < -4.9f || local.z > 3.7f)
                {
                    MoveGrab(grab, entry.Value.position, entry.Value.rotation);
                    if (grab == pan && PanReady) DockFryingPan();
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
                case Location.Plate:
                    var plate = tools[WesternItem.Plate].Grab.transform;
                    SetFoodPosition(food, plate.position + room.up * .038f +
                        room.right * (food.Item == WesternItem.Chicken ? -.065f : .069f), room.rotation);
                    SetFoodSelectable(food, round.IsUnsafe(food.Item));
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
                    if ((item == WesternItem.RawTongs && round.Step == WesternStep.Pan && chicken.Where is Location.Prep or Location.Free) ||
                        (item == WesternItem.CleanTongs && round.Step == WesternStep.Plate && chicken.Where is Location.Pan or Location.Free))
                        TryCarry(chicken, tool);
                }
                if (!tool.WasClosed && salad.Where is Location.Prep or Location.Free && Near(tip, salad.Transform.position, .19f))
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
            var plate = tools[WesternItem.Plate].Grab.transform;
            if (item == WesternItem.CleanTongs && Near(tip, plate.position, .26f) && round.Plate(food.Item, item))
            {
                Pin(food, Location.Plate, tip, room.rotation);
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

            Vector3 prepPoint = isSalad ? lettuce.BoardPoint(saladBoard) : rawZone.position + room.up * .025f;
            if (Near(point, prepPoint, .24f) && round.Stage(food.Item))
            {
                Pin(food, Location.Prep, prepPoint, isSalad ? saladBoard.rotation : room.rotation);
                if (isSalad && round.SaladCut) food.Grab.enabled=false;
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
            if (food.Item == WesternItem.Chicken) effects?.FreshChicken();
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
            SetFoodSelectable(food, location is not (Location.Pan or Location.Plate or Location.HeldByTongs));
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
            position.z -= .18f;
            position.y = .900f + .0205f;
            var root = ItemObject("Training probe", position, new Vector3(.236f, .045f, .047f));
            root.GetComponent<BoxCollider>().center = Vector3.up * .002f;
            Shape(root.transform, PrimitiveType.Cube, new Vector3(-.047f, 0f, 0f),
                new Vector3(.121f, .041f, .039f), new Color(.14f, .23f, .27f));
            Shape(root.transform, PrimitiveType.Cube, new Vector3(-.066f, .022f, 0f),
                new Vector3(.054f, .004f, .023f), new Color(.61f, .79f, .65f));
            Shape(root.transform, PrimitiveType.Cube, new Vector3(.055f, 0f, 0f),
                new Vector3(.126f, .010f, .012f), Color.gray);
            Shape(root.transform, PrimitiveType.Sphere, new Vector3(.116f, 0f, 0f),
                Vector3.one * .025f, new Color(.86f, .67f, .24f));
            var grab = RegisterGrab(root);
            grab.selectExited.AddListener(_ => root.GetComponent<Rigidbody>().isKinematic = false);
            return grab;
        }

        private XRGrabInteractable CreateShaker()
        {
            var root = ItemObject("Training seasoning", new Vector3(-3.99f, .9665f, 1.28f), new Vector3(.065f, .133f, .065f));
            Instantiate(Resources.Load<GameObject>("WesternCooking/Paprika"), root.transform, false);
            var grab = RegisterGrab(root);
            grab.selectExited.AddListener(_ => root.GetComponent<Rigidbody>().isKinematic = false);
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
