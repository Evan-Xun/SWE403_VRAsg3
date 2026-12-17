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
            var t=g.AddComponent<TextMesh>();t.text=value;t.anchor=TextAnchor.MiddleCenter;t.characterSize=size;t.fontSize=58;t.color=Color.white;return t;
        }
        void Counter(Vector3 center,Vector3 size){
            Shape("Worktop",PrimitiveType.Cube,center-Vector3.up*.07f,size,cream);
            Shape("Vermilion lacquer front",PrimitiveType.Cube,center+new Vector3(0,-.48f,-size.z*.5f),new Vector3(size.x-.12f,.66f,.045f),new Color(.64f,.12f,.075f));
            Shape("Brass cabinet rail",PrimitiveType.Cube,center+new Vector3(0,-.22f,-size.z*.5f-.03f),new Vector3(size.x-.19f,.024f,.025f),new Color(.89f,.65f,.29f));
            Shape("Cabinet",PrimitiveType.Cube,center-Vector3.up*.50f,new Vector3(size.x-.08f,.80f,size.z-.08f),wood);
        }
        void Prop(Act action,string name,Vector3 at,PrimitiveType shape,Vector3 size,Color color){
            var g=Shape(name,shape,at,size,color);var rb=g.AddComponent<Rigidbody>();rb.mass=.18f;
            var grab=g.AddComponent<XRGrabInteractable>();
            Label(name,at+new Vector3(0,-.12f,-.21f),.019f);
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
            Shape("Wok",PrimitiveType.Cylinder,wok+Vector3.up*.06f,new Vector3(.54f,.05f,.54f),Color.gray);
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




