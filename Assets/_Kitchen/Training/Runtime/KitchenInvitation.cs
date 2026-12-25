using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;
using static Kitchen.Training.WarmTrainingUi;
using static Kitchen.Training.KitchenRouteSign;

namespace Kitchen.Training
{
    // The invitation stays in world space. It never moves with the player's gaze.
    internal sealed class KitchenInvitation : MonoBehaviour
    {
        private PlazaLevelRouter router;
        private Camera view;
        private RectTransform card, countdown;
        private CanvasGroup opacity;
        private Image sky;
        private KitchenArt meal;
        private KitchenArt[] stars;
        private readonly Text[] captions=new Text[3];
        private readonly KitchenArt[] steps=new KitchenArt[3];
        private Text heading, dish, ready;
        private AudioSource speaker;
        private AudioClip pop, start;
        private float elapsed;
        private bool saidGo, recenterHeld, opening;
        private const float CardScale=.00153f;

        internal void Initialize(PlazaLevelRouter owner, Camera camera)
        {
            router=owner;
            view=camera;
            card=WarmTrainingUi.Canvas(transform,view,"Kitchen invitation",new Vector2(900,554),34);
            opacity=card.gameObject.AddComponent<CanvasGroup>();
            Frame(card,Paper);
            sky=Shape(card,"Kitchen colour",new Vector2(0,193),new Vector2(846,113),Sage);
            heading=Label(card,"Welcome",new Vector2(34,193),new Vector2(730,98),46,bold:true);
            KitchenArt.Put(card,Pic.Chef,-355,192,112);
            meal=KitchenArt.Put(card,Pic.FriedRice,-247,4,285);
            dish=Label(card,"Today's dish",new Vector2(143,83),new Vector2(521,68),39,bold:true);
            for(int i=0;i<3;i++)
            {
                int x=143+(i-1)*175;
                Shape(card,"Recipe step",new Vector2(x,-28),new Vector2(155,143),Cream);
                steps[i]=KitchenArt.Put(card,Pic.Pan,x,-8,89);
                captions[i]=Label(card,"Action",new Vector2(x,-71),new Vector2(151,48),25,bold:true);
            }
            stars=StarRow(card,-247,-133,60,1);
            Label(card,"Controls",new Vector2(143,-136),new Vector2(531,52),24,"Aim at a button and squeeze the trigger.");
            Button(card,"Back to Plaza",new Vector2(-190,-206),new Vector2(302,81),router.DeclineKitchen,false,28);
            Button(card,"Let's Cook!",new Vector2(168,-206),new Vector2(360,83),router.AcceptKitchen,true,38);
            countdown=WarmTrainingUi.Canvas(transform,view,"Chef countdown",new Vector2(616,322),35);
            Frame(countdown,Paper);
            KitchenArt.Put(countdown,Pic.Chef,0,51,172);
            KitchenArt.Put(countdown,Pic.Star,-157,46,70);
            KitchenArt.Put(countdown,Pic.Star,157,46,70);
            ready=Label(countdown,"Start signal",new Vector2(0,-78),new Vector2(572,109),62,bold:true);
            if(KitchenBoard.IsHeadset(view))
            {
                KitchenBoard.ApplyOverlay(card);
                KitchenBoard.ApplyOverlay(countdown);
            }
            speaker=gameObject.AddComponent<AudioSource>();
            speaker.playOnAwake=false;
            speaker.ignoreListenerPause=true;
            speaker.spatialBlend=0;
            pop=Chirp(450f,740f,.15f);
            start=Chirp(640f,1080f,.22f);
            card.gameObject.SetActive(false);
            countdown.gameObject.SetActive(false);
            router.ScreenChanged+=Refresh;
        }
        private void OnDestroy()
        {
            if(router) router.ScreenChanged-=Refresh;
            if(pop) Destroy(pop);
            if(start) Destroy(start);
        }
        private static AudioClip Chirp(float low,float high,float seconds)
        {
            const int rate=24000;
            var samples=new float[(int)(seconds*rate)];
            float phase=0;
            for(int i=0;i<samples.Length;i++)
            {
                float u=i/(float)samples.Length;
                phase+=2*Mathf.PI*Mathf.Lerp(low,high,u)/rate;
                samples[i]=Mathf.Sin(phase)*Mathf.Sin(Mathf.PI*u)*(1-u)*.27f;
            }
            var clip=AudioClip.Create("Kitchen bubble",samples.Length,1,rate,false);
            clip.SetData(samples,0);
            return clip;
        }
        private void Anchor()
        {
            Vector3 f=Vector3.ProjectOnPlane(view.transform.forward,Vector3.up);
            if(f.sqrMagnitude<.01f) f=router.Invited.transform.forward;
            var p=view.transform.position+f.normalized*1.52f-Vector3.up*.06f;
            var q=Quaternion.LookRotation(f,Vector3.up);
            card.SetPositionAndRotation(p,q);
            countdown.SetPositionAndRotation(p,q);
        }
        private void Refresh(PlazaScreen screen)
        {
            elapsed=0;
            opening=screen==PlazaScreen.Invitation;
            card.gameObject.SetActive(opening || screen==PlazaScreen.Starting);
            countdown.gameObject.SetActive(false);
            opacity.interactable=opacity.blocksRaycasts=opening;
            if(opening)
            {
                int id=router.Invited.LevelId;
                heading.text="Welcome to the "+Title(id)+"!";
                heading.color=Theme(id);
                sky.color=Tint(id);
                dish.text=Dish(id);
                meal.Icon=Meal(id);
                SetStars(stars,id);
                SetStep(0,id==3?Pic.Flour:id==1?Pic.Egg:Pic.Knife,"Prepare");
                SetStep(1,id==3?Pic.Mixer:Pic.Pan,id==3?"Mix":id==1?"Stir-fry":"Cook");
                SetStep(2,id==3?Pic.Oven:Meal(id),id==3?"Bake":"Serve");
                Anchor();
                opacity.alpha=0;
                recenterHeld=Primary();
                speaker.PlayOneShot(pop);
            }
            else if(screen==PlazaScreen.Starting)
            {
                saidGo=false;
                ready.text="Ready, Chef?";
                foreach(var hand in new[]{XRNode.LeftHand,XRNode.RightHand})
                {
                    var device=InputDevices.GetDeviceAtXRNode(hand);
                    if(device.TryGetHapticCapabilities(out var caps) && caps.supportsImpulse)
                        device.SendHapticImpulse(0,.24f,.08f);
                }
            }
        }
        private static bool Primary() => Held(XRNode.LeftHand) || Held(XRNode.RightHand);
        private static bool Held(XRNode hand) => InputDevices.GetDeviceAtXRNode(hand)
            .TryGetFeatureValue(CommonUsages.primaryButton,out bool pressed) && pressed;
        private void SetStep(int i,Pic icon,string action)
        {
            captions[i].text=action;
            steps[i].Icon=icon;
        }
        private void Update()
        {
            if(!opening && router.Screen!=PlazaScreen.Starting) return;
            elapsed+=Time.unscaledDeltaTime;
            if(opening)
            {
                bool held=Primary();
                if(held && !recenterHeld) Anchor();
                recenterHeld=held;
                float u=Mathf.Clamp01(elapsed/.28f);
                opacity.alpha=u;
                card.localScale=Vector3.one*(CardScale*Mathf.SmoothStep(.80f,1f,u));
                return;
            }
            if(elapsed<.2f)
            {
                opacity.alpha=1-elapsed/.2f;
                card.localScale=Vector3.one*(CardScale*Mathf.Lerp(1,.80f,elapsed/.2f));
                return;
            }
            if(card.gameObject.activeSelf)
            {
                card.gameObject.SetActive(false);
                countdown.gameObject.SetActive(true);
            }
            if(!saidGo && elapsed>=.85f)
            {
                saidGo=true;
                ready.text="Let's Go!";
                speaker.PlayOneShot(start);
            }
            float t=Mathf.Clamp01((elapsed-(saidGo ? .85f : .2f))/.28f);
            countdown.localScale=Vector3.one*CardScale*(1f+.08f*Mathf.Sin(t*Mathf.PI));
            if(elapsed>2.2f) ready.text="Getting ready...";
        }
    }
}
