using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using Act = Kitchen.Training.FriedRiceRound.Action;

namespace Kitchen.Training
{
    public class ChineseStation : MonoBehaviour
    {
        FriedRiceRound round;
        TextMesh prompt,shadow;
        string transient;
        readonly string[] instructions={"Crack the egg into the bowl","Whisk inside the bowl","Pick up the rice","Prepare the vegetables","Turn on the burner","Tilt the oil over the wok","Warn others and leave","Use the outdoor phone","Pour in the beaten egg","Add the rice","Add the vegetables","Stir left","Stir right","Stir left","Stir right","Finish the last stroke","Add seasoning","Turn off the burner","Bring the plate to the wok","Place the dish on the counter"};
        GameObject cue; float whiskTravel; Vector3 lastWhisk; bool whiskInside;
        GameObject flame;
        readonly List<GameObject> wokStages = new();
        AudioSource alarm;
        GameObject plated, rawEgg, eggMix, smoke, choiceBoard;
        readonly List<Tool> tools = new List<Tool>();
        // Left wing: preparation. Back: range. Right wing: service. These match the "Chinese Kitchen Interior" prefab.
        readonly Vector3 prep = new Vector3(-1.70f,.92f,.20f), wok = new Vector3(0,.95f,1.55f), firePan = new Vector3(-.62f,.95f,1.55f), pass = new Vector3(1.72f,.92f,-.10f);
        float messageUntil;
        class Tool {public GameObject obj; public XRGrabInteractable grab; public Act action; public Vector3 home; public Vector3 tip; public bool passive; public int zone=-1;}
        const string Kit = "ChineseKit/";
        // Every visible object comes from a prefab that already has its own URP materials.
        // Do not use CreatePrimitive here: its default material turns pink in the headset build.
        GameObject Spawn(string id, Vector3 at, float yaw = 0, Transform parent = null)
        {
            var prefab = Resources.Load<GameObject>(Kit + id);
            if (!prefab) { Debug.LogError("Missing Chinese kitchen prefab: " + id, this); return new GameObject(id); }
            var item = Instantiate(prefab, parent ? parent : transform);
            item.name = id;
            item.transform.localPosition = at;
            item.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            return item;
        }

        TextMesh Label(string value, Vector3 at, float size)
        {
            var g = new GameObject("Guide text");
            g.transform.SetParent(transform, false);
            g.transform.localPosition = at;
            var t = g.AddComponent<TextMesh>();
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.text = value;
            t.anchor = TextAnchor.MiddleCenter;
            t.characterSize = size * .58f;
            t.fontSize = 58;
            g.GetComponent<MeshRenderer>().sharedMaterial = GuideTextMaterial(t.font);
            return t;
        }

        Material guideText;
        Material GuideTextMaterial(Font font)
        {
            if (!guideText) guideText = new Material(Resources.Load<Shader>("KitchenDrillWorldText")) { mainTexture = font.material.mainTexture };
            return guideText;
        }

        /// <summary>Adds a grabbable tool. The tip is the working end, in the tool's own space.</summary>
        GameObject Prop(Act action, string id, Vector3 at, Vector3 tip, float mass = .18f)
        {
            var item = Spawn(id, at);
            item.AddComponent<Rigidbody>().mass = mass;
            var grab = item.AddComponent<XRGrabInteractable>();
            grab.useDynamicAttach = true;
            tools.Add(new Tool { obj = item, grab = grab, action = action, home = at, tip = tip });
            return item;
        }
        readonly Dictionary<GameObject, System.Action> desktopButtons = new Dictionary<GameObject, System.Action>();
        Tool held;
        Plane dragPlane;
        Vector3 dragOffset;
        bool wasKinematic;

        bool openingEgg;
        Mesh shellMesh;
        AudioClip crackSound;

        void TryCrackEgg(bool trigger)
        {
            if (openingEgg || round.Step != 0 || !owner || !owner.Router || owner.Router.IsGameplayBlocked) return;
            var egg = tools[0];
            if (!egg.grab.isSelected && held != egg) return;
            var bowl = tools[2].obj.transform;
            var center = egg.obj.transform.position;
            // The Chinese bowl is 22 cm wide and its rim is 8.5 cm above the base.
            Vector3 offset = bowl.InverseTransformPoint(center) - Vector3.up * .085f;
            float radius = new Vector2(offset.x, offset.z).magnitude;
            bool atRim = radius > .065f && radius < .15f && offset.y > -.025f && offset.y < .107f;
            bool above = radius < .15f && offset.y >= 0 && offset.y < .33f;
            if (Vector3.Dot(bowl.up, Vector3.up) < .75f || !(atRim || trigger && above)) return;

            openingEgg = true;
            StartCoroutine(OpenEgg(egg, bowl, center));
        }

