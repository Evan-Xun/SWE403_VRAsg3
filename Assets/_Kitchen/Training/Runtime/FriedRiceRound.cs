using UnityEngine;

namespace Kitchen.Training
{
    public sealed class FriedRiceRound : MonoBehaviour
    {
        public enum Action { CrackEgg, BeatEgg, PrepareRice, PrepareVegetables, HeatOn, AddOil,
            Evacuate, ReportOutside, EggIntoWok, RiceIntoWok, VegetablesIntoWok,
            StirLeft, StirRight, Season, HeatOff, Plate, Deliver, CoolOil, DiscardBatch, SplashWater, MoveWok, RetrieveItems }
        private static readonly Action[] Recipe = { Action.CrackEgg, Action.BeatEgg, Action.PrepareRice,
            Action.PrepareVegetables, Action.HeatOn, Action.AddOil, Action.Evacuate, Action.ReportOutside,
            Action.EggIntoWok, Action.RiceIntoWok, Action.VegetablesIntoWok, Action.StirLeft,
            Action.StirRight, Action.StirLeft, Action.StirRight, Action.StirLeft, Action.Season, Action.HeatOff,
            Action.Plate, Action.Deliver };
        public event System.Action<string> Feedback;
        public int Step { get; private set; }
        public bool Complete => Step == Recipe.Length;
        private bool hotOil, burnt, alarmHandled;
        private float idle, coolUntil;
        public bool Hazard => hotOil || burnt;
        public bool Cooling {get; private set;}
        public bool Fire => Step==6 || Step==7;
        private void Awake(){gameObject.AddComponent<ChineseStation>();}
        public TrainingRoundScore Results { get; private set; } = new();
        public int Score => Results.Total;
        public int CookingScore => Results.Cooking;
        public int SafetyScore => Results.Safety;
        public int Stars => Results.Stars;
        public event System.Action<int,int,int> Finished;
        public string Prompt => Complete ? "Training complete" : Hazard && !Cooling ? "Switch heat off" : Cooling && Time.time < coolUntil ? "Wait for the pan to cool" : hotOil ? "Reset cooled wok" :
            burnt ? "Discard the burnt batch" : Step==6 ? "Drill: second pan fire. Warn others and leave." : Step==7 ? "At the outdoor phone, report the kitchen fire." : Recipe[Step].ToString();
        private void OnEnable(){
            Step=0; Cooling=false; hotOil=burnt=alarmHandled=false; idle=0;
            Results = new TrainingRoundScore();
        }
        private void Update(){
            if(Complete || hotOil || burnt || (Step!=8 && (Step<11 || Step>15))) return;
            idle+=Time.deltaTime;
            if(idle>=18f){hotOil=Step==8;burnt=!hotOil; Feedback?.Invoke(Prompt);}
        }
        public bool TryAction(Action action){
            if(Complete)return false;
            if(hotOil || burnt){
                if(!Cooling && action==Action.HeatOff){Cooling=true;coolUntil=Time.time+4;Feedback?.Invoke(Prompt);return true;}
                if(!Cooling || Time.time<coolUntil){Penalty(action,2,5);return false;}
                if(hotOil && action==Action.CoolOil){hotOil=false;Cooling=false;idle=0;}
                else if(burnt && action==Action.DiscardBatch){burnt=false;Cooling=false;Step=2;idle=0;}
                else { Penalty(action,hotOil?2:1,hotOil?5:2);return false;}
            }else if(action==Recipe[Step]){
                Step++;idle=0;
                if(action==Action.ReportOutside)alarmHandled=true;
                if(action==Action.AddOil && alarmHandled)Step=8;
            }else{int category=Fire?3:action==Action.Deliver?1:action==Action.Plate && Step<18?4:0;
                Penalty(action,category,category==3?5:category==4?3:2);return false;}
            if(Complete)Finished?.Invoke(CookingScore,SafetyScore,Stars);
            Feedback?.Invoke(Prompt);return true;
        }
        private void Penalty(Action action,int category,int amount){
            string message = "Check the current step: " + Prompt;
            Results.Record(Step.ToString(), category + "-" + action, (TrainingScoreItem)category, message, amount);
            Feedback?.Invoke(message);
        }
    }
}


