using System.Collections.Generic;
using UnityEngine;

namespace Kitchen.Training
{
    // Shared by the three kitchens. Vertices and clearances are in world metres.
    internal sealed class KitchenArrow
    {
        private readonly Transform root, room;
        private readonly Camera head;
        private readonly LineRenderer guide, outline;
        private readonly Material material;
        private readonly Vector3[] points = new Vector3[5];
        private readonly List<MeshRenderer> extraModels = new(128);
        private Transform powerFrame;
        private Vector3[] cord;
        internal static float Wave => .5f * (1f + Mathf.Sin(Time.time * 5f));
        internal bool Visible => guide && guide.enabled;
        internal Vector3 Top => points[0];

        internal KitchenArrow(Transform root, Transform room, Camera head, Color color, bool border = true)
        {
            this.root = root;
            this.room = room;
            this.head = head;
            material = new Material(Shader.Find("Sprites/Default"));
            if (border) outline = StrokeLine("Arrow rim", Color.white, 0);
            guide = StrokeLine("Current action pointer", color, 1);
        }

        private LineRenderer StrokeLine(string name, Color color, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            var line = go.AddComponent<LineRenderer>();
            line.enabled = false;
            line.sharedMaterial = material;
            line.sortingOrder = order;
            line.useWorldSpace = true;
            line.positionCount = 5;
            line.numCapVertices = 5;
            line.numCornerVertices = 4;
            line.startColor = line.endColor = color;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return line;
        }

        internal void Hide()
        {
            if (guide) guide.enabled = false;
            if (outline) outline.enabled = false;
        }

        internal void Dispose()
        {
            Hide();
            if (guide) Object.Destroy(guide.gameObject);
            if (outline) Object.Destroy(outline.gameObject);
            if (material) Object.Destroy(material);
        }

        internal void SetCable(Transform frame, Vector3[] links)
        {
            powerFrame = frame;
            cord = links;
        }

        // World-space metres. Reserve the complete bob and the rounded line caps,
        // so the arrow never has to jump to another position during one cycle.
        private const float Shaft = .18f, Wing = .058f, Travel = .066f;
        private readonly List<MeshRenderer> guideModels = new(640);
        private readonly List<MeshRenderer> targetModels = new(24);
        private readonly List<Collider> targetShapes = new(8);
        private readonly List<Bounds> nearby = new(100);
        private Transform guideOwner;
        private MeshRenderer lead, caption, captionShadow;
        private MeshRenderer wallShell;
        private readonly List<Collider> wallSections = new();

        // A single renderer can span every wall of a hollow building. Only replace
        // its box when the prefab supplies separate physical sections for it.
        internal void UseWallSections(string wallName)
        {
            string sectionName = wallName + " collision";
            room.GetComponentsInChildren(true, wallSections);
            wallSections.RemoveAll(c => c.isTrigger || c.name != sectionName);
            if (wallSections.Count == 0) return;
            room.GetComponentsInChildren(true, extraModels);
            foreach (var model in extraModels)
            {
                if (model.name != wallName) continue;
                var size = model.bounds.size;
                if (size.x > 3f && size.y > 2f && size.z > 3f)
                {
                    wallShell = model;
                    break;
                }
            }
            extraModels.Clear();
        }

        internal void IgnoreLabels(TextMesh text, TextMesh shadow)
        {
            caption = text.GetComponent<MeshRenderer>();
            captionShadow = shadow.GetComponent<MeshRenderer>();
        }

        private float refreshModels;

        internal Bounds Measure(Transform owner, Vector3 position)
        {
            if (guideOwner != owner || Time.unscaledTime >= refreshModels || guideModels.Count == 0)
            {
                guideOwner = owner;
                refreshModels = Time.unscaledTime + .5f;
                targetModels.Clear();
                targetShapes.Clear();
                if (owner)
                {
                    owner.GetComponentsInChildren(true, targetModels);
                    owner.GetComponentsInChildren(true, targetShapes);
                }
                // Western props and the original room are in separate scenes.
                room.GetComponentsInChildren(true, guideModels);
                if (!root.IsChildOf(room))
                {
                    root.GetComponentsInChildren(true, extraModels);
                    guideModels.AddRange(extraModels);
                }
                if (!lead && powerFrame)
                {
                    var line = powerFrame.Find("Flexible rubber power lead");
                    if (line) lead = line.GetComponent<MeshRenderer>();
                }
            }
            Bounds bounds = new Bounds(position, Vector3.zero);
            foreach (var model in targetModels)
                if (model && model.enabled && model.gameObject.activeInHierarchy)
                    bounds.Encapsulate(model.bounds);
            foreach (var shape in targetShapes)
                if (shape && shape.enabled && !shape.isTrigger && shape.gameObject.activeInHierarchy)
                    bounds.Encapsulate(shape.bounds);
            return bounds;
        }

