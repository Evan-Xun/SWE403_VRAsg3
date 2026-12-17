using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using Act = Kitchen.Training.FriedRiceRound.Action;

namespace Kitchen.Training
{
    public class ChineseStation : MonoBehaviour
    {
        FriedRiceRound round;
        TextMesh card;
        GameObject flame, food;
        AudioSource alarm;
        GameObject plated, eggMix, smoke;
        bool confirmExit;
        readonly List<Tool> tools = new List<Tool>();
        Vector3 prep = new Vector3(-2,.92f,.5f), wok = new Vector3(0,.95f,1.55f), pass = new Vector3(2,.92f,-.7f);
        float messageUntil;
        class Tool {public GameObject obj; public XRGrabInteractable grab; public Act action; public Vector3 home; public int zone=-1;}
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
                void PlaceAsset(string id,Vector3 basePoint,Vector3 size){
            var model=Instantiate(Resources.Load<GameObject>("ChineseModels/"+id));
            var group=new GameObject(id);model.transform.SetParent(group.transform,false);
            var rs=model.GetComponentsInChildren<Renderer>();var b=rs[0].bounds;foreach(var r in rs)b.Encapsulate(r.bounds);
            foreach(var renderer in rs){
                if(id=="Avocado")continue;
                string part=renderer.name.ToLowerInvariant();
                Color finish=id=="Steamer"?new Color(.74f,.52f,.29f):id=="Boards"?new Color(.56f,.36f,.19f): id=="Wok"||part.Contains("burner")||part.Contains("grate")||part.Contains("knob")?new Color(.18f,.17f,.16f):new Color(.69f,.70f,.68f);
                var mat=new Material(Shader.Find("Universal Render Pipeline/Lit"));mat.color=finish;mat.SetFloat("_Metallic",.18f);mat.SetFloat("_Smoothness",.48f);
                var slots=renderer.sharedMaterials;for(int i=0;i<slots.Length;i++)slots[i]=mat;renderer.sharedMaterials=slots;
            }
            model.transform.position-=new Vector3(b.center.x,b.min.y,b.center.z);
            group.transform.SetParent(transform,false);group.transform.localScale=new Vector3(size.x/b.size.x,size.y/b.size.y,size.z/b.size.z);group.transform.localPosition=basePoint;if(id=="Prep" || id=="Range")group.transform.localRotation=Quaternion.Euler(0,180,0);
        }
        void HouseDetails(){
            PlaceAsset("Range",new Vector3(0,.015f,1.55f),new Vector3(1.96f,1.11f,.94f));
            PlaceAsset("Prep",new Vector3(-2,.01f,.5f),new Vector3(1.94f,.92f,.93f));
            PlaceAsset("Wok",wok,new Vector3(.9f,.20f,.58f));
            PlaceAsset("Boards",prep+new Vector3(-.52f,.05f,.30f),new Vector3(.46f,.32f,.19f));
            PlaceAsset("Avocado",prep+new Vector3(.38f,.04f,-.16f),new Vector3(.13f,.08f,.18f));
            PlaceAsset("Steamer",pass+new Vector3(-.44f,.04f,.12f),new Vector3(.42f,.32f,.42f));
                        // Framed service window and low shelves give the pass its own architectural volume.
            for(int side=-1;side<=1;side+=2){
                Decor("Pass upright",PrimitiveType.Cube,pass+new Vector3(side*.69f,.60f,.38f),new Vector3(.07f,1.25f,.09f),wood);
            }
            Decor("Pass canopy",PrimitiveType.Cube,pass+new Vector3(0,1.23f,.15f),new Vector3(1.56f,.10f,.63f),wood);
            Decor("Order rail",PrimitiveType.Cube,pass+new Vector3(0,1.03f,.29f),new Vector3(1.35f,.026f,.04f),Color.gray);
            for(int i=0;i<3;i++){
                float px=(i-1)*.29f;
                Decor("Order slip",PrimitiveType.Cube,pass+new Vector3(px,.95f,.28f),new Vector3(.19f,.17f,.01f),cream);
                SignText("0"+(i+1),pass+new Vector3(px,.95f,.26f),.023f,wood);
            }
            Color elm=new Color(.24f,.105f,.058f), cinnabar=new Color(.56f,.09f,.048f), gold=new Color(.9f,.69f,.37f), paper=new Color(.96f,.85f,.61f), ink=new Color(.10f,.18f,.16f);
            // A continuous timber valance ties the three work areas into one shopfront.
            Decor("Continuous shop cornice",PrimitiveType.Cube,new Vector3(0,3.03f,2.46f),new Vector3(8.6f,.15f,.42f),elm);
            Decor("Gilded cornice edge",PrimitiveType.Cube,new Vector3(0,2.98f,2.23f),new Vector3(8.58f,.022f,.03f),gold);
            Decor("House name frame",PrimitiveType.Cube,new Vector3(0,2.88f,1.96f),new Vector3(2.45f,.48f,.12f),gold);
            Decor("Carved house name plaque",PrimitiveType.Cube,new Vector3(0,2.88f,1.885f),new Vector3(2.39f,.42f,.04f),ink);
            SignText("GOLDEN  WOK",new Vector3(0,2.90f,1.85f),.089f,paper);
            // Menu posters hang on wood rails with an illustrated bowl and steam motif.
            foreach(int side in new[]{-1,1}){
                float x=side<0?-3.25f:3.08f;
                Decor("Menu poster mount",PrimitiveType.Cube,new Vector3(x,1.37f,1.94f),new Vector3(.77f,.87f,.045f),elm);
                Decor("Printed menu paper",PrimitiveType.Cube,new Vector3(x,1.37f,1.91f),new Vector3(.72f,.81f,.025f),paper);
                SignText(side<0?"HOUSE SPECIAL":"WOK KITCHEN",new Vector3(x,1.65f,1.88f),.024f,cinnabar);
                Decor("Printed bowl illustration",PrimitiveType.Sphere,new Vector3(x,1.34f,1.875f),new Vector3(.38f,.15f,.014f),cinnabar);
                for(int i=-1;i<=1;i++){var steam=Decor("Ink steam stroke",PrimitiveType.Cube,new Vector3(x+i*.074f,1.47f,1.87f),new Vector3(.014f,.082f,.01f),gold);steam.transform.localRotation=Quaternion.Euler(0,0,i*13);}
                SignText(side<0?"EGG FRIED RICE":"FRESH TO ORDER",new Vector3(x,1.11f,1.87f),.021f,ink);
            }
            // Bamboo steamers and condiment bottles anchor the service end.
            
            for(int i=0;i<3;i++){
                var at=prep+new Vector3(-.82f+i*.15f,.11f,.31f);
                Decor("Soy cruet",PrimitiveType.Cylinder,at,new Vector3(.10f,.11f,.10f),ink);
                Decor("Printed bottle band",PrimitiveType.Cylinder,at,new Vector3(.105f,.04f,.105f),i==0?cinnabar:paper);
                Decor("Bottle neck",PrimitiveType.Cylinder,at+Vector3.up*.14f,new Vector3(.045f,.04f,.045f),gold);
            }
            for(int i=0;i<7;i++){
                var stalk=Decor("Scallion bunch",PrimitiveType.Cylinder,prep+new Vector3(.40f+i*.022f,.048f,.18f),new Vector3(.018f,.12f,.018f),new Color(.18f,.42f,.17f));
                stalk.transform.localRotation=Quaternion.Euler(78,0,i*2);
            }
        }
        void DressKitchen(){
            HouseDetails();
            Color jade=new Color(.17f,.32f,.29f), walnut=new Color(.30f,.15f,.09f), brass=new Color(.79f,.52f,.22f);
            Color ivory=new Color(.93f,.87f,.71f), steel=new Color(.30f,.32f,.31f);
            // Narrow reveals separate the glaze tiles; all dressing is non-interactive.
            for(int y=0;y<8;y++)for(int x=0;x<25;x++){
                float offset=(y%2)*.16f;
                Decor("Glazed backsplash tile",PrimitiveType.Cube,new Vector3(-4.12f+x*.33f+offset,.87f+y*.155f,2.65f),new Vector3(.323f,.149f,.036f),Color.Lerp(ivory,new Color(.61f,.69f,.59f),((x*7+y*3)%9)/18f));
            }
            foreach(float x in new[]{-3.45f,2.75f}){
                Decor("Walnut wall cabinet",PrimitiveType.Cube,new Vector3(x,2.24f,2.47f),new Vector3(1.75f,1.0f,.32f),walnut);
                for(int j=0;j<3;j++){
                    float cx=x+(j-1)*.55f;
                    Decor("Recessed lacquer panel",PrimitiveType.Cube,new Vector3(cx,2.24f,2.29f),new Vector3(.50f,.86f,.06f),jade);
                    for(int k=-1;k<=1;k++)Decor("Timber lattice",PrimitiveType.Cube,new Vector3(cx+k*.12f,2.34f,2.25f),new Vector3(.021f,.54f,.025f),brass);
                    Decor("Lattice crossbar",PrimitiveType.Cube,new Vector3(cx,2.41f,2.24f),new Vector3(.47f,.028f,.02f),brass);
                    Decor("Cabinet pull",PrimitiveType.Sphere,new Vector3(cx,1.96f,2.23f),Vector3.one*.048f,brass);
                }
            }
            Decor("Hood chimney",PrimitiveType.Cube,new Vector3(0,2.74f,2.25f),new Vector3(.54f,.81f,.39f),steel);
            Decor("Extraction hood",PrimitiveType.Cube,new Vector3(0,2.38f,2.16f),new Vector3(1.48f,.25f,.72f),steel);
            Decor("Brass hood lip",PrimitiveType.Cube,new Vector3(0,2.26f,1.80f),new Vector3(1.5f,.045f,.045f),brass);
            for(int i=0;i<12;i++)Decor("Vent grille",PrimitiveType.Cube,new Vector3(-.56f+i*.10f,2.37f,1.79f),new Vector3(.048f,.095f,.014f),walnut);
            foreach(float x in new[]{-2.18f,2.12f}){
                Decor("Spice shelf",PrimitiveType.Cube,new Vector3(x,1.46f,2.18f),new Vector3(1.20f,.065f,.34f),walnut);
                for(int i=0;i<4;i++){
                    float px=x-.43f+i*.28f;Color col=i%2==0?ivory:jade;
                    Decor("Ceramic spice jar",PrimitiveType.Cylinder,new Vector3(px,1.61f,2.15f),new Vector3(.18f,.115f,.18f),col);
                    Decor("Jar lid",PrimitiveType.Cylinder,new Vector3(px,1.74f,2.15f),new Vector3(.19f,.022f,.19f),brass);
                }
            }
            for(int i=0;i<4;i++){
                float px=-1.42f+i*.20f;
                Decor("Utensil shaft",PrimitiveType.Cube,new Vector3(px,1.65f,2.11f),new Vector3(.026f,.34f,.028f),brass);
                Decor("Hanging ladle",PrimitiveType.Sphere,new Vector3(px,1.46f,2.10f),new Vector3(.12f,.14f,.055f),steel);
            }
            Decor("Utensil rail",PrimitiveType.Cube,new Vector3(-1.12f,1.83f,2.12f),new Vector3(.88f,.032f,.04f),walnut);
            for(int i=0;i<5;i++)Vessel("Stacked porcelain",pass+new Vector3(.49f,i*.024f,.14f),.16f,.045f,ivory);
            Decor("Cutting board",PrimitiveType.Cube,prep+new Vector3(0,.016f,0),new Vector3(1.48f,.035f,.54f),wood);
            foreach(float x in new[]{-2f,0f,2f}){
                var l=new GameObject("Warm task light");l.transform.SetParent(transform,false);l.transform.localPosition=new Vector3(x,2.6f,1.3f);
                var bulb=l.AddComponent<Light>();bulb.type=LightType.Point;bulb.color=new Color(1,.76f,.48f);bulb.range=3.1f;bulb.intensity=1.6f;
            }
        }
        void Counter(Vector3 center,Vector3 size){
            if(center==prep || center==wok){var surface=Shape("Worktop collider",PrimitiveType.Cube,center-Vector3.up*.07f,size,cream);surface.GetComponent<Renderer>().enabled=false;return;}
            Shape("Worktop",PrimitiveType.Cube,center-Vector3.up*.07f,size,cream);
            Shape("Vermilion lacquer front",PrimitiveType.Cube,center+new Vector3(0,-.48f,-size.z*.5f),new Vector3(size.x-.12f,.66f,.045f),new Color(.64f,.12f,.075f));
            Shape("Brass cabinet rail",PrimitiveType.Cube,center+new Vector3(0,-.22f,-size.z*.5f-.03f),new Vector3(size.x-.19f,.024f,.025f),new Color(.89f,.65f,.29f));
            for(int i=0;i<3;i++){float x=(i-1)*size.x/3f;Decor("Framed drawer",PrimitiveType.Cube,center+new Vector3(x,-.45f,-size.z*.5f-.032f),new Vector3(size.x/3f-.04f,.48f,.025f),new Color(.50f,.095f,.055f));Decor("Brass pull",PrimitiveType.Cube,center+new Vector3(x,-.29f,-size.z*.5f-.06f),new Vector3(.15f,.024f,.034f),new Color(.88f,.62f,.26f));}
            if(center==prep || center==wok)return;
            Shape("Cabinet",PrimitiveType.Cube,center-Vector3.up*.50f,new Vector3(size.x-.08f,.80f,size.z-.08f),wood);
        }
        void Prop(Act action,string name,Vector3 at,PrimitiveType shape,Vector3 size,Color color){
            var g=Shape(name,shape,at,size,color);var rb=g.AddComponent<Rigidbody>();rb.mass=.18f;
            var grab=g.AddComponent<XRGrabInteractable>();
            
            tools.Add(new Tool{obj=g,grab=grab,action=action,home=at});
        }
        void Button(string title,Vector3 at,System.Action click){
            var g=Shape(title,PrimitiveType.Cube,at,new Vector3(.48f,.19f,.10f),new Color(.15f,.30f,.27f));
            g.AddComponent<XRSimpleInteractable>().selectEntered.AddListener(_=>click());
            Label(title,at+Vector3.back*.06f,.022f);
        }
        void Start(){
            round=GetComponent<FriedRiceRound>();round.Feedback+=Feedback;
            Counter(prep,new Vector3(1.9f,.14f,.9f));Counter(wok,new Vector3(2.15f,.14f,.9f));Counter(pass,new Vector3(1.4f,.14f,.9f));
            Shape("Lacquer backsplash",PrimitiveType.Cube,wok+new Vector3(0,.69f,.83f),new Vector3(3.6f,1.55f,.10f),new Color(.46f,.075f,.045f));
            foreach(float height in new[]{.05f,1.38f}) Shape("Brass backsplash border",PrimitiveType.Cube,wok+new Vector3(0,height,.765f),new Vector3(3.45f,.025f,.018f),new Color(.93f,.68f,.32f));
            foreach(float x in new[]{-1.4f,1.4f}){Shape("Red lantern",PrimitiveType.Sphere,wok+new Vector3(x,1.15f,.62f),new Vector3(.26f,.31f,.24f),new Color(.91f,.11f,.045f));Shape("Lantern tassel",PrimitiveType.Cylinder,wok+new Vector3(x,.93f,.62f),new Vector3(.028f,.075f,.028f),new Color(.88f,.59f,.17f));}
            DressKitchen();

            food=Shape("Wok contents",PrimitiveType.Sphere,wok+Vector3.up*.13f,new Vector3(.38f,.05f,.38f),Color.yellow);
            flame=Shape("Drill fire - second burner",PrimitiveType.Sphere,wok+new Vector3(.8f,.28f,0),new Vector3(.31f,.52f,.31f),new Color(1,.23f,.02f));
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
            Button("Reset pan",wok+new Vector3(.65f,.30f,.32f),()=>round.TryAction(round.Prompt.Contains("burnt")?Act.DiscardBatch:Act.CoolOil));
            Button("Move wok",wok+new Vector3(.95f,.64f,.28f),()=>{if(round.Fire)round.TryAction(Act.MoveWok);});
            Button("Use water",wok+new Vector3(.42f,.64f,.28f),()=>{if(round.Fire)round.TryAction(Act.SplashWater);});
            Button("Warn / evacuate",new Vector3(0,1.1f,-5.2f),()=>round.TryAction(Act.Evacuate));
            Button("Simulate 999",new Vector3(.65f,1.15f,-6.1f),()=>{if(round.Step==7 && Camera.main && transform.InverseTransformPoint(Camera.main.transform.position).z < -5.5f && round.TryAction(Act.ReportOutside))Teleport(wok+Vector3.back);});
            Button("Prep station",new Vector3(-1,1.1f,-4.9f),()=>{if(!round.Fire)Teleport(prep+Vector3.back);});
            Button("Safe exit",wok+new Vector3(-1,.65f,.22f),()=>Teleport(new Vector3(0,0,-4.85f)));
            var level=GetComponentInParent<KitchenLevel>();
            eggMix=Shape("Beaten egg",PrimitiveType.Sphere,Vector3.zero,Vector3.one,Color.yellow);
            eggMix.GetComponent<Collider>().enabled=false;
            eggMix.transform.SetParent(tools[2].obj.transform,false);eggMix.transform.localPosition=Vector3.up*.8f;eggMix.transform.localScale=new Vector3(.84f,.24f,.84f);
            plated=Shape("Plated rice",PrimitiveType.Sphere,Vector3.zero,Vector3.one,cream);
            plated.GetComponent<Collider>().enabled=false;
            plated.transform.SetParent(tools[8].obj.transform,false);plated.transform.localPosition=Vector3.up*1.4f;plated.transform.localScale=new Vector3(.8f,2f,.8f);
            smoke=Shape("Simulated smoke",PrimitiveType.Sphere,wok+Vector3.up*.58f,new Vector3(.20f,.40f,.20f),Color.gray);
            smoke.GetComponent<Collider>().enabled=false;
            Button("Main menu",pass+new Vector3(.73f,.40f,.3f),()=>{if(confirmExit)level.Router.ReturnToPlaza();else{confirmExit=true;Feedback("Press Main menu again to leave");}});
            Button("Practice bowl",prep+new Vector3(0,.48f,.32f),()=>Feedback("Grip the yellow bowl, release to place it."));
            
            Button("Retry",pass+new Vector3(-.40f,.40f,.3f),()=>level.Router.RetryCurrent());
            Button("Next",pass+new Vector3(.18f,.40f,.3f),()=>{if(round.Complete)level.Router.GoToNextEntrance();});
            card=Label("",wok+new Vector3(0,1.05f,.55f),.048f);
        }
        void Teleport(Vector3 at){
            var mover=FindFirstObjectByType<PlazaLocomotion>();if(!mover)return;
            var marker=new GameObject("Teleport destination");marker.transform.SetParent(transform,false);
            marker.transform.localPosition=new Vector3(at.x,0,at.z);mover.PlaceAt(marker.transform);Destroy(marker);
        }
        void Feedback(string msg){if(card){card.text=msg;messageUntil=Time.time+1.3f;}}
        void Update(){
            if(!card)return;
            eggMix.SetActive(round.Step>=2 && round.Step<=8);plated.SetActive(round.Step>=19);smoke.SetActive(round.Fire||round.Hazard);
            flame.SetActive(round.Fire);food.SetActive(round.Step>=8 && round.Step<18);
            if(round.Fire && !alarm.isPlaying)alarm.Play();if(!round.Fire && alarm.isPlaying)alarm.Stop();
            if(Time.time>messageUntil)card.text=round.Complete?"Completed  "+round.Stars+" stars\nCooking "+round.CookingScore+"/40   Safety "+round.SafetyScore+"/60":round.Prompt;
            foreach(var t in tools){
                var p=t.obj.transform.localPosition;
                if(!t.grab.isSelected){t.zone=-1;if(p.y<.25f){t.obj.GetComponent<Rigidbody>().position=transform.TransformPoint(t.home);t.obj.GetComponent<Rigidbody>().linearVelocity=Vector3.zero;}continue;}
                Act a=t.action; Vector3 target=wok;int zone=0;
                if(a==Act.CrackEgg || a==Act.BeatEgg)target=tools[2].obj.transform.localPosition;
                if(round.Step==2 && a==Act.RiceIntoWok){a=Act.PrepareRice;target=t.home;}
                if(round.Step==3 && a==Act.VegetablesIntoWok){a=Act.PrepareVegetables;target=t.home;}
                if(a==Act.StirLeft){zone=p.x<wok.x-.045f?1:p.x>wok.x+.045f?2:-1;if(zone==2)a=Act.StirRight;}
                if(a==Act.Plate && round.Step==19){a=Act.Deliver;target=pass;}
                if(Vector3.Distance(p,target)> .40f || (a==Act.AddOil && Vector3.Angle(t.obj.transform.up,Vector3.up)<35f))zone=-1;
                if(zone>=0 && zone!=t.zone)round.TryAction(a);t.zone=zone;
            }
        }
    }
}









