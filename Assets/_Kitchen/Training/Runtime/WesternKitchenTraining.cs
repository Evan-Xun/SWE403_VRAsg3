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
        private enum Location { Hidden, Shelf, Free, Prep, Pan, HeldByTongs, Plate }

        private sealed class Food
        {
            public WesternItem Item;
            public XRGrabInteractable Grab;
            public Rigidbody Body;
            public Location Where;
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
        private readonly HashSet<WesternItem> washTray = new();
        private readonly List<Material> materials = new();
        private KitchenLevel level;
        private WesternTrainingControls controls;
        private Transform room;
        private Transform rawZone, saladBoard, saladBowl, saladStation, panZone, washZone, wasteZone, passZone;
        private KitchenHinge leftDoor, rightDoor, burner, faucet;
        private XRGrabInteractable pan, spatula, shaker, knife;
        private Food chicken, salad;
        private GameObject wash, sanitize, cleanCounter, review, serve, returnTools, next;
        private bool probeInside, started, contaminationDemonstrated;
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
            if (level.Router && level.Router.SelectedWesternLesson != WesternLesson.Chicken)
                return;

            controls = GetComponent<WesternTrainingControls>();
            room = level.Room;
            if (!room)
                return;
            propertyBlock = new MaterialPropertyBlock();

            rawZone = Find("Raw Chicken Placement");
            saladBoard = Find("Salad Cutting Board");
            saladBowl = Find("Salad Bowl");
            saladStation = Find("Salad Bowl Placement");
            knife = Find("Chef Knife").GetComponent<XRGrabInteractable>();
            panZone = Find("Pan Placement");
            washZone = Find("Wash Basin Position");
            wasteZone = Find("Waste Drop Position");
            passZone = Find("Finished Plate Placement");
            leftDoor = Find("Cold Door L Hinge").GetComponent<KitchenHinge>();
            rightDoor = Find("Cold Door R Hinge").GetComponent<KitchenHinge>();
            burner = Find("Burner 1 Dial").GetComponent<KitchenHinge>();
            faucet = Find("Faucet Lever Hinge").GetComponent<KitchenHinge>();
            pan = Find("Frying Pan").GetComponent<XRGrabInteractable>();
            spatula = Find("Cooking Spatula").GetComponent<XRGrabInteractable>();

            chicken = CreateFood(WesternItem.Chicken, new Vector3(-4.23f, 1.12f, 2.48f));
            salad = CreateFood(WesternItem.Salad, new Vector3(-4.23f, 1.39f, 3.05f));
            Supply(chicken, chicken.Shelf);
            Supply(salad, salad.Shelf);
            RegisterTool(WesternItem.RawTongs, Find("Raw Poultry Tongs").GetComponent<XRGrabInteractable>());
            RegisterTool(WesternItem.CleanTongs, Find("Clean Salad Tongs").GetComponent<XRGrabInteractable>());
            RegisterTool(WesternItem.Plate, Find("Serving Plate").GetComponent<XRGrabInteractable>());
            RegisterTool(WesternItem.Probe, CreateProbe());
            shaker = CreateShaker();
            foreach (var tool in new[] { knife, pan, spatula, shaker })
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
            BuildButtons();
            started = true;
        }

        private void OnDisable()
        {
            if (spatula)
                spatula.activated.RemoveListener(Flip);
            if (cutBlood) Destroy(cutBlood);
            if (pan)
                pan.selectExited.RemoveListener(OnFryingPanReleased);
            foreach (var station in new[] { saladBoard, saladBowl })
                if (station && station.TryGetComponent<XRGrabInteractable>(out var grab))
                    grab.selectExited.RemoveListener(OnPreparationStationReleased);

            // Authored tools retain their listeners between visits to the restaurant.
            foreach (var entry in tools)
                if (entry.Value.Grab && (entry.Value.RestoreAfterDock || entry.Value.HomeDocked || washTray.Contains(entry.Key)))
                    entry.Value.Grab.GetComponent<Rigidbody>().isKinematic = false;
            foreach (var unbind in toolUnbind.Values)
                unbind();
            toolUnbind.Clear();
        }

        private void OnDestroy()
        {
            foreach (var material in materials)
                Destroy(material);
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
            if (!started || round.Completed || round.DecisionPending)
            {
                if (started) RefreshGuide();
                return;
            }

            UpdateCutBlood();
            round.SetHeat(Mathf.Abs(burner.Angle) >= 12f);
            round.AdvanceHeat(Time.deltaTime, PanReady);
            TrackFood(chicken);
            TrackFood(salad);
            TrackCutting();
            TrackTongs(WesternItem.RawTongs);
            TrackTongs(WesternItem.CleanTongs);
            TrackProbe();
            TrackFloors();
            if (round.Step == WesternStep.Season && shaker.isSelected &&
                Near(shaker.transform.position, chicken.Transform.position + Vector3.up * .10f, .24f) &&
                Vector3.Dot(shaker.transform.up, Vector3.up) < .64f)
                round.Season();

            RefreshGuide();
        }

        private bool PanReady => !pan.isSelected && Near(pan.transform.position, panZone.position, .19f);
        private Vector3 PanFoodPoint => pan.transform.position + room.up * .071f;
        private Vector3 CutPoint => saladBoard.position + room.up * .055f;
        private Vector3 BowlPoint => saladBowl.position + room.up * .055f;
        private Vector3 CleanSupply => saladStation.position + room.right * .29f + room.up * .10f;
        private Vector3 Waste => wasteZone.position + room.up * .10f;
        private Vector3 WashTray => washZone.position + room.right * .33f + room.up * .16f;
        private static bool Near(Vector3 a, Vector3 b, float radius) => (a - b).sqrMagnitude < radius * radius;

        private void BuildButtons()
        {
            wash = controls.CreateButton(roomAnchor, new Vector3(-2.64f, 1.24f, 2.92f), "Wash hands", "water", WashHands);
            sanitize = controls.CreateButton(roomAnchor, new Vector3(-2.23f, 1.24f, 2.92f), "Sanitize tool", "reset", Sanitize);
            cleanCounter = controls.CreateButton(roomAnchor, new Vector3(-.28f, 1.23f, .49f), "Clean prep surface", "water", CleanPrepSurface);
            review = controls.CreateButton(roomAnchor, new Vector3(-.64f, 1.24f, .47f), "Review contacts", "alert", round.ReviewContacts);
            serve = controls.CreateButton(roomAnchor, new Vector3(1.43f, 1.31f, -.21f), "Serve dish", "prep",
                () => round.Serve(Near(tools[WesternItem.Plate].Grab.transform.position, passZone.position, .21f)));
            returnTools = controls.CreateButton(roomAnchor, new Vector3(.40f, 1.31f, -.21f), "Return tools", "reset", ReturnTools);
            next = controls.AddNextButton();
            next.SetActive(false);
        }

        private void Flip(UnityEngine.XR.Interaction.Toolkit.ActivateEventArgs _)
        {
            if (started && Near(spatula.transform.position, PanFoodPoint, .36f))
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
            if (!knifeBlade || !knife.isSelected || round.Step != WesternStep.Cut ||
                round.FirstAid != WesternFirstAid.None || salad.Where != Location.Prep ||
                !Near(salad.Transform.position, CutPoint, .24f))
            {
                chopArmed = false;
                previousBladeHeight = float.PositiveInfinity;
                return;
            }

            Transform blade = knifeBlade.transform;
            foreach (var hand in cuttingHands)
            {
                if (!hand || !hand.isActiveAndEnabled || knife.IsSelected(hand) ||
                    !hand.TryGetComponent<SphereCollider>(out var handVolume))
                    continue;

                Vector3 palm = handVolume.transform.TransformPoint(handVolume.center);
                Vector3 contact = blade.TransformPoint(bladeBounds.ClosestPoint(blade.InverseTransformPoint(palm)));
                float radius = handVolume.radius * Mathf.Max(Mathf.Abs(handVolume.transform.lossyScale.x),
                    Mathf.Abs(handVolume.transform.lossyScale.y), Mathf.Abs(handVolume.transform.lossyScale.z));
                if (Near(contact, palm, radius) && round.CutHand())
                {
                    ShowCutBlood(hand, contact);
                    chopArmed = false;
                    previousBladeHeight = float.PositiveInfinity;
                    return;
                }
            }

            float height = knifeBlade.bounds.min.y;
            var vegetables = salad.Grab.GetComponent<BoxCollider>();
            if (!vegetables) return;
            float top = vegetables.bounds.max.y;
            if (height >= top + .045f) chopArmed = true;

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
                        round.CutVegetables();
                        break;
                    }
            }
            previousBladeHeight = height;
        }

        private void ShowCutBlood(XRDirectInteractor hand, Vector3 contact)
        {
            if (cutBlood) Destroy(cutBlood);
            cutBlood = new GameObject("Simulated hand cut");
            cutBlood.transform.SetParent(hand.transform, false);
            var visual = hand.transform.Find("Hand Visual");
            if (visual && visual.TryGetComponent<MeshRenderer>(out var renderer))
                contact = renderer.bounds.ClosestPoint(contact);
            cutBlood.transform.position = contact;
            Color blood = new(.54f, .025f, .035f);
            Shape(cutBlood.transform, PrimitiveType.Sphere, Vector3.zero, new Vector3(.019f, .012f, .019f), blood);
            for (int i = 0; i < bloodDrops.Length; i++)
                bloodDrops[i] = Shape(cutBlood.transform, PrimitiveType.Sphere, Vector3.zero, new Vector3(.008f, .013f, .008f), blood);
        }

        private void UpdateCutBlood()
        {
            if (!cutBlood) return;
            if (round.FirstAid is WesternFirstAid.Glove or WesternFirstAid.Discard or WesternFirstAid.CleanBoard or WesternFirstAid.None)
            {
                Destroy(cutBlood);
                cutBlood = null;
                return;
            }
            bool bleeding = round.FirstAid == WesternFirstAid.Pressure;
            for (int i = 0; i < bloodDrops.Length; i++)
            {
                bloodDrops[i].SetActive(bleeding);
                float fall = Mathf.Repeat(Time.time * 2f + i / (float)bloodDrops.Length, 1f);
                bloodDrops[i].transform.position = cutBlood.transform.position + Vector3.down * (.10f * fall);
            }
        }

        private void CleanPrepSurface()
        {
            if (round.FirstAid == WesternFirstAid.CleanBoard)
                round.AdvanceFirstAid(WesternFirstAid.CleanBoard);
            else
                round.CleanCounter();
        }

        private void WashHands()
        {
            if (Mathf.Abs(faucet.Angle) < 10f)
            {
                Notice("Open the sink faucet first.");
                return;
            }

            bool replacing = round.Recovery == WesternRecovery.FinalWash;
            round.WashHands();
            if (replacing && round.Recovery == WesternRecovery.None)
                Supply(salad, room.InverseTransformPoint(CleanSupply));
        }

        private void Sanitize()
        {
            foreach (var entry in tools)
            {
                WesternItem item = entry.Key;
                if (!washTray.Contains(item) || (round.Recovery != WesternRecovery.None && item != round.SourceTool))
                    continue;
                if (item == WesternItem.Plate && (round.ChickenPlated || round.SaladPlated))
                {
                    Notice("Discard the unsafe food before sanitizing the plate.");
                    return;
                }
                if (!round.Sanitize(item))
                    return;

                washTray.Remove(item);
                entry.Value.Grab.GetComponent<Rigidbody>().isKinematic = false;
                DockToolHome(entry.Value);
                return;
            }
            Notice("Release the unsafe tool in the marked wash tray first.");
        }

        private void ReturnTools()
        {
            if (round.Completed || round.DecisionPending) return;
            foreach (var entry in tools)
            {
                var tool = entry.Value;
                if (!tool.Grab.isSelected && !washTray.Contains(entry.Key))
                    DockToolHome(tool);
            }
            foreach (var entry in cookingToolHomes)
                if (entry.Key && !entry.Key.isSelected && (entry.Key != pan || !round.InPan))
                    MoveGrab(entry.Key, entry.Value.position, entry.Value.rotation);
            if (PanReady) DockFryingPan();
            Notice("Tools returned to their stations. Contamination still requires cleaning.");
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
                tool.RestoreAfterDock = washTray.Remove(item) || tool.HomeDocked;
                tool.HomeDocked = false;
            };
            UnityEngine.Events.UnityAction<UnityEngine.XR.Interaction.Toolkit.SelectExitEventArgs>
                exit = _ => TryDock(item);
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

        private void TryDock(WesternItem item)
        {
            var tool = tools[item];
            if (tool.RestoreAfterDock)
            {
                tool.Grab.GetComponent<Rigidbody>().isKinematic = false;
                tool.RestoreAfterDock = false;
            }
            if (!started || !isActiveAndEnabled) return;
            if (Near(tool.Grab.transform.position, tool.Home, .14f))
            {
                DockToolHome(tool);
                return;
            }
            if (round.DecisionPending || !Near(tool.Grab.transform.position, WashTray, .29f) || !round.Isolate(item))
                return;

            washTray.Add(item);
            tool.Grab.GetComponent<Rigidbody>().isKinematic = true;
            MoveTool(tool, WashTray + room.right * (.055f * washTray.Count - .10f), tool.Rotation);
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
                DockPreparationStation(grab);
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
                if (local.y < .125f || Mathf.Abs(local.x) > 4.6f || local.z < -4.9f || local.z > 3.7f)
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
                case Location.Prep:
                    if (food.Item == WesternItem.Salad && round.SaladInBowl && !food.Grab.isSelected)
                        SetFoodPosition(food, BowlPoint, saladBowl.rotation);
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
                    SetFoodPosition(food, TongTip(food.Carrier), food.Carrier.transform.rotation);
                    break;
                case Location.Free:
                    float height = room.InverseTransformPoint(point).y;
                    if (!food.Grab.isSelected && height < .104f &&
                        (round.Fall(food.Item) || height < -.24f))
                        Pin(food, Location.Free, room.TransformPoint(FloorRecoveryPoint(point)), room.rotation);
                    break;
            }

            if (food.Item == WesternItem.Chicken)
            {
                float cooked = Mathf.Clamp01((round.FirstSide + round.SecondSide) / 5.5f);
                foreach (var visual in food.Visuals)
                    Tint(visual, Color.Lerp(RawPink, Seared, cooked));
            }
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
                    Near(tip, chicken.Transform.position, .18f))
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

            if (closed && !tool.WasClosed)
            {
                if (Near(tip, chicken.Transform.position, .19f))
                {
                    if ((item == WesternItem.RawTongs && round.Step == WesternStep.Pan && chicken.Where is Location.Prep or Location.Free) ||
                        (item == WesternItem.CleanTongs && round.Step == WesternStep.Plate && chicken.Where == Location.Pan))
                        TryCarry(chicken, tool);
                }
                if (salad.Where is Location.Prep or Location.Free && Near(tip, salad.Transform.position, .19f))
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
            if (round.Recovery != WesternRecovery.None || round.IsUnsafe(food.Item) ||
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
            Drop(food, tip);
        }

        private void FoodReleased(Food food)
        {
            if (!started || !isActiveAndEnabled || round.DecisionPending || (level.Router && level.Router.IsGameplayBlocked)) return;
            Vector3 point = food.Transform.position;
            if (Near(point, Waste, .28f) && round.Discard(food.Item))
            {
                if (food.Item == WesternItem.Salad && round.Recovery != WesternRecovery.None)
                {
                    food.Where = Location.Hidden;
                    food.Grab.gameObject.SetActive(false);
                }
                else
                {
                    Vector3 supply = food.Item == WesternItem.Chicken ? food.Shelf : room.InverseTransformPoint(CleanSupply);
                    Supply(food, supply);
                }
                return;
            }

            bool isSalad = food.Item == WesternItem.Salad;
            if (isSalad && !round.IsUnsafe(food.Item) && Near(point, BowlPoint, .24f))
            {
                if (round.SaladInBowl || round.PutSaladInBowl())
                {
                    Pin(food, Location.Prep, BowlPoint, saladBowl.rotation);
                    return;
                }
                if (round.Step is WesternStep.Prep or WesternStep.Cut)
                    Notice("Prepare the vegetables on the salad cutting board first.");
            }

            Vector3 prepPoint = isSalad ? CutPoint : rawZone.position + room.up * .025f;
            if (Near(point, prepPoint, .24f) && round.Stage(food.Item))
            {
                Pin(food, Location.Prep, prepPoint, room.rotation);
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
            var root = ItemObject(poultry ? "Chicken breast" : "Salad vegetables", source,
                poultry ? new Vector3(.216f, .070f, .125f) : new Vector3(.219f, .085f, .192f));
            if (poultry)
            {
                Shape(root.transform, PrimitiveType.Sphere, Vector3.zero,
                    new Vector3(.201f, .068f, .120f), RawPink);
                Shape(root.transform, PrimitiveType.Sphere, new Vector3(.054f, -.008f, .009f),
                    new Vector3(.130f, .051f, .093f), RawPink);
            }
            else
            {
                Shape(root.transform, PrimitiveType.Cylinder, Vector3.down * .026f,
                    new Vector3(.184f, .027f, .163f), new Color(.73f, .79f, .73f));
                for (int i = 0; i < 11; i++)
                {
                    float angle = i * 2.39996f;
                    float radius = .067f * Mathf.Sqrt(i / 11f);
                    var leaf = Shape(root.transform, PrimitiveType.Sphere,
                        new Vector3(Mathf.Cos(angle) * radius, .001f + i % 3 * .010f, Mathf.Sin(angle) * radius),
                        new Vector3(.075f, .026f, .041f), i % 3 == 0 ? new Color(.73f, .28f, .14f)
                        : new Color(.24f + (i % 3) * .11f, .49f, .18f));
                    leaf.transform.localRotation = Quaternion.Euler(12f, angle * Mathf.Rad2Deg, 15f);
                }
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
            Vector3 position = room.InverseTransformPoint(Find("Probe Rest Position").position) + new Vector3(-.02f, .042f, -.10f);
            var root = ItemObject("Training probe", position, new Vector3(.236f, .047f, .047f));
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
            var root = ItemObject("Training seasoning", new Vector3(-3.99f, .987f, 1.28f), new Vector3(.065f, .128f, .065f));
            Shape(root.transform, PrimitiveType.Cylinder, Vector3.zero,
                new Vector3(.059f, .050f, .059f), new Color(.82f, .74f, .60f));
            Shape(root.transform, PrimitiveType.Cylinder, Vector3.up * .051f,
                new Vector3(.061f, .011f, .061f), new Color(.27f, .32f, .33f));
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
