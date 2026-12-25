using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.UI;

namespace Kitchen.Training
{
    [DefaultExecutionOrder(150)]
    internal sealed class KitchenBoard : MonoBehaviour
    {
        private PlazaLevelRouter router;
        private Camera view;
        private RectTransform menu, steps;
        private Transform rig;
        private bool pauseHeld;
        private const float Distance = 1.18f, Scale = .00106f, Height = .335f;
        private readonly Collider[] nearby = new Collider[24];
        private static Material overlay;
        internal static Material Foreground => overlay;
        internal static bool IsHeadset(Camera camera) =>
            Application.platform == RuntimePlatform.Android || (camera && camera.stereoEnabled);

        internal void Setup(PlazaLevelRouter owner, Camera camera, RectTransform toolbar)
        {
            router = owner;
            view = camera;
            var origin = camera.GetComponentInParent<Unity.XR.CoreUtils.XROrigin>();
            rig = origin ? origin.transform : camera.transform;
            menu = toolbar;
            Depth(menu);
        }

        private Material boardMaterial;
        private static readonly int EyeProjection = Shader.PropertyToID("_EyeProjection");

        private void Depth(RectTransform panel)
        {
            // Keep ray blocking even with the final visual safeguard for late
            // moving geometry and text shaders which ignore the depth buffer.
            ApplyOverlay(panel);
            if (overlay)
            {
                if (!boardMaterial) boardMaterial=new Material(overlay) { name="Kitchen instructions" };
                foreach (var graphic in panel.GetComponentsInChildren<Graphic>(true))
                {
                    graphic.material=boardMaterial;
                    if (!graphic.TryGetComponent<BoardProjectionBounds>(out _))
                        graphic.gameObject.AddComponent<BoardProjectionBounds>();
                }
            }
            var caster = panel.GetComponent<TrackedDeviceGraphicRaycaster>();
            if (caster) caster.checkFor3DOcclusion = true;
        }

        internal void Register(RectTransform instructions)
        {
            steps = instructions;
            Depth(steps);
            IndexScenery();
            Follow();
        }

        private Renderer[] scenery;
        private Canvas[] signs;
        private readonly System.Collections.Generic.List<Renderer> close = new();
        private int nextScan;
        private Vector3 lastScan;

        private void IndexScenery()
        {
            scenery = FindObjectsByType<Renderer>(FindObjectsInactive.Include,FindObjectsSortMode.None);
            signs = FindObjectsByType<Canvas>(FindObjectsInactive.Include,FindObjectsSortMode.None);
            nextScan = -1;
        }

        // Sweep the expanding panel footprint through the local bounds of a
        // renderer. A rotated sign's world AABB can extend all the way to the
        // camera even though the sign itself is still well in front of it.
        private static bool ClipAxis(float origin, float rate, float spread, float extent,
            ref float enter, ref float exit)
        {
            // Both inequalities must hold for the same positive distance.
            return Clip(rate+spread,-extent-origin,ref enter,ref exit) &&
                   Clip(spread-rate,origin-extent,ref enter,ref exit);
        }

        private static bool Clip(float slope,float minimum,ref float enter,ref float exit)
        {
            if (Mathf.Abs(slope)<.000001f) return minimum<=0;
            float t=minimum/slope;
            if (slope>0) enter=Mathf.Max(enter,t);
            else exit=Mathf.Min(exit,t);
            return enter<=exit;
        }

        private const float HalfWidth=.365f, Low=Height-.235f, High=Height+.302f;
        private const float Gap=.010f, StereoDepth=.32f;
        private float VisibleSpace(Vector3 eye, Quaternion rotation, float limit)
        {
            if (scenery == null) return limit;
            if (Time.frameCount >= nextScan || (eye-lastScan).sqrMagnitude>.25f)
            {
                nextScan = Time.frameCount+18;
                lastScan = eye;
                close.Clear();
                foreach (var r in scenery)
                {
                    if (!r || !(r is MeshRenderer || r is SkinnedMeshRenderer) ||
                        !r.enabled || !r.gameObject.activeInHierarchy || r.bounds.SqrDistance(eye)>6.25f ||
                        r.transform.IsChildOf(rig)) continue;
                    close.Add(r);
                }
            }

            var right=rotation*Vector3.right;
            var up=rotation*Vector3.up;
            var forward=rotation*Vector3.forward;
            var centre=forward+up*((Low+High)*.5f/Distance);
            var dx=right*(HalfWidth/Distance);
            var dy=up*((High-Low)*.5f/Distance);
            void Limit(Matrix4x4 local,Bounds bounds)
            {
                var origin=local.MultiplyPoint3x4(eye)-bounds.center;
                var extent=bounds.extents;
                // Room shells are not solid blocks around the player.
                if (bounds.Contains(origin+bounds.center)) return;
                var rate=local.MultiplyVector(centre);
                var x=local.MultiplyVector(dx);
                var y=local.MultiplyVector(dy);
                float start=0, end=limit;
                for (int i=0;i<3;i++)
                {
                    float spread=Mathf.Abs(x[i])+Mathf.Abs(y[i]);
                    if (!ClipAxis(origin[i],rate[i],spread,extent[i],ref start,ref end)) return;
                }
                limit=Mathf.Min(limit,start);
            }
            foreach (var r in close)
            {
                if (!r || !r.enabled || !r.gameObject.activeInHierarchy || r.bounds.SqrDistance(eye)>2.2f) continue;
                Limit(r.worldToLocalMatrix,r.localBounds);
            }
            foreach (var canvas in signs)
            {
                if (!canvas || !canvas.isActiveAndEnabled || canvas.renderMode!=RenderMode.WorldSpace ||
                    canvas.transform.IsChildOf(rig) || canvas.transform==steps || canvas.transform==menu) continue;
                var rect=(RectTransform)canvas.transform;
                Limit(rect.worldToLocalMatrix,new Bounds(rect.rect.center,rect.rect.size));
            }
            return limit;
        }

