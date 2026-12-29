using System;
using System.Collections.Generic;
using System.Numerics;
using V=System.Numerics.Vector3;
using M=System.Numerics.Matrix4x4;

namespace Bwaa
{
    internal sealed class Mesh
    {
        internal struct Node
        {
            internal V p,n,c;
            internal Vector2 uv;
        }
        internal const float Pi=(float)Math.PI;
        internal readonly List<Node> verts=new List<Node>();
        internal readonly List<int> tris=new List<int>();
        internal static V Color(int rgb){return new V((rgb>>16)&255,(rgb>>8)&255,rgb&255)/255f;}
        internal int Vertex(V p,V n,int rgb){return Vertex(p,n,Color(rgb),Vector2.Zero);}
        internal int Vertex(V p,V n,V c,Vector2 uv)
        {
            verts.Add(new Node{p=p,n=n,c=c,uv=uv});
            return verts.Count-1;
        }
        internal void Tri(int a,int b,int c){tris.Add(a);tris.Add(b);tris.Add(c);}
        internal void Quad(int a,int b,int c,int d){Tri(a,b,c);Tri(a,c,d);}
        internal void Add(Mesh b,M matrix)
        {
            int offset=verts.Count;
            M inverse;M.Invert(matrix,out inverse);M normals=M.Transpose(inverse);
            foreach(Node t in b.verts)Vertex(V.Transform(t.p,matrix),V.Normalize(V.TransformNormal(t.n,normals)),t.c,t.uv);
            foreach(int i in b.tris)tris.Add(i+offset);
        }

        internal static V Safe(V p,V fallback){return p.LengthSquared()<1e-10f?fallback:V.Normalize(p);}
        internal static float Sin(float v){return (float)Math.Sin(v);}
        internal static float Cos(float v){return (float)Math.Cos(v);}
        internal static float Clamp(float x){return Math.Min(1,Math.Max(0,x));}

        internal void Grid(int cols,int rows,Func<float,float,V> pos,Func<float,float,int> color,bool flip=false)
        {
            int begin=verts.Count;
            const float d=.00035f;
            for(int j=0;j<=rows;j++)for(int i=0;i<=cols;i++){
                float u=(float)i/cols,v=(float)j/rows;
                float sm=.0006f;
                float a=Math.Min(1-sm,Math.Max(sm,u)),b=Math.Min(1-sm,Math.Max(sm,v));
                V dx=pos(a+d,b)-pos(a-d,b),dy=pos(a,b+d)-pos(a,b-d);
                V n=Safe(V.Cross(dx,dy),V.UnitY);
                int k=Vertex(pos(u,v),flip?-n:n,Color(color(u,v)),new Vector2(u,v));
                if(j*i!=0)Quad(k-cols-2,k-cols-1,k,k-1);
            }
        }
        internal void Ball(V center,V radii,int rgb,int slices=24,int rings=14)
        {
            for(int j=0;j<=rings;j++){
                float b=Pi*(j/(float)rings-.5f);
                for(int i=0;i<=slices;i++){
                    float a=Pi*2*i/slices;
                    V n=new V(Sin(a)*Cos(b),Sin(b),Cos(a)*Cos(b));
                    int k=Vertex(center+radii*n,Safe(n/radii,n),Color(rgb),new Vector2((float)i/slices,(float)j/rings));
                    if(j*i!=0)Quad(k-slices-2,k-slices-1,k,k-1);
                }
            }
        }
        internal void Box(V center,V size,float radius,int rgb)
        {
            V half=size*.5f;
            float r=Math.Max(.001f,Math.Min(radius,Math.Min(half.X,Math.Min(half.Y,half.Z))*.999f));
            V[] axes={V.UnitX,V.UnitY,V.UnitZ}; V inner=half-new V(r);
            for(int k=0;k<3;k++)for(int sign=-1;sign<=1;sign+=2){
                V a=axes[(k+1)%3],b=axes[(k+2)%3],c=sign*axes[k];
                for(int j=0;j<6;j++)for(int i=0;i<6;i++){
                    float u=i<3?i*.5f-1:(i-3)*.5f;
                    float v=j<3?j*.5f-1:(j-3)*.5f;
                    V q=inner*(c+(i<3?-a:a)+(j<3?-b:b));
                    V n=V.Normalize(c+u*a+v*b);
                    int t=Vertex(center+q+r*n,n,rgb);
                    if(i*j!=0)Quad(t-7,t-6,t,t-1);
                }
            }
        }
        internal void Tube(V[] centers,float[] radii,int rgb,int sides=12)
        {
            V a=V.UnitY;
            for(int j=0;j<centers.Length;j++){
                int start=Math.Max(0,j-1),end=Math.Min(j+1,centers.Length-1);
                V dir=centers[end]-centers[start];
                float slope=(radii[end]-radii[start])/Math.Max(.001f,dir.Length());
                dir=Safe(dir,V.UnitZ);
                a=Safe(a-dir*V.Dot(a,dir),Math.Abs(dir.X)<.8f?V.UnitX:V.UnitZ);
                V b=Safe(V.Cross(dir,a),V.UnitY);
                for(int i=0;i<=sides;i++){
                    float t=i*2*Pi/sides;
                    V n=Cos(t)*a+Sin(t)*b;
                    int k=Vertex(centers[j]+n*radii[j],Safe(n-dir*slope,n),Color(rgb),
                        new Vector2((float)i/sides,j/(float)(centers.Length-1)));
                    if(i*j!=0)Quad(k-sides-2,k-sides-1,k,k-1);
                }
            }
        }

        internal float[] Data()
        {
            float[] data=new float[11*verts.Count];
            int j=0;
            foreach(Node v in verts){
                data[j++]=v.p.X;data[j++]=v.p.Y;data[j++]=v.p.Z;
                data[j++]=v.n.X;data[j++]=v.n.Y;data[j++]=v.n.Z;
                data[j++]=v.c.X;data[j++]=v.c.Y;data[j++]=v.c.Z;
                data[j++]=v.uv.X;data[j++]=v.uv.Y;
            }
            return data;
        }
        internal int Upload(Gpu gpu){return gpu.Upload(Data(),tris.ToArray());}
    }
}
