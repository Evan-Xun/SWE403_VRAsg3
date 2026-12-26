using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Kitchen.Training
{
    public sealed partial class BakingTraining
    {
        private XRGrabInteractable knife, pin, pat, block;
        private Transform edge;
        private Vector3 pinLast;
        private bool sliced, rolling, eggBusy, cupReady;
        private float travel;
        private readonly float[] stock = {1f, 1f};
        private readonly GameObject[] streams = new GameObject[2];
        private readonly Vector3[] fillScale = new Vector3[2];
        private readonly float[] pourClock = new float[2];

        private GameObject Visual(Transform parent, string label, PrimitiveType type, Vector3 position,
            Vector3 size, Color color)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = label;
            var hit = go.GetComponent<Collider>();
            hit.enabled = false;
            Destroy(hit);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = size;
            var renderer = go.GetComponent<Renderer>();
            renderer.sharedMaterial = rawCookie;
            var props = new MaterialPropertyBlock();
            props.SetColor("_BaseColor", color);
            props.SetColor("_Color", color);
            renderer.SetPropertyBlock(props);
            return go;
        }

        private XRGrabInteractable Tool(GameObject go, Vector3 centre, Vector3 size, Vector3 grip)
        {
            var hit = go.AddComponent<BoxCollider>();
            hit.center = centre;
            hit.size = size;
            var hand = new GameObject("Grip").transform;
            hand.SetParent(go.transform, false);
            hand.localPosition = grip;
            var body = go.AddComponent<Rigidbody>();
            body.mass = .18f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            var item = go.AddComponent<XRGrabInteractable>();
            item.attachTransform = hand;
            item.throwOnDetach = false;
            item.movementType = XRBaseInteractable.MovementType.Kinematic;
            item.interactionLayers = cup.interactionLayers;
            item.attachEaseInTime = .10f;
            return item;
        }

        private readonly Transform[] toppings = new Transform[4];
        private Mesh star, shellMesh, servingDish;
        private Transform butterVisual;
        private Vector3 cutScale, cutPosition;
        private BoxCollider butterHit;
        private Vector3 cutSize;

        private void PrepareButter()
        {
            // The ceramic, trim and decorative spreader share a mesh. Keep the
            // first two submeshes on this instance only, leaving the source intact.
            var plate = block.transform.parent.Find("Butter serving dish");
            var filter = plate.GetComponent<MeshFilter>();
            servingDish = Instantiate(filter.sharedMesh);
            servingDish.subMeshCount = 2;
            filter.sharedMesh = servingDish;
            var surface = plate.GetComponent<Renderer>();
            surface.sharedMaterials = surface.sharedMaterials.Take(2).ToArray();

            pat.gameObject.SetActive(false);
            butterVisual = block.transform.Find("Vinish butter");
            cutScale = butterVisual.localScale;
            cutPosition = butterVisual.localPosition;
            butterHit = block.GetComponent<BoxCollider>();
            cutSize = butterHit.size;
            // Extend the single bevelled block across the missing portion.
            const float whole = 1.25f;
            butterVisual.localScale = Vector3.Scale(cutScale,new Vector3(whole,1,1));
            butterVisual.localPosition = new Vector3(cutPosition.x*whole,cutPosition.y,cutPosition.z);
            butterHit.size = new Vector3(cutSize.x*whole,cutSize.y,cutSize.z);
        }
        private float warmup;

        private void OnDestroy()
        {
            if (cable) Destroy(cable);
            if (crackle) Destroy(crackle);
            if (binShell) Destroy(binShell);
            if (click) Destroy(click);
            foreach (var mesh in bezels) Destroy(mesh);
            if (servingDish) Destroy(servingDish);
            if (star) Destroy(star);
            if (cutterMesh) Destroy(cutterMesh);
            if (pastryMesh) Destroy(pastryMesh);
            if (yellow) Destroy(yellow);
            if (shellMesh) Destroy(shellMesh);
        }

        private void ShowPortion(int bit)
        {
            int index = bit==Flour ? 0 : bit==Sugar ? 1 : bit==Butter ? 2 : 3;
            Color shade = bit==Egg ? new Color(1,.44f,.01f) : bit==Butter ? new Color(1,.78f,.17f) :
                bit==Sugar ? Color.white : new Color(.95f,.84f,.64f);
            var size = bit==Butter ? new Vector3(.058f,.03f,.033f) :
                bit==Egg ? new Vector3(.052f,.04f,.052f) : new Vector3(.093f,.052f,.084f);
            var top=Visual(bowl.transform,"Unmixed portion",bit==Butter ? PrimitiveType.Cube : PrimitiveType.Sphere,
                Vector3.zero,size,shade).transform;
            toppings[index]=top;
            Blend();
        }

        private void Blend()
        {
            float mixed=Mathf.Clamp01(mixElapsed/mixingSeconds);
            for(int i=0;i<toppings.Length;i++)
            {
                var part=toppings[i];
                if (!part) continue;
                var a=i*Mathf.PI*.5f+mixElapsed*6;
                part.localPosition=bowlFilling.transform.localPosition+Vector3.up*(.036f-.047f*mixed)
                    +new Vector3(Mathf.Sin(a),0,Mathf.Cos(a))*(.048f*(1-mixed));
                if (mixed>=.96f) part.gameObject.SetActive(false);
            }
        }

        // Each kitchen owns and disposes its shell mesh.
        private Mesh HalfShell()
        {
            if (!shellMesh) shellMesh = CreateHalfShell();
            return shellMesh;
        }

        internal static Mesh CreateHalfShell()
        {
            const int slices=18, rings=7;
            var points=new Vector3[(rings+1)*slices];
            var triangles=new System.Collections.Generic.List<int>();
            for(int row=0;row<=rings;row++)
            {
                float a=row*Mathf.PI*.5f/rings;
                for(int k=0;k<slices;k++)
                {
                    float b=k*Mathf.PI*2/slices;
                    int p=row*slices+k;
                    float tooth=row==rings && (k&1)==0 ? .15f : 0;
                    points[p]=new Vector3(.036f*(Mathf.Cos(a)+tooth),
                        .027f*Mathf.Sin(a)*Mathf.Cos(b),.027f*Mathf.Sin(a)*Mathf.Sin(b));
                    if(row==rings) continue;
                    int q=row*slices+(k+1)%slices;
                    triangles.AddRange(new[]{p,p+slices,q,q,p+slices,q+slices,
                        q,p+slices,p,q+slices,p+slices,q});
                }
            }
            var shellMesh=new Mesh {name="Cracked shell",vertices=points,triangles=triangles.ToArray()};
            shellMesh.RecalculateNormals();
            shellMesh.RecalculateBounds();
            return shellMesh;
        }

        private void SetupPreparation()
        {
            ShapeCookies();
            SetupDough();
            pat = butter.First(x => x.name.Contains("sliced"));
            block = butter.First(x => x != pat);
            PrepareButter();
            pat.enabled = false;
            pat.GetComponent<Rigidbody>().isKinematic = true;
            block.GetComponent<Rigidbody>().isKinematic = true;
            block.enabled = false;
            var tool = new GameObject("BA_Butter knife");
            tool.transform.SetParent(block.transform.parent, false);
            tool.transform.localPosition = new Vector3(-.60f,.936f,-.25f);
            knife = Tool(tool, new Vector3(0,0,.045f), new Vector3(.037f,.032f,.213f),Vector3.zero);
            var steel = new Color(.76f,.82f,.88f);
            var handle = Visual(tool.transform,"Walnut handle",PrimitiveType.Capsule,Vector3.zero,
                new Vector3(.031f,.062f,.031f),new Color(.26f,.075f,.032f));
            handle.transform.localRotation = Quaternion.Euler(90,0,0);
            Visual(tool.transform,"Ferrule",PrimitiveType.Cube,new Vector3(0,0,.052f),
                new Vector3(.032f,.032f,.015f),new Color(.95f,.60f,.17f));
            edge = Visual(tool.transform,"Rounded blade",PrimitiveType.Cube,new Vector3(0,0,.102f),
                new Vector3(.005f,.028f,.095f),steel).transform;
            Visual(tool.transform,"Tip",PrimitiveType.Sphere,new Vector3(0,0,.149f),new Vector3(.005f,.028f,.026f),steel);
            var roller = GetComponentsInChildren<Transform>(true).First(t => t.name == "Rolling pin");
            var parent = roller.parent;
            var meshBounds = new Bounds();
            bool first = true;
            foreach (var r in roller.GetComponentsInChildren<MeshRenderer>(true))
            {
                var b = r.localBounds;
                for(int n = 0; n < 8; n++)
                {
                    var ext = Vector3.Scale(b.extents,new Vector3((n&1)==0?-1:1,(n&2)==0?-1:1,(n&4)==0?-1:1));
                    var point = roller.InverseTransformPoint(r.transform.TransformPoint(b.center + ext));
                    if (first) { meshBounds = new Bounds(point,Vector3.zero); first=false; }
                    else meshBounds.Encapsulate(point);
                }
            }
            var root = new GameObject("BA_Rolling pin");
            root.transform.SetParent(parent,false);
            root.transform.SetPositionAndRotation(roller.TransformPoint(meshBounds.center),parent.rotation);
            roller.SetParent(root.transform,true);
            var size = meshBounds.size;
            var diameter = Mathf.Clamp(Mathf.Min(size.x,size.y,size.z),.055f,.105f);
            pin = Tool(root, Vector3.zero, new Vector3(Mathf.Max(size.x,size.y,size.z),diameter,diameter), Vector3.zero);
            fillScale[0] = flourFilling.transform.localScale;
            fillScale[1] = sugarFilling.transform.localScale;
            for(int i=0;i<2;i++)
            {
                streams[i] = Visual(transform,"Powder stream",PrimitiveType.Capsule,Vector3.zero,
                    Vector3.one, i==0 ? new Color(1,.91f,.73f) : Color.white);
                streams[i].SetActive(false);
            }
        }

        private void BindPreparation()
        {
            BindSolid(pat,Butter);
            foreach (var egg in eggs)
            {
                UnityEngine.Events.UnityAction<ActivateEventArgs> tap = _ => Crack(egg,true);
                egg.activated.AddListener(tap);
                unsubscribe.Add(() => egg.activated.RemoveListener(tap));
                UnityEngine.Events.UnityAction<SelectExitEventArgs> release = args =>
                {
                    if (!args.isCanceled && !eggBusy && CanTrain && stage == BakingStage.Ingredients &&
                        Near(egg.transform,ingredientTarget,.24f) && (ingredients & Egg)==0)
                    {
                        Notice("Grip egg. Tap rim or trigger above bowl.");
                        StartCoroutine(ReturnWholeEgg(egg));
                    }
                };
                egg.selectExited.AddListener(release);
                unsubscribe.Add(() => egg.selectExited.RemoveListener(release));
            }
        }

        private IEnumerator ReturnWholeEgg(XRGrabInteractable egg)
        {
            yield return null;
            if (egg && !egg.isSelected && !consumedSolids.Contains(egg)) ResetProp(egg);
        }

        private void UpdateIngredients()
        {
            if (!sliced && knife.isSelected)
            {

                // Let either end of the edge cross the butter, including a tilted wrist.
                var p = block.transform.position-edge.position;
                float along = Mathf.Clamp(Vector3.Dot(p,edge.forward),-.048f,.048f);
                var delta = block.transform.InverseTransformPoint(edge.position+edge.forward*along);
                if (Mathf.Abs(delta.x)<.082f && Mathf.Abs(delta.z)<.066f && delta.y>=-.04f && delta.y<.065f)
                {
                    sliced = true;
                    butterVisual.localScale = cutScale;
                    butterVisual.localPosition = cutPosition;
                    butterHit.size = cutSize;
                    pat.gameObject.SetActive(true);
                    pat.transform.position += (pat.transform.position-block.transform.position).normalized*.007f;
                    pat.transform.position += Vector3.up*.008f;
                    Undock(pat);
                    pat.enabled=true;
                    PlayTone();
                    Notice("Slice cut. Grip it and release over bowl.");
                    Debug.Log("[Bakery] Butter sliced");
                }
            }
            foreach (var egg in eggs)
                if (egg.isSelected) Crack(egg,false);
            UpdateJars();
            if (cupIngredient==0) return;
            if (!cupReady)
            {
                if (!Tilted(cup.transform) || (!Near(cupMouth,flourMouth,.18f) && !Near(cupMouth,sugarMouth,.18f)))
                    cupReady=true;
            }
            if (!cupReady || !cup.isSelected || !Tilted(cup.transform) || !OverBowl(cupMouth.position)) return;
            if (!BowlAccessible()) { Notice("Lift the mixer head before pouring."); return; }
            int ingredient=cupIngredient;
            cupIngredient=0; tared=false;
            cup.GetComponent<Rigidbody>().mass=cupBaseMass;
            cupFilling.SetActive(false);
            StartCoroutine(Fall(cupMouth.position,ingredientTarget.position-Vector3.up*.05f,
                ingredient==Flour ? new Color(1,.91f,.73f) : Color.white));
            AddIngredient(ingredient);
        }

        private bool OverBowl(Vector3 point)
        {
            Vector3 offset = point-ingredientTarget.position;
            return offset.y>-.09f && offset.y<.33f && Vector3.ProjectOnPlane(offset,Vector3.up).magnitude<.195f;
        }

        private void UpdateJars()
        {
            Powder(0,Flour,flour,flourLid,flourMouth,flourFilling);
            Powder(1,Sugar,sugar,sugarLid,sugarMouth,sugarFilling);
        }

        private void Powder(int i,int bit,XRGrabInteractable jar,Transform lid,Transform mouth,GameObject fill)
        {
            var flow = streams[i];
            bool open = !Near(lid,mouth,.061f);
            bool pouring = open && Vector3.Dot(jar.transform.up,Vector3.up)<.48f;
            bool needed = (ingredients & bit)==0 && cupIngredient!=bit;
            bool available = cupIngredient==0 && needed;
            var delta = cupMouth.position-mouth.position;
            float lateral = Vector3.ProjectOnPlane(delta,Vector3.up).magnitude;
            bool scoop = cup.isSelected && !pouring && lateral<.126f && delta.y>-.125f && delta.y<.095f;
            bool catchCup = pouring && lateral<.131f && delta.y<.055f && delta.y>-.37f && !Tilted(cup.transform);
            if (needed && !open && (scoop || (jar.isSelected && Tilted(jar.transform)))) Notice("Lift off the lid first.");
            if (flow.activeSelf != (pouring && stock[i]>.001f)) flow.SetActive(!flow.activeSelf);
            if (!pouring && stock[i]>.001f) pourClock[i]=0;
            if (flow.activeSelf)
            {
                var start=mouth.position;
                var end=catchCup ? cupMouth.position-Vector3.up*.04f : start-Vector3.up*.32f;
                if (!catchCup && Physics.Raycast(start,Vector3.down,out var hit,.45f,~0,QueryTriggerInteraction.Ignore))
                    end=hit.point;
                Stretch(flow.transform,start,end,.017f+.003f*Mathf.Sin(Time.time*39));
                pourClock[i]+=Time.deltaTime;
                stock[i]=Mathf.Max(0,stock[i]-Time.deltaTime*.45f);
            }
            else pourClock[i]=0;
            if (stock[i] <= .001f && !pouring && needed && jar.transform.up.y>.8f)
            {
                stock[i]=1;
                Notice("Practice jar refilled. Scoop one portion.");
            }
            if (available && open && stock[i]>.001f && (scoop || (catchCup && pourClock[i]>.09f)))
            {
                stock[i]=Mathf.Max(0,stock[i]-.30f);
                cupIngredient=bit;
                cupReady=!scoop;
                int grams=bit==Flour ? 120 : 50;
                cup.GetComponent<Rigidbody>().mass=cupBaseMass+grams/1000f;
                cupFilling.SetActive(true);
                cupFilling.transform.localScale=new Vector3(.075f,bit==Flour?.042f:.025f,.075f);
                cupFilling.transform.localPosition=Vector3.up*(bit==Flour?.036f:.025f);
                Notice((bit==Flour?"Flour ":"Sugar ")+grams+" g. Tilt cup over open bowl.");
                Debug.Log($"[Bakery] {(scoop?"Scoop":"Pour")} {grams} g");
                PlayTone();
            }
            var size=Vector3.Scale(fillScale[i],new Vector3(1,Mathf.Max(.001f,stock[i]),1));
            if (fill.transform.localScale!=size) fill.transform.localScale=size;
            if (fill.activeSelf!=(stock[i]>.001f)) fill.SetActive(stock[i]>.001f);
        }

        private static void Stretch(Transform t,Vector3 a,Vector3 b,float width)
        {
            t.position=(a+b)*.5f;
            if ((b-a).sqrMagnitude>.00001f) t.up=(b-a).normalized;
            t.localScale=new Vector3(width,Vector3.Distance(a,b)*.5f,width);
        }

        private IEnumerator Fall(Vector3 from,Vector3 to,Color color)
        {
            var drop=Visual(transform,"Ingredient falling",PrimitiveType.Sphere,Vector3.zero,Vector3.one*.044f,color);
            for(float t=0;t<1;t+=Time.deltaTime*3.2f)
            {
                drop.transform.position=Vector3.Lerp(from,to,t*t);
                drop.transform.localScale=new Vector3(.038f,.04f+.085f*Mathf.Sin(t*Mathf.PI),.038f);
                yield return null;
            }
            Destroy(drop);
        }

        private void Crack(XRGrabInteractable egg,bool trigger)
        {
            if (!CanTrain || eggBusy || !egg.isSelected || stage!=BakingStage.Ingredients || (ingredients & Egg)!=0) return;
            var center=egg.transform.TransformPoint(0,.04f,0);
            var offset=center-ingredientTarget.position;
            float r=Vector3.ProjectOnPlane(offset,Vector3.up).magnitude;
            bool rim = r>.065f && r<.175f && offset.y>-.025f && offset.y<.107f;
            if (!rim && !(trigger && OverBowl(center)))
            {
                if(trigger) Notice("Tap egg on rim or trigger over bowl.");
                return;
            }
            if (!BowlAccessible()) { Notice("Lift the mixer head first."); return; }
            eggHand=Side(egg.firstInteractorSelecting);
            if(eggHand<0) eggHand=Vector3.Distance(center,hands[0].transform.position) < Vector3.Distance(center,hands[1].transform.position) ? 0 : 1;
            eggBusy=true;
            consumedSolids.Add(egg);
            StartCoroutine(OpenShell(egg,center));
        }

        private IEnumerator OpenShell(XRGrabInteractable egg,Vector3 center)
        {
            // Defer release until after the XR activation callback.
            yield return null;
            Release(egg);
            egg.gameObject.SetActive(false);
            var shells=new Transform[2];
            for(int i=0;i<2;i++)
            {
                shells[i]=Visual(transform,"Broken shell",PrimitiveType.Sphere,Vector3.zero,
                    Vector3.one,new Color(1,.81f,.59f)).transform;
                shells[i].GetComponent<MeshFilter>().sharedMesh=HalfShell();
                shells[i].position=center;
            }
            var side=Vector3.ProjectOnPlane(head.transform.right, Vector3.up).normalized;
            var facing=Quaternion.LookRotation(Vector3.Cross(side,Vector3.up));
            var above=ingredientTarget.position+Vector3.up*.145f;
            PlayTone();
            for(float t=0;t<1;t+=Time.deltaTime*1.4f)
            {
                for(int i=0;i<2;i++)
                {
                    float sign=i==0?-1:1;
                    shells[i].position=Vector3.Lerp(center,above,Mathf.Min(1,t*4))+side*sign*(.012f+.055f*t);
                    shells[i].rotation=facing*Quaternion.Euler(0,i==0?180:0,t*53);
                }
                if (t>.3f && (ingredients & Egg)==0)
                {
                    StartCoroutine(Fall(above,ingredientTarget.position-Vector3.up*.06f,new Color(1,.52f,.015f)));
                    AddIngredient(Egg);
                }
                yield return null;
            }
            foreach(var shell in shells) Destroy(shell.gameObject);
            eggBusy=false;
        }

        // The baked-in bowl filling is just a visual. The finished dough needs
        // its own XR target, independent of the bowl rigidbody.
        private XRGrabInteractable dough;
        private BoxCollider bowlHit;
        private Vector3 bowlSize, bowlCentre;
        private bool doughReleased;
        private Vector3 releasePoint;

        private void SetupDough()
        {
            bowlHit = bowl.GetComponent<BoxCollider>();
            bowlSize = bowlHit.size;
            bowlCentre = bowlHit.center;
            var ball = new GameObject("BA_Finished dough");
            ball.transform.SetParent(transform,false);
            ball.SetActive(false);
            var shape=Visual(ball.transform,"Kneaded dough",PrimitiveType.Sphere,Vector3.zero,
                new Vector3(.186f,.126f,.178f),new Color(1f,.74f,.36f));
            shape.GetComponent<Renderer>().sharedMaterial=rawCookie;
            var hit = ball.AddComponent<SphereCollider>();
            hit.radius=.086f;
            var body=ball.AddComponent<Rigidbody>();
            body.mass=.31f;
            body.useGravity=false;
            body.isKinematic=true;
            dough=ball.AddComponent<XRGrabInteractable>();
            dough.throwOnDetach=false;
            dough.interactionLayers=cup.interactionLayers;
            dough.movementType=XRBaseInteractable.MovementType.Kinematic;
            dough.attachEaseInTime=.09f;
            dough.selectEntered.AddListener(_ => {
                doughReleased=false;
                RestoreBowlHit();
                Debug.Log("[Bakery] Dough picked up");
            });
            dough.selectExited.AddListener(args => {
                releasePoint=dough.transform.position;
                doughReleased=!args.isCanceled;
            });
        }

        private void RestoreBowlHit()
        {
            bowlHit.size=bowlSize;
            bowlHit.center=bowlCentre;
        }

        private bool OverBoard(Vector3 position, bool held=false)
        {
            var surface = boardSurface.transform;
            var local = surface.InverseTransformPoint(position)-boardSurface.center;
            var half = boardSurface.size*.5f;
            var scale = surface.lossyScale;
            float margin = held ? .035f : .095f;
            float height = (local.y-half.y)*scale.y;
            return (Mathf.Abs(local.x)-half.x)*Mathf.Abs(scale.x) <= margin &&
                   (Mathf.Abs(local.z)-half.z)*Mathf.Abs(scale.z) <= margin &&
                   height >= -.115f && height <= (held ? .125f : .44f);
        }

        private void PresentDough()
        {
            if (dough.isSelected || doughReleased) return;
            bool open=BowlAccessible();
            if (dough.gameObject.activeSelf!=open)
            {
                dough.gameObject.SetActive(open);
                bowlFilling.SetActive(!open);
                if (open) Physics.IgnoreCollision(dough.GetComponent<SphereCollider>(),bowlHit);
                else RestoreBowlHit();
            }
            if (!open) return;
            // The original solid box covers the whole rim. Keep the lower part
            // grabbable and leave the upper opening clear for fingers and rays.
            if (bowlHit.size==bowlSize)
            {
                const float height=.072f;
                bowlHit.size=new Vector3(bowlSize.x,height,bowlSize.z);
                bowlHit.center=bowlCentre-Vector3.up*((bowlSize.y-height)*.5f);
            }
            dough.transform.SetPositionAndRotation(bowl.transform.TransformPoint(0,.145f,-.042f),bowl.transform.rotation);
        }

        private void TransferDough()
        {
            if (dough.isSelected)
            {
                if (!OverBoard(dough.transform.position,true)) return;
                Release(dough);
                Debug.Log("[Bakery] Dough snapped to board");
            }
            bool placed=doughReleased && OverBoard(releasePoint);
            bool poured=!doughReleased && bowl.isSelected && Tilted(bowl.transform) &&
                (OverBoard(ingredientTarget.position) || OverBoard(bowl.transform.position));
            if (placed || poured)
            {
                doughReleased=false;
                dough.gameObject.SetActive(false);
                bowlFilling.SetActive(false);
                RestoreBowlHit();
                BeginSheet();
                return;
            }
            if (doughReleased)
            {
                doughReleased=false;
                Notice("Missed board. Pick up dough from bowl.");
            }
            PresentDough();
        }

        private void BeginSheet()
        {
            FreshPastry();
            travel=0; rolling=false;
            rolledDough.SetActive(true);
            ShapeSheet();
            Transition(BakingStage.Forming);
        }

        private void ShapeSheet()
        {
            float ratio=Mathf.Clamp01(travel/.42f);
            float radiusScale=Mathf.Lerp(.57f,1f,ratio);
            // Keep the volume and board contact constant as the disc spreads.
            pastry.transform.localScale=new Vector3(radiusScale,1f/(radiusScale*radiusScale),radiusScale);
            pastry.gameObject.SetActive(true);
        }

        private bool Rolled => travel>=.42f;
        private void Roll()
        {
            Vector3 position=pin.transform.position;
            var p=pastry.transform.InverseTransformPoint(position);
            float height=position.y-pastry.transform.position.y;
            const float contact=StarPastry.SheetRadius+.055f;
            if (!pin.isSelected || p.x*p.x+p.z*p.z>contact*contact || height<-.025f || height>.17f)
            { rolling=false; return; }
            if (rolling)
            {
                var step=Vector3.ProjectOnPlane(position-pinLast,Vector3.up);
                if (step.magnitude<.20f && step.magnitude>.001f)
                    travel+=step.magnitude;
                ShapeSheet();
                if (Rolled) { PlayTone(); Notice("Dough flat. Press the star cutter."); }
            }
            pinLast=position;
            rolling=true;
        }
    }
}

