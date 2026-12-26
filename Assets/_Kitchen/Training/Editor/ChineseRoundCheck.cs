using System;
using UnityEditor.SceneManagement;
using UnityEngine;
using Kitchen.Training;
using Act = Kitchen.Training.FriedRiceRound.Action;
public static class ChineseRoundCheck
{
    static void Capture(ChineseStation station,int step){
        var dir=Environment.GetEnvironmentVariable("CHINESE_CAPTURE_DIR");if(string.IsNullOrEmpty(dir))return;
        var flags=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
        typeof(ChineseStation).GetMethod("Update",flags).Invoke(station,null);
        var go=new GameObject("Evidence camera");var cam=go.AddComponent<Camera>();
        var origin=station.transform;cam.transform.position=origin.TransformPoint(new Vector3(-.4f,1.85f,-2.85f));
        cam.transform.LookAt(origin.TransformPoint(new Vector3(0,1.18f,1.45f)));cam.fieldOfView=65;
        var rt=RenderTexture.GetTemporary(1280,720,24);var old=RenderTexture.active;cam.targetTexture=rt;
        UnityEditor.ShaderUtil.allowAsyncCompilation=false;cam.Render();RenderTexture.active=rt;
        var im=new Texture2D(1280,720,TextureFormat.RGB24,false);im.ReadPixels(new Rect(0,0,1280,720),0,0);im.Apply();
        System.IO.Directory.CreateDirectory(dir);System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir,"stage"+step+".jpg"),im.EncodeToJPG(94));
        RenderTexture.active=old;cam.targetTexture=null;RenderTexture.ReleaseTemporary(rt);UnityEngine.Object.DestroyImmediate(im);UnityEngine.Object.DestroyImmediate(go);
    }
    static void Require(bool result,string check){if(!result)throw new Exception(check);}
    static void ExpireIdle(FriedRiceRound round){
        var flags=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
        typeof(FriedRiceRound).GetField("idle",flags).SetValue(round,19f);
        typeof(FriedRiceRound).GetMethod("Update",flags).Invoke(round,null);
    }
    public static void Run(){
        EditorSceneManager.OpenScene("Assets/_Kitchen/Restaurant/Restaurant.unity");
        var rig=GameObject.Find("Plaza XR Origin");
        if(!rig)throw new Exception("Missing plaza XR rig");
        var room=Array.Find(UnityEngine.Object.FindObjectsByType<KitchenPortal>(FindObjectsSortMode.None),p=>p.LevelId==1).Room;
        Require(UnityEngine.Object.FindFirstObjectByType<ChineseKitchenInterior>(), "Resident interior");
        var round=UnityEngine.Object.FindFirstObjectByType<FriedRiceRound>(FindObjectsInactive.Include);
        if(!round)throw new Exception("Missing round on Chinese scene");
        round.transform.root.SetPositionAndRotation(room.position,room.rotation);
        round.GetComponentInParent<KitchenLevel>(true).ContentRoot.gameObject.SetActive(true);
        var station=round.gameObject.AddComponent<ChineseStation>();typeof(ChineseStation).GetMethod("Start",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).Invoke(station,null);
        foreach(var id in new[]{"SoupLadle","ServingTongs","Colander","LiddedPot"}){
            var prop = station.transform.Find(id);
            Require(prop && prop.GetComponent<Rigidbody>() && prop.GetComponent<Collider>() && prop.GetComponent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRGrabInteractable>(), id);
        }
        Act[] path={Act.CrackEgg,Act.BeatEgg,Act.PrepareRice,Act.PrepareVegetables,Act.HeatOn,Act.AddOil,Act.Evacuate,Act.ReportOutside,Act.EggIntoWok,Act.RiceIntoWok,Act.VegetablesIntoWok,Act.StirLeft,Act.StirRight,Act.StirLeft,Act.StirRight,Act.StirLeft,Act.Season,Act.HeatOff,Act.Plate,Act.Deliver};
        foreach(var action in path){
            if(action == Act.Evacuate){
                Require(!round.TryAction(Act.Evacuate), "warning required");
                Require(round.TryAction(Act.WarnOthers), "warn");
                round.CheckExit(Vector3.zero);
                Require(round.Step == 6, "indoor evacuation blocked");
                round.CheckExit(Vector3.back * 6);
                Require(round.Step == 7 && !round.CallFrom(Vector3.zero), "indoor call blocked");
                continue;
            }
            if(action == Act.ReportOutside){
                Require(round.CallFrom(Vector3.back * 6), "outdoor report");
                continue;
            }
            if(!round.TryAction(action))throw new Exception("Rejected "+action);
            if(round.Step==1 || round.Step==6 || round.Step==20)Capture(station,round.Step);
        }
        if(!round.Complete || round.Score!=100)throw new Exception("Completion mismatch");
        typeof(FriedRiceRound).GetMethod("OnEnable",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).Invoke(round,null);
        round.TryAction(Act.Deliver);round.TryAction(Act.Deliver);
        if(round.Score!=98 || round.Step!=0)throw new Exception("Duplicate penalty");
        var flags=System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance;
        for(int i=0;i<6;i++) Require(round.TryAction(path[i]),"checkpoint");
        Require(!round.TryAction(Act.SplashWater) && round.Mistakes==2,"fire penalty");
        Require(round.TryAction(Act.WarnOthers) && round.TryAction(Act.Evacuate) && round.TryAction(Act.ReportOutside),"checkpoint");
        ExpireIdle(round);Require(round.Hazard,"overheat");Require(!round.PutOutFire(),"extinguisher only works on the drill fire");
        Require(!round.TryAction(Act.EggIntoWok),"hot oil blocks egg");
        Require(round.TryAction(Act.HeatOff),"turn off heat");
        Require(!round.TryAction(Act.CoolOil),"cooldown gate");
        typeof(FriedRiceRound).GetField("coolUntil",flags).SetValue(round,Time.time-1);
        Require(round.TryAction(Act.CoolOil) && round.Step==8,"cooled oil recovery");
        for(int i=8;i<11;i++)Require(round.TryAction(path[i]),"ingredients");
        ExpireIdle(round);Require(round.Burnt && !round.TryAction(Act.Deliver),"burnt delivery blocked");
        Require(round.TryAction(Act.HeatOff),"burnt heat off");
        typeof(FriedRiceRound).GetField("coolUntil",flags).SetValue(round,Time.time-1);
        Require(round.TryAction(Act.DiscardBatch) && round.Step==2 && round.Refills==1 && round.Score<100,"discard and restart");
        for(int i=2;i<6;i++)Require(round.TryAction(path[i]),"reprepare");
        Require(round.Step==8 && !round.Fire,"no repeated drill");
        for(int i=8;i<path.Length;i++)Require(round.TryAction(path[i]),"recovered completion");
        typeof(FriedRiceRound).GetMethod("OnEnable",flags).Invoke(round,null);
        for(int i=0;i<6;i++) Require(round.TryAction(path[i]),"extinguisher route");
        Require(round.Fire && round.PutOutFire() && !round.Fire && round.Step==8,"extinguisher puts the fire out");
        for(int i=8;i<path.Length;i++) Require(round.TryAction(path[i]),"extinguisher completion");
        Require(round.Complete && round.Score==100,"extinguisher full score");
        Debug.Log("A2_A3_PASS conditional events, cooling gates, discarded batch, no repeated fire and completion.");
        Debug.Log("CHINESE_CHECK_PASS scene binding, station assembly, twenty-step completion, round reset and duplicate penalty.");
    }
}






