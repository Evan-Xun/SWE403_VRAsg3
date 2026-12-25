using System;
using System.Collections.Generic;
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
        GameObject flame, food;
        AudioSource alarm;
        GameObject plated, eggMix, smoke;
        bool confirmExit;
        readonly List<Tool> tools = new List<Tool>();
        Vector3 prep = new Vector3(-2,.92f,.5f), wok = new Vector3(0,.95f,1.55f), pass = new Vector3(2,.92f,-.7f);
        float messageUntil;
        class Tool {public GameObject obj; public XRGrabInteractable grab; public Act action; public Vector3 home; public bool passive; public int zone=-1;}
        static Color wood = new Color(.55f,.31f,.16f), cream=new Color(.96f,.86f,.69f);
        GameObject Shape(string name,PrimitiveType type,Vector3 pos,Vector3 scale,Color color){
            var g=GameObject.CreatePrimitive(type);g.name=name;g.transform.SetParent(transform,false);
            g.transform.localPosition=pos;g.transform.localScale=scale;
            var renderer=g.GetComponent<Renderer>();var block=new MaterialPropertyBlock();
            block.SetColor("_BaseColor",color);block.SetColor("_Color",color);renderer.SetPropertyBlock(block);return g;
        }
        TextMesh Label(string value,Vector3 at,float size){
            var g=new GameObject(value);g.transform.SetParent(transform,false);g.transform.localPosition=at;
            var t=g.AddComponent<TextMesh>();t.text=value;t.anchor=TextAnchor.MiddleCenter;t.characterSize=size*.58f;t.fontSize=58;t.color=Color.white;return t;
        }
                GameObject Decor(string name,PrimitiveType type,Vector3 at,Vector3 size,Color tint){
            var obj=Shape(name,type,at,size,tint);obj.GetComponent<Collider>().enabled=false;return obj;
        }
        GameObject Vessel(string name,Vector3 at,float radius,float height,Color tint){
            var obj=Decor(name,PrimitiveType.Cube,at,Vector3.one,tint);
            const int sides=32;float[] radii={.38f,.67f,.93f,1,.94f,.84f,.51f,.01f};
            float[] levels={0,.18f,.72f,1,1,.72f,.22f,.22f};
            var v=new Vector3[sides*radii.Length];var tris=new List<int>();
            for(int j=0;j<radii.Length;j++)for(int i=0;i<sides;i++){
                float a=2*Mathf.PI*i/sides;int k=j*sides+i;
                v[k]=new Vector3(radius*radii[j]*Mathf.Cos(a),height*levels[j],radius*radii[j]*Mathf.Sin(a));
                if(j==0)continue;int next=j*sides+(i+1)%sides;
                tris.AddRange(new[]{k-sides,k,next,next,next-sides,k-sides});
            }
            var mesh=new Mesh();mesh.vertices=v;mesh.triangles=tris.ToArray();mesh.RecalculateNormals();mesh.RecalculateBounds();
            obj.GetComponent<MeshFilter>().mesh=mesh;return obj;
        }
                void SignText(string words,Vector3 pos,float size,Color color){
            var text=Label(words,pos,size);text.color=color;text.fontStyle=FontStyle.Bold;
        }
                GameObject PlaceAsset(string id,Vector3 basePoint,Vector3 size){
            var model=Instantiate(Resources.Load<GameObject>("ChineseModels/"+id));
            var group=new GameObject(id);model.transform.SetParent(group.transform,false);
            var rs=model.GetComponentsInChildren<Renderer>();var b=rs[0].bounds;foreach(var r in rs)b.Encapsulate(r.bounds);
            foreach(var renderer in rs){
                if(id=="Avocado")continue;
                string part=renderer.name.ToLowerInvariant();
                Color finish=id=="Steamer"?new Color(.74f,.52f,.29f):id=="Boards"?new Color(.56f,.36f,.19f): id=="Wok"||part.Contains("burner")||part.Contains("grate")||part.Contains("knob")?new Color(.18f,.17f,.16f):new Color(.69f,.70f,.68f);
                var mat=new Material(Resources.Load<Shader>("ChineseModels/GlazedSurface"));mat.SetColor("_Tint",finish);
                var slots=renderer.sharedMaterials;for(int i=0;i<slots.Length;i++)slots[i]=mat;renderer.sharedMaterials=slots;
            }
            model.transform.position-=new Vector3(b.center.x,b.min.y,b.center.z);
            group.transform.SetParent(transform,false);group.transform.localScale=new Vector3(size.x/b.size.x,size.y/b.size.y,size.z/b.size.z);group.transform.localPosition=basePoint;if(id=="Prep" || id=="Range")group.transform.localRotation=Quaternion.Euler(0,180,0); return group;
        }
        Color timber=new Color(.47f,.22f,.12f), porcelain=new Color(.94f,.87f,.72f), gilt=new Color(.78f,.52f,.18f);
        GameObject Panel(string n,Vector3 p,Vector3 size,Color c,string pattern=null){
            var o=Decor(n,PrimitiveType.Cube,p,size,c);
            if(pattern!=null)Skin(o,pattern);
            return o;
        }
        void Skin(GameObject o,string pattern){
            var r=o.GetComponent<Renderer>();r.SetPropertyBlock(null);
            var m=new Material(Resources.Load<Shader>("ChineseModels/GlazedSurface"));m.mainTexture=Resources.Load<Texture2D>("ChineseModels/"+pattern);r.sharedMaterial=m;
        }
        void DressKitchen(){
                        foreach(float px in new[]{-2f,.25f,2.6f}){
                var lamp=new GameObject("Warm work light");lamp.transform.SetParent(transform,false);lamp.transform.localPosition=new Vector3(px,2.58f,.63f);
                var l=lamp.AddComponent<Light>();l.type=LightType.Point;l.range=4.6f;l.intensity=1.25f;l.color=new Color(1,.95f,.87f);
            }
            Panel("Plaster rear wall",new Vector3(.1f,1.57f,2.5f),new Vector3(7.8f,3.14f,.1f),porcelain);
            for(int ix=0;ix<12;ix++)for(int iz=0;iz<12;iz++)
                Panel("Sandstone floor tile",new Vector3(-3.8f+ix*.66f,.007f,-5.0f+iz*.64f),new Vector3(.655f,.012f,.635f),Color.Lerp(porcelain,Color.white,((ix+iz)%3)*.055f));
            for(int k=0;k<5;k++){
                var v=new Vector3(-3.1f+.05f*k,.62f,.94f);
                Decor("Bamboo cane",PrimitiveType.Cylinder,v,new Vector3(.025f,.54f,.025f),new Color(.35f,.42f,.15f));
                for(int j=0;j<4;j++){var leaf=Decor("Bamboo leaf",PrimitiveType.Sphere,v+new Vector3((j%2-.5f)*.13f,j*.12f,0),new Vector3(.22f,.042f,.06f),new Color(.19f,.38f,.12f));leaf.transform.localRotation=Quaternion.Euler(0,k*22,j%2==0?30:-30);}
            }
            Vessel("Bamboo planter",new Vector3(-3.02f,0,.94f),.23f,.35f,timber);
            PlaceAsset("Range",new Vector3(0,.01f,1.55f),new Vector3(1.96f,1.11f,.94f));
            PlaceAsset("Wok",wok,new Vector3(.82f,.18f,.56f));
            Counter(new Vector3(-2,.92f,1.58f),new Vector3(2.08f,.14f,.84f));
            Counter(new Vector3(1.56f,.92f,1.55f),new Vector3(1.12f,.14f,.85f));
            Counter(new Vector3(2,.92f,.55f),new Vector3(.92f,.14f,1.35f));
                        PlaceAsset("LiddedPot",new Vector3(1.52f,.94f,1.68f),new Vector3(.44f,.31f,.39f));
            PlaceAsset("Colander",new Vector3(-2.52f,.94f,.74f),new Vector3(.34f,.15f,.29f));
            PlaceAsset("ServingTongs",pass+new Vector3(.41f,.035f,-.16f),new Vector3(.33f,.037f,.10f));
            PlaceAsset("SoupLadle",new Vector3(.42f,.98f,1.37f),new Vector3(.38f,.075f,.10f));
            for(int i=0;i<4;i++){
                var bowl=Vessel("Serving bowl",pass+new Vector3(.40f,.02f+i*.026f,.17f),.155f,.083f,Color.white);
                Vessel("Cobalt foot ring",pass+new Vector3(.40f,.026f+i*.026f,.17f),.084f,.013f,new Color(.09f,.19f,.43f));
            }
            PlaceAsset("Steamer",new Vector3(-2.65f,.94f,1.5f),new Vector3(.44f,.36f,.44f));
            PlaceAsset("Steamer",new Vector3(-2.15f,.94f,1.5f),new Vector3(.39f,.26f,.39f));
            for(int i=0;i<3;i++){
                Vector3 p=new Vector3(-1.86f+i*.27f,1.08f,1.81f);
                var jar=Decor("Floral ginger jar",PrimitiveType.Sphere,p,new Vector3(.23f,.28f,.23f),porcelain);Skin(jar,"Cobalt");
                var lid=Decor("Porcelain lid",PrimitiveType.Sphere,p+Vector3.up*.14f,new Vector3(.17f,.07f,.17f),porcelain);Skin(lid,"Cobalt");
            }
            for(int j=0;j<9;j++)for(int i=0;i<12;i++)
                Panel("Ivory glazed tile",new Vector3(-1.56f+i*.28f,.79f+j*.16f,2.18f),new Vector3(.276f,.156f,.035f),Color.Lerp(porcelain,Color.white,(i+j)%3*.09f));
            for(int i=0;i<3;i++){
                float x=-3.18f+i*.95f;
                Panel("Carved screen surround",new Vector3(x,1.85f,2.32f),new Vector3(.93f,2.72f,.17f),timber,"Rosewood");
                if(i==1){var med=Decor("Brass wok emblem",PrimitiveType.Sphere,new Vector3(x,1.99f,2.16f),new Vector3(.57f,.43f,.11f),gilt);
                    Panel("Emblem handle",new Vector3(x+.29f,2.21f,2.15f),new Vector3(.08f,.35f,.06f),gilt).transform.localRotation=Quaternion.Euler(0,0,-40);continue;}
                Panel("Rice paper screen",new Vector3(x,1.85f,2.21f),new Vector3(.75f,2.22f,.03f),porcelain);
                for(int u=-1;u<=1;u++)for(int v=0;v<5;v++){
                    float px=x+u*.23f,py=.96f+v*.42f;
                    Panel("Lattice vertical",new Vector3(px,py,2.18f),new Vector3(.026f,.41f,.028f),timber);
                    Panel("Lattice return",new Vector3(px+.055f,py+.14f,2.17f),new Vector3(.13f,.025f,.03f),timber);
                    Panel("Lattice key",new Vector3(px+.11f,py+.06f,2.17f),new Vector3(.025f,.18f,.03f),timber);
                }
            }
            Panel("Exposed lintel",new Vector3(0,3.1f,2.3f),new Vector3(7.9f,.17f,.24f),timber,"Rosewood");
            Panel("Steel exhaust flue",new Vector3(0,2.65f,2.04f),new Vector3(.43f,.85f,.39f),Color.gray);
            for(int k=0;k<12;k++)Panel("Tapered extractor",new Vector3(0,2.21f+k*.024f,1.99f),new Vector3(1.35f-k*.074f,.026f,.62f-k*.024f),Color.gray);
            foreach(float x in new[]{-1.12f,-.75f,.77f,1.16f}){
                Panel("Lantern hanger",new Vector3(x,2.84f,1.97f),new Vector3(.027f,.38f,.029f),gilt);
                for(int k=0;k<12;k++){float angle=k*30*Mathf.Deg2Rad;Decor("Silk lantern rib",PrimitiveType.Sphere,new Vector3(x+.064f*Mathf.Cos(angle),2.60f,1.97f+.064f*Mathf.Sin(angle)),new Vector3(.14f,.25f,.14f),new Color(.88f,.19f,.055f));}
                Decor("Lantern tassel",PrimitiveType.Cylinder,new Vector3(x,2.42f,1.97f),new Vector3(.025f,.06f,.025f),gilt);
            }
            Panel("Utensil rail",new Vector3(1.15f,1.87f,2.06f),new Vector3(.99f,.035f,.035f),timber);
            for(int k=0;k<4;k++){float x=.78f+k*.24f;Panel("Ladle handle",new Vector3(x,1.69f,2.03f),new Vector3(.025f,.33f,.03f),Color.gray);
                Decor("Ladle cup",PrimitiveType.Sphere,new Vector3(x,1.50f,2.01f),new Vector3(.15f,.15f,.055f),Color.gray);}
            var green=new Color(.18f,.34f,.22f);
            Panel("Green safety door",new Vector3(2.84f,1.1f,2.2f),new Vector3(.95f,2.2f,.10f),green);
            Panel("Door glazing",new Vector3(2.84f,1.47f,2.13f),new Vector3(.69f,.83f,.025f),porcelain);
            Panel("Panic bar",new Vector3(2.84f,.92f,2.09f),new Vector3(.79f,.056f,.08f),Color.gray);
            Panel("Exit sign",new Vector3(2.84f,2.41f,2.16f),new Vector3(.65f,.24f,.05f),green);
            SignText("EXIT",new Vector3(2.84f,2.41f,2.12f),.068f,Color.white);

            Decor("Extinguisher",PrimitiveType.Cylinder,new Vector3(2.18f,.38f,2.0f),new Vector3(.19f,.34f,.19f),Color.red);
            Panel("Extinguisher lever",new Vector3(2.18f,.76f,2f),new Vector3(.17f,.04f,.06f),Color.black);
            Panel("Emergency call box",new Vector3(3.51f,1.2f,2.10f),new Vector3(.28f,.43f,.15f),new Color(.67f,.08f,.04f));
            
        }
        void Counter(Vector3 center,Vector3 size){
            if(center==wok){var surface=Shape("Worktop collider",PrimitiveType.Cube,center-Vector3.up*.07f,size,cream);surface.GetComponent<Renderer>().enabled=false;return;}
            Skin(Shape("Worktop",PrimitiveType.Cube,center-Vector3.up*.07f,size,cream),"IvoryStone");
            Shape("Vermilion lacquer front",PrimitiveType.Cube,center+new Vector3(0,-.48f,-size.z*.5f),new Vector3(size.x-.12f,.66f,.045f),timber);
            Shape("Brass cabinet rail",PrimitiveType.Cube,center+new Vector3(0,-.22f,-size.z*.5f-.03f),new Vector3(size.x-.19f,.024f,.025f),new Color(.89f,.65f,.29f));
            for(int i=0;i<3;i++){float x=(i-1)*size.x/3f;Decor("Framed drawer",PrimitiveType.Cube,center+new Vector3(x,-.45f,-size.z*.5f-.032f),new Vector3(size.x/3f-.04f,.48f,.025f),timber);Decor("Brass pull",PrimitiveType.Cube,center+new Vector3(x,-.29f,-size.z*.5f-.06f),new Vector3(.15f,.024f,.034f),new Color(.88f,.62f,.26f));}
            if(center==wok)return;
            Shape("Cabinet",PrimitiveType.Cube,center-Vector3.up*.50f,new Vector3(size.x-.08f,.80f,size.z-.08f),wood);
        }
        void Prop(Act action,string name,Vector3 at,PrimitiveType shape,Vector3 size,Color color){
            var g=Shape(name,shape,at,size,color);var rb=g.AddComponent<Rigidbody>();rb.mass=.18f;
            if(action==Act.BeatEgg || action==Act.StirLeft){var visual=PlaceAsset(action==Act.BeatEgg?"WireWhisk":"Turner",at,new Vector3(.09f,.24f,.065f));visual.transform.SetParent(g.transform,true);g.GetComponent<Renderer>().enabled=false;}
            if(action==Act.RiceIntoWok || action==Act.VegetablesIntoWok){
                g.GetComponent<Renderer>().enabled=false;
                var dish=Vessel("Ingredient dish",at-Vector3.up*.035f,.095f,.055f,porcelain);dish.transform.SetParent(g.transform,true);
                for(int i=0;i<36;i++){
                    float angle=i*2.39996f,radius=.065f*Mathf.Sqrt(i/36f);
                    var pos=at+new Vector3(radius*Mathf.Cos(angle),.021f-.014f*i/36f,radius*Mathf.Sin(angle));
                    var grain=Decor("Ingredient",action==Act.RiceIntoWok?PrimitiveType.Sphere:PrimitiveType.Cube,pos,action==Act.RiceIntoWok?new Vector3(.019f,.009f,.011f):Vector3.one*.019f,action==Act.RiceIntoWok?cream:i%3==0?new Color(.89f,.40f,.08f):new Color(.28f,.51f,.14f));
                    grain.transform.SetParent(g.transform,true);
                    (action==Act.RiceIntoWok ? ricePieces : vegetablePieces).Add(grain);
                }
            }
            var grab=g.AddComponent<XRGrabInteractable>();
            
            tools.Add(new Tool{obj=g,grab=grab,action=action,home=at});
        }
        readonly Dictionary<GameObject, System.Action> desktopButtons = new Dictionary<GameObject, System.Action>();
        Tool held;
        Plane dragPlane;
        Vector3 dragOffset;
        bool wasKinematic;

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
                action=Act.StirLeft, passive=!stir });
        }

        void ReturnProps()
        {
            ReleaseTool();
            foreach(var tool in tools)
            {
                if(tool.grab.isSelected) continue;
                var rb = tool.obj.GetComponent<Rigidbody>();
                rb.position = transform.TransformPoint(tool.home);
                rb.rotation = transform.rotation;
                if(!rb.isKinematic) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
                tool.zone = -1;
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
        void Button(string title,Vector3 at,System.Action click){
            string icon=title switch {"Heat ON"=>"on","Heat OFF"=>"off","Reset pan"=>"reset","Move wok"=>"pan","Use water"=>"water","Warn others"=>"alert","Simulate 999"=>"call","Prep station"=>"prep","Safe exit"=>"exit","Main menu"=>"home","Retry"=>"retry","Next"=>"next",_=>"prep"};
            var g=Shape(title,PrimitiveType.Cube,at,new Vector3(.145f,.145f,.035f),Color.white);
            var r=g.GetComponent<Renderer>();r.SetPropertyBlock(null);
            var material=new Material(Resources.Load<Shader>("ChineseModels/GlazedSurface"));
            material.mainTexture=Resources.Load<Texture2D>("KitchenIcons/"+icon);r.sharedMaterial=material;
            desktopButtons.Add(g,click);
            g.AddComponent<XRSimpleInteractable>().selectEntered.AddListener(_=>click());
        }
        public void BuildInterior(){
            Counter(prep,new Vector3(1.9f,.14f,.9f));Counter(wok,new Vector3(2.15f,.14f,.9f));Counter(pass,new Vector3(1.4f,.14f,.9f));
            DressKitchen();
        }
        void Start(){
            round=GetComponent<FriedRiceRound>();round.Feedback+=Feedback;
            if (!GetComponentInParent<KitchenLevel>().GetComponentInChildren<ChineseKitchenInterior>()) BuildInterior();

            Button("Safe exit",new Vector3(2.84f,.92f,2.01f),()=>Teleport(new Vector3(0,0,-4.85f)));
            food=Decor("Wok contents",PrimitiveType.Sphere,wok+Vector3.up*.13f,new Vector3(.38f,.05f,.38f),Color.yellow);
            BuildDrill();
            alarm=gameObject.AddComponent<AudioSource>();alarm.loop=true;alarm.volume=.12f;
            var clip=AudioClip.Create("Simulated alarm",22050,1,22050,false);var wave=new float[22050];
            for(int i=0;i<wave.Length;i++)wave[i]=i<11025?Mathf.Sin(i*2*Mathf.PI*630/22050):0;clip.SetData(wave,0);alarm.clip=clip;
            var small=new Vector3(.12f,.12f,.12f);
            Prop(Act.CrackEgg,"Egg",prep+new Vector3(-.7f,.12f,0),PrimitiveType.Sphere,small,cream);
            Prop(Act.BeatEgg,"Whisk",prep+new Vector3(-.43f,.14f,0),PrimitiveType.Cube,new Vector3(.05f,.22f,.05f),Color.gray);
            Prop(Act.EggIntoWok,"Egg bowl",prep+new Vector3(-.1f,.10f,0),PrimitiveType.Cylinder,new Vector3(.21f,.06f,.21f),Color.yellow);
            Prop(Act.RiceIntoWok,"Rice",prep+new Vector3(.3f,.10f,0),PrimitiveType.Sphere,small,Color.white);
            Prop(Act.VegetablesIntoWok,"Vegetables",prep+new Vector3(.65f,.10f,0),PrimitiveType.Sphere,small,Color.green);
            Prop(Act.AddOil,"Oil",wok+new Vector3(-.85f,.16f,0),PrimitiveType.Cylinder,new Vector3(.10f,.14f,.10f),Color.yellow);
            Prop(Act.StirLeft,"Spatula",wok+new Vector3(.55f,.15f,0),PrimitiveType.Cube,new Vector3(.07f,.25f,.06f),wood);
            Prop(Act.Season,"Seasoning",wok+new Vector3(-.56f,.10f,0),PrimitiveType.Cylinder,small,Color.red);
            Prop(Act.Plate,"Serving plate",pass+Vector3.up*.1f,PrimitiveType.Cylinder,new Vector3(.32f,.035f,.32f),cream);
            Button("Heat ON",wok+new Vector3(-.65f,.30f,.32f),()=>round.TryAction(Act.HeatOn));
            Button("Heat OFF",wok+new Vector3(0,.30f,.32f),()=>{if(!round.Fire)round.TryAction(Act.HeatOff);else Feedback("Switch off only if safe. Leave by the exit.");});
            Button("Reset pan",wok+new Vector3(.65f,.30f,.32f),()=>round.TryAction(round.Burnt?Act.DiscardBatch:Act.CoolOil));
            Button("Move wok",wok+new Vector3(.95f,.64f,.28f),()=>{if(round.Fire)round.TryAction(Act.MoveWok);});
            Button("Use water",wok+new Vector3(.42f,.64f,.28f),()=>{if(round.Fire)round.TryAction(Act.SplashWater);});
            Button("Warn others",wok+new Vector3(-.43f,.65f,.22f),()=>round.TryAction(Act.WarnOthers));
            Button("Simulate 999",new Vector3(.65f,1.15f,-6.1f),()=>{if(Camera.main && round.CallFrom(transform.InverseTransformPoint(Camera.main.transform.position)))Teleport(wok+Vector3.back);});
            warnButton=transform.Find("Warn others").gameObject;
            callButton=transform.Find("Simulate 999").gameObject;
            Button("Prep station",new Vector3(-1,1.1f,-4.9f),()=>{if(!round.Fire)Teleport(prep+Vector3.back);});
            Button("Safe exit",wok+new Vector3(-1,.65f,.22f),()=>Teleport(new Vector3(0,0,-4.85f)));
            var level=GetComponentInParent<KitchenLevel>();
            owner = level;
            var interior = level.GetComponentInChildren<ChineseKitchenInterior>();
            if(interior){
                AddUtensil(interior.transform,"SoupLadle",true);
                AddUtensil(interior.transform,"ServingTongs");
                AddUtensil(interior.transform,"Colander");
                AddUtensil(interior.transform,"LiddedPot");
            }
            panel = gameObject.AddComponent<TrainingRoundPanel>();
            panel.Initialize(Camera.main, () => Feedback("Check the highlighted item"), ReturnProps, () => level.Router.RetryCurrent());
            eggMix=Shape("Beaten egg",PrimitiveType.Sphere,Vector3.zero,Vector3.one,Color.yellow);
            eggMix.GetComponent<Collider>().enabled=false;
            eggMix.transform.SetParent(tools[2].obj.transform,false);eggMix.transform.localPosition=Vector3.up*.8f;eggMix.transform.localScale=new Vector3(.84f,.24f,.84f);
            plated=Shape("Plated rice",PrimitiveType.Sphere,Vector3.zero,Vector3.one,cream);
            plated.GetComponent<Collider>().enabled=false;
            plated.transform.SetParent(tools[8].obj.transform,false);plated.transform.localPosition=Vector3.up*1.4f;plated.transform.localScale=new Vector3(.8f,2f,.8f);

            Button("Main menu",pass+new Vector3(.73f,.40f,.3f),()=>{if(confirmExit)level.Router.ReturnToPlaza();else{confirmExit=true;Feedback("Press Main menu again to leave");}});
            
            
            Button("Retry",pass+new Vector3(-.40f,.40f,.3f),()=>level.Router.RetryCurrent());
            Button("Next",pass+new Vector3(.18f,.40f,.3f),()=>{if(round.Complete)level.Router.GoToNextEntrance();});
            prompt=Label("",Vector3.zero,.020f);prompt.color=new Color(1,.95f,.81f);prompt.fontStyle=FontStyle.Bold;
            shadow=Label("",Vector3.zero,.020f);shadow.fontStyle=FontStyle.Bold;shadow.color=new Color(.17f,.10f,.055f);
            cue=Decor("Next target marker",PrimitiveType.Sphere,prep,Vector3.one*.038f,Color.yellow);
        }
        GameObject burntRice, warnButton, callButton;
        readonly List<GameObject> ricePieces = new();
        readonly List<GameObject> vegetablePieces = new();
        int refillCount;
        bool warningActive;
        AudioClip warningTone;
        Light glow;

        void BuildDrill()
        {
            var exit = new GameObject("Front exit");
            exit.transform.SetParent(transform, false);
            exit.transform.localPosition = new Vector3(0,1.2f,-5.55f);
            flame = new GameObject("Oil fire");
            flame.transform.SetParent(transform,false);
            flame.transform.localPosition = wok + Vector3.up * .15f;
            glow = flame.AddComponent<Light>();
            glow.range = 2.3f;
            glow.color = new Color(1,.32f,.04f);
            smoke = new GameObject("Rising smoke");
            smoke.transform.SetParent(transform,false);
            smoke.transform.localPosition = flame.transform.localPosition;
            for(int i=0;i<8;i++)
            {
                var tint = i%2==0 ? new Color(1,.24f,.02f) : new Color(1,.68f,.06f);
                var tongue = Decor("Flame", PrimitiveType.Sphere,Vector3.zero,Vector3.one,tint);
                tongue.transform.SetParent(flame.transform,false);
                var puff = Decor("Smoke",PrimitiveType.Sphere,Vector3.zero,Vector3.one,Color.Lerp(Color.gray,Color.black,i*.065f));
                puff.transform.SetParent(smoke.transform,false);
            }
            burntRice = Decor("Scorched rice",PrimitiveType.Sphere,wok+Vector3.up*.13f,new Vector3(.39f,.065f,.39f),new Color(.18f,.075f,.025f));
            for(int i=0;i<44;i++)
            {
                float angle=i*2.4f, radius=.17f*Mathf.Sqrt(i/44f);
                var grain=Decor("Charred grain",PrimitiveType.Sphere,wok+new Vector3(radius*Mathf.Cos(angle),.162f-radius*.06f,radius*Mathf.Sin(angle)),
                    new Vector3(.037f,.016f,.022f),i%3==0?Color.black:new Color(.32f,.14f,.035f));
                grain.transform.SetParent(burntRice.transform,true);
            }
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
            foreach(var piece in ricePieces) piece.SetActive(round.Step<10);
            foreach(var piece in vegetablePieces) piece.SetActive(round.Step<11);
            burntRice.SetActive(round.Burnt);
            if(round.Hazard && !warningActive) alarm.PlayOneShot(warningTone);
            warningActive=round.Hazard;
            if(!round.Fire && !round.Hazard) return;
            float time=Time.time;
            glow.intensity=1.6f+.35f*Mathf.Sin(time*19);
            for(int i=0;i<8;i++)
            {
                float angle=i*2.4f;
                var tongue=flame.transform.GetChild(i);
                float height=.29f+.18f*Mathf.Sin(time*11+angle);
                tongue.localPosition=new Vector3(.11f*Mathf.Cos(angle),height*.46f,.11f*Mathf.Sin(angle));
                tongue.localScale=new Vector3(.14f,height,.14f);
                var puff=smoke.transform.GetChild(i);
                float t=Mathf.Repeat(time*.66f+i/8f,1);
                puff.localPosition=new Vector3(.10f*Mathf.Sin(angle+time),t*.94f+(round.Fire ? .32f : .06f),.07f*Mathf.Cos(angle));
                puff.localScale=Vector3.one*Mathf.Sin(t*Mathf.PI)*(round.Fire ? .32f : .15f);
            }
        }

        void Teleport(Vector3 at){
            var mover=FindFirstObjectByType<PlazaLocomotion>();if(!mover)return;
            var marker=new GameObject("Teleport destination");marker.transform.SetParent(transform,false);
            marker.transform.localPosition=new Vector3(at.x,0,at.z);mover.PlaceAt(marker.transform);Destroy(marker);
        }
        void Feedback(string msg){if(msg.StartsWith("Review:")){transient=msg;messageUntil=Time.time+2f;return;}transient=msg.StartsWith("Check")?"Try the highlighted step":msg;messageUntil=(msg.StartsWith("Check")||msg.StartsWith("Press")||msg.StartsWith("Switch off only"))?Time.time+1.4f:0;}
        readonly int[] targetTool={0,1,3,4,-1,5,-1,-1,2,3,4,6,6,6,6,6,7,-1,8,8};
        void Update(){
            if(!cue || !owner || !owner.Router)return;
            panel.SetVisible(!owner.Router.IsGameplayBlocked);
            if(owner.Router.IsGameplayBlocked) { ReleaseTool(); return; }
#if UNITY_EDITOR
            HandleMouse();
#endif
            if(Camera.main) round.CheckExit(transform.InverseTransformPoint(Camera.main.transform.position));
            UpdateDrill();
            warnButton.SetActive(round.Step == 6 && !round.Warned);
            callButton.SetActive(round.Step == 7);
            string instruction = round.Fire || round.Hazard || round.Complete ? round.Prompt : instructions[round.Step];
            if (!round.Complete)
                panel.Show("Chinese Kitchen", $"Egg fried rice   {round.Step+1}/20", instruction,
                    Time.time < messageUntil ? transient : "Grip utensils  •  Trigger controls");
            else if(!resultsShown)
            {
                resultsShown = true;
                panel.Results(true);
                panel.Show("Chinese Kitchen", $"{round.Stars} stars  |  {round.Score}/100", $"Cooking {round.CookingScore}/40    Safety {round.SafetyScore}/60", round.Mistakes == 0 ? "No errors" : $"{round.Mistakes} errors | {round.LastCorrection}");
                if (owner.Router.CanAdvance)
                    panel.SetActions(("Plaza", () => panel.Confirm("Leave this kitchen?", owner.Router.ReturnToPlaza)), ("Retry", () => panel.Confirm("Restart this round?", () => owner.Router.RetryCurrent())), ("Next", () => owner.Router.GoToNextEntrance()));
                else panel.SetActions(("Plaza", () => panel.Confirm("Leave this kitchen?", owner.Router.ReturnToPlaza)), ("Retry", () => panel.Confirm("Restart this round?", () => owner.Router.RetryCurrent())));
            }
            int index=round.Complete?-1:targetTool[round.Step];
            Transform guideTarget=index>=0?tools[index].obj.transform:null;
            if(round.Hazard || !guideTarget){
                string key=round.Hazard?(round.Cooling?"Reset pan":"Heat OFF"):round.Complete?"Next":round.Step==4?"Heat ON":round.Step==6?(round.Warned?"Front exit":"Warn others"):round.Step==7?"Simulate 999":"Heat OFF";
                guideTarget=transform.Find(key);
            }
            if(guideTarget)cue.transform.position=guideTarget.position+Vector3.up*(.14f+.02f*Mathf.Sin(Time.time*4));
            cue.transform.localScale=Vector3.one*.023f;
            prompt.text=Time.time<messageUntil?transient:round.Complete?$"{round.Stars} stars   •   {round.Score}/100":instruction;
            shadow.text=prompt.text;
            prompt.transform.position=cue.transform.position+Vector3.up*.083f;
            var eye=Camera.main;
            if(eye){var direction=prompt.transform.position-eye.transform.position;if(direction.sqrMagnitude>.0001f)prompt.transform.rotation=Quaternion.LookRotation(direction,Vector3.up);}
            else prompt.transform.rotation=transform.rotation;
            shadow.transform.SetPositionAndRotation(prompt.transform.position+prompt.transform.TransformVector(new Vector3(.0018f,-.002f,.0012f)),prompt.transform.rotation);
            foreach(string key in new[]{"Retry","Next","Main menu","Move wok","Use water"}){
                bool show=key=="Move wok"||key=="Use water"?round.Fire:round.Complete;
                for(int i=0;i<transform.childCount;i++){var part=transform.GetChild(i);if(part.name==key && part.gameObject.activeSelf!=show)part.gameObject.SetActive(show);}
            }
            eggMix.SetActive(round.Step>=2 && round.Step<=8);plated.SetActive(round.Step>=19);smoke.SetActive(round.Fire||round.Hazard);
            flame.SetActive(round.Fire);food.SetActive(round.Step>=9 && round.Step<=18 && !round.Burnt);
            if(round.Fire && !alarm.isPlaying){alarm.loop=true;alarm.Play();}if(!round.Fire && alarm.loop){alarm.Stop();alarm.loop=false;}

            foreach(var t in tools){
                var p=transform.InverseTransformPoint(t.obj.transform.position);
                if(!t.grab.isSelected && t != held){t.zone=-1;if(p.y<.25f){t.obj.GetComponent<Rigidbody>().position=transform.TransformPoint(t.home);t.obj.GetComponent<Rigidbody>().linearVelocity=Vector3.zero;}continue;}
                if(t.passive) continue;
                Act a=t.action; Vector3 target=wok;int zone=0;
                if(a==Act.CrackEgg || a==Act.BeatEgg)target=transform.InverseTransformPoint(tools[2].obj.transform.position);
                if(round.Step==2 && a==Act.RiceIntoWok){a=Act.PrepareRice;target=t.home;}
                if(round.Step==3 && a==Act.VegetablesIntoWok){a=Act.PrepareVegetables;target=t.home;}
                if(a==Act.StirLeft){zone=p.x<wok.x-.045f?1:p.x>wok.x+.045f?2:-1;if(zone==2)a=Act.StirRight;}
                if(a==Act.Plate && round.Step==19){a=Act.Deliver;target=pass;}
                if(Vector3.Distance(p,target)> .40f || (a==Act.AddOil && Vector3.Angle(t.obj.transform.up,Vector3.up)<35f))zone=-1;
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















