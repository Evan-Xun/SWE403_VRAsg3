using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Kitchen.Training
{
    public sealed partial class BakingTraining
    {
        [SerializeField] private Transform outlet, plugBoot, motorExit, powerFrame;
        [SerializeField] private XRGrabInteractable plug;
        [SerializeField] private GameObject pilot, flash;
        private AudioClip crackle;
        private bool plugged, pulling, loose;
        private Vector3 pullStart;
        private float flashAge, seating, stillTime;
        private Pose insertionStart;
        [SerializeField] private MeshFilter powerLead;

        private void SetupPower()
        {
            // Clone the saved resting lead before moving it. Each ring is centred on
            // one simulated point, so the first frame starts in the authored pose.
            cable = Instantiate(powerLead.sharedMesh);
            cable.MarkDynamic();
            powerLead.sharedMesh = cable;
            var vertices = cable.vertices;
            for (int i = 0; i <= Links; i++)
            {
                var centre = Vector3.zero;
                for (int j = 0; j < Sides; j++) centre += vertices[i * Sides + j];
                cord[i] = previous[i] = centre / Sides;
            }
            stillTime = 2f;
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
