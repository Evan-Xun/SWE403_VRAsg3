using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Kitchen.Training
{
    public sealed partial class BakingTraining
    {
        private Transform outlet, plugBoot, motorExit, powerFrame;
        private XRGrabInteractable plug;
        private GameObject pilot, flash;
        private AudioClip crackle;
        private bool plugged, pulling, loose;
        private Vector3 pullStart;
        private float flashAge, seating, stillTime;
        private Pose insertionStart;
        private static readonly Color Rubber = new Color(.057f,.065f,.074f);
        private static readonly Color Graphite = new Color(.14f,.15f,.16f);
        private static readonly Color Brass = new Color(.91f,.7f,.32f);

        private void SetupPower()
        {
            powerFrame=bowlSeat.parent.parent;
            // The tile face is at local z = .495. Plug pins point into the wall along +Z.
            outlet=Child(powerFrame,"Mixer outlet",new Vector3(1.19f,1.265f,.464f));
            var cream=new Color(.96f,.94f,.88f);
            Bevel(outlet,"Wall gasket",Vector3.forward*.024f,.169f,.165f,.014f,Graphite);
            Bevel(outlet,"Porcelain faceplate",Vector3.forward*.012f,.166f,.162f,.025f,cream);
            Bevel(outlet,"Socket recess",Vector3.back*.001f,.105f,.098f,.004f,new Color(.78f,.77f,.73f));
            foreach(float sign in new[]{ -1f,1f })
            {
                var head=Visual(outlet,"Steel screw",PrimitiveType.Cylinder,new Vector3(.068f*sign,0,-.001f),
                    new Vector3(.009f,.0014f,.009f),Color.gray);
                head.transform.localRotation=Quaternion.Euler(90,0,0);
                Visual(outlet,"Screw slot",PrimitiveType.Cube,new Vector3(.068f*sign,0,-.0026f),
                    new Vector3(.006f,.0012f,.0008f),Rubber).transform.localRotation=Quaternion.Euler(0,0,sign*25);
            }
            Visual(outlet,"Power lens",PrimitiveType.Cube,new Vector3(0,.064f,-.002f),new Vector3(.04f,.012f,.004f),Graphite);
            pilot=Visual(outlet,"Connected",PrimitiveType.Cube,new Vector3(0,.064f,-.005f),new Vector3(.036f,.008f,.003f),new Color(.14f,1,.49f));
            pilot.SetActive(false);

            var body=Child(powerFrame,"BA_Mixer plug",new Vector3(1.205f,.968f,-.268f));
            body.localRotation=Quaternion.Euler(0,14,-90);
            body.gameObject.SetActive(false);
            Bevel(body,"Moulded plug",Vector3.zero,.102f,.095f,.051f,Rubber);
            Bevel(body,"Raised grip",Vector3.back*.026f,.088f,.075f,.019f,Graphite);
            Bevel(body,"Housing seam",Vector3.forward*.018f,.104f,.096f,.003f,Graphite);
            for(int i=0;i<5;i++)
                Visual(body,"Grip flute",PrimitiveType.Cube,new Vector3(0,.009f*(i-2),-.036f),
                    new Vector3(.054f,.003f,.003f),Rubber);
            for(int i=-1;i<=1;i++)
            {
                bool earth=i==0;
                var centre=new Vector3(i*.025f,earth ? .022f : -.014f,0);
                Vector3 size=earth ? new Vector3(.009f,.017f,.039f) : new Vector3(.014f,.008f,.031f);
                Visual(outlet,"Shutter",PrimitiveType.Cube,centre+Vector3.back*.003f,
                    new Vector3(size.x+.004f,size.y+.004f,.003f),Rubber);
                Visual(body,"Brass pin",PrimitiveType.Cube,centre+Vector3.forward*(.025f+size.z*.5f),size,Brass);
                if(!earth) Visual(body,"Insulating sleeve",PrimitiveType.Cube,centre+Vector3.forward*.033f,
                    new Vector3(.015f,.009f,.016f),Graphite);
            }
            for(int i=0;i<7;i++)
            {
                float width=.031f-i*.0025f;
                Visual(body,"Flex collar",PrimitiveType.Cylinder,Vector3.down*(.049f+i*.006f),
                    new Vector3(width,.0037f,width),i%2==0 ? Graphite : Rubber);
            }
            plugBoot=Child(body,"Lead outlet",Vector3.down*.087f);
            motorExit=Child(bowlSeat.parent,"Motor grommet",new Vector3(.098f,.064f,.144f));
            Visual(motorExit,"Insulated cable exit",PrimitiveType.Cylinder,Vector3.left*.034f,
                new Vector3(.021f,.04f,.021f),Rubber).transform.localRotation=Quaternion.Euler(0,0,90);
            plug=Tool(body.gameObject,Vector3.back*.008f,new Vector3(.109f,.115f,.075f),Vector3.back*.058f);
            PinTool(plug);
            body.gameObject.SetActive(true);
            BuildCord();

            flash=Child(outlet,"Electrical warning",Vector3.back*.036f).gameObject;
            for(int i=0;i<9;i++)
            {
                Quaternion angle=Quaternion.Euler(0,0,i*40);
                Visual(flash.transform,"Warning ray",PrimitiveType.Cube,angle*Vector3.up*.098f,
                    new Vector3(.005f,.05f,.005f),i%2==0 ? Color.white : new Color(1,.63f,.1f)).transform.localRotation=angle;
            }
            flash.SetActive(false);
            crackle=AudioClip.Create("Electrical warning",4100,1,24000,false);
            var data=new float[4100];
            var random=new System.Random(9);
            for(int i=0;i<data.Length;i++)
                data[i]=((float)random.NextDouble()-.5f)*Mathf.Exp(-(i%1370)*.005f);
            crackle.SetData(data,0);
        }

        private void WetAttempt(int hand)
        {
            if(stage!=BakingStage.Connect || !IsWetHand(hand)) return;
            wetPlugHand=hand;
            if(plug.isSelected) Release(plug);
            loose=false;
            Home(plug);
            flashAge=.36f;
            score.Record("Connect","wet-plug",TrainingScoreItem.Habits,"Wet hands at the mixer outlet.");
            Transition(BakingStage.WetQuiz);
            if(feedbackAudio) feedbackAudio.PlayOneShot(crackle);
            var device=InputDevices.GetDeviceAtXRNode(hand==0 ? XRNode.LeftHand : XRNode.RightHand);
            if(device.TryGetHapticCapabilities(out var caps) && caps.supportsImpulse)
                device.SendHapticImpulse(0,.45f,.18f);
        }

        private void SeatPlug()
        {
            var finish=outlet.TransformPoint(0,0,-.030f);
            if(seating<=0) { plug.transform.SetPositionAndRotation(finish,outlet.rotation); return; }
            seating=Mathf.Max(0,seating-Time.deltaTime);
            float t=1f-seating/.19f;
            var front=finish-outlet.forward*.056f;
            var position=t<.64f ? Vector3.Lerp(insertionStart.position,front,t/.64f) :
                Vector3.Lerp(front,finish,(t-.64f)/.36f);
            plug.transform.SetPositionAndRotation(position,Quaternion.Slerp(insertionStart.rotation,outlet.rotation,t/.64f));
        }

        private void UpdatePower()
        {
            if(flashAge>0)
            {
                flashAge=Mathf.Max(0,flashAge-Time.deltaTime);
                flash.SetActive(flashAge>.24f || (flashAge>.06f && flashAge<.17f));
            }
            if(!plug.isSelected)
            {
                if(loose || pulling)
                {
                    if(plugged) SeatPlug(); else Home(plug);
                    loose=pulling=false;
                }
                return;
            }
            var grip=plug.firstInteractorSelecting;
            var p=plug.transform;
            if(plugged)
            {
                if(stage!=BakingStage.Unplug || IsMixerRunning) return;
                Vector3 hand=outlet.InverseTransformPoint(grip.transform.position);
                if(!pulling) { pulling=true; pullStart=hand; }
                float back=Mathf.Max(0,pullStart.z-hand.z);
                p.position=outlet.TransformPoint(0,0,-.03f-Mathf.Min(.05f,back));
                if(back<.055f) return;
                plugged=pulling=false;
                pilot.SetActive(false);
                Release(plug);
                plug.trackPosition=plug.trackRotation=true;
                Home(plug);
                c2=true;
                Transition(BakingStage.MixerStopped);
                return;
            }
            if(stage!=BakingStage.Connect) return;
            loose=true;
            if((p.position-motorExit.position).sqrMagnitude>1.35f*1.35f)
            {
                Release(plug);
                Home(plug);
                Notice("The cord has reached its limit. Move closer to the mixer.");
                return;
            }
            // Aim the body approximately at the socket. Pin alignment is assisted for VR.
            var tip=outlet.InverseTransformPoint(p.TransformPoint(0,0,.05f));
            if(Mathf.Abs(tip.x)>.146f || Mathf.Abs(tip.y)>.146f || tip.z<-.22f || tip.z>.075f) return;
            if(Vector3.Dot(p.forward,outlet.forward)<.32f)
            { Notice("Point the brass pins toward the outlet."); return; }
            int side=Side(grip);
            if(side<0) return;
            if(IsWetHand(side)) { WetAttempt(side); return; }
            insertionStart=new Pose(p.position,p.rotation);
            seating=.19f;
            Release(plug);
            plug.trackPosition=plug.trackRotation=false;
            powerPassed=true;
            plugged=true;
            loose=false;
            PinTool(plug);
            pilot.SetActive(true);
            if(feedbackAudio) feedbackAudio.PlayOneShot(click);
            var controller=InputDevices.GetDeviceAtXRNode(side==0?XRNode.LeftHand:XRNode.RightHand);
            if(controller.TryGetHapticCapabilities(out var caps) && caps.supportsImpulse)
                controller.SendHapticImpulse(0,.24f,.08f);
            Transition(BakingStage.MixReady);
        }

        // A short inextensible lead with pinned ends. All particles live in
        // counter coordinates, so relocating the entire kitchen keeps the sag.
        private const int Links=28, Sides=8;
        private readonly Vector3[] cord=new Vector3[Links+1], previous=new Vector3[Links+1];
        private readonly Vector3[] tube=new Vector3[(Links+1)*Sides], normals=new Vector3[(Links+1)*Sides];
        private Mesh cable;

        private void BuildCord()
        {
            var line=Child(powerFrame,"Flexible rubber power lead",Vector3.zero);
            cable=new Mesh { name="Mixer cord" };
            cable.MarkDynamic();
            line.gameObject.AddComponent<MeshFilter>().sharedMesh=cable;
            var display=line.gameObject.AddComponent<MeshRenderer>();
            display.sharedMaterial=rawCookie;
            var tint=new MaterialPropertyBlock();
            tint.SetColor("_BaseColor",Rubber);
            tint.SetColor("_Color",Rubber);
            display.SetPropertyBlock(tint);
            var triangles=new int[Links*Sides*6];
            for(int i=0,k=0;i<Links;i++)
                for(int j=0;j<Sides;j++)
                {
                    int a=i*Sides+j,b=i*Sides+(j+1)%Sides;
                    triangles[k++]=a; triangles[k++]=b; triangles[k++]=a+Sides;
                    triangles[k++]=b; triangles[k++]=b+Sides; triangles[k++]=a+Sides;
                }
            var start=powerFrame.InverseTransformPoint(motorExit.position);
            var end=powerFrame.InverseTransformPoint(plugBoot.position);
            for(int i=0;i<=Links;i++)
            {
                float u=(float)i/Links;
                cord[i]=previous[i]=Vector3.Lerp(start,end,u)+Vector3.right*(.27f*Mathf.Sin(u*Mathf.PI));
            }
            DrawCord();
            cable.triangles=triangles;
        }

        private void DrawCord()
        {
            var start=powerFrame.InverseTransformPoint(motorExit.position);
            var end=powerFrame.InverseTransformPoint(plugBoot.position);
            if(!plug.isSelected && (end-cord[Links]).sqrMagnitude<.0000001f)
            {
                stillTime+=Time.deltaTime;
                if(stillTime>1.5f) return;
            }
            else stillTime=0;
            var exit=powerFrame.InverseTransformDirection(-plugBoot.up);
            float length=Mathf.Max(.91f,(start-end).magnitude+.03f)/Links;
            float dt=Mathf.Min(.025f,Time.deltaTime);
            for(int i=1;i<Links;i++)
            {
                Vector3 v=Vector3.ClampMagnitude(cord[i]-previous[i],.025f);
                previous[i]=cord[i];
                cord[i]+=v*.93f+Vector3.down*(9.81f*dt*dt);
            }
            cord[0]=start;
            cord[Links]=end;
            for(int pass=0;pass<9;pass++)
            {
                cord[1]=start+Vector3.right*length;
                cord[Links-1]=end+exit*length;
                for(int i=1;i<Links-1;i++)
                {
                    var edge=cord[i+1]-cord[i];
                    Vector3 correction=edge-edge.normalized*length;
                    if(i>1) cord[i]+=correction*(i==Links-2 ? 1f : .5f);
                    if(i<Links-2) cord[i+1]-=correction*(i==1 ? 1f : .5f);
                }
                for(int i=2;i<Links-1;i++)
                {
                    var point=cord[i];
                    point.z=Mathf.Min(.48f,point.z);
                    if(point.z>-.555f && point.x<1.684f) point.y=Mathf.Max(.919f,point.y);
                    if(point.z>-.43f && point.z<.159f) point.x=Mathf.Max(.936f,point.x);
                    cord[i]=point;
                }
            }
            Vector3 axis=Vector3.up;
            for(int i=0;i<=Links;i++)
            {
                var tangent=(cord[Mathf.Min(i+1,Links)]-cord[Mathf.Max(0,i-1)]).normalized;
                if(tangent.sqrMagnitude<.1f) tangent=Vector3.right;
                if(Mathf.Abs(Vector3.Dot(axis,tangent))>.997f)
                    axis=Mathf.Abs(tangent.x)<.8f ? Vector3.right : Vector3.forward;
                var across=Vector3.Cross(tangent,axis).normalized;
                axis=Vector3.Cross(across,tangent);
                for(int j=0;j<Sides;j++)
                {
                    float angle=j*(2*Mathf.PI/Sides);
                    int k=i*Sides+j;
                    normals[k]=axis*Mathf.Cos(angle)+across*Mathf.Sin(angle);
                    tube[k]=cord[i]+normals[k]*.0053f;
                }
            }
            cable.vertices=tube;
            cable.normals=normals;
            cable.RecalculateBounds();
        }
    }
}