        void PlayCrack()
        {
            const int rate = 24000;
            var samples = new float[3600];
            var noise = new System.Random(17);
            for (int i = 0; i < samples.Length; i++)
            {
                float time = i / (float)rate;
                float pulse = Mathf.Exp(-105f * time);
                if (time > .048f) pulse += .65f * Mathf.Exp(-80f * (time - .048f));
                samples[i] = pulse * (float)(noise.NextDouble() * 2 - 1);
            }
            crackSound = AudioClip.Create("Eggshell snap", samples.Length, 1, rate, false);
            crackSound.SetData(samples, 0);
            AudioSource.PlayClipAtPoint(crackSound, tools[2].obj.transform.position, .65f);
        }

        System.Collections.IEnumerator OpenEgg(Tool egg, Transform bowl, Vector3 center)
        {
            // Wait until XR has finished dispatching the activation event.
            yield return null;
            if (held == egg) ReleaseTool();
            foreach (var hand in egg.grab.interactorsSelecting.ToArray())
                egg.grab.interactionManager.SelectExit(hand, egg.grab);
            egg.obj.SetActive(false);
            PlayCrack();
            shellMesh = BakingTraining.CreateHalfShell();
            var halves = new Transform[2];
            for (int i = 0; i < halves.Length; i++)
            {
                var half = new GameObject("Broken shell", typeof(MeshFilter), typeof(MeshRenderer));
                half.transform.SetParent(transform, false);
                half.GetComponent<MeshFilter>().sharedMesh = shellMesh;
                half.GetComponent<MeshRenderer>().sharedMaterial = egg.obj.GetComponent<MeshRenderer>().sharedMaterial;
                halves[i] = half.transform;
            }

            var eye = Camera.main;
            var side = Vector3.ProjectOnPlane(eye ? eye.transform.right : transform.right, Vector3.up).normalized;
            if (side.sqrMagnitude < .5f) side = transform.right;
            var facing = Quaternion.LookRotation(Vector3.Cross(side, Vector3.up));
            var drop = Instantiate(rawEgg, bowl);
            drop.name = "Falling egg";
            var pivot = drop.GetComponent<MeshFilter>().sharedMesh.bounds.center;
            for (float t = 0; t < 1; t += Time.deltaTime * 1.4f)
            {
                Vector3 above = bowl.TransformPoint(Vector3.up * .23f);
                for (int i = 0; i < halves.Length; i++)
                {
                    float sign = i == 0 ? -1 : 1;
                    halves[i].position = Vector3.Lerp(center, above, t * 4) + side * sign * (.003f + .06f * t);
                    halves[i].rotation = facing * Quaternion.Euler(0, i == 0 ? 180 : 0, 53 * t);
                }
                drop.SetActive(t >= .3f);
                float fall = Mathf.Clamp01((t - .3f) / .52f);
                float spread = Mathf.SmoothStep(.27f, 1, Mathf.InverseLerp(.75f, 1, fall));
                drop.transform.localScale = new Vector3(spread, 1 + 1.4f * Mathf.Sin(Mathf.PI * fall), spread);
                drop.transform.localPosition = Vector3.Lerp(Vector3.up * .217f, pivot, fall * fall)
                    - Vector3.Scale(pivot, drop.transform.localScale);
                yield return null;
            }
            foreach (var half in halves) Destroy(half.gameObject);
            Destroy(drop);
            round.TryAction(Act.CrackEgg);
            rawEgg.SetActive(round.Step == 1);
            openingEgg = false;
        }

        void OnDestroy()
        {
            if (shellMesh) Destroy(shellMesh);
            if (crackSound) Destroy(crackSound);
        }

        void ReleaseTool(){
            if(held == null) return;
            var body = held.obj.GetComponent<Rigidbody>();
            body.isKinematic = wasKinematic;
            held.zone = -1;
            held = null;
        }

        readonly List<GameObject> originals = new();
        TrainingRoundPanel panel;
        KitchenLevel owner;
        bool resultsShown;

        void OnDisable(){
            ReleaseTool();
            foreach(var original in originals) if(original) original.SetActive(true);
            if(guideText) Destroy(guideText);
            if(round) round.Feedback -= Feedback;
        }

        void AddUtensil(Transform interior, string id, bool stir = false)
        {
            var source = interior.Find(id);
            if (!source) return;
            var item = new GameObject(id);
            item.transform.SetParent(transform, false);
            var model = Instantiate(source, item.transform);
            model.SetPositionAndRotation(source.position, source.rotation);
            var renderers = model.GetComponentsInChildren<Renderer>();
            var bounds = renderers[0].bounds;
            foreach(var r in renderers) bounds.Encapsulate(r.bounds);
            model.SetParent(transform, true);
            item.transform.position = bounds.center;
            model.SetParent(item.transform, true);
            source.gameObject.SetActive(false);
            originals.Add(source.gameObject);
            var box = item.AddComponent<BoxCollider>();
            var size = item.transform.InverseTransformVector(bounds.size);
            box.size = new Vector3(Mathf.Abs(size.x), Mathf.Max(.055f, size.y), Mathf.Abs(size.z));
            item.AddComponent<Rigidbody>().mass = .22f;
            var grip = item.AddComponent<XRGrabInteractable>();
            grip.useDynamicAttach = true;
            tools.Add(new Tool { obj=item, grab=grip, home=item.transform.localPosition,
                action=Act.StirLeft, passive=!stir, tip=stir ? new Vector3(0,0,.12f) : Vector3.zero });
        }

