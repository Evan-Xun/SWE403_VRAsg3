using UnityEngine;
using UnityEngine.UI;
using static Kitchen.Training.WarmTrainingUi;

namespace Kitchen.Training
{
    // The existing enamel boards provide the anchors and physical collision.
    [DisallowMultipleComponent]
    public sealed class KitchenRouteSign : MonoBehaviour
    {
        [SerializeField] private PlazaLevelRouter router;
        [SerializeField] private int levelId;
        [SerializeField] private Text label;
        private RectTransform face;
        private Image glow;
        private KitchenArt[] stars;
        private bool near;
        private float wave = 2f;
        private static readonly Color Honey = new Color32(255,191,72,255);
        private static readonly Color Pearl = new Color32(255,250,225,255);

        internal static string Title(int id) => id==1 ? "Chinese Kitchen" : id==2 ? "Western Kitchen" : "Baking Kitchen";
        internal static string Dish(int id) => id==1 ? "Egg Fried Rice" : id==2 ? "Chicken & Salad" : "Butter Cookies";
        internal static Pic Meal(int id) => id==1 ? Pic.FriedRice : id==2 ? Pic.Chicken : Pic.Shortbread;
        internal static Color Theme(int id) => id==1 ? new Color32(173,52,50,255) :
            id==2 ? new Color32(19,110,90,255) : new Color32(145,62,82,255);
        internal static Color Tint(int id) => id==1 ? new Color32(255,209,161,255) :
            id==2 ? new Color32(172,233,202,255) : new Color32(255,212,214,255);

        private static string Key(int id) => "Kitchen.BestStars."+id;
        internal static int Best(int id) => Mathf.Clamp(PlayerPrefs.GetInt(Key(id),0),0,3);
        internal static void Record(int id,int stars)
        {
            if(id<1 || id>3 || stars<=Best(id)) return;
            PlayerPrefs.SetInt(Key(id),Mathf.Min(stars,3));
            PlayerPrefs.Save();
        }