        private void NearbySurfaces(Vector3 point, float radius = .9f)
        {
            nearby.Clear();
            float range = radius*radius;
            // Knobs, trim, the lid and the clear mixer guard can have no physical collider.
            // Read live bounds after docking and control animations, not prefab dimensions.
            foreach (var model in guideModels)
            {
                if (!model || model == wallShell || model == lead || model == caption || model == captionShadow || !model.enabled || !model.gameObject.activeInHierarchy) continue;
                var bounds = model.bounds;
                if (bounds.SqrDistance(point) < range) nearby.Add(bounds);
            }
            foreach (var wall in wallSections)
                if (wall && wall.enabled && wall.gameObject.activeInHierarchy && wall.bounds.SqrDistance(point) < range)
                    nearby.Add(wall.bounds);
            // A single box around the entire curved cord would fill the space over the mixer.
            if (!lead || !lead.enabled || lead.bounds.SqrDistance(point) >= range) return;
            var previousPoint = powerFrame.TransformPoint(cord[0]);
            for (int i=1; i<cord.Length; i++)
            {
                var end = powerFrame.TransformPoint(cord[i]);
                Bounds link = new Bounds(previousPoint, Vector3.zero);
                link.Encapsulate(end);
                link.Expand(.012f);
                nearby.Add(link);
                previousPoint = end;
            }
        }

        private bool ClearGuide(Bounds sweep)
        {
            foreach (var obstacle in nearby)
                if (sweep.Intersects(obstacle)) return false;
            return true;
        }

        private static float Stroke(float size) => Mathf.Max(.012f, .02f*size);

        private bool FitsGuide(Vector3 bottom, Vector3 right, float size)
        {
            Vector3 side = right * (Wing*size);
            float padding = .014f + Stroke(size)*.5f + (outline ? .003f : 0f);
            // Tight separate boxes for the stem and head allow space beside switches.
            float full = (Shaft+Travel)*size;
            Bounds stem = new Bounds(bottom+Vector3.up*(full*.5f), Vector3.up*full);
            stem.Expand(2f*padding);
            if (!ClearGuide(stem)) return false;
            Bounds wings = new Bounds(bottom, Vector3.zero);
            Vector3 high = bottom+Vector3.up*((.072f+Travel)*size);
            wings.Encapsulate(high+side);
            wings.Encapsulate(high-side);
            wings.Expand(2f*padding);
            return ClearGuide(wings);
        }

        private bool PlaceGuide(ref Vector3 bottom, Vector3 right, Vector3 outward, ref float size)
        {
            // Try the exact spot first. For shelves, move out toward the open side
            // instead of lifting the pointer onto the next shelf.
            float original = size;
            for (int pass=0; pass<2; pass++)
            {
                size = pass==0 ? original : original*.63f;
                for (int step=0; step<=8; step++)
                {
                    var p = bottom + outward*(step*.035f);
                    if (FitsGuide(p,right,size)) { bottom=p; return true; }
                    if (step>2) continue;
                    var raised = p + Vector3.up*.059f;
                    if (FitsGuide(raised,right,size)) { bottom=raised; return true; }
                }
            }
            return false;
        }

        internal void PointAt(Vector3 target, Transform owner, bool compact = false)
        {
            if (!head) { Hide(); return; }
            var bounds = Measure(owner, target);
            Vector3 bottom = target;
            bottom.y = bounds.max.y + (compact ? .032f : .046f);
            Vector3 outward = Vector3.ProjectOnPlane(head.transform.position-target,Vector3.up).normalized;
            if (outward.sqrMagnitude < .5f) outward = -room.forward;
            if (compact) bottom += outward*.058f;
            DrawWorld(bottom, outward, compact ? .62f : 1f);
        }