        void ReturnHome(Tool tool)
        {
            var body = tool.obj.GetComponent<Rigidbody>();
            body.position = transform.TransformPoint(tool.home);
            body.rotation = transform.rotation;
            if(!body.isKinematic) { body.linearVelocity = Vector3.zero; body.angularVelocity = Vector3.zero; }
            tool.zone = -1;
        }

        void ReturnProps()
        {
            ReleaseTool();
            foreach(var tool in tools)
            {
                if(tool.grab.isSelected) continue;
                ReturnHome(tool);
            }
        }

#if UNITY_EDITOR
        void HandleMouse(){
            var mouse = Mouse.current;
            var camera = Camera.main;
            var headset = InputSystem.GetDevice<XRHMD>();
            var desktop = camera ? camera.GetComponentInParent<PlazaDesktopInput>() : null;
            if (!Application.isFocused || mouse == null || !camera || (desktop && desktop.Active) || (headset != null && headset.isTracked.isPressed)){
                ReleaseTool();
                return;
            }
            var ray = camera.ScreenPointToRay(mouse.position.ReadValue());
            if(mouse.leftButton.wasPressedThisFrame && Physics.Raycast(ray, out var hit, 4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)){
                for(var node = hit.transform; node != null && node != transform; node = node.parent){
                    if(desktopButtons.TryGetValue(node.gameObject, out var click)){ click(); return; }
                    var tool = tools.Find(item => item.obj == node.gameObject);
                    if(tool == null || tool.grab.isSelected) continue;
                    held = tool;
                    var body = tool.obj.GetComponent<Rigidbody>();
                    wasKinematic = body.isKinematic;
                    body.isKinematic = true;
                    dragPlane = new Plane(Vector3.up, hit.point);
                    dragOffset = tool.obj.transform.position - hit.point + Vector3.up * .10f;
                    break;
                }
            }
            if(held == null) return;
            if(!mouse.leftButton.isPressed){ ReleaseTool(); return; }
            if(dragPlane.Raycast(ray, out var distance) && distance <= 4.5f)
                held.obj.transform.position = ray.GetPoint(distance) + dragOffset;
            if(held.action == Act.AddOil)
                held.obj.transform.localRotation = Quaternion.Euler(0,0,Keyboard.current != null && Keyboard.current.rKey.isPressed ? 55f : 0f);
        }

#endif
        GameObject Button(string title, Vector3 at, float yaw, System.Action click)
        {
            var g = Spawn("Button " + title, at, yaw);
            g.name = title;
            desktopButtons.Add(g, click);
            g.AddComponent<XRSimpleInteractable>().selectEntered.AddListener(_ => click());
            return g;
        }

        // Finds a point on an upright board that stands on the counter.
        static Vector3 OnBoard(Vector3 foot, float yaw, float x, float y) => foot + Quaternion.Euler(0, yaw, 0) * new Vector3(x, y, -.012f);