        private void OnEnable() => Application.onBeforeRender += Follow;
        private void OnDestroy() { if (boardMaterial) Destroy(boardMaterial); }
        private void OnDisable() => Application.onBeforeRender -= Follow;

        private void LateUpdate() => Follow();

        // Check the entire expanding footprint, including the corners and toolbar.
        // A centre ray would miss a wall at an oblique angle. These boxes contain
        // the frustum from the eyes to the UI, even when looking up or down.
        private bool Blocked(Vector3 eye, Quaternion rotation, float from, float to)
        {
            float bottom = from * Low / Distance;
            float top = to * High / Distance;
            var centre = new Vector3(0, (bottom+top)*.5f, (from+to)*.5f);
            var half = new Vector3(HalfWidth*to/Distance, (top-bottom)*.5f, (to-from)*.5f);
            int n = Physics.OverlapBoxNonAlloc(eye + rotation*centre, half + Vector3.one*.0005f,
                nearby,rotation,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
            if (n == nearby.Length) return true;
            for (int i=0; i<n; i++)
            {
                var c = nearby[i];
                if (c.transform.IsChildOf(rig) || c is CharacterController) continue;
                return true;
            }
            return false;
        }

        private float FreeDistance(Vector3 eye, Quaternion rotation)
        {
            const int slices = 6;
            float lo = 0;
            for (int i=1; i<=slices; ++i)
            {
                float hi = (Distance+Gap)*i/slices;
                if (!Blocked(eye,rotation,lo,hi)) { lo=hi; continue; }
                for (int j=0;j<8;j++)
                {
                    float mid=(lo+hi)*.5f;
                    if (Blocked(eye,rotation,lo,mid)) hi=mid;
                    else lo=mid;
                }
                return lo;
            }
            return Distance+Gap;
        }

        [BeforeRenderOrder(50)]
        private void Follow()
        {
            if (!view || !menu || !router || !router.ActiveLevel || router.IsGameplayBlocked) return;
            var eye=view.transform;
            var rotation=eye.rotation;
            // Recompute the stop from the head pose every pass. Moving towards
            // or away from a flat wall leaves the same small gap to its face.
            float contact=VisibleSpace(eye.position,rotation,FreeDistance(eye.position,rotation));
            float distance=Mathf.Clamp(contact-Mathf.Min(Gap,contact*.20f),.003f,Distance);
            // Limit stereo separation when leaning close. The contact surface
            // and the raycast plane stay at the actual wall.
            if (boardMaterial)
            {
                var p=eye.position;
                boardMaterial.SetVector(EyeProjection, distance<StereoDepth
                    ? new Vector4(p.x,p.y,p.z,StereoDepth/distance) : Vector4.zero);
            }
            float ratio=distance/Distance;
            void Place(RectTransform panel,float y)
            {
                if (!panel) return;
                panel.SetPositionAndRotation(eye.position+rotation*new Vector3(0,y*ratio,distance),rotation);
                panel.localScale=new Vector3(Scale*ratio,Scale*ratio,1);
            }
            Place(steps,Height);
            Place(menu,Height+(steps ? 239f*Scale : 0));
        }

        internal static void ApplyOverlay(RectTransform card)
        {
            if (!overlay)
            {
                var shader = Resources.Load<Shader>("KitchenBoard");
                if (!shader || !shader.isSupported) return;
                overlay = new Material(shader) { name = "Kitchen panel foreground", renderQueue = 4000 };
            }
            foreach (var graphic in card.GetComponentsInChildren<Graphic>(true))
                graphic.material = overlay;
            var caster = card.GetComponent<UnityEngine.XR.Interaction.Toolkit.UI.TrackedDeviceGraphicRaycaster>();
            if (caster) caster.checkFor3DOcclusion = false;
        }

        private static bool Down(XRNode hand, InputFeatureUsage<bool> button) =>
            InputDevices.GetDeviceAtXRNode(hand).TryGetFeatureValue(button, out bool pressed) && pressed;

        private void Update()
        {
            if (!view) return;
            bool pause = Down(XRNode.LeftHand, CommonUsages.secondaryButton) || Down(XRNode.RightHand, CommonUsages.secondaryButton);
            if (router.ActiveLevel)
            {
                if (pause && !pauseHeld && !router.IsGameplayBlocked) router.Pause();
            }
            pauseHeld = pause;
        }
    }
}
