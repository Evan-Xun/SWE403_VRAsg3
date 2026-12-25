using System.Collections.Generic;
using UnityEngine;

namespace Kitchen.Training
{
    // All three meshes use metres and the same ten vertices, with a narrow
    // clearance for the cutting edge. The origin is on the work surface.
    internal static class StarPastry
    {
        internal const float Radius = .065f;
        internal const float Thickness = .026f;
        internal const float RimHeight = .052f;
        internal const float SheetRadius = .25f;
        internal static Vector2[] Outline(float radius, Vector2 centre, float yaw)
        {
            var points=new Vector2[10];
            for(int i=0;i<10;i++)
            {
                float angle=i*Mathf.PI*.2f+yaw*Mathf.Deg2Rad;
                var dir=new Vector2(Mathf.Sin(angle),Mathf.Cos(angle));
                points[i]=centre+dir*(i%2==0 ? radius : radius*.56f);
            }
            return points;
        }

        private static Vector3 Point(Vector2 p,float y) => new Vector3(p.x,y,p.y);

        private sealed class Surface
        {
            private readonly List<Vector3> vertices = new();
            private readonly List<int> indices = new();

            internal void Triangle(Vector3 a,Vector3 b,Vector3 c)
            {
                if (Vector3.Cross(b-a,c-a).sqrMagnitude < 1e-16f) return;
                int n=vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c);
                indices.Add(n); indices.Add(n+1); indices.Add(n+2);
            }

            internal void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d)
            {
                Triangle(a,b,c); Triangle(a,c,d);
            }

            // Connect successive rings in a closed radial cross-section.
            internal void Band(Vector2[] first,float y0,Vector2[] next,float y1)
            {
                for(int i=0;i<first.Length;i++)
                {
                    int j=(i+1)%first.Length;
                    Quad(Point(first[i],y0),Point(first[j],y0),Point(next[j],y1),Point(next[i],y1));
                }
            }

            internal void Finish(Mesh mesh)
            {
                mesh.Clear();
                mesh.SetVertices(vertices); mesh.SetTriangles(indices,0);
                mesh.RecalculateNormals(); mesh.RecalculateBounds();
            }
        }

        public static Mesh Cutter()
        {
            var s=new Surface();
            var inner=Outline(Radius,Vector2.zero,0);
            var outer=Outline(Radius+.005f,Vector2.zero,0);
            var rolled=Outline(Radius+.009f,Vector2.zero,0);
            var lip=Outline(Radius+.007f,Vector2.zero,0);
            s.Band(inner,0,outer,0);
            s.Band(outer,0,outer,RimHeight-.009f);
            s.Band(outer,RimHeight-.009f,rolled,RimHeight-.006f);
            s.Band(rolled,RimHeight-.006f,rolled,RimHeight-.002f);
            s.Band(rolled,RimHeight-.002f,lip,RimHeight);
            s.Band(lip,RimHeight,inner,RimHeight);
            s.Band(inner,RimHeight,inner,0);
            var mesh=new Mesh { name="Rolled steel star cutter" };
            s.Finish(mesh);
            return mesh;
        }

        public static Mesh Biscuit()
        {
            var s=new Surface();
            var baseRing=Outline(Radius-.0007f,Vector2.zero,0);
            var top=Outline(Radius-.002f,Vector2.zero,0);
            const float h=Thickness+.002f;
            s.Band(baseRing,0,baseRing,h-.0016f);
            s.Band(baseRing,h-.0016f,top,h);
            for(int i=0;i<10;i++)
            {
                int j=(i+1)%10;
                s.Triangle(Vector3.up*h,Point(top[i],h),Point(top[j],h));
                s.Triangle(Vector3.zero,Point(baseRing[j],0),Point(baseRing[i],0));
            }
            var mesh=new Mesh { name="Star shortbread" };
            s.Finish(mesh);
            return mesh;
        }

        // Split at every vertex height. Each strip has straight edges in a
        // fixed order. The even/odd pairs span only the dough, leaving actual
        // openings through both faces, with vertical walls along the cuts.
        public static void Sheet(Mesh mesh,List<Vector2[]> holes)
        {
            var s=new Surface();
            // Build one circular blank. The rounded rim stays intact after stamping.
            const int segments=96;
            const float bevel=.005f;
            var outline=new Vector2[segments];
            var edge=new Vector2[segments];
            for(int i=0;i<segments;i++)
            {
                float angle=i*(2f*Mathf.PI/segments);
                var radial=new Vector2(Mathf.Sin(angle),Mathf.Cos(angle));
                outline[i]=radial*(SheetRadius-bevel);
                edge[i]=radial*SheetRadius;
            }
            s.Band(outline,0,edge,bevel);
            s.Band(edge,bevel,edge,Thickness-bevel);
            s.Band(edge,Thickness-bevel,outline,Thickness);
            var contours=new List<Vector2[]> { outline };
            contours.AddRange(holes);
            var levels=new List<float>();
            foreach(var ring in contours)
            {
                if(ring!=outline) s.Band(ring,Thickness,ring,0);
                foreach(var p in ring) levels.Add(p.y);
            }
            levels.Sort();
            var crossings=new List<Vector2>();
            for(int k=1;k<levels.Count;k++)
            {
                float lo=levels[k-1],hi=levels[k],mid=(lo+hi)*.5f;
                if(hi-lo<.0000001f) continue;
                crossings.Clear();
                foreach(var ring in contours)
                for(int i=0;i<ring.Length;i++)
                {
                    Vector2 a=ring[i],b=ring[(i+1)%ring.Length];
                    if((a.y>mid)==(b.y>mid)) continue;
                    float dx=(b.x-a.x)/(b.y-a.y);
                    crossings.Add(new Vector2(a.x+(lo-a.y)*dx,a.x+(hi-a.y)*dx));
                }
                crossings.Sort((a,b)=>(a.x+a.y).CompareTo(b.x+b.y));
                for(int i=0;i+1<crossings.Count;i+=2)
                {
                    var l=crossings[i];var r=crossings[i+1];
                    var a=new Vector3(l.x,0,lo);var b=new Vector3(l.y,0,hi);
                    var c=new Vector3(r.y,0,hi);var d=new Vector3(r.x,0,lo);
                    var up=Vector3.up*Thickness;
                    s.Quad(a+up,b+up,c+up,d+up);
                    s.Quad(d,c,b,a);
                }
            }
            s.Finish(mesh);
        }
    }
}