        void Start(){
            round=GetComponent<FriedRiceRound>();round.Feedback+=Feedback;
            var level=GetComponentInParent<KitchenLevel>();
            owner = level;
            var interior = level.GetComponentInChildren<ChineseKitchenInterior>();
            if (!interior) interior = Spawn("Chinese Kitchen Interior", Vector3.zero).GetComponent<ChineseKitchenInterior>();

            foreach (var id in new[] { "Wok oil", "Wok egg", "Wok egg rice", "Wok fried rice" })
                wokStages.Add(Spawn(id, wok + Vector3.up * WokFood));
            BuildDrill();
            alarm=gameObject.AddComponent<AudioSource>();alarm.loop=true;alarm.volume=.12f;
            var clip=AudioClip.Create("Simulated alarm",22050,1,22050,false);var wave=new float[22050];
            for(int i=0;i<wave.Length;i++)wave[i]=i<11025?Mathf.Sin(i*2*Mathf.PI*630/22050):0;clip.SetData(wave,0);alarm.clip=clip;

            // The order matters: targetTool refers to these by index.
            Prop(Act.CrackEgg, "Egg", new Vector3(-1.66f,.957f,-.50f), Vector3.zero, .06f);
            Prop(Act.BeatEgg, "Whisk", new Vector3(-1.70f,.933f,-.12f), new Vector3(-.10f,.035f,0));
            var eggBowl = Prop(Act.EggIntoWok, "Egg bowl", prep + Vector3.up * .001f, new Vector3(0,.04f,0), .3f);
            var riceBowl = Prop(Act.RiceIntoWok, "Rice bowl", new Vector3(-1.70f,.935f,.57f), new Vector3(0,.04f,0), .3f);
            var vegetableBowl = Prop(Act.VegetablesIntoWok, "Vegetable bowl", new Vector3(-1.70f,.935f,.88f), new Vector3(0,.04f,0), .3f);
            Prop(Act.AddOil, "Oil bottle", new Vector3(.54f,.916f,1.36f), new Vector3(0,.22f,0), .3f);
            Prop(Act.StirLeft, "Spatula", new Vector3(1.13f,.932f,1.30f), new Vector3(0,.01f,.14f));
            Prop(Act.Season, "Seasoning", new Vector3(.76f,.916f,1.36f), new Vector3(0,.06f,0));
            var plate = Prop(Act.Plate, "Serving plate", new Vector3(1.70f,.921f,.56f), Vector3.zero, .3f);

            tools[0].grab.activated.AddListener(_ => TryCrackEgg(true));
            rawEgg = eggBowl.transform.Find("Raw egg").gameObject;
            eggMix = eggBowl.transform.Find("Beaten egg").gameObject;
            riceContents = riceBowl.transform.Find("Contents").gameObject;
            vegetableContents = vegetableBowl.transform.Find("Contents").gameObject;
            plated = plate.transform.Find("Plated rice").gameObject;

            // Gas controls stand on the counter to the right of the range, clear of the burners.
            var post = new Vector3(1.30f,.92f,1.72f);
            Button("Heat ON", OnBoard(post,32,0,.42f), 32, ()=>round.TryAction(Act.HeatOn));
            Button("Heat OFF", OnBoard(post,32,0,.27f), 32, ()=>{if(!round.Fire)round.TryAction(Act.HeatOff);else Feedback("Switch off only if safe. Leave by the exit.");});
            Button("Reset pan", OnBoard(post,32,0,.12f), 32, ()=>round.TryAction(round.Burnt?Act.DiscardBatch:Act.CoolOil));
            // Shown only during the pan fire.
            var board = new Vector3(1.76f,.92f,1.70f);
            choiceBoard = Spawn("Safety choice board", board, 42);
            warnButton = Button("Warn others", OnBoard(board,42,-.17f,.11f), 42, ()=>round.TryAction(Act.WarnOthers));
            waterButton = Button("Use water", OnBoard(board,42,0,.11f), 42, ()=>{if(round.Fire)round.TryAction(Act.SplashWater);});
            moveButton = Button("Move wok", OnBoard(board,42,.17f,.11f), 42, ()=>{if(round.Fire)round.TryAction(Act.MoveWok);});
            extinguisher = AddExtinguisher();
            callButton = Button("Simulate 999", new Vector3(.65f,1.15f,-6.1f), 180, ReportFire);

            AddUtensil(interior.transform,"SoupLadle",true);
            AddUtensil(interior.transform,"ServingTongs");
            AddUtensil(interior.transform,"Colander");
            AddUtensil(interior.transform,"LiddedPot");
            panel = gameObject.AddComponent<TrainingRoundPanel>();
            panel.Initialize(Camera.main,1);

            prompt=Label("",Vector3.zero,.020f);prompt.color=new Color(1,.95f,.81f);prompt.fontStyle=FontStyle.Bold;
            shadow=Label("",Vector3.zero,.020f);shadow.fontStyle=FontStyle.Bold;shadow.color=new Color(.17f,.10f,.055f);
            BuildArrow();
        }
        const float WokFood = .05f;

        // ---- Guide arrow. Same shape, size and movement as the bakery's pointer, in red.
        const float Shaft = .18f, Wing = .058f, Travel = .066f, ControlSize = .48f;
        static readonly string[] StackedControls = { "Heat ON", "Heat OFF", "Reset pan" };
        LineRenderer arrow, arrowEdge;

        void BuildArrow()
        {
            cue = new GameObject("Guide arrow");
            cue.transform.SetParent(transform, false);
            arrowEdge = ArrowLine("Pale edge", "GuideEdge");
            arrow = ArrowLine("Red arrow", "GuideRed");
        }

        LineRenderer ArrowLine(string title, string material)
        {
            var part = new GameObject(title);
            part.transform.SetParent(cue.transform, false);
            var line = part.AddComponent<LineRenderer>();
            line.sharedMaterial = Resources.Load<Material>(Kit + "Materials/" + material);
            line.useWorldSpace = true;
            line.positionCount = 5;
            line.numCapVertices = 5;
            line.numCornerVertices = 4;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }

