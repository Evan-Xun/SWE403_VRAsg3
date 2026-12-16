using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Readers;
namespace Kitchen.Training
{
    [DefaultExecutionOrder(-100)]
    public class KitchenHand : MonoBehaviour
    {
        XRNode node;
        XRDirectInteractor hand;
        Renderer visual;
        public static void Install(Transform trackingSpace){
            if(!trackingSpace || trackingSpace.root.GetComponentInChildren<XRBaseInputInteractor>(true))return;
            foreach(var side in new[]{XRNode.LeftHand,XRNode.RightHand}){
                var g=GameObject.CreatePrimitive(PrimitiveType.Sphere);
                g.name=side+" grip";g.SetActive(false);g.transform.SetParent(trackingSpace,false);
                g.transform.localScale=Vector3.one*.10f;g.GetComponent<SphereCollider>().isTrigger=true;
                var rb=g.AddComponent<Rigidbody>();rb.isKinematic=true;rb.useGravity=false;
                var h=g.AddComponent<KitchenHand>();h.node=side;h.visual=g.GetComponent<Renderer>();
                h.hand=g.AddComponent<XRDirectInteractor>();
                h.hand.selectInput.inputSourceMode=XRInputButtonReader.InputSourceMode.ManualValue;
                g.SetActive(true);
            }
        }
        void Update(){
            var d=InputDevices.GetDeviceAtXRNode(node);
            bool tracked=d.TryGetFeatureValue(CommonUsages.devicePosition,out var pos);
            visual.enabled=tracked;hand.enabled=tracked;
            if(!tracked)return;
            transform.localPosition=pos;
            if(d.TryGetFeatureValue(CommonUsages.deviceRotation,out var rotation))transform.localRotation=rotation;
            d.TryGetFeatureValue(CommonUsages.gripButton,out var grip);
            d.TryGetFeatureValue(CommonUsages.triggerButton,out var trigger);
            hand.selectInput.manualPerformed=grip||trigger;
        }
    }
}
