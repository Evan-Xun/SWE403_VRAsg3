using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Kitchen.Training
{
    public sealed class PracticeBowl : MonoBehaviour
    {
        Vector3 home;
        Quaternion rotation;
        Rigidbody body;
        XRGrabInteractable grab;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Install(){SceneManager.sceneLoaded-=OnLoaded;SceneManager.sceneLoaded+=OnLoaded;}
        static void OnLoaded(Scene scene,LoadSceneMode mode){
            if(scene.name!="Restaurant")return;
            var camera=Camera.main;if(camera)KitchenHand.Install(camera.transform.parent);
            var point=GameObject.Find("Optional Shared Practice Point");
            if(!point || point.GetComponentInChildren<PracticeBowl>())return;
            var table=GameObject.CreatePrimitive(PrimitiveType.Cube);
            table.name="Practice pedestal";table.transform.SetParent(point.transform,false);
            table.transform.localPosition=Vector3.up*.43f;table.transform.localScale=new Vector3(.65f,.86f,.55f);
            var bowl=GameObject.CreatePrimitive(PrimitiveType.Cylinder);bowl.name="Practice bowl";
            bowl.transform.SetParent(point.transform,false);bowl.transform.localPosition=Vector3.up*.94f;
            bowl.transform.localScale=new Vector3(.21f,.065f,.21f);
            bowl.AddComponent<Rigidbody>();bowl.AddComponent<XRGrabInteractable>();bowl.AddComponent<PracticeBowl>();
        }
        void Start(){body=GetComponent<Rigidbody>();grab=GetComponent<XRGrabInteractable>();home=body.position;rotation=body.rotation;}
        void FixedUpdate(){
            if(grab.isSelected || (body.position.y>home.y-.45f && Vector3.Distance(body.position,home)<2f))return;
            body.position=home;body.rotation=rotation;body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;
        }
    }
}

