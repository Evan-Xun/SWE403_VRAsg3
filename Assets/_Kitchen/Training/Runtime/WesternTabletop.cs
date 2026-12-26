using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Kitchen.Training
{
    // The room lives in Restaurant across retries. Prepare it before taking the round's reset poses.
    [DisallowMultipleComponent]
    internal sealed class WesternTabletop : MonoBehaviour
    {
        internal readonly List<XRGrabInteractable> Plates = new();
        private readonly Dictionary<string, Transform> parts = new();

        internal static WesternTabletop Prepare(Transform room)
        {
            if (room.TryGetComponent<WesternTabletop>(out var existing)) return existing;
            var setup = room.gameObject.AddComponent<WesternTabletop>();
            setup.Arrange();
            return setup;
        }

        private void Arrange()
        {
            var all = GetComponentsInChildren<Transform>(true);
            foreach (var t in all) parts.TryAdd(t.name, t);

            // Leave a clear border around the board, especially on the player's side.
            Place("Salad Cutting Board", -4.56f, 1.345f, 1.066f);
            Place("Clean Salad Tongs", -.53f, .31f);
            Place("Salad Bowl", -.085f, .31f);
            Place("Salad Bowl Placement", -.085f, .31f);
            Place("Dressing Bowl", -.18f, .70f);
            Place("Prep herb bowl", .055f, .70f);
            for (int i = 0; i < 6; i++)
                Place("Salad Ingredient Pan " + (i+1), -1.275f + (i%3)*.335f, i<3 ? 1.105f : .765f);

            // The serving plate used to sit inside the hand-in tray. Keep the two actions separate.
            Place("Serving Plate", .355f, 1.045f, .951f);
            Place("Service Tray", 1.125f, 1.045f);
            Place("Finished Plate Placement", 1.125f, 1.045f);
            Place("Spare Plate", .355f, 1.045f, .927f);
            Place("Island guest plate", .355f, 1.045f, .902f);
            Place("Island cup", 1.445f, .68f);
            Place("Island front bowl", 1.115f, .68f);
            Place("Mayonnaise squeeze bottle", .465f, .68f);
            Place("Sauce squeeze bottle", .685f, .68f);
            foreach (var t in all)
            {
                if (t.name != "Table fork" && t.name != "Table knife") continue;
                float x = Local(t).x < .81f ? .59f : .81f;
                t.position = transform.TransformPoint(x + (t.name=="Table fork" ? -.052f : .052f), .897f, .31f);
            }

            // Front handles stay on the accessible side of each worktop.
            Place("Chef Knife", -4.396f, .877f, 1.166f);
            Place("Raw Poultry Tongs", -4.195f, .17f);
            Place("Raw Prep Cutting Board", -4.56f, .47f, 1.066f);
            foreach (var key in new[]{"Salad Cutting Board","Raw Prep Cutting Board","Chef Knife"})
            {
                var t = parts[key];
                t.rotation = transform.rotation * (key=="Chef Knife" ? KnifeRotation : BoardRotation);
                t.GetComponent<Rigidbody>().rotation = t.rotation;
            }
            Place("Raw Poultry Tray", -4.32f, 1.746f);
            Place("Salt shaker", .10f, 3.525f);
            Place("Pepper shaker", .245f, 3.525f);
            Place("Glass seasoning dispenser", .405f, 3.525f);
            Place("Cooking Spatula", -.107f, 3.19f);
            // Don't let lifting the pot catapult the loose lid.
            Place("Saucepan Lid", 1.585f, 3.134f, .801f);
            Place("Saucepan", 1.665f, 3.425f);
            Place("Soiled Utensil Tray", -2.11f, 3.43f);
            if (parts.TryGetValue("Soap dispenser",out var bottle) && parts.TryGetValue("Soap pump",out var pump))
            {
                var soap = new GameObject("Hand soap").transform;
                soap.SetParent(bottle.parent,false);
                soap.position = bottle.position;
                // These two authored cubes are statically batched with the walls on Quest.
                // Keep the materials and shape, without moving a combined room mesh.
                foreach (var original in new[]{bottle,pump})
                {
                    var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    part.name = original.name;
                    part.transform.SetParent(soap,false);
                    part.transform.SetPositionAndRotation(original.position,original.rotation);
                    part.transform.localScale = original.localScale;
                    part.GetComponent<MeshRenderer>().sharedMaterial = original.GetComponent<MeshRenderer>().sharedMaterial;
                    original.gameObject.SetActive(false);
                }
                soap.position = transform.TransformPoint(-1.99f,1.035f,3.12f);
                PrepareGrab(soap,false,false,false);
            }

            // Lay out the imported crockery individually instead of overlapping stacks.
            for (int i=0; i<6; i++)
                Place("Clean sideboard plate " + (i+1), 4.04f, 1.45f - i*.37f, .901f);
            Place("Whisk in utensil tray", 4.43f, -.52f);
            Place("Serving ladle", 4.36f, -.21f);
            Place("Colander on counter", 4.38f, .13f);
            Place("Sideboard fruit bowl", 4.395f, .49f);
            Place("Coffee cup 1", 4.38f, 1.11f);
            Place("Coffee cup 2", 4.38f, .89f);
            Place("Sugar pot", 4.38f, 1.36f);
            Place("Water pitcher", 4.595f, 1.12f);
            Place("Tea cup", 4.60f, .82f);

            foreach (var t in all)
            {
                bool plate = t.name is "Serving Plate" or "Spare Plate" or "Island guest plate" or "Sharing platter"
                    || t.name.StartsWith("Clean sideboard plate ");
                bool board = t.name is "Salad Cutting Board" or "Raw Prep Cutting Board";
                bool bowl = t.name is "Salad Bowl" or "Dressing Bowl" or "Island front bowl" or "Prep herb bowl"
                    or "Sideboard fruit bowl" or "Colander on counter" || t.name.StartsWith("Shelf Bowl ");
                bool small = t.name is "Table fork" or "Table knife" or "Island cup" or "Whisk in utensil tray"
                    or "Serving ladle" or "Brewing cup" or "Coffee cup 1" or "Coffee cup 2" or "Tea cup"
                    or "Mayonnaise squeeze bottle" or "Sauce squeeze bottle" or "Water pitcher" or "Sugar pot"
                    or "Salt shaker" or "Pepper shaker" or "Glass seasoning dispenser" or "Glass beer mug"
                    or "Commercial Blender" || t.name.StartsWith("Stemmed wine glass ") ||
                    t.name.StartsWith("Water tumbler ") || t.name.StartsWith("Cup shelf ");
                bool tray = t.name is "Service Tray" or "Raw Poultry Tray" or "Soiled Utensil Tray"
                    or "Saucepan Lid" || t.name.StartsWith("Salad Ingredient Pan ");
                if (!plate && !board && !bowl && !small && !tray) continue;
                var grab = PrepareGrab(t, board, plate, bowl);
                if (plate)
                {
                    Plates.Add(grab);
                    t.gameObject.AddComponent<WesternDishRest>().Setup(this,grab);
                }
            }
            parts.Clear();
        }

        internal static Quaternion KnifeRotation => Quaternion.Euler(0,0,90);
        internal static Quaternion BoardRotation => Quaternion.LookRotation(Vector3.up,Vector3.right);

        private Vector3 Local(Transform t) => transform.InverseTransformPoint(t.position);

        private void Place(string key, float x, float z, float? y = null)
        {
            if (!parts.TryGetValue(key,out var t)) return;
            var point = transform.TransformPoint(x, y ?? Local(t).y, z);
            t.position = point;
            if (t.TryGetComponent<Rigidbody>(out var body)) body.position = point;
        }

        // Use the model's real local extents, including FBX pivots and child rotations.
        internal static Bounds ModelBounds(Transform root, bool visibleOnly = false)
        {
            var bounds = new Bounds();
            bool first = true;
            foreach (var mesh in root.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!mesh.sharedMesh || (visibleOnly && (!mesh.gameObject.activeInHierarchy ||
                    !mesh.TryGetComponent<MeshRenderer>(out var renderer) || !renderer.enabled))) continue;
                var b = mesh.sharedMesh.bounds;
                var matrix = root.worldToLocalMatrix * mesh.transform.localToWorldMatrix;
                for (int i=0; i<8; i++)
                {
                    var v = matrix.MultiplyPoint3x4(new Vector3((i&1)==0 ? b.min.x : b.max.x,
                        (i&2)==0 ? b.min.y : b.max.y, (i&4)==0 ? b.min.z : b.max.z));
                    if (first) { bounds = new Bounds(v, Vector3.zero); first=false; }
                    else bounds.Encapsulate(v);
                }
            }
            return bounds;
        }

        private static XRGrabInteractable PrepareGrab(Transform t, bool board, bool plate, bool bowl)
        {
            var box = ModelBounds(t);
            var grab = t.GetComponent<XRGrabInteractable>();
            bool active = t.gameObject.activeSelf;
            t.gameObject.SetActive(false);
            if (!grab)
            {
                var body = t.gameObject.AddComponent<Rigidbody>();
                body.mass = plate || bowl ? .32f : .16f;
                body.useGravity = true;
                var solids = t.GetComponentsInChildren<Collider>(true);
                if (solids.Length == 0)
                {
                    var solid = t.gameObject.AddComponent<BoxCollider>();
                    solid.center = box.center;
                    solid.size = Vector3.Max(box.size, new Vector3(.012f,.009f,.012f));
                    solids = new Collider[] { solid };
                }
                grab = t.gameObject.AddComponent<XRGrabInteractable>();
                foreach (var solid in solids)
                    if (!grab.colliders.Contains(solid)) grab.colliders.Add(solid);
            }

            // These triggers assist the hand only. They do not push food, lift the board or block a knife.
            void Assist(Vector3 center, Vector3 size)
            {
                var hull = t.gameObject.AddComponent<BoxCollider>();
                hull.isTrigger = true;
                hull.center = center;
                hull.size = size;
                grab.colliders.Add(hull);
            }
            if (board)
            {
                // A raised perimeter leaves a lower central region for grabbing the lettuce.
                foreach (int sign in new[]{-1,1})
                {
                    Assist(box.center + new Vector3(sign*.198f,.042f,0), new Vector3(.11f,.116f,.34f));
                    Assist(box.center + new Vector3(0,.042f,sign*.145f), new Vector3(.30f,.116f,.053f));
                }
            }
            else
            {
                var extra = plate ? new Vector3(.025f,.082f,.025f) : new Vector3(.012f,.035f,.012f);
                Assist(box.center + Vector3.up * (extra.y*.5f), box.size + extra);
            }
            grab.useDynamicAttach = true;
            grab.matchAttachPosition = true;
            grab.matchAttachRotation = true;
            grab.snapToColliderVolume = false;
            grab.throwOnDetach = false;
            grab.retainTransformParent = true;
            grab.movementType = XRBaseInteractable.MovementType.Kinematic;
            grab.distanceCalculationMode = XRBaseInteractable.DistanceCalculationMode.ColliderVolume;
            var rigid = t.GetComponent<Rigidbody>();
            rigid.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rigid.isKinematic = true;
            rigid.useGravity = true;
            grab.selectExited.AddListener(e =>
            {
                if (!e.isCanceled && !grab.isSelected) rigid.isKinematic = false;
            });
            t.gameObject.SetActive(active);
            return grab;
        }
    }
    // Plates stay level. Clamp against the worktops even while a tracked hand
    // pushes below them. A release in open space uses the last supported point.
    internal sealed class WesternDishRest : MonoBehaviour, UnityEngine.XR.Interaction.Toolkit.Filtering.IXRSelectFilter
    {
        private WesternTabletop table;
        private XRGrabInteractable grab;
        private Rigidbody body;
        private Vector3 lastSupport;
        private float radius, thickness;

        public void Setup(WesternTabletop owner, XRGrabInteractable item)
        {
            table = owner;
            grab = item;
            item.selectFilters.Add(this);
            body = GetComponent<Rigidbody>();
            var box = WesternTabletop.ModelBounds(transform);
            radius = Mathf.Max(box.extents.x,box.extents.z);
            thickness = box.size.y+.002f;
            item.selectEntered.AddListener(_ =>
            {
                lastSupport = transform.position;
            });
            item.selectExited.AddListener(e =>
            {
                if (!e.isCanceled) Settle();
            });
        }

        public bool canProcess => isActiveAndEnabled;
        public bool Process(UnityEngine.XR.Interaction.Toolkit.Interactors.IXRSelectInteractor hand,
            IXRSelectInteractable item) => Top();

        internal bool Top()
        {
            foreach (var other in table.Plates)
            {
                if (other == grab || other.isSelected) continue;
                var d=other.transform.position-transform.position;
                if (d.y>.005f && d.y<.09f && d.x*d.x+d.z*d.z<.0225f) return false;
            }
            return true;
        }

        // Dimensions from the imported stone, steel and oak worktops in Restaurant.
        internal static bool OnWorktop(Vector3 p,float margin)
        {
            bool Over(float x,float z,float w,float d) =>
                Mathf.Abs(p.x-x)<=w-margin && Mathf.Abs(p.z-z)<=d-margin;
            return Over(0,.70f,1.59f,.65f) || Over(-4.312f,.98f,.439f,.955f) ||
                Over(1.063f,3.313f,1.337f,.439f) || Over(4.293f,.5f,.458f,1.225f);
        }

        private bool Surface(Vector3 world, out Vector3 point)
        {
            var p=table.transform.InverseTransformPoint(world);
            bool valid=OnWorktop(p,radius-.025f);
            point=table.transform.TransformPoint(p.x,.902f,p.z);
            if (!valid) return false;
            foreach (var other in table.Plates)
            {
                if (other==grab || other.isSelected) continue;
                var d=other.transform.position-point;
                if (d.x*d.x+d.z*d.z>.045f || Mathf.Abs(d.y)>.17f) continue;
                var rest=other.GetComponent<WesternDishRest>();
                var top=other.transform.position + Vector3.up*rest.thickness;
                if (top.y>point.y) point=top;
            }
            return true;
        }

        internal void Limit(ref Pose pose)
        {
            pose.rotation=Quaternion.Euler(0,pose.rotation.eulerAngles.y,0);
            // Never let even the overhanging rim cross the counter edge.
            if (Surface(pose.position,out var floor)) lastSupport=floor;
            else if (!OnWorktop(table.transform.InverseTransformPoint(pose.position),-radius)) return;
            if (pose.position.y<floor.y) pose.position.y=floor.y;
        }

        private void Settle()
        {
            if (Surface(transform.position,out var surface)) lastSupport=surface;
            body.isKinematic=true;
            var q=Quaternion.Euler(0,transform.eulerAngles.y,0);
            body.position=lastSupport;
            body.rotation=q;
            transform.SetPositionAndRotation(lastSupport,q);
        }
    }
}
