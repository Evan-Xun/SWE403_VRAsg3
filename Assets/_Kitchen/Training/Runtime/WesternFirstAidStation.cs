using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Kitchen.Training
{
    public sealed partial class WesternKitchenTraining
    {
        private XRGrabInteractable meatKnife;
        private MeshRenderer meatBlade;
        private Transform pad, swab, strap, wound;
        private Renderer injuredMesh, meatHandle;
        private MaterialPropertyBlock originalHand, originalHandle;
        private readonly Transform[] strips = new Transform[12];
        private TextMesh aidSign;
        private float careTime;
        private Vector3 Outlet => washZone.TransformPoint(0f, .240f, .060f);
        private Vector3 Basin => Outlet - room.up * .14f;
        private bool TapOn => Mathf.Abs(faucet.Angle) >= 10f;

        private void PrepareKnives()
        {
            meatKnife = knife;
            knife = Instantiate(meatKnife, transform);
            knife.name = "Green vegetable knife";
            knife.transform.SetPositionAndRotation(room.TransformPoint(-4.396f,1.166f,1.017f),
                room.rotation * WesternTabletop.KnifeRotation);
            foreach (var mesh in meatKnife.GetComponentsInChildren<MeshRenderer>())
            {
                if (mesh.name == "GYU_Blade") meatBlade = mesh;
                if (mesh.name == "GYU_Handle")
                {
                    meatHandle = mesh;
                    originalHandle = new MaterialPropertyBlock();
                    mesh.GetPropertyBlock(originalHandle);
                    Tint(mesh, new Color(.91f,.08f,.04f));
                }
            }
            foreach (var mesh in knife.GetComponentsInChildren<MeshRenderer>())
                if (mesh.name == "GYU_Handle") Tint(mesh, new Color(.04f,.68f,.19f));
            RegisterTool(WesternItem.MeatKnife, meatKnife);
            RegisterTool(WesternItem.VegetableKnife, knife);
        }

        private void TrackBlade(XRGrabInteractable held, MeshRenderer edge, WesternItem id)
        {
            if (!edge || !held.isSelected || round.FirstAid != WesternFirstAid.None) return;
            Transform blade = edge.transform;
            foreach (var hand in cuttingHands)
            {
                if (!hand || !hand.isActiveAndEnabled || held.IsSelected(hand) ||
                    !hand.TryGetComponent<SphereCollider>(out var handVolume)) continue;
                Vector3 palm = handVolume.transform.TransformPoint(handVolume.center);
                Vector3 contact = blade.TransformPoint(bladeBounds.ClosestPoint(blade.InverseTransformPoint(palm)));
                float radius = Mathf.Min(.054f, handVolume.radius * handVolume.transform.lossyScale.x);
                if (Near(contact, palm, radius) && round.CutHand(id))
                {
                    injuredBoard=id==WesternItem.MeatKnife ? rawZone : saladBoard;
                    ShowCutBlood(hand, contact);
                    Debug.Log("[KitchenXR] Hand injury: " + id);
                    break;
                }
            }
            Vector3 scale = blade.lossyScale;
            var extents = Vector3.Scale(bladeBounds.extents, new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z)));
            int count = Physics.OverlapBoxNonAlloc(blade.TransformPoint(bladeBounds.center),
                extents + Vector3.one * .004f, bladeHits, blade.rotation, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (bladeHits[i].attachedRigidbody == chicken.Body) round.BladeContact(id, chicken.Item);
                if (bladeHits[i].attachedRigidbody == salad.Body) round.BladeContact(id, salad.Item);
            }
        }

        private void ClearTreatment()
        {
            if (injuredMesh) injuredMesh.SetPropertyBlock(originalHand);
            injuredMesh = null;
            if (cutBlood) Destroy(cutBlood);
            if (aidSign) Destroy(aidSign.gameObject);
            careTime = 0;
        }

        private void ShowCutBlood(XRDirectInteractor hand, Vector3 contact)
        {
            ClearTreatment();
            cutBlood = new GameObject("Simulated hand cut");
            Transform site = cutBlood.transform;
            site.SetParent(hand.transform, false);
            site.position = contact;
            injuredMesh = hand.transform.Find("Hand Visual")?.GetComponent<Renderer>();
            if (injuredMesh)
            {
                originalHand = new MaterialPropertyBlock();
                injuredMesh.GetPropertyBlock(originalHand);
                site.position = injuredMesh.bounds.ClosestPoint(contact);
            }
            var red = new Color(.62f,.045f,.055f);
            wound = Shape(site, PrimitiveType.Sphere, Vector3.zero, new Vector3(.025f,.013f,.015f), red).transform;
            for (int i = 0; i < bloodDrops.Length; i++)
                bloodDrops[i] = Shape(site, PrimitiveType.Sphere, Vector3.zero, new Vector3(.009f,.015f,.009f), red);
            pad = Shape(site, PrimitiveType.Cube, Vector3.zero, new Vector3(.057f,.018f,.046f), Color.white).transform;
            swab = Shape(site, PrimitiveType.Sphere, Vector3.zero, Vector3.one*.026f, Cream).transform;
            strap = new GameObject("Dressing roll").transform;
            strap.SetParent(site, false);
            for (int i=0; i<strips.Length; i++)
            {
                float angle = 360f*i/strips.Length;
                var rotation = Quaternion.Euler(0,0,angle);
                var strip = Shape(strap, PrimitiveType.Cube, rotation*Vector3.up*.028f,
                    new Vector3(.017f,.004f,.035f), new Color(.10f,.54f,.96f));
                strips[i] = strip.transform;
                strips[i].localRotation = rotation;
            }
            aidSign = Label("Sink first aid", room.InverseTransformPoint(Basin + Vector3.up*.30f), .009f);
            UpdateCutBlood();
        }

        private void CheckBlood(Food food, Vector3 from, float length)
        {
            if (food.Where == Location.Shelf || round.IsUnsafe(food.Item)) return;
            var box = food.Grab.GetComponent<BoxCollider>();
            Vector3 p = food.Transform.InverseTransformPoint(from) - box.center;
            var bounds = new Bounds(Vector3.zero, box.size + Vector3.one*.018f);
            if (bounds.Contains(p) || (bounds.IntersectRay(new Ray(p,food.Transform.InverseTransformDirection(Vector3.down)),out float d) && d <= length))
                round.SoilFood(food.Item,"Blood contact");
        }

        // All effects stay attached to the actual injured controller. The simulated
        // sink sequence progresses only while the player and wound are at the basin.
        private void UpdateCutBlood()
        {
            if (!cutBlood) return;
            var stage = round.FirstAid;
            bool pressing = stage == WesternFirstAid.Pressure;
            bool rinse = stage == WesternFirstAid.Rinse;
            bool clean = stage == WesternFirstAid.Clean;
            bool dry = stage == WesternFirstAid.Dry;
            bool dress = stage == WesternFirstAid.Dress;
            var site = cutBlood.transform;
            var head = level.Router.PlayerHead;
            bool near = Vector3.ProjectOnPlane(head.position - Basin, Vector3.up).magnitude < 1.35f &&
                Near(site.position, Basin, .53f) && site.parent.gameObject.activeInHierarchy;
            bool ready = !knife.isSelected && !meatKnife.isSelected && (pressing || near);
            bool done = stage >= WesternFirstAid.Discard;
            float duration = pressing ? 1.6f : rinse ? 2.3f : 1.35f;
            if (ready && !done) careTime += Time.deltaTime;
            float t = Mathf.Clamp01(careTime / duration);
            aidSign.gameObject.SetActive(!done);
            aidSign.text = pressing ? "FIRST AID" : !near ? "FIRST AID\nHold injured hand here" :
                stage.ToString().ToUpperInvariant() + "   " + Mathf.RoundToInt(t*100f) + "%";
            Face(aidSign.transform, Camera.main);
            wound.gameObject.SetActive(stage < WesternFirstAid.Dress);
            pad.gameObject.SetActive((pressing && ready) || dry || dress);
            pad.localPosition = Vector3.up * (pressing || dry ? Mathf.Lerp(.07f,.008f,Mathf.Clamp01(t*3f)) : .008f);
            swab.gameObject.SetActive(clean);
            swab.localPosition = new Vector3(.035f * Mathf.Sin(t * 12f),.015f,.025f);
            strap.gameObject.SetActive(stage >= WesternFirstAid.Dress);
            float wrap = dress ? Mathf.SmoothStep(.01f,1,t) : 1;
            strap.localPosition = Vector3.down*.008f;
            for (int i=0; i<strips.Length; i++)
                strips[i].gameObject.SetActive(i < wrap*strips.Length);
            if (injuredMesh && stage >= WesternFirstAid.Glove)
                Tint(injuredMesh,Color.Lerp(Color.white,new Color(.10f,.62f,.84f),done ? 1 : t));
            if (pressing)
            {
                CheckBlood(chicken,site.position,.27f);
                CheckBlood(salad,site.position,.27f);
            }
            for (int i=0;i<bloodDrops.Length;i++)
            {
                var drop=bloodDrops[i];
                drop.SetActive((pressing && t<.4f) || (rinse && ready));
                if (!drop.activeSelf) continue;
                float fall = Mathf.Repeat(Time.time*2.5f+i/(float)bloodDrops.Length,1);
                drop.transform.position = site.position + Vector3.down * (.27f*fall-(rinse ? .17f : 0));
                if (rinse)
                {
                    Tint(drop.GetComponent<Renderer>(), new Color(.18f,.74f,1));
                    drop.transform.localScale = new Vector3(.012f,.09f,.012f);
                }
            }
            if (t >= 1 && !done)
            {
                round.AdvanceFirstAid(stage);
                careTime = 0;
                sound.PlayOneShot(cue);
                Debug.Log("[KitchenXR] First aid completed: " + stage);
            }
        }
    }
}