        // Once the right tool is in the hand, point to where it has to go.
        bool Destination(int toolIndex, out Vector3 spot)
        {
            spot = Vector3.zero;
            if(toolIndex < 0 || round.Fire || round.Hazard) return false;
            var tool = tools[toolIndex];
            if(tool != held && !tool.grab.isSelected) return false;
            switch(round.Step)
            {
                case 0: case 1:
                    spot = tools[2].obj.transform.position + transform.up*.10f;
                    return true;
                case 2: case 3: return false;
                case 19:
                    spot = transform.TransformPoint(pass + Vector3.up*.04f);
                    return true;
                default:
                    float side = round.Step is 11 or 13 or 15 ? -.11f : round.Step is 12 or 14 ? .11f : 0;
                    spot = transform.TransformPoint(wok + new Vector3(side,.17f,0));
                    return true;
            }
        }

        // Returns the place for the short instruction, clear of the arrow.
        Vector3 PointArrow(int toolIndex, Transform target)
        {
            bool placed = Destination(toolIndex, out var tip);
            arrow.enabled = arrowEdge.enabled = placed || target;
            if(!placed && !target) return transform.TransformPoint(prep + Vector3.up*.6f);
            var eye = Camera.main ? Camera.main.transform : transform;
            var side = Vector3.ProjectOnPlane(eye.right, Vector3.up).normalized;
            if(side.sqrMagnitude < .5f) side = transform.right;
            var axis = Vector3.up;
            float size = 1f;
            Vector3? textAt = null;
            if(placed) tip += Vector3.up*.046f;
            else if(desktopButtons.ContainsKey(target.gameObject))
            {
                size = ControlSize;
                tip = target.position - target.forward*.05f;
                if(Array.IndexOf(StackedControls, target.name) >= 0)
                {
                    // These sit one above another. Point from the right so no other button is covered.
                    axis = target.right;
                    side = Vector3.up;
                    tip += axis*.095f;
                    textAt = transform.TransformPoint(new Vector3(1.30f,1.53f,1.72f));
                }
                else tip += Vector3.up*(target.GetComponent<Collider>().bounds.extents.y + .02f);
            }
            else
            {
                var solid = target.GetComponent<Collider>();
                tip = target.position;
                if(solid) tip = new Vector3(solid.bounds.center.x, solid.bounds.max.y, solid.bounds.center.z);
                else if(target == flame.transform) tip += Vector3.up*.45f;
                tip += Vector3.up*.046f;
            }
            float wave = .5f*(1f + Mathf.Sin(Time.time*5f)), width = Mathf.Max(.012f,.02f*size);
            var moving = tip + axis*(Travel*size*wave);
            DrawArrow(arrow, moving, axis, side, Shaft*size, width);
            // A pale edge just behind keeps the red readable against the red walls and signs.
            var back = (moving - eye.position).normalized*.006f;
            DrawArrow(arrowEdge, moving + back, axis, side, Shaft*size, width + .005f);
            return textAt ?? tip + Vector3.up*((Shaft + Travel)*size + .055f);
        }

        static void DrawArrow(LineRenderer line, Vector3 tip, Vector3 axis, Vector3 side, float length, float width)
        {
            var shoulder = tip + axis*(length*.4f);
            var wing = side*(length*(Wing/Shaft));
            line.startWidth = line.endWidth = width;
            line.SetPosition(0, tip + axis*length);
            line.SetPosition(1, tip);
            line.SetPosition(2, shoulder - wing);
            line.SetPosition(3, tip);
            line.SetPosition(4, shoulder + wing);
        }

        // ---- Fire extinguisher: pick it up during the drill and it sprays wherever it is pointed.
        const float SprayRange = 3.6f, SprayWidth = .42f, SecondsToPutOut = 3f;
        Tool extinguisher;
        Transform nozzle;
        AudioSource hiss;
        readonly List<Transform> mist = new();
        float fireDamped, firePutOutAt = -10f;
        bool HoldingExtinguisher => extinguisher != null && (extinguisher == held || extinguisher.grab.isSelected);

        Tool AddExtinguisher()
        {
            var item = Prop(Act.HeatOff, "Fire extinguisher", new Vector3(1.72f,.11f,-.95f), new Vector3(0,.47f,0), 1.2f);
            var tool = tools[tools.Count-1];
            tool.passive = true;
            nozzle = item.transform.Find("Nozzle");
            for(int i=0;i<16;i++)
            {
                var puff = Spawn("Extinguisher mist", Vector3.zero);
                puff.SetActive(false);
                mist.Add(puff.transform);
            }
            hiss = item.AddComponent<AudioSource>();
            hiss.loop = true;
            hiss.volume = .22f;
            var noise = new System.Random(4);
            var samples = new float[11025];
            for(int i=0;i<samples.Length;i++) samples[i] = (float)noise.NextDouble()*2f-1f;
            hiss.clip = AudioClip.Create("Extinguisher spray",samples.Length,1,22050,false);
            hiss.clip.SetData(samples,0);
            return tool;
        }

