using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Kitchen.Training
{
    public sealed partial class BakingTraining
    {
        private sealed class ApplianceControl
        {
            public Transform face, pointer;
            public XRSimpleInteractable input;
            public Renderer lamp;
            public float pressed = -1f, angle;
            public int state = -1;
        }

        private readonly List<ApplianceControl> controls = new();
        private readonly List<Mesh> bezels = new();
        private AudioClip click;
        private MaterialPropertyBlock lampTint;

        // Rounded rectangles in panel coordinates, front face towards -Z.
        private Transform Bevel(Transform frame, string label, Vector3 at, float w, float h, float depth, Color color)
        {
            var part = Visual(frame,label,PrimitiveType.Cube,at,Vector3.one,color);
            const int count = 24;
            var vertices = new List<Vector3>();
            var indices = new List<int>();
            float radius = Mathf.Min(.012f,h*.36f);
            for(int ring=0; ring<3; ring++)
            {
                float bevel = ring==2 ? Mathf.Min(.0025f,depth*.35f) : 0;
                for(int i=0;i<count;i++)
                {
                    int side=i/6;
                    float a=(side+(i%6)/5f)*Mathf.PI*.5f;
                    float x=(side==0 || side==3 ? 1 : -1)*(w*.5f-radius);
                    float y=(side<2 ? 1 : -1)*(h*.5f-radius);
                    vertices.Add(new Vector3(x+Mathf.Cos(a)*(radius-bevel), y+Mathf.Sin(a)*(radius-bevel),
                        ring==0 ? depth*.5f : -depth*.5f+(ring==1 ? Mathf.Min(.0025f,depth*.35f) : 0)));
                    if (ring==0) continue;
                    int j=ring*count+i, k=ring*count+(i+1)%count;
                    indices.AddRange(new[]{j-count,j,k,k,k-count,j-count});
                }
            }
            for(int i=1;i<count-1;i++)
                indices.AddRange(new[]{2*count,2*count+i+1,2*count+i});
            var mesh=new Mesh { name=label };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(indices,0);
            mesh.RecalculateNormals();
            part.GetComponent<MeshFilter>().sharedMesh=mesh;
            bezels.Add(mesh);
            return part.transform;
        }

        private void SetupControls()
        {
            lampTint=new MaterialPropertyBlock();
            var metal=new Color(.51f,.56f,.61f);
            var dark=new Color(.057f,.08f,.10f);
            foreach (var display in new[]{mixerDisplay,ovenDisplay})
            {
                bool mixer=display==mixerDisplay;
                var panel=display.transform.parent;
                if (mixer) panel.localRotation=Quaternion.Euler(19f,0,0);
                panel.Find("Control housing").GetComponent<Renderer>().enabled=false;
                Bevel(panel,"Brushed surround",Vector3.zero,mixer ? .31f:.245f,mixer ? .16f:.31f,.05f,metal);
                Bevel(panel,"Inset fascia",new Vector3(0,0,-.025f),mixer ? .301f:.236f,mixer ? .151f:.301f,.006f,dark);
                Bevel(panel,"Readout glass",new Vector3(0,display.transform.localPosition.y,-.03f),
                    mixer ? .268f:.21f,mixer ? .042f:.065f,.005f,new Color(.012f,.035f,.044f));
                display.color=new Color(.53f,1f,.9f);
            }
            foreach(var item in new[]{mixerStart,mixerStop,ovenStart,ovenStop,ovenTemp,ovenTime})
            {
                var frame=item.transform;
                var old=frame.Find("Button surface");
                var label=frame.Find("Button label");
                old.GetComponent<Renderer>().enabled=false;
                bool dial=item==ovenTemp || item==ovenTime;
                bool start=item==mixerStart || item==ovenStart;
                float width=old.localScale.x;
                var control=new ApplianceControl { input=item };
                controls.Add(control);
                label.GetComponent<TextMesh>().color=Color.white;
                var moving=new GameObject("Spring carrier").transform;
                moving.SetParent(frame,false);
                control.face=moving;
                if (!dial)
                {
                    var hit=old.GetComponent<BoxCollider>();
                    hit.center=Vector3.back*.39f;
                    hit.size=new Vector3(1,1,1.23f);
                }
                if (dial)
                {
                    Transform Disc(Transform parent,string name,float z,float diameter,float length,Color color)
                    {
                        var disc=Visual(parent,name,PrimitiveType.Cylinder,new Vector3(0,0,z),
                            new Vector3(diameter,length*.5f,diameter),color).transform;
                        disc.localRotation=Quaternion.Euler(90f,0,0);
                        return disc;
                    }
                    moving.localPosition=Vector3.up*.009f;
                    control.lamp=Disc(moving,"Dial ring",-.004f,.058f,.01f,metal).GetComponent<Renderer>();
                    Disc(moving,"Aluminium knob",-.014f,.048f,.02f,metal);
                    Disc(moving,"Grip inset",-.024f,.041f,.003f,dark);
                    control.pointer=Visual(moving,"Index",PrimitiveType.Cube,new Vector3(0,.014f,-.027f),
                        new Vector3(.0035f,.014f,.003f),new Color(1,.68f,.15f)).transform;
                    label.localPosition=new Vector3(0,-.029f,-.006f);
                    int ticks=item==ovenTemp ? 6 : 5;
                    for(int i=0;i<ticks;i++)
                    {
                        var turn=Quaternion.Euler(0,0,DialAngle(i,ticks));
                        Visual(frame,"Detent",PrimitiveType.Cube,new Vector3(0,.009f,-.001f)+turn*Vector3.up*.034f,
                            new Vector3(.002f,.005f,.003f),metal).transform.localRotation=turn;
                    }
                    control.angle=DialAngle(0,ticks);
                    moving.localRotation=Quaternion.Euler(0,0,control.angle);
                    var hit=old.GetComponent<BoxCollider>();
                    hit.center=new Vector3(0,.04f,-.55f);
                    hit.size=new Vector3(1,1.22f,1.85f);
                }
                else
                {
                    Bevel(frame,"Switch bezel",Vector3.zero,width,.055f,.011f,metal);
                    Bevel(moving,"Key",Vector3.back*.011f,width-.009f,.046f,.018f,
                        start ? new Color(.018f,.32f,.21f) : new Color(.60f,.058f,.038f));
                    label.SetParent(moving,false);
                    label.localPosition=new Vector3(.006f,0,-.021f);
                    control.lamp=Visual(moving,"Pilot light",PrimitiveType.Sphere,
                        new Vector3(-width*.33f,0,-.020f),new Vector3(.009f,.009f,.004f),dark).GetComponent<Renderer>();
                }
            }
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
