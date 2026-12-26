using UnityEngine;
using UnityEngine.UI;
using static Kitchen.Training.WarmTrainingUi;

namespace Kitchen.Training
{
    // Artwork is authored in Restaurant. Only the score and proximity feedback change at runtime.
    [DisallowMultipleComponent]
    public sealed class KitchenRouteSign : MonoBehaviour
    {
        [SerializeField] private PlazaLevelRouter router;
        [SerializeField] private int levelId;
        [SerializeField] private RectTransform face;
        [SerializeField] private Image glow;
        [SerializeField] private KitchenArt[] stars;
        private bool near;
        private float wave = 2f;
        private static readonly Color Honey = new Color32(255,191,72,255);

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
            Refresh(0);
        }
        private void OnDisable()
        {
            if(router) router.ActiveLevelChanged-=Refresh;
        }
        private void Refresh(int _)
        {
            if (!glow || stars == null || stars.Length != 3) return;
            glow.color = Honey;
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
            for (int i = 0; i < 3; i++)
                if (row[i]) row[i].Icon = i < best ? Pic.Star : Pic.EmptyStar;
        }
        private void Update()
        {
            if (!glow || !face || !router || !router.PlayerHead || stars == null || stars.Length != 3) return;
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
                if (!stars[i]) continue;
                float f=Mathf.Clamp01((wave-.14f*i)/.48f);
                stars[i].rectTransform.localScale=Vector3.one*(1f+Mathf.Sin(f*Mathf.PI)*.22f);
            }
        }
    }
}
