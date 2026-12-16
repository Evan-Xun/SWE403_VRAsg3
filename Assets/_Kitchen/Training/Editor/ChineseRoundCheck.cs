using System;
using UnityEditor.SceneManagement;
using UnityEngine;
using Kitchen.Training;
using Act = Kitchen.Training.FriedRiceRound.Action;
public static class ChineseRoundCheck
{
    public static void Run(){
        EditorSceneManager.OpenScene("Assets/_Kitchen/Restaurant/Restaurant.unity");
        var rig=GameObject.Find("Plaza XR Origin");
        UnityEditor.PrefabUtility.SaveAsPrefabAsset(rig,"Assets/_Kitchen/Training/SharedXRPlayer.prefab");
        EditorSceneManager.OpenScene("Assets/_Kitchen/Training/Levels/Chinese.unity");
        var round=UnityEngine.Object.FindFirstObjectByType<FriedRiceRound>(FindObjectsInactive.Include);
        if(!round)throw new Exception("Missing round on Chinese scene");
        round.gameObject.SetActive(true);
        var station=round.gameObject.AddComponent<ChineseStation>();typeof(ChineseStation).GetMethod("Start",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).Invoke(station,null);
        Act[] path={Act.CrackEgg,Act.BeatEgg,Act.PrepareRice,Act.PrepareVegetables,Act.HeatOn,Act.AddOil,Act.Evacuate,Act.ReportOutside,Act.EggIntoWok,Act.RiceIntoWok,Act.VegetablesIntoWok,Act.StirLeft,Act.StirRight,Act.StirLeft,Act.StirRight,Act.StirLeft,Act.Season,Act.HeatOff,Act.Plate,Act.Deliver};
        foreach(var action in path)if(!round.TryAction(action))throw new Exception("Rejected "+action);
        if(!round.Complete || round.Score!=100)throw new Exception("Completion mismatch");
        typeof(FriedRiceRound).GetMethod("OnEnable",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).Invoke(round,null);
        round.TryAction(Act.Deliver);round.TryAction(Act.Deliver);
        if(round.Score!=98 || round.Step!=0)throw new Exception("Duplicate penalty");
        Debug.Log("CHINESE_CHECK_PASS scene binding, station assembly, twenty-step completion, round reset and duplicate penalty.");
    }
}


