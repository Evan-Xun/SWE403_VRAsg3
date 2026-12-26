using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Kitchen.Training
{
    public sealed partial class BakingTraining
    {
        [System.Serializable]
        private sealed class ApplianceControl
        {
            public Transform face, pointer;
            public XRSimpleInteractable input;
            public Renderer lamp;
            [System.NonSerialized] public float pressed = -1f, angle;
            [System.NonSerialized] public int state = -1;
        }

        [SerializeField] private List<ApplianceControl> controls = new();
        private AudioClip click;
        private MaterialPropertyBlock lampTint;

        private void SetupControls()
        {
            lampTint = new MaterialPropertyBlock();
            foreach (var key in controls)
                if (key.pointer) key.angle = DialAngle(0, key.input == ovenTemp ? 6 : 5);
            click=AudioClip.Create("Mechanical key",1200,1,24000,false);
            var data=new float[1200];
            var noise=new System.Random(319);
            for(int i=0;i<data.Length;i++)
            {
                float t=i/24000f;
                data[i]=(.35f*(float)(noise.NextDouble()-.5)+.22f*Mathf.Sin(t*4100f))*Mathf.Exp(-t*137f);
            }
            click.SetData(data,0);
        }

        private static float DialAngle(int step,int count) => 115f-230f*step/(count-1);
        private void Actuate(XRSimpleInteractable input,SelectEnterEventArgs args)
        {
            var key=controls.Find(c=>c.input==input);
            key.pressed=Time.unscaledTime;
            if (feedbackAudio) feedbackAudio.PlayOneShot(click,.85f);
            var source=args.interactorObject;
            if (source==null) return;
            for (int i=0;i<hands.Length;i++)
            {
                if (!hands[i] || !source.transform.IsChildOf(hands[i].transform.parent)) continue;
                var device=InputDevices.GetDeviceAtXRNode(i==0 ? XRNode.LeftHand : XRNode.RightHand);
                if (device.TryGetHapticCapabilities(out var caps) && caps.supportsImpulse)
                    device.SendHapticImpulse(0,.22f,.038f);
                break;
            }
        }

        private void UpdateControls()
        {
            foreach(var key in controls)
            {
                float age=Time.unscaledTime-key.pressed;
                float travel=Mathf.SmoothStep(0f,1f,Mathf.Min(age/.048f,(.19f-age)/.14f));
                var input=key.input;
                bool dial=key.pointer;
                if (dial)
                {
                    float target=input==ovenTemp ? DialAngle((temperature-150)/10,6) : DialAngle((minutes-8)/2,5);
                    key.angle=Mathf.MoveTowards(key.angle,target,Time.unscaledDeltaTime*820f);
                    key.face.localRotation=Quaternion.Euler(0,0,key.angle);
                }
                key.face.localPosition=new Vector3(0,dial ? .009f:0,travel*(dial ? .003f:.0075f));
                bool running=input==mixerStart ? IsMixerRunning : input==ovenStart && (heating || heatLight.activeSelf);
                int state=input.isHovered || age<.18f ? 2 : running ? 1 : 0;
                if (key.state==state) continue;
                key.state=state;
                var tint=state==2 ? new Color(1,.75f,.18f) : state==1 ? new Color(.35f,1,.53f) :
                    dial ? new Color(.24f,.28f,.31f) : new Color(.04f,.06f,.07f);
                lampTint.SetColor("_BaseColor",tint);
                lampTint.SetColor("_Color",tint);
                key.lamp.SetPropertyBlock(lampTint);
            }
        }
    }
}