        // Headset: the ray of the hand that holds it. Desktop: the mouse pointer.
        Ray SprayAim()
        {
            var eye = Camera.main;
            var desktop = eye.GetComponentInParent<PlazaDesktopInput>();
            if((extinguisher == held || (desktop && desktop.Active)) && Mouse.current != null)
                return eye.ScreenPointToRay(Mouse.current.position.ReadValue());
            var hand = extinguisher.grab.interactorsSelecting[0].transform;
            for(var node = hand; node; node = node.parent)
            {
                var aim = node.Find("Aim Pose");
                if(aim) return new Ray(aim.position, aim.forward);
            }
            return new Ray(hand.position, hand.forward);
        }

        void UpdateExtinguisher()
        {
            bool spraying = round.Fire && HoldingExtinguisher && Camera.main;
            if(hiss.isPlaying != spraying) { if(spraying) hiss.Play(); else hiss.Stop(); }
            if(!spraying)
            {
                foreach(var puff in mist) if(puff.gameObject.activeSelf) puff.gameObject.SetActive(false);
                nozzle.localRotation = Quaternion.identity;
                if(!round.Fire) fireDamped = 0;
                else fireDamped = Mathf.Max(0, fireDamped - Time.deltaTime*.15f);
                return;
            }
            var ray = SprayAim();
            var fire = transform.TransformPoint(firePan + Vector3.up*.28f);
            float along = Vector3.Dot(fire - ray.origin, ray.direction);
            bool onTarget = along > 0 && Vector3.Distance(ray.origin + ray.direction*along, fire) < SprayWidth
                && Vector3.Distance(nozzle.position, fire) < SprayRange;
            var end = onTarget ? fire : ray.GetPoint(SprayRange);
            var direction = (end - nozzle.position).normalized;
            nozzle.rotation = Quaternion.LookRotation(direction, Vector3.up);
            float length = Mathf.Min(Vector3.Distance(nozzle.position, end), SprayRange*.8f);
            for(int i=0;i<mist.Count;i++)
            {
                float t = Mathf.Repeat(Time.time*1.7f + i/(float)mist.Count, 1), angle = i*2.4f;
                var spread = nozzle.right*Mathf.Cos(angle) + nozzle.up*Mathf.Sin(angle);
                mist[i].position = nozzle.position + direction*(.21f + t*Mathf.Max(0,length-.21f)) + spread*(.16f*t*Mathf.Repeat(i*.37f,1));
                mist[i].localScale = Vector3.one*Mathf.Lerp(.035f,.38f,t);
                mist[i].gameObject.SetActive(true);
            }
            fireDamped = onTarget ? fireDamped + Time.deltaTime/SecondsToPutOut : Mathf.Max(0, fireDamped - Time.deltaTime*.15f);
            if(fireDamped < 1f || !round.PutOutFire()) return;
            fireDamped = 0;
            firePutOutAt = Time.time;
        }

        // The plaza opens its "leave the kitchen?" menu at the doorway, from about 3.43 m to 4 m in front
        // of the room centre. During the drill, step past that strip to the phone outside.
        const float DoorLine = -3.2f;
        static readonly Vector3 PhoneSpot = new(.65f,-.067f,-6.9f), StoveSpot = new(0,0,.35f);
        PlazaLocomotion mover;

        void MovePlayer(Vector3 spot)
        {
            if(!mover) mover = FindFirstObjectByType<PlazaLocomotion>();
            if(mover) mover.PlaceAt(transform.TransformPoint(spot), transform.rotation);
        }

        void LeaveThroughDoor()
        {
            if(round.Step != 6 || !round.Warned || !Camera.main) return;
            var at = transform.InverseTransformPoint(Camera.main.transform.position);
            if(at.z > DoorLine || at.z < -5.5f || Mathf.Abs(at.x) > 1.1f) return;
            ReleaseTool();
            MovePlayer(PhoneSpot);
        }

        void ReportFire()
        {
            if(!Camera.main || !round.CallFrom(transform.InverseTransformPoint(Camera.main.transform.position))) return;
            if(!HoldingExtinguisher) ReturnHome(extinguisher);
            // The fire is out. Return to the range, or the plaza treats the player as having left.
            MovePlayer(StoveSpot);
        }
        GameObject burntRice, warnButton, waterButton, moveButton, callButton, riceContents, vegetableContents;
        int refillCount;
        bool warningActive;
        AudioClip warningTone;
        Light glow;

