using UnityEngine;
using UnityEngine.UI;

namespace Kitchen.Training
{
    internal enum Pic { Chef, Star, Rice, Salad, Cookie, Wash, Mixer, Mitt, Bolt, Fire, Egg, Flour, Sugar, Butter,
        Heart, Warning, Clock, Check, Roll, Oven, Phone, Bin, Pause, Pan, Knife, Bandage, Plug, Towel, Tray, Thermometer, FriedRice, Chicken, Shortbread, EmptyStar, Spark, Direction }

    // Small, flat illustrations in a 100-unit square. The board shader takes vertex
    // colours directly, so this also works on the stereo foreground canvas.
    [ExecuteAlways]
    internal sealed class KitchenArt : MaskableGraphic
    {
        [SerializeField] private Pic kind;
        private VertexHelper mesh;
        private static readonly Color Ink = WarmTrainingUi.Ink, White = Color.white,
            Gold = Hex(0xffc44d), Orange = Hex(0xff8747), Red = Hex(0xeb5551), Teal = Hex(0x168579),
            Mint = Hex(0x80dcb7), Milk = Hex(0xffefd3), Brown = Hex(0xb86738), Sky = Hex(0x73cfea);
        private static Color Hex(int n) => new Color32((byte)(n>>16),(byte)(n>>8),(byte)n,255);
        internal Pic Icon { get => kind; set { if(kind!=value){ kind=value; SetVerticesDirty(); } } }
        internal static KitchenArt Put(Transform parent, Pic icon, float x, float y, float size)
        {
            var art = new GameObject("Picture " + icon,typeof(RectTransform),typeof(CanvasRenderer)).AddComponent<KitchenArt>();
            art.rectTransform.SetParent(parent,false);
            art.rectTransform.sizeDelta=Vector2.one*size;
            art.rectTransform.anchoredPosition=new Vector2(x,y);
            art.raycastTarget=false;
            art.Icon=icon;
            return art;
        }
        private void V(float x,float y,Color c)
        {
            float k=rectTransform.rect.width*.01f;
            mesh.AddVert(new Vector3((x-50)*k,(y-50)*k),c*color,Vector2.zero);
        }
        private void Oval(float x,float y,float a,float b,Color c,int steps=28)
        {
            int start=mesh.currentVertCount;
            V(x,y,c);
            for(int i=0;i<=steps;i++)
            {
                float t=i*Mathf.PI*2/steps;
                V(x+a*Mathf.Sin(t),y+b*Mathf.Cos(t),c);
                if(i>0) mesh.AddTriangle(start,start+i,start+i+1);
            }
        }
        private void Dot(float x,float y,float r,Color c) => Oval(x,y,r,r,c);
        private void Line(float x,float y,float u,float v,float w,Color c)
        {
            var d=new Vector2(y-v,u-x).normalized*w*.5f;
            int i=mesh.currentVertCount;
            V(x+d.x,y+d.y,c);V(u+d.x,v+d.y,c);V(u-d.x,v-d.y,c);V(x-d.x,y-d.y,c);
            mesh.AddTriangle(i,i+1,i+2);mesh.AddTriangle(i,i+2,i+3);
            Dot(x,y,w*.5f,c);Dot(u,v,w*.5f,c);
        }
        private void Box(float x,float y,float w,float h,Color c)
        {
            int i=mesh.currentVertCount;
            V(x,y,c);V(x,y+h,c);V(x+w,y+h,c);V(x+w,y,c);
            mesh.AddTriangle(i,i+1,i+2);mesh.AddTriangle(i,i+2,i+3);
        }
        private void Tri(float x,float y,float u,float v,float a,float b,Color c)
        {
            int i=mesh.currentVertCount; V(x,y,c);V(u,v,c);V(a,b,c);
            if((u-x)*(b-y)>(v-y)*(a-x)) mesh.AddTriangle(i,i+2,i+1);
            else mesh.AddTriangle(i,i+1,i+2);
        }
        private void Star(float x,float y,float r,Color c)
        {
            for(int i=0;i<10;i++)
            {
                float a=i*Mathf.PI/5,b=(i+1)*Mathf.PI/5;
                float s=i%2==0?r:r*.54f,t=i%2==0?r*.54f:r;
                Tri(x,y,x+s*Mathf.Sin(a),y+s*Mathf.Cos(a),x+t*Mathf.Sin(b),y+t*Mathf.Cos(b),c);
            }
        }
        private void Smile(float y)
        {
            foreach(int sign in new[]{-1,1})
            {
                Dot(50+sign*14,y,3.7f,Ink); Dot(49+sign*14,y+1,1.2f,White);
                Oval(50+sign*21,y-6,5,3,Red);
                Line(50,y-10,50+sign*5,y-7,2.8f,Ink);
            }
        }
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            mesh=vh;vh.Clear();
            switch(kind)
            {
                case Pic.EmptyStar:
                    Star(50,49,48,Hex(0x947652));Star(50,49,39,Milk);break;
                case Pic.Spark:
                    Tri(50,99,69,49,31,49,White);Tri(50,1,69,51,31,51,White);
                    Tri(0,50,51,70,51,30,White);Tri(100,50,49,70,49,30,White);break;
                case Pic.Direction:
                    Line(50,19,50,78,16,Ink);Line(20,49,50,80,16,Ink);Line(50,80,80,49,16,Ink);break;
                case Pic.FriedRice:
                    Oval(50,14,39,7,Hex(0xe48e52));
                    Line(65,41,94,69,11,Ink);Line(78,55,94,69,7,Brown);
                    Line(24,44,7,51,7,Ink);
                    for(int i=0;i<3;i++)
                    {
                        float x=27+i*14,y=72+(i%2)*8;
                        Line(x,y,x+3,y+7,3,White);Line(x+3,y+7,x,y+13,3,White);
                    }
                    Oval(46,39,37,27,Ink);Oval(46,45,37,20,Ink);Oval(46,45,33,16,Teal);
                    Oval(46,47,31,18,Gold);Oval(46,55,23,14,Gold);
                    for(int j=0;j<34;j++)
                    {
                        float a=j*2.4f,r=Mathf.Sqrt(j/34f);
                        float x=46+28*r*Mathf.Cos(a),y=50+14*r*Mathf.Sin(a);
                        if(j%4==0) Dot(x,y,2.8f,j%8==0?Teal:Red);
                        else Line(x-1,y,x+1,y+1,2.6f,j%3==0?Orange:Milk);
                    }
                    Oval(51,61,15,9,White);Dot(43,63,7,White);Dot(52,63,6,Orange);Dot(50,65,2,Gold);
                    Oval(46,33,33,15,Ink);Oval(46,35,33,14,Ink);
                    Oval(46,44,33,7,Gold);Oval(46,40,33,5,Ink);
                    Line(22,31,32,25,3,Mint);Line(42,22,49,22,3,Teal);break;
                case Pic.Chicken:
                    Oval(50,42,46,35,Hex(0x62b691));
                    Oval(50,48,46,36,Ink);Oval(50,49,43,34,White);Oval(50,49,36,28,Milk);
                    for(int j=0;j<9;j++)
                    {
                        float x=41+j*4,y=60+8*Mathf.Sin(j*.58f);
                        Dot(x,y,9,j%2==0?Teal:Hex(0x68b843));Dot(x,y+2,6,j%2==0?Mint:Hex(0xc1e66e));
                    }
                    Dot(52,66,7,Red);Dot(50,68,2,White);Dot(73,58,7,Red);Dot(71,60,2,White);
                    Dot(70,40,10,Orange);Dot(70,40,8,Gold);
                    Line(70,40,65,45,1.6f,White);Line(70,40,76,42,1.6f,White);Line(70,40,68,33,1.6f,White);
                    Oval(39,42,24,17,Brown);Oval(35,50,17,16,Brown);
                    Oval(39,45,22,15,Hex(0xef8533));Oval(35,51,15,13,Gold);
                    for(int j=0;j<3;j++)Line(25+j*8,44-j*4,37+j*8,58-j*4,3.4f,Hex(0x9d4424));
                    Line(29,31,37,29,2,Gold);break;
                case Pic.Shortbread:
                    Oval(49,20,41,8,Hex(0xe78b85));
                    Line(12,48,83,89,10,Brown);Line(23,54,72,83,20,Brown);
                    Line(24,56,71,84,16,Gold);Line(23,60,68,87,4,Milk);
                    Dot(68,40,23,Brown);Dot(68,43,22,Orange);Dot(68,44,19,Gold);
                    for(int j=0;j<7;j++)Dot(68+13*Mathf.Cos(j*6.28f/7),44+13*Mathf.Sin(j*6.28f/7),2.6f,Brown);
                    Star(40,39,35,Brown);Star(40,43,35,Brown);Star(40,43,31,Orange);
                    Star(40,44,27,Gold);Star(40,44,20,Milk);Star(40,44,16,Gold);
                    Star(40,44,9,Red);break;
                case Pic.Chef:
                    Tri(50,14,28,3,28,22,Red);Tri(50,14,72,3,72,22,Red);Dot(50,12,7,Teal);
                    foreach(int x in new[]{17,83}){Dot(x,51,13,Ink);Dot(x,51,10,Orange);Dot(x,51,6,Brown);}
                    Oval(50,40,37,29,Ink);Oval(50,40,34,26,Gold);
                    Oval(50,32,16,12,Milk);Smile(40);Oval(50,36,4,3,Ink);
                    foreach(var edge in new[]{4,0})
                    {
                        var c=edge==0?White:Ink;
                        Box(23-edge,57-edge,54+edge*2,17+edge,c);
                        Dot(27,73,12+edge,c);Dot(73,73,12+edge,c);Dot(50,79,16+edge,c);
                    }
                    Line(25,59,75,59,5,Mint);Line(39,69,37,76,3,Milk);Line(61,69,63,76,3,Milk);break;
                case Pic.Star: Star(50,48,49,Brown);Star(50,49,42,Gold);Line(43,59,49,70,4,Milk);break;
                case Pic.Rice: case Pic.Salad:
                    Line(60,49,83,92,5,Brown);Line(65,45,93,85,5,Ink);
                    for(int i=0;i<4;i++) Dot(23+17*i,54+(i==1||i==2?9:0),15,kind==Pic.Rice?White:i%2==0?Mint:Teal);
                    Dot(34,60,7,Orange);Dot(56,68,6,Gold);Dot(73,57,6,Red);
                    Line(36,13,64,13,8,Ink);Oval(50,36,36,23,Teal);
                    Line(10,52,90,52,9,Ink);Line(13,52,87,52,4,Milk);Oval(50,34,22,10,Mint);Star(50,35,9,White);break;
                case Pic.Cookie:
                    Dot(50,48,43,Brown);Dot(50,52,39,Gold);
                    foreach(var p in new[]{new Vector2(32,74),new Vector2(65,76),new Vector2(22,52),new Vector2(76,35),new Vector2(46,24)})Dot(p.x,p.y,5,Brown);
                    Smile(54);break;
                case Pic.Egg: Oval(50,44,33,40,Brown);Oval(50,47,30,38,White);Dot(50,41,19,Gold);Dot(45,48,5,Milk);break;
                case Pic.Flour: case Pic.Sugar:
                    Box(17,16,66,53,Brown);Line(26,15,74,15,16,Brown);Box(21,17,58,50,White);
                    Line(25,75,75,75,16,kind==Pic.Flour?Orange:Teal);
                    Line(26,84,74,84,5,Ink);Dot(50,43,20,kind==Pic.Flour?Gold:Sky);
                    if(kind==Pic.Flour) {Line(50,29,50,56,3,Brown);for(int i=0;i<3;i++){Line(48,36+i*7,42,41+i*7,4,White);Line(52,36+i*7,58,41+i*7,4,White);}}
                    else {Box(39,40,13,13,White);Box(51,31,12,12,Milk);}break;
                case Pic.Butter: Line(10,27,90,27,11,Teal);Box(16,33,68,32,Orange);Box(16,44,68,23,Gold);Line(22,66,78,66,9,Milk);Line(66,42,66,67,3,Brown);break;
                case Pic.Wash: Line(21,81,60,81,11,Ink);Line(20,81,20,62,11,Ink);Line(61,81,61,70,11,Ink);
                    Line(44,30,78,38,20,Gold);Line(19,42,45,29,19,Orange);
                    for(int i=0;i<3;i++)Line(51+i*10,59,48+i*10,47,5,Sky);
                    Dot(34,55,7,Teal);Dot(34,56,4,White);Dot(83,63,5,Sky);break;
                case Pic.Mixer:Line(18,16,82,16,12,Ink);Line(25,23,25,74,18,Teal);Line(24,75,77,75,24,Red);
                    Line(65,61,65,42,6,Ink);Dot(28,75,7,Milk);Oval(62,39,26,18,Sky);Line(37,46,87,46,7,Ink);break;
                case Pic.Mitt:Line(54,30,54,68,42,Ink);Line(52,37,23,56,23,Ink);Line(54,30,54,68,35,Red);Line(52,37,23,56,16,Red);
                    Line(37,19,72,19,17,Teal);Star(54,58,14,Milk);break;
                case Pic.Bolt:Tri(52,94,20,42,67,42,Orange);Tri(37,56,82,56,41,5,Orange);Tri(53,86,30,47,61,47,Gold);Tri(41,52,72,52,45,17,Gold);break;
                case Pic.Fire:Tri(18,39,40,94,67,44,Red);Tri(40,39,77,76,83,39,Orange);Oval(50,39,33,31,Red);Tri(30,26,56,65,67,24,Gold);Dot(50,29,18,Gold);break;
                case Pic.Heart: case Pic.Bandage:Dot(33,61,23,Red);Dot(67,61,23,Red);Tri(13,50,87,50,50,7,Red);Box(44,33,12,34,White);Box(33,44,34,12,White);break;
                case Pic.Warning:Tri(50,95,3,13,97,13,Red);Tri(50,82,15,20,85,20,Gold);Line(50,43,50,61,8,Ink);Dot(50,31,4,Ink);break;
                case Pic.Clock:Dot(50,48,40,Teal);Dot(50,48,32,White);Line(50,49,50,73,6,Ink);Line(50,49,69,41,6,Red);break;
                case Pic.Check:Dot(50,50,44,Teal); Line(26,50,43,33,10,White);Line(43,33,74,67,10,White);break;
                case Pic.Roll:Line(12,13,87,88,12,Brown);Line(30,31,69,70,32,Orange);Line(27,38,61,72,7,Gold);break;
                case Pic.Oven:Box(12,9,76,80,Teal);Box(19,18,62,45,Ink);Line(26,51,74,51,5,White);Star(50,34,13,Gold);Dot(29,76,6,Red);Dot(45,76,6,Gold);Box(61,72,16,8,Mint);break;
                case Pic.Phone:Line(34,79,66,79,18,Ink);Box(16,20,68,58,Teal);Dot(50,46,18,White);Dot(50,46,9,Red);Line(12,74,24,86,15,Ink);Line(88,74,76,86,15,Ink);break;
                case Pic.Bin:Box(22,12,56,55,Teal);Line(17,75,83,75,9,Ink);Line(40,84,60,84,8,Ink);for(int i=0;i<3;i++)Line(35+15*i,26,35+15*i,55,5,Mint);break;
                case Pic.Pause:Dot(50,50,44,Teal);Box(32,28,12,44,White);Box(56,28,12,44,White);break;
                case Pic.Pan:Line(48,42,90,82,12,Ink);Oval(41,43,36,27,Ink);Oval(41,48,31,20,Teal);Dot(40,49,15,White);Dot(40,49,8,Orange);break;
                case Pic.Knife:Line(17,21,44,48,15,Teal);Tri(30,50,86,90,56,33,Sky);Line(31,50,86,90,4,Ink);break;
                case Pic.Plug:Line(37,58,37,87,7,Ink);Line(63,58,63,87,7,Ink);Line(50,10,50,36,9,Ink);Line(37,51,63,51,33,Teal);Line(26,65,74,65,8,Ink);break;
                case Pic.Towel:Box(25,48,25,36,White);Tri(43,41,57,86,78,76,Milk);Box(9,18,82,40,Sky);Line(28,56,72,56,6,Ink);Star(50,37,13,White);break;
                case Pic.Tray:Line(10,23,90,23,12,Ink);Star(32,47,21,Orange);Star(67,47,21,Orange);Star(50,73,21,Gold);break;
                case Pic.Thermometer:Line(50,30,50,82,21,Teal);Line(50,32,50,80,12,Milk);Line(50,25,50,54,7,Red);Dot(50,24,17,Red);Dot(73,76,6,Orange);break;
            }
            mesh=null;
        }
    }
}