        private void OnEnable()
        {
            if(router) router.ActiveLevelChanged+=Refresh;
            if(stars!=null) Refresh(0);
        }
        private void OnDisable()
        {
            if(router) router.ActiveLevelChanged-=Refresh;
        }
        private void Start()
        {
            face=label ? label.transform.parent as RectTransform : transform.Find("World labels") as RectTransform;
            if(!face || !router) return;
            Dress(face,Theme(levelId));
            glow=face.Find("Light").GetComponent<Image>();
            face=(RectTransform)face.Find("Artwork");
            // The dish is the landmark. Keep the reading side quiet and high contrast.
            Shape(face,"Illustration mat",new Vector2(-504,0),new Vector2(820,938),Tint(levelId));
            KitchenArt.Put(face,Meal(levelId),-504,0,798);
            foreach(int s in new[]{-1,1})
            {
                KitchenArt.Put(face,Pic.Spark,-504+318*s,359*s,91);
                KitchenArt.Put(face,Pic.Spark,-504+256*s,392*s,43);
            }
            Shape(face,"Dish ribbon",new Vector2(406,-53),new Vector2(886,164),levelId==3?OrangeWash:Tint(levelId));
            Label(face,"Kitchen",new Vector2(406,194),new Vector2(953,280),119,Title(levelId),true,Theme(levelId));
            Label(face,"Recipe",new Vector2(406,-53),new Vector2(858,151),95,Dish(levelId),true);
            stars=StarRow(face,406,-299,196,levelId);
            Refresh(0);
            Debug.Log("[KitchenXR] Sign ready: "+Title(levelId));
        }
        private void Refresh(int _)
        {
            if(stars==null) return;
            SetStars(stars,levelId);
            near=false;
        }
        internal static KitchenArt[] StarRow(RectTransform parent,float x,float y,float size,int id)
        {
            var row=new KitchenArt[3];
            for(int i=0;i<3;i++) row[i]=KitchenArt.Put(parent,Pic.EmptyStar,x+(i-1)*size*1.1f,y,size);
            SetStars(row,id);
            return row;
        }
        internal static void SetStars(KitchenArt[] row,int id)
        {
            int best=Best(id);
            for(int i=0;i<3;i++) row[i].Icon=i<best?Pic.Star:Pic.EmptyStar;
        }
        private void Update()
        {
            if(!glow || !router.PlayerHead) return;
            var delta=router.PlayerHead.position-face.position;
            delta.y=0;
            bool close=router.ActiveLevelId==0 && delta.sqrMagnitude<(near?16f:12.25f);
            if(close!=near)
            {
                near=close;
                glow.color=near?new Color32(255,234,103,255):Honey;
                if(close) wave=0;
            }
            if(wave>1.05f) return;
            wave+=Time.unscaledDeltaTime;
            for(int i=0;i<3;i++)
            {
                float f=Mathf.Clamp01((wave-.14f*i)/.48f);
                stars[i].rectTransform.localScale=Vector3.one*(1f+Mathf.Sin(f*Mathf.PI)*.22f);
            }
        }
        private static void Dress(RectTransform root,Color color)
        {
            foreach(Transform child in root) child.gameObject.SetActive(false);
            // Retain the solid brass backing, posts and original collision shapes.
            var enamel=root.parent.Find("Enamel sign face");
            if(enamel && enamel.TryGetComponent<Renderer>(out var r)) r.enabled=false;
            // Design in quarter-size units, keeping the original physical dimensions.
            root.sizeDelta*=.25f;
            root.localScale*=4;
            var size=root.sizeDelta;
            Shape(root,"Edge",Vector2.down*3,size+new Vector2(20,22),color);
            Shape(root,"Light",Vector2.zero,size+new Vector2(12,12),Honey);
            Shape(root,"Enamel",Vector2.zero,size,Pearl);
            var art=new GameObject("Artwork",typeof(RectTransform)).GetComponent<RectTransform>();
            art.SetParent(root,false);
            art.sizeDelta=size*4;
            art.localScale=Vector3.one*.25f;
        }
        internal static void BuildMap()
        {
            var board=GameObject.Find("Plaza orientation sign");
            if(!board) return;
            var root=board.transform.Find("World labels") as RectTransform;
            if(!root || root.Find("Artwork")) return;
            Dress(root,Toast);
            Debug.Log("[KitchenXR] Plaza map ready");
            var map=(RectTransform)root.Find("Artwork");
            Shape(map,"Sky",new Vector2(0,497),new Vector2(2210,252),Sage);
            KitchenArt.Put(map,Pic.Chef,-835,494,264);
            Label(map,"Title",new Vector2(20,498),new Vector2(1410,243),155,"Pick a kitchen!",true);
            KitchenArt.Put(map,Pic.Star,835,503,162);
            KitchenArt.Put(map,Pic.Spark,952,540,80);
            for(int id=1;id<=3;id++)
            {
                int side=id-2;
                float x=738*side;
                Shape(map,"Shop",new Vector2(x,51),new Vector2(686,558),Tint(id));
                KitchenArt.Put(map,Meal(id),x,119,421);
                Shape(map,"Awning",new Vector2(x,-142),new Vector2(682,162),Theme(id));
                Label(map,"Kitchen name",new Vector2(x,-142),new Vector2(654,148),76,Title(id),true,Paper);
                for(int j=1;j<=6;j++)
                {
                    float t=j/7f;
                    Shape(map,"Path",new Vector2(x*t,-481+222*t*t),Vector2.one*27,Theme(id));
                }
                var arrow=KitchenArt.Put(map,Pic.Direction,x,-292,131);
                arrow.rectTransform.localEulerAngles=new Vector3(0,0,-side*55);
            }
            Shape(map,"Start",new Vector2(0,-510),new Vector2(545,170),Toast);
            Label(map,"Your position",new Vector2(0,-510),new Vector2(525,147),77,"You are here",true,Paper);
            Label(map,"Walk",new Vector2(-714,-516),new Vector2(700,124),65,"Left stick   /   Move",true);
            Label(map,"Turn",new Vector2(714,-516),new Vector2(700,124),65,"Right stick   /   Turn",true);
        }
    }
}