        internal void DrawWorld(Vector3 bottom, Vector3 outward, float size)
        {
            Transform eye = head.transform;
            float wave = Wave;
            Vector3 right = Vector3.ProjectOnPlane(eye.right,Vector3.up).normalized;
            if (right.sqrMagnitude<.5f) right=room.right;
            if (wallShell)
                NearbySurfaces((bottom+eye.position)*.5f,Vector3.Distance(eye.position,bottom)*.5f+.55f);
            else
                NearbySurfaces(bottom);
            if (!PlaceGuide(ref bottom,right,outward,ref size))
            {
                // A fully enclosed target still gets a pointer in free space along
                // the same sight line. Its apparent size and point of aim stay fixed.
                DrawViewCue(bottom,Vector3.up,right,Shaft*size,Stroke(size),Travel*size,wave);
                return;
            }
            // A pan rim or condiment bottle can cover a clear spot from across
            // the Western kitchen. Prefer a nearby visible spot over hiding it.
            if (wallShell && !TipVisible(bottom, size))
            {
                for (int i=1; i<=3; i++)
                {
                    var raised = bottom + Vector3.up*(i*.05f);
                    if (!FitsGuide(raised,right,size) || !TipVisible(raised,size)) continue;
                    bottom = raised;
                    break;
                }
            }
            WriteGuide(bottom+Vector3.up*(Travel*size*wave),Vector3.up,right,Shaft*size,Stroke(size));
        }

        private bool TipVisible(Vector3 bottom, float size)
        {
            Vector3 eye = head.transform.position;
            var low = new Ray(eye, bottom-eye);
            var high = new Ray(eye, bottom+Vector3.up*(Travel*size)-eye);
            float lowDistance = Vector3.Distance(eye,bottom);
            float highDistance = Vector3.Distance(eye,bottom+Vector3.up*(Travel*size));
            foreach (var obstacle in nearby)
            {
                if (obstacle.IntersectRay(low,out float a) && a < lowDistance) return false;
                if (obstacle.IntersectRay(high,out float b) && b < highDistance) return false;
            }
            return true;
        }

        internal void DrawViewCue(Vector3 point, Vector3 axis, Vector3 side, float length, float width, float travel, float wave)
        {
            var from = head.transform.position;
            // Test all depths on the sight line, including the off-screen direction cue.
            Vector3 delta = point-from;
            float distance = delta.magnitude;
            Vector3 wing = side*(length*(Wing/Shaft));
            NearbySurfaces(from+delta*.5f, distance*.5f+length+travel+width+.02f);
            for (int i=0;i<10;i++)
            {
                float scale = 1f-i*.1f;
                if (distance*scale < head.nearClipPlane+.045f) break;
                var p=from+delta*scale;
                var sweep=new Bounds(p,Vector3.zero);
                sweep.Encapsulate(p+axis*((length+travel)*scale));
                sweep.Encapsulate(p+(axis*(length*.4f+travel)+wing)*scale);
                sweep.Encapsulate(p+(axis*(length*.4f+travel)-wing)*scale);
                sweep.Expand((outline ? .022f : .016f)+width*scale);
                if (!ClearGuide(sweep)) continue;
                WriteGuide(p+axis*(travel*wave*scale),axis,side,length*scale,width*scale);
                return;
            }
            Hide();
        }

        private void WriteGuide(Vector3 tip, Vector3 axis, Vector3 side, float length, float width)
        {
            Vector3 shoulder = tip + axis*(length*.4f);
            Vector3 wing = side*(length*(Wing/Shaft));
            points[0] = tip + axis*length;
            points[1] = points[3] = tip;
            points[2] = shoulder-wing;
            points[4] = shoulder+wing;
            if (outline)
            {
                outline.startWidth = outline.endWidth = width+.006f;
                outline.SetPositions(points);
                outline.enabled = true;
            }
            guide.startWidth = guide.endWidth = width;
            guide.SetPositions(points);
            guide.enabled = true;
        }
    }
}
