using System;
using UnityEngine;
using UnityEngine.UI;
using static Kitchen.Training.WarmTrainingUi;

namespace Kitchen.Training
{
    public sealed class TrainingRoundPanel : MonoBehaviour
    {
        private Camera head;
        private KitchenBoard board;
        private PlazaLevelRouter router;
        private bool requestedVisible=true, finished, details, wasAlert;
        private RectTransform canvas, task, results, badgeStrip, ingredients, toast;
        private Image header;
        private Text heading, body, hint, toastText, resultTitle, resultText, detailText, detailButtonText;
        private KitchenArt illustration, award;
        private readonly KitchenArt[] stars=new KitchenArt[3], medals=new KitchenArt[5];
        private readonly Image[] dots=new Image[6], foods=new Image[4];
        private readonly KitchenArt[] ticks=new KitchenArt[4];
        private readonly KitchenButton[] buttons=new KitchenButton[3];
        internal Transform ActionRow => buttons[1].transform;
        private QuizFeedback quiz;
        private int awarded, pendingAwards, stepNow=-1, lastIngredients=-2, kitchen;
        private float toastLeft, elapsed;
        private string[] names;
        private Pic[] badges;
        private TrainingRoundScore score;
        private string summary;
        private int detailIndex;
        private Button more;
        private static readonly Color Safety = new Color32(255,216,207,255);
        private static readonly Color Leaf = new Color32(27,128,102,255);
        private static readonly Color Sun = new Color32(247,142,59,255);

        private RectTransform Group(string label)
        {
            var t=(RectTransform)new GameObject(label,typeof(RectTransform)).transform;
            t.SetParent(canvas,false);
            t.sizeDelta=canvas.sizeDelta;
            return t;
        }
        internal void Initialize(Camera camera, int level)
        {
            head=camera;
            kitchen=level;
            router=FindFirstObjectByType<PlazaLevelRouter>();
            canvas=WarmTrainingUi.Canvas(transform,head,"Little chef",new Vector2(660,366),20);
            Frame(canvas,Paper);
            task=Group("Recipe card");
            header=Shape(task,"Task heading",new Vector2(0,125),new Vector2(614,68),OrangeWash);
            heading=Label(task,"Step",new Vector2(-82,125),new Vector2(418,58),34,bold:true);
            heading.alignment=TextAnchor.MiddleLeft;
            for(int i=0;i<6;i++)
                dots[i]=Shape(task,"Recipe progress",new Vector2(149+26*i,125),new Vector2(18,18),Paper);
            Shape(task,"Picture patch",new Vector2(-235,12),new Vector2(132,132),Cream);
            illustration=KitchenArt.Put(task,Pic.Chef,-235,12,116);
            body=Label(task,"Do this",new Vector2(74,12),new Vector2(436,143),33,bold:true);
            body.alignment=TextAnchor.MiddleLeft;
            hint=Label(task,"Tip",new Vector2(0,-111),new Vector2(594,80),24,color:Spice);
            ingredients=Group("Ingredients");
            string[] foodNames={"Flour 120 g","Sugar 50 g","Butter","Egg"};
            Pic[] art={Pic.Flour,Pic.Sugar,Pic.Butter,Pic.Egg};
            for(int i=0;i<4;i++)
            {
                float x=(i-1.5f)*152;
                foods[i]=Shape(ingredients,"Ingredient",new Vector2(x,-113),new Vector2(145,82),Cream);
                KitchenArt.Put(ingredients,art[i],x,-99,49);
                Label(ingredients,"Food",new Vector2(x,-136),new Vector2(139,31),21,foodNames[i],true);
                ticks[i]=KitchenArt.Put(ingredients,Pic.Check,x+44,-97,32);
            }
            ingredients.gameObject.SetActive(false);
            toast=Group("Reward");
            Shape(toast,"Mint ribbon",new Vector2(0,-112),new Vector2(590,80),Sage);
            award=KitchenArt.Put(toast,Pic.Star,-241,-111,66);
            toastText=Label(toast,"Praise",new Vector2(40,-112),new Vector2(483,70),27,bold:true,color:Leaf);
            toast.gameObject.SetActive(false);

            badges=level==3 ? new[]{Pic.Mitt,Pic.Mixer,Pic.Cookie,Pic.Wash,Pic.Bolt} :
                level==2 ? new[]{Pic.Knife,Pic.Thermometer,Pic.Wash,Pic.Salad,Pic.Star} :
                new[]{Pic.Egg,Pic.Phone,Pic.Rice,Pic.Pan,Pic.Star};
            names=level==3 ? new[]{"Heat Hero","Mixer Master","Baking Buddy","Clean Hands","Power Pro"} :
                level==2 ? new[]{"Prep Star","Temp Pro","Clean Hands","Salad Star","Chef Quiz"} :
                new[]{"Egg Expert","Safety Hero","Rice Chef","Stir Star","Dish Ready"};
            results=Group("Celebration");
            resultTitle=Label(results,"Praise",new Vector2(-72,132),new Vector2(460,57),35,bold:true);
            var detail=Button(results,"View Details",new Vector2(219,126),new Vector2(176,53),ToggleDetails,false,22);
            detailButtonText=detail.GetComponentInChildren<Text>();
            resultText=Label(results,"Achievement",new Vector2(0,27),new Vector2(600,38),25,bold:true,color:Leaf);
            for(int i=0;i<3;i++) stars[i]=KitchenArt.Put(results,Pic.Star,(i-1)*83,77,i==1?62:52);
            badgeStrip=Group("My badges");
            for(int i=0;i<5;i++)
            {
                float x=(i-2)*122;
                Shape(badgeStrip,"Badge",new Vector2(x,-39),new Vector2(117,92),Cream);
                medals[i]=KitchenArt.Put(badgeStrip,badges[i],x,-25,61);
                Label(badgeStrip,"Badge name",new Vector2(x,-68),new Vector2(115,30),18,names[i],true);
            }
            detailText=Label(results,"Score details",new Vector2(0,2),new Vector2(598,178),24);
            more=Button(results,"More",new Vector2(86,126),new Vector2(81,46),NextTip,false,17);
            more.gameObject.SetActive(false);
            badgeStrip.gameObject.SetActive(false);
            results.gameObject.SetActive(false);
            for(int i=0;i<3;i++)
                buttons[i]=(KitchenButton)Button(canvas,"",new Vector2(0,-119),new Vector2(193,75),null,false,25);
            SetActions();
            board=router?router.GetComponent<KitchenBoard>():null;
            if(board) board.Register(canvas);
            else if(KitchenBoard.IsHeadset(camera)) KitchenBoard.ApplyOverlay(canvas);
        }