        void BuildDrill()
        {
            var exit = new GameObject("Front exit");
            exit.transform.SetParent(transform, false);
            exit.transform.localPosition = new Vector3(0,1.4f,-3.4f);
            flame = new GameObject("Oil fire");
            flame.transform.SetParent(transform,false);
            flame.transform.localPosition = firePan + Vector3.up * .11f;
            glow = flame.AddComponent<Light>();
            glow.range = 2.3f;
            glow.color = new Color(1,.32f,.04f);
            smoke = new GameObject("Rising smoke");
            smoke.transform.SetParent(transform,false);
            smoke.transform.localPosition = wok + Vector3.up * .11f;
            for(int i=0;i<8;i++)
            {
                Spawn(i%2==0 ? "Flame orange" : "Flame yellow", Vector3.zero, 0, flame.transform);
                Spawn("Smoke puff", Vector3.zero, 0, smoke.transform);
            }
            burntRice = Spawn("Wok burnt rice", wok + Vector3.up * WokFood);
            warningTone=AudioClip.Create("Overheat cue",6615,1,22050,false);
            var samples=new float[6615];
            for(int i=0;i<samples.Length;i++) samples[i]=Mathf.Sin(i*.145f)*(1f-i/(float)samples.Length);
            warningTone.SetData(samples,0);
        }

        void UpdateDrill()
        {
            if(round.Refills!=refillCount)
            {
                refillCount=round.Refills;
                ReturnProps();
            }
            riceContents.SetActive(round.Step<10);
            vegetableContents.SetActive(round.Step<11);
            // The egg leaves the basket once it has been cracked.
            var egg = tools[0];
            if(egg.obj.activeSelf && round.Step>=1)
            {
                if(held==egg) ReleaseTool();
                egg.obj.SetActive(false);
            }
            burntRice.SetActive(round.Burnt);
            if(round.Hazard && !warningActive) alarm.PlayOneShot(warningTone);
            warningActive=round.Hazard;
            if(!round.Fire && !round.Hazard) return;
            // The drill fire is on the second pan. Overheating and burning happen in the main wok.
            smoke.transform.localPosition = (round.Fire ? firePan : wok) + Vector3.up * .11f;
            float time=Time.time;
            float left=1f-.85f*Mathf.Clamp01(fireDamped);
            glow.intensity=(1.6f+.35f*Mathf.Sin(time*19))*left;
            for(int i=0;i<8;i++)
            {
                float angle=i*2.4f;
                var tongue=flame.transform.GetChild(i);
                float height=(.29f+.18f*Mathf.Sin(time*11+angle))*left;
                tongue.localPosition=new Vector3(.11f*Mathf.Cos(angle),height*.46f,.11f*Mathf.Sin(angle));
                tongue.localScale=new Vector3(.14f*left,height,.14f*left);
                var puff=smoke.transform.GetChild(i);
                float t=Mathf.Repeat(time*.66f+i/8f,1);
                puff.localPosition=new Vector3(.10f*Mathf.Sin(angle+time),t*.94f+(round.Fire ? .32f : .06f),.07f*Mathf.Cos(angle));
                puff.localScale=Vector3.one*Mathf.Sin(t*Mathf.PI)*(round.Fire ? .32f : .15f);
            }
        }

