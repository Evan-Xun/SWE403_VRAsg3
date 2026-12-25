using UnityEngine;
using UnityEngine.UI;

namespace Kitchen.Training
{
    internal sealed class PlazaSessionPanel : MonoBehaviour
    {
        private PlazaLevelRouter router;
        private Camera view;
        private PlazaLocomotion player;
        private bool placed, recenterHeld;
        private float trackedTime, waitingTime;
        private RectTransform welcome, toolbar, dialog;
        private Text title, message;
        private Button gasButton;
        private bool pendingDrill;
        private Button continueButton, pauseButton, exitButton, cancelButton, confirmButton;

        internal void Initialize(PlazaLevelRouter levelRouter, Camera camera)
        {
            router = levelRouter;
            view = camera;
            player = view.GetComponentInParent<PlazaLocomotion>();
            BuildWelcome();
            BuildToolbar();
            BuildDialog();
            gameObject.AddComponent<KitchenBoard>().Setup(router, view, toolbar);
            if (KitchenBoard.IsHeadset(view))
            {
                KitchenBoard.ApplyOverlay(dialog);
                KitchenBoard.ApplyOverlay(welcome);
            }
            router.ScreenChanged += Refresh;
            router.ActiveLevelChanged += OnLevelChanged;
            Refresh(router.Screen);
        }

        private void OnDestroy()
        {
            if (!router) return;
            router.ScreenChanged -= Refresh;
            router.ActiveLevelChanged -= OnLevelChanged;
        }

        private void OnLevelChanged(int _) => Refresh(router.Screen);

        private void LateUpdate()
        {
            if (!view) return;
            if (welcome.gameObject.activeSelf) UpdateWelcome();
            if (dialog.gameObject.activeSelf) WarmTrainingUi.Place(dialog, view.transform, new Vector3(0, .015f, 1.25f), .00128f);
        }

        // Compute the world-space card from its viewport bounds so the XR ray stays interactive
        // and the toolbar's outer corner stays fixed as the view size changes.
        private void PlaceInViewport(RectTransform card, Vector2 anchor, Vector2 corner, Vector2 limits, float distance)
        {
            Vector3 lowerLeft = view.ViewportToWorldPoint(new Vector3(0, 0, distance));
            Vector3 upperRight = view.ViewportToWorldPoint(new Vector3(1, 1, distance));
            Vector3 diagonal = view.transform.InverseTransformVector(upperRight - lowerLeft);
            Vector2 size = card.sizeDelta;
            float scale = Mathf.Min(diagonal.x * limits.x / size.x, diagonal.y * limits.y / size.y);
            Vector3 anchorPoint = view.ViewportToWorldPoint(new Vector3(anchor.x, anchor.y, distance));
            var offset = new Vector3(corner.x * size.x, corner.y * size.y, 0) * scale;
            card.SetPositionAndRotation(anchorPoint - view.transform.TransformVector(offset), view.transform.rotation);
            card.localScale = Vector3.one * scale;
        }