        internal void SetVisible(bool visible)
        {
            if (visible && !requestedVisible && board && kitchen==2) board.Register(canvas);
            requestedVisible=visible;
            ApplyVisibility();
        }
        private void ApplyVisibility()
        {
            bool visible=requestedVisible && (!router || !router.IsGameplayBlocked);
            if(canvas && canvas.gameObject.activeSelf!=visible) canvas.gameObject.SetActive(visible);
        }
        private void LateUpdate()
        {
            if (!head || !canvas) return;
            ApplyVisibility();
            if (!canvas.gameObject.activeInHierarchy) return;
            var submit=quiz?.Advance(Time.unscaledDeltaTime);
            if(submit!=null){PaintOptions();submit();}
            if(!board) Place(canvas,head.transform,new Vector3(0,.335f,1.18f),.00106f);
            if(finished && !details && elapsed<1.3f)
            {
                elapsed+=Time.unscaledDeltaTime;
                for(int i=0;i<3;i++) Pop(stars[i].transform,elapsed-i*.11f);
                for(int i=0;i<5;i++) Pop(medals[i].transform,elapsed-.32f-i*.08f);
            }
            if(toast.gameObject.activeSelf)
            {
                toastLeft-=Time.unscaledDeltaTime;
                Pop(toast,2f-toastLeft);
                if(toastLeft<=0) toast.gameObject.SetActive(false);
            }
        }
        private static void Pop(Transform target,float t)
        {
            float u=Mathf.Clamp01(t/.36f)-1f;
            target.localScale=Vector3.one*(1+u*u*(2.55f*u+1.55f));
        }