        void Feedback(string msg){if(msg.StartsWith("Review:")){transient="Follow the red arrow and try again.";messageUntil=Time.time+2f;return;}transient=msg.StartsWith("Check")?"Try the highlighted step":msg;messageUntil=(msg.StartsWith("Check")||msg.StartsWith("Press")||msg.StartsWith("Switch off only"))?Time.time+1.4f:0;}
        readonly int[] targetTool={0,1,3,4,-1,5,-1,-1,2,3,4,6,6,6,6,6,7,-1,8,8};
        void Update(){
            if(!cue || !owner || !owner.Router)return;
            panel.SetVisible(!owner.Router.IsGameplayBlocked);
            if(owner.Router.IsGameplayBlocked) { ReleaseTool(); return; }
#if UNITY_EDITOR
            HandleMouse();
#endif
            LeaveThroughDoor();
            if(Camera.main) round.CheckExit(transform.InverseTransformPoint(Camera.main.transform.position));
            UpdateExtinguisher();
            UpdateDrill();
            warnButton.SetActive(round.Step == 6 && !round.Warned);
            callButton.SetActive(round.Step == 7);
            string instruction = round.Fire || round.Hazard || round.Complete ? round.Prompt : instructions[round.Step];
            if (round.Step == 0 && (tools[0].grab.isSelected || held == tools[0]))
                instruction = "Tap the rim or press trigger over the bowl";
            if (openingEgg) instruction = "Cracking the egg...";
            if(round.Fire && HoldingExtinguisher) instruction="Aim the spray at the flames";
            else if(Time.time<firePutOutAt+3f) instruction="Fire out! Put the extinguisher down";
            int earned=(round.Step>=2?1:0)|(round.Step>=8?2:0)|(round.Step>=11?4:0)|(round.Step>=16?8:0);
            if (!round.Complete)
            {
                int phase=round.Step<4?1:round.Step<6?2:round.Step<8?3:round.Step<11?4:round.Step<18?5:6;
                Pic icon=round.Hazard?Pic.Warning:round.Fire?round.Step==7?Pic.Phone:Pic.Fire:
                    round.Step<=1?Pic.Egg:round.Step==3||round.Step==10?Pic.Salad:
                    round.Step==2||round.Step==9||round.Step>17?Pic.Rice:Pic.Pan;
                panel.Task(round.Fire?"Get to safety!":round.Hazard?"Watch the heat!":"Egg fried rice",phase,icon,
                    instruction,Time.time<messageUntil?transient:"",round.Fire||round.Hazard,earned);
            }
            else if(!resultsShown)
            {
                resultsShown=true;
                panel.Finish(round.Results,31,round.Mistakes==0?"No mistakes!":$"Things to try again: {round.Mistakes}");
                cue.SetActive(false);prompt.gameObject.SetActive(false);shadow.gameObject.SetActive(false);
            }
            int index=round.Complete?-1:targetTool[round.Step];
            Transform guideTarget=index>=0?tools[index].obj.transform:null;
            if(round.Hazard || !guideTarget){
                string key=round.Hazard?(round.Cooling?"Reset pan":"Heat OFF"):round.Complete?"Next":round.Step==4?"Heat ON":round.Step==6?(HoldingExtinguisher?"Oil fire":round.Warned?"Fire extinguisher":"Warn others"):round.Step==7?"Simulate 999":"Heat OFF";
                guideTarget=transform.Find(key);
            }
            if (openingEgg) guideTarget = tools[2].obj.transform;
            var textAt=PointArrow(index,guideTarget);
            prompt.text=round.Complete?"":instruction;
            shadow.text=prompt.text;
            prompt.transform.position=textAt;
            var eye=Camera.main;
            if(eye){var direction=prompt.transform.position-eye.transform.position;if(direction.sqrMagnitude>.0001f)prompt.transform.rotation=Quaternion.LookRotation(direction,Vector3.up);}
            else prompt.transform.rotation=transform.rotation;
            shadow.transform.SetPositionAndRotation(prompt.transform.position+prompt.transform.TransformVector(new Vector3(.0018f,-.002f,.0012f)),prompt.transform.rotation);
            choiceBoard.SetActive(round.Fire);waterButton.SetActive(round.Fire);moveButton.SetActive(round.Fire);
            rawEgg.SetActive(round.Step==1);
            eggMix.SetActive(round.Step>=2 && round.Step<=8);plated.SetActive(round.Step>=19);smoke.SetActive(round.Fire||round.Hazard);
            flame.SetActive(round.Fire);
            int stage=round.Burnt || round.Step>18 || round.Step<6?-1:round.Step<9?0:round.Step<10?1:round.Step<11?2:3;
            for(int i=0;i<wokStages.Count;i++)wokStages[i].SetActive(i==stage);
            if(round.Fire && !alarm.isPlaying){alarm.loop=true;alarm.Play();}if(!round.Fire && alarm.loop){alarm.Stop();alarm.loop=false;}

            foreach(var t in tools){
                var p=transform.InverseTransformPoint(t.obj.transform.TransformPoint(t.tip));
                if(!t.grab.isSelected && t != held){t.zone=-1;if(p.y<.25f)ReturnHome(t);continue;}
                if(t.passive) continue;
                Act a=t.action; Vector3 target=wok;int zone=0;
                if (a == Act.CrackEgg)
                {
                    TryCrackEgg(false);
                    continue;
                }
                if(a==Act.BeatEgg)target=transform.InverseTransformPoint(tools[2].obj.transform.TransformPoint(tools[2].tip));
                if(round.Step==2 && a==Act.RiceIntoWok){a=Act.PrepareRice;target=t.home;}
                if(round.Step==3 && a==Act.VegetablesIntoWok){a=Act.PrepareVegetables;target=t.home;}
                if(a==Act.StirLeft){zone=p.x<wok.x-.045f?1:p.x>wok.x+.045f?2:-1;if(zone==2)a=Act.StirRight;}
                if(a==Act.Plate && round.Step==19){a=Act.Deliver;target=pass;}
                float reach = a == Act.BeatEgg ? .20f : .40f;
                if(Vector3.Distance(p,target)>reach || (a==Act.AddOil && Vector3.Angle(t.obj.transform.up,Vector3.up)<35f))zone=-1;
                if(a==Act.BeatEgg && round.Step==1){
                    if(zone<0){whiskInside=false;whiskTravel=0;continue;}
                    if(whiskInside)whiskTravel+=Mathf.Min(Vector3.Distance(lastWhisk,p),.05f);
                    lastWhisk=p;whiskInside=true;if(whiskTravel<.18f)continue;whiskTravel=0;whiskInside=false;
                }
                if(zone>=0 && zone!=t.zone && (a!=Act.StirLeft && a!=Act.StirRight || round.Step>=11 && round.Step<=15))round.TryAction(a);t.zone=zone;
            }
        }
    }
}