        private void UpdateWelcome()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            var hmd = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.Head);
            waitingTime += Time.unscaledDeltaTime;
            bool tracking = hmd.TryGetFeatureValue(UnityEngine.XR.CommonUsages.isTracked, out bool tracked) && tracked;
            trackedTime = tracking ? trackedTime + Time.unscaledDeltaTime : 0f;
            // Keep Start accessible even if the runtime doesn't publish isTracked.
            if (trackedTime < .2f && waitingTime < 1.5f) return;
            bool recenter = Primary(UnityEngine.XR.XRNode.RightHand) || Primary(UnityEngine.XR.XRNode.LeftHand);
            bool pressed = recenter && !recenterHeld;
            recenterHeld = recenter;
            if (placed && !pressed) return;
            player.CalibrateHeight();
            Vector3 facing = Vector3.ProjectOnPlane(view.transform.forward, Vector3.up);
            if (facing.sqrMagnitude < .01f) facing = player.transform.forward;
            welcome.SetPositionAndRotation(view.transform.position + facing.normalized * 1.55f - Vector3.up * .08f,
                Quaternion.LookRotation(facing, Vector3.up));
            welcome.localScale = Vector3.one * .00165f;
#else
            if (placed) return;
            PlaceInViewport(welcome, new Vector2(.5f, .5f), Vector2.zero, new Vector2(.58f, .62f), 1.45f);
#endif
            placed = true;
            Debug.Log("[KitchenXR] Welcome panel anchored.");
        }

        private static bool Primary(UnityEngine.XR.XRNode hand) =>
            UnityEngine.XR.InputDevices.GetDeviceAtXRNode(hand)
                .TryGetFeatureValue(UnityEngine.XR.CommonUsages.primaryButton, out bool down) && down;

        private bool pendingRetry;
        private Button retry;
        private KitchenArt dialogArt;

        private void BuildWelcome()
        {
            welcome=WarmTrainingUi.Canvas(transform,view,"Welcome panel",new Vector2(856,460),31);
            WarmTrainingUi.Frame(welcome,WarmTrainingUi.Paper);
            WarmTrainingUi.Shape(welcome,"Apricot sky",new Vector2(0,128),new Vector2(806,155),WarmTrainingUi.OrangeWash);
            KitchenArt.Put(welcome,Pic.Chef,0,127,159);
            KitchenArt.Put(welcome,Pic.Rice,-211,126,109);
            KitchenArt.Put(welcome,Pic.Cookie,211,126,100);
            KitchenArt.Put(welcome,Pic.Salad,330,119,87);
            KitchenArt.Put(welcome,Pic.Mitt,-330,119,92);
            foreach(int side in new[]{-1,1})
            {
                KitchenArt.Put(welcome,Pic.Star,side*113,161,48);
                KitchenArt.Put(welcome,Pic.Star,side*142,104,25);
            }
            WarmTrainingUi.Label(welcome,"Title",new Vector2(0,12),new Vector2(792,78),57,"VR Culinary Academy",true);
            WarmTrainingUi.Label(welcome,"Invitation",new Vector2(0,-46),new Vector2(782,57),29,
                "Pick a kitchen. Cook a dish. Earn your badges!");
            WarmTrainingUi.Button(welcome,"Start",new Vector2(0,-117),new Vector2(332,79),()=>
            {
                player.CalibrateHeight();
                router.StartExploring();
                Debug.Log("[KitchenXR] Start selected. Movement enabled.");
            },true,39);
            WarmTrainingUi.Label(welcome,"Controls",new Vector2(0,-188),new Vector2(784,48),23,
                "Grip to pick up     /     Trigger to choose     /     B or Y to pause");
        }

        private void BuildToolbar()
        {
            toolbar=WarmTrainingUi.Canvas(transform,view,"Kitchen menu",new Vector2(214,70),24);
            WarmTrainingUi.Button(toolbar,"Pause",new Vector2(0,0),new Vector2(176,57),router.Pause,false,25);
            KitchenArt.Put(toolbar,Pic.Pause,-61,0,36);
        }

        private void BuildDialog()
        {
            dialog=WarmTrainingUi.Canvas(transform,view,"Kitchen dialog",new Vector2(730,410),30);
            WarmTrainingUi.Frame(dialog,WarmTrainingUi.Paper);
            WarmTrainingUi.Shape(dialog,"Banner",new Vector2(0,125),new Vector2(680,107),WarmTrainingUi.Sage);
            dialogArt=KitchenArt.Put(dialog,Pic.Chef,-268,124,102);
            title=WarmTrainingUi.Label(dialog,"Title",new Vector2(40,126),new Vector2(544,88),40,bold:true);
            message=WarmTrainingUi.Label(dialog,"Message",new Vector2(0,26),new Vector2(653,78),27);
            Button Option(string label,float x,float y,int w,System.Action onClick,bool main=false) =>
                WarmTrainingUi.Button(dialog,label,new Vector2(x,y),new Vector2(w,68),onClick,main,25);
            continueButton=Option("Keep cooking",-218,-130,205,router.Resume,true);
            pauseButton=Option("Stay here",0,-130,205,router.Pause);
            exitButton=Option("Leave",218,-130,205,router.RequestExit);
            gasButton=Option("Gas safety practice",0,-46,313,RequestDrill);
            retry=Option("Start over",0,-130,205,()=>{pendingRetry=true;Refresh(router.Screen);});
            cancelButton=Option("Go back",-129,-122,239,Cancel,true);
            confirmButton=Option("Leave",129,-122,239,Confirm);
        }

        private void RequestDrill(){pendingDrill=true;Refresh(router.Screen);}
        private void Cancel()
        {
            if(!pendingRetry && !pendingDrill){router.CancelExit();return;}
            pendingRetry=pendingDrill=false;
            Refresh(router.Screen);
        }
        private void Confirm()
        {
            if(pendingRetry){pendingRetry=false;router.Resume();router.RetryCurrent();return;}
            if(pendingDrill){pendingDrill=false;router.StartWesternGasDrill();return;}
            router.ReturnToPlaza();
        }
        private void Refresh(PlazaScreen screen)
        {
            bool doorway=screen==PlazaScreen.Doorway;
            if(screen!=PlazaScreen.Paused) pendingRetry=pendingDrill=false;
            bool confirm=screen==PlazaScreen.ConfirmExit || pendingDrill || pendingRetry;
            bool paused=screen==PlazaScreen.Paused && !confirm;
            bool offer=paused && router.ActiveLevelId==2 && !router.IsWesternGasDrill;
            welcome.gameObject.SetActive(screen==PlazaScreen.Welcome);
            toolbar.gameObject.SetActive(screen==PlazaScreen.Exploring && router.ActiveLevelId!=0);
            dialog.gameObject.SetActive(doorway||paused||confirm);
            gasButton.gameObject.SetActive(offer);
            retry.gameObject.SetActive(paused);
            continueButton.gameObject.SetActive(doorway||paused);
            pauseButton.gameObject.SetActive(doorway);
            exitButton.gameObject.SetActive(doorway||paused);
            cancelButton.gameObject.SetActive(confirm);
            confirmButton.gameObject.SetActive(confirm);
            dialogArt.Icon=confirm?Pic.Warning:Pic.Chef;
            title.text=pendingRetry?"Start over?":pendingDrill?"Try the gas drill?":confirm?"Leave this kitchen?":
                doorway?"Come back, chef!":"Time for a break";
            message.text=confirm?"You will lose this round's progress and score.":
                doorway?"Go back to your dish or take a break.":"Your dish is waiting for you.";
            continueButton.GetComponentInChildren<Text>(true).text=doorway?"Go back":"Continue";
            confirmButton.GetComponentInChildren<Text>(true).text=pendingRetry?"Start over":pendingDrill?"Start drill":"Go to plaza";
            LateUpdate();
        }
    }
}
