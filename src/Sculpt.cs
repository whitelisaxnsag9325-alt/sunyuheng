using System;
using V=System.Numerics.Vector3;
using M=System.Numerics.Matrix4x4;

namespace Bwaa
{
    internal sealed partial class Scene
    {
        // Coordinates in the frontal registration. Each cross section stores
        // height, half width, front and back depth. There is no chin/neck seam.
        static readonly float[,] sections={
            {-75,0,0,0},{-74,11,13,-11},{-71,21,24,-22},{-66,30,33,-31},
            {-59,39,42,-39},{-47,48,51,-48},{-31,54,56,-55},
            {-17,55.8f,57,-57},{-3,55.4f,56.5f,-57},{11,53.3f,54,-54},
            {26,49.5f,51.7f,-49},{40,44.5f,48,-44},{51,40.7f,40,-40},
            {59,39.4f,36,-38},{66,39.8f,36,-37},{75,42,38,-37},
            {86,43,39,-38},{100,44,41,-41},{113,47,42.3f,-46},
            {125,51,43,-51},{138,54,41,-55},{150,55,38,-57},
            {162,54,33,-56},{171,51,28,-53},{177,46,22,-47},
            {181,38,14,-40},{183,27,6,-32},{183.2f,0,-13,-13}
        };
        static float Section(float y,int column){
            int last=sections.GetLength(0)-1,i=0;
            while(i<last-1 && y>sections[i+1,0])i++;
            int a=Math.Max(0,i-1),d=Math.Min(last,i+2);
            float span=sections[i+1,0]-sections[i,0],t=Mesh.Clamp((y-sections[i,0])/span);
            float b=sections[i,column],c=sections[i+1,column];
            float s=(c-sections[a,column])/(sections[i+1,0]-sections[a,0])*span;
            float e=(sections[d,column]-b)/(sections[d,0]-sections[i,0])*span;
            return b+(c-b)*t*t*(3-2*t)+t*(1-t)*(s*(1-t)-e*t);
        }
        static float Front(float x,float y){
            float f=Section(y,2),b=Section(y,3),u=x/Math.Max(.01f,Section(y,1));
            float z=.5f*(f+b+(f-b)*Pow(Math.Max(0,1-u*u),.50f));
            float cheek=(float)Math.Exp(-Math.Pow((Math.Abs(x)-38)/13,2)-Math.Pow((y+7)/13,2));
            float belly=(float)Math.Exp(-Math.Pow(x/32,2)-Math.Pow((y-115)/37,2));
            // Roll the pad into the flank instead of adding a raised disc.
            float front=Mesh.Clamp(1-u*u);
            return z+front*(4.6f*cheek+3.5f*belly);
        }
        int Sculpt(){
            var m=new Mesh();
            m.Grid(128,152,(u,v)=>{
                float a=u*2*Mesh.Pi, y=54.1f+129.1f*Sin(Mesh.Pi*(v-.5f));
                float x=Section(y,1)*Sin(a), z=Front(x,y);
                if(Cos(a)<0)z=Section(y,3)+.5f*(Section(y,2)-Section(y,3))*(1+Cos(a));
                return new V(x,y,z);
            },(u,v)=>White);
            return m.Upload(gpu);
        }
        // One continuous leg, ankle, toe and flat sole. The rounded cap
        // extends into the haunch so the ankle still reads in side view.
        int Foot(){
            var m=new Mesh();
            // Loft from the heel to the toe. A broad, almost flat end
            // faces forward and slightly outwards, carrying the pink pad.
            // Each row holds z, centre x/y, horizontal and vertical radii.
            float[,] profile={
                {-44,31,158,0,0},{-38,32,158,8,11},{-27,33,158,16,19},
                {-11,35,159,21,23},{8,37,161,22,22.2f},{21,39,162,22,21.35f},
                {32,41,161,21.5f,22.3f},{41,42.5f,160,20,23.3f},
                {47,43.5f,160,18.8f,22.5f},{50,44,160,16.7f,20.2f},
                {51.5f,44.4f,160,13,16},{52.4f,44.5f,160,0,0}
            };
            var value=new float[5];
            m.Grid(80,64,(u,v)=>{
                float t=v*(profile.GetLength(0)-1);
                int i=Math.Min((int)t,profile.GetLength(0)-2);
                float a=u*Mesh.Pi*2,k=t-i;
                for(int c=0;c<5;c++){
                    float prev=profile[Math.Max(0,i-1),c],next=profile[Math.Min(i+2,profile.GetLength(0)-1),c];
                    float start=profile[i,c],end=profile[i+1,c];
                    value[c]=start+(end-start)*k*k*(3-2*k)+.5f*k*(1-k)*((end-prev)*(1-k)-(next-start)*k);
                }
                float dx=value[3]*Signed(Cos(a),.93f),dy=value[4]*Signed(Sin(a),.93f);
                float cant=Mesh.Clamp((value[0]-25)/25);
                return new V(value[1]+dx+.13f*dy+.7f*cant,Math.Min(183.35f,value[2]+dy-.114f*dx),
                             value[0]-cant*(.235f*dx-.06f*dy));
            },(u,v)=>White);
            return m.Upload(gpu);
        }
        // The mouth wraps around the cheeks. Outer edge, vermilion, wet line
        // and inner wall all use the same curve at their shared boundaries.
        static V Contour(float phase,float t,bool cavity) {
            float a=phase*2*Mesh.Pi;
            float u=Signed(Sin(a),.645f),v=Signed(-Cos(a),.668f);
            float k=cavity?0:t;
            float w=(41.3f+5.12f*k)*(cavity?1-t:1);
            float h=(14.9f+14.8f*k)*(cavity?1-t:1);
            float x=w*u*(1-.137f*v);
            float q=x/41.3f;
            // Lifting only the two corners keeps the lower rim rounded.
            float y=14.12f+h*v-(6.25f-4.8f*k)*q*q*(1-v)-k*(6.15f*q*q+2.3f*Pow(q,4))*Mesh.Clamp(v)
                   -1.5f*(1-k)*Mesh.Clamp(v)*Cos(q*4.82f)+.58f*Mesh.Clamp(-v)*Cos(q*4.1f);
            float z=Front(x,y);
            if(cavity)z+=5.8f-45*Pow(t,.53f);
            else {
                float roll=Sin(Mesh.Pi*Pow(t,.73f));
                z+=5.8f*(1-t)+(4.3f-1.5f*v)*roll-.62f*t;
            }
            return new V(x,y,z);
        }
        // Both meshes use the same sleeping lip seam. Their outer contour
        // stays stitched to the cheeks and only the inner edge rolls closed.
        static V RelaxedLip(float u,float v,bool inside) {
            V p=Contour(u,v,inside);
            float angle=u*2*Mesh.Pi;
            float x=30*Signed(Sin(angle),.75f)*(inside?1-v:1);
            float y=15-3.4f*(x*x/900)-1.08f*Cos(angle)*(inside?1-v:1);
            float z=Front(x,y)+1.5f;
            if(inside)return new V(x,y,z-38*Pow(v,.58f));
            float blend=v*v*(3-2*v);
            x=x+(p.X-x)*blend;
            y=y+(p.Y-y)*blend;
            // Bury the outside of the relaxed lip under the continuous
            // face. A wide, open-mouth skin patch would leave a visible mask.
            z=Front(x,y)+1.5f*(1-v)+.23f*Sin(v*Mesh.Pi)-3.3f*v;
            return new V(x,y,z);
        }
        int Muzzle(bool inside) {
            var m=new Mesh();
            // Material 7/8 own their colour in the fragment shader. Use the
            // spare vec3 to store a true 3D morph target on the same topology.
            m.Grid(160,38,(u,v)=>Contour(u,v,inside),(u,v)=>inside?0x551822:Peach,!inside);
            for(int i=0;i<m.verts.Count;i++){
                var vertex=m.verts[i];
                vertex.c=RelaxedLip(vertex.uv.X,vertex.uv.Y,inside);
                m.verts[i]=vertex;
            }
            return m.Upload(gpu);
        }
        int Incisors() {
            var m=new Mesh();
            for(int side=-1;side<=1;side+=2){
                var tooth=new Mesh();
                tooth.Box(V.Zero,new V(19.6f,17.9f,11.8f),4.1f,0xfffdf6);
                for(int i=0;i<tooth.verts.Count;i++){
                    var a=tooth.verts[i];
                    a.p.X*=1-a.p.Y*.005f;
                    a.p.Z-=.012f*a.p.X*a.p.X+.005f*a.p.Y*a.p.Y;
                    a.n=V.Normalize(a.n+new V(a.p.X*.032f,a.p.Y*.013f,0));
                    tooth.verts[i]=a;
                }
                m.Add(tooth,M.CreateRotationY(side*.34f)*R(-side*.114f)*T(side*16.7f,.68f,49.1f));
            }
            return m.Upload(gpu);
        }
        int Shell() {
            var m=new Mesh();
            // Curved pinna with a real front recess, rolled ivory edge
            // and a broad convex back. The rim follows the taper at the root.
            m.Grid(112,92,(u,v)=>{
                float a=u*2*Mesh.Pi,k=Sin((v-.5f)*Mesh.Pi);
                float r=Pow(Math.Max(0,1-k*k),.463f);
                float x=r*Sin(a),z=r*Cos(a);
                float rim=Mesh.Clamp((.808f-x*x-(k+.052f)*(k+.052f))/.452f);
                float cavity=rim*rim*(3-2*rim);
                return new V(x*(23.9f-7.5f*k),-45+58*k,
                    18.1f*z-5*k*k+10*k-(z>0?10.9f*cavity:0));
            },(u,v)=>White);
            return m.Upload(gpu);
        }
        int Parametric(int columns,int rows){
            var mesh=new Mesh();
            mesh.Grid(columns,rows,(u,v)=>new V(u,v,0),(u,v)=>White);
            return mesh.Upload(gpu);
        }
    }
}
