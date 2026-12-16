using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kitchen.Training
{
    public sealed class FriedRiceRound : MonoBehaviour
    {
        public enum Action { CrackEgg, BeatEgg, PrepareRice, PrepareVegetables, HeatOn, AddOil,
            Evacuate, ReportOutside, EggIntoWok, RiceIntoWok, VegetablesIntoWok,
            StirLeft, StirRight, Season, HeatOff, Plate, Deliver, CoolOil, DiscardBatch }
        private static readonly Action[] Recipe = { Action.CrackEgg, Action.BeatEgg, Action.PrepareRice,
            Action.PrepareVegetables, Action.HeatOn, Action.AddOil, Action.Evacuate, Action.ReportOutside,
            Action.EggIntoWok, Action.RiceIntoWok, Action.VegetablesIntoWok, Action.StirLeft,
            Action.StirRight, Action.StirLeft, Action.StirRight, Action.Season, Action.HeatOff,
            Action.Plate, Action.Deliver };
        public event System.Action<string> Feedback;
        public int Step { get; private set; }
        public bool Complete => Step == Recipe.Length;
        private bool hotOil, burnt, alarmHandled;
        private float idle;
        private readonly HashSet<string> errors = new HashSet<string>();
        private readonly int[] points = {30,10,15,30,15};
        public int Score => points[0]+points[1]+points[2]+points[3]+points[4];
        public string Prompt => Complete ? "Training complete" : hotOil ? "Cool the oil" :
            burnt ? "Discard the burnt batch" : Recipe[Step].ToString();
        private void OnEnable(){ Step=0; hotOil=burnt=alarmHandled=false; idle=0; errors.Clear();
            int[] start={30,10,15,30,15}; Array.Copy(start,points,5); }
        private void Update(){
            if(Complete || hotOil || burnt || (Step!=8 && (Step<11 || Step>14))) return;
            idle+=Time.deltaTime;
            if(idle>=18f){hotOil=Step==8;burnt=!hotOil; Feedback?.Invoke(Prompt);}
        }
        public bool TryAction(Action action){
            if(Complete)return false;
            if(hotOil || burnt){
                if(hotOil && action==Action.CoolOil){hotOil=false;idle=0;}
                else if(burnt && action==Action.DiscardBatch){burnt=false;Step=2;idle=0;}
                else { Penalty(action,hotOil?2:1,hotOil?5:2);return false;}
            }else if(action==Recipe[Step]){
                Step++;idle=0;
                if(action==Action.ReportOutside)alarmHandled=true;
                if(action==Action.AddOil && alarmHandled)Step=8;
            }else{Penalty(action,Step==6||Step==7?3:0,Step==6||Step==7?5:2);return false;}
            Feedback?.Invoke(Prompt);return true;
        }
        private void Penalty(Action action,int category,int amount){
            if(errors.Add(Step+"-"+category+"-"+action))points[category]=Mathf.Max(0,points[category]-amount);
            Feedback?.Invoke("Check the current step: "+Prompt);
        }
    }
}