        internal void Task(string title,int step,Pic icon,string action,string tip="",bool safety=false,int earned=0,int food=-1)
        {
            if(finished) return;
            heading.text=title;
            if(step!=stepNow || safety!=wasAlert)
            {
                wasAlert=safety;stepNow=step;
                header.color=safety?Safety:OrangeWash;
                heading.color=safety?Spice:Ink;
                for(int i=0;i<dots.Length;i++)
                {
                    dots[i].gameObject.SetActive(step>0);
                    dots[i].color=i+1<step?Leaf:i+1==step?Sun:Paper;
                    dots[i].rectTransform.sizeDelta=Vector2.one*(i+1==step?23:17);
                }
            }
            illustration.Icon=icon;
            body.text=action;
            bool row=buttons[0].gameObject.activeSelf;
            pendingAwards |= earned & ~awarded;
            awarded|=earned;
            if(row || safety || !string.IsNullOrEmpty(tip)) toast.gameObject.SetActive(false);
            else if(pendingAwards!=0 && kitchen!=0 && !toast.gameObject.activeSelf)
            {
                int i=0;while(i<4 && (pendingAwards&(1<<i))==0)i++;
                pendingAwards &= ~(1<<i);
                award.Icon=badges[i];
                toastText.text="Great job!   "+names[i]+" badge!";
                toastLeft=2f;
                toast.gameObject.SetActive(true);
            }
            bool free=!row && !toast.gameObject.activeSelf;
            bool shopping=free && food>=0 && string.IsNullOrEmpty(tip);
            ingredients.gameObject.SetActive(shopping);
            if(shopping && lastIngredients!=food)
            {
                lastIngredients=food;
                for(int i=0;i<4;i++)
                {
                    bool done=(food&(1<<i))!=0;
                    ticks[i].gameObject.SetActive(done);
                    foods[i].color=done?Sage:Cream;
                }
            }
            hint.text=free && !shopping?tip:"";
        }
        internal void SetActions(params (string label,Action action)[] items)
        {
            quiz=null;
            if(items.Length>0){toast.gameObject.SetActive(false);ingredients.gameObject.SetActive(false);hint.text="";}
            for(int i=0;i<buttons.Length;i++)
            {
                var button=buttons[i];
                button.onClick.RemoveAllListeners();
                button.gameObject.SetActive(i<items.Length);
                if(i>=items.Length)continue;
                var entry=items[i];
                var rect=(RectTransform)button.transform;
                rect.sizeDelta=new Vector2(items.Length==3?194:255,73);
                rect.anchoredPosition=new Vector2((i-(items.Length-1)*.5f)*(items.Length==3?203:273),finished?-127:-115);
                button.GetComponentInChildren<Text>(true).text=entry.label;
                button.onClick.AddListener(()=>entry.action?.Invoke());
            }
            PaintOptions();
        }
        internal void SetQuestion(int correctIndex,Action<bool> answer,params string[] labels)
        {
            Ask(correctIndex,index=>answer(index==correctIndex),labels);
        }
        internal void Ask(int correctIndex,Action<int> answer,params string[] labels)
        {
            var state=new QuizFeedback();
            var choices=new (string label,Action action)[labels.Length];
            for(int i=0;i<labels.Length;i++)
            {
                int index=i;
                bool right=index==correctIndex;
                choices[i]=(labels[i],()=>{if(state.TryShow(index,right,()=>answer(index))) PaintOptions();});
            }
            SetActions(choices);
            quiz=state;
            PaintOptions();
        }
        private void PaintOptions()
        {
            for(int i=0;i<buttons.Length;i++)buttons[i].SetQuiz(quiz,i);
        }
        internal void ResumeTask()
        {
            finished=false;
            task.gameObject.SetActive(true);
            results.gameObject.SetActive(false);
            badgeStrip.gameObject.SetActive(false);
            SetActions();
        }
        internal void Finish(TrainingRoundScore final,int earned,string note,Action practice=null)
        {
            KitchenRouteSign.Record(kitchen,final.Stars);
            score=final;summary=note;finished=true;pendingAwards=0;details=false;elapsed=0;detailIndex=0;
            awarded|=earned;
            task.gameObject.SetActive(false);ingredients.gameObject.SetActive(false);toast.gameObject.SetActive(false);
            results.gameObject.SetActive(true);
            int count=0;
            for(int i=0;i<5;i++)
            {
                bool won=(awarded&(1<<i))!=0;
                medals[i].color=won?Color.white:new Color(1,1,1,.24f);
                if(won) count++;
            }
            for(int i=0;i<3;i++)stars[i].color=i<score.Stars?Color.white:new Color(1,1,1,.22f);
            resultText.text=(kitchen==3?"Butter cookies":kitchen==2?"Chicken & salad":"Egg fried rice")+"   /   "+count+" of 5 badges";
            RenderResults();
            (string,Action) again=("Play again",()=>router.RetryCurrent()),home=("Plaza",router.ReturnToPlaza);
            if(practice!=null) SetActions(again,("First aid",practice),home);
            else if(router.CanAdvance) SetActions(again,("Next kitchen",()=>router.GoToNextEntrance()),home);
            else SetActions(again,home);
        }
        private void ToggleDetails(){details=!details;RenderResults();}
        private void NextTip(){detailIndex=(detailIndex+1)%score.Corrections.Count;RenderResults();}
        private void RenderResults()
        {
            resultTitle.text=details?"Your score":"Great job, chef!";
            detailButtonText.text=details?"Back":"View Details";
            detailText.gameObject.SetActive(details);
            badgeStrip.gameObject.SetActive(!details);
            foreach(var star in stars)star.gameObject.SetActive(!details);
            resultText.gameObject.SetActive(!details);
            more.gameObject.SetActive(details && score.Corrections.Count>1);
            if(details)
            {
                string tip=score.Corrections.Count==0?"":$"\nTip {detailIndex+1}/{score.Corrections.Count}   {score.Corrections[detailIndex]}";
                detailText.text=score.Details()+"\n"+summary+tip;
            }
        }
    }
}
