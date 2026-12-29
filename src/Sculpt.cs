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
            {-70,0,1,1}, {-69,12,13,-12}, {-66,23,24,-24}, {-60,35,35,-36},
            {-51,45,44,-46}, {-39,52,51,-55}, {-24,55.8f,54.8f,-60},
            {-10,56.5f,56,-61},{3,55.4f,55,-60},{16,53,52.6f,-57},
            {31,49.3f,49,-52},{44,45.1f,43,-46},{53,41.4f,36.5f,-42},
            {60,39.4f,33,-41},{65,40.4f,33,-42},{74,46,34.8f,-46},
            {84,47.4f,38,-49},{96,48.5f,41,-53},{112,52.2f,44.5f,-57},
            {125,53.4f,44,-58.5f},{138,51.8f,40.6f,-56},{149,48.4f,34,-50},
            {157,42,24,-42},{162,33,14,-34},{165,20,5,-21},{166,0,-8,-8}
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
            return z+front*(4.3f*cheek+6.8f*belly);
        }
        int Sculpt(){
            var m=new Mesh();
            m.Grid(128,152,(u,v)=>{
                float a=u*2*Mesh.Pi, y=48+118*Sin(Mesh.Pi*(v-.5f));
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
            float[,] profile={
                {126, 0, 0,-7},{134,19,22,-7},{143,24.1f,27,-6.5f},
                {153,24.2f,28,-5.7f},{164,23.1f,27,-4.4f},{172,22.2f,27.3f,-3.4f},
                {178,22.1f,28,-2.9f},{181,21.7f,27.5f,-2.7f},{183,20,25,-2.7f},
                {183.35f,15,20,-2.7f},{183.35f,0,0,-2.7f}
            };
            m.Grid(64,52,(u,v)=>{
                float t=v*(profile.GetLength(0)-1);
                int i=Math.Min((int)t,profile.GetLength(0)-2);
                float a=u*Mesh.Pi*2;
                V pos=V.Zero;
                for(int c=0;c<4;c++){
                    float prev=profile[Math.Max(0,i-1),c],next=profile[Math.Min(i+2,profile.GetLength(0)-1),c];
                    float start=profile[i,c],end=profile[i+1,c],k=t-i;
                    float val=start+(end-start)*k*k*(3-2*k)+.5f*k*(1-k)*((end-prev)*(1-k)-(next-start)*k);
                    if(c==0)pos.Y=val;
                    if(c==1)pos.X=val*Signed(Sin(a),.91f);
                    if(c==2)pos.Z=val*Signed(Cos(a),.91f);
                    if(c==3)pos.Z+=val;
                }
                float inner=Mesh.Clamp(-pos.X/22), arch=Mesh.Clamp((175-pos.Y)/12);
                pos.X+=25.7f+.083f*(pos.Y-152)+.102f*pos.Z-2.28f*inner*arch*arch;
                return pos;
            },(u,v)=>White);
            return m.Upload(gpu);
        }
        // The mouth wraps around the cheeks. Outer edge, vermilion, wet line
        // and inner wall all use the same curve at their shared boundaries.
        static V Contour(float phase,float t,bool cavity) {
            float a=phase*2*Mesh.Pi;
            float u=Signed(Sin(a),.714f),v=Signed(-Cos(a),.765f);
            float k=cavity?0:t;
            float w=(44.2f+6.1f*k)*(cavity?1-t:1);
            float h=(17.7f+12.6f*k)*(cavity?1-t:1);
            float x=w*u*(1-.115f*v);
            float q=x/44.2f;
            // Independently lifted corners, a slightly sagging upper lip
            // and an off-centre, two-lobed lower lip.
            float y=19.6f+h*v-8.1f*q*q+.72f*q+.64f*Sin(q*3.2f)
                   -2.8f*Mesh.Clamp(v)*Cos(q*5.16f+.45f)+.38f*Mesh.Clamp(-v)*Cos(q*4.2f);
            float z=Front(x,y);
            if(cavity)z+=5.3f-43*Pow(t,.49f);
            else {
                float roll=Sin(Mesh.Pi*Pow(t,.65f));
                z+=5.3f*(1-t)+(4.95f-2.4f*v)*roll-.32f*t;
            }
            return new V(x,y,z);
        }
        int Muzzle(bool inside) {
            var m=new Mesh();
            m.Grid(160,38,(u,v)=>Contour(u,v,inside),(u,v)=>inside?0x551822:Peach,!inside);
            return m.Upload(gpu);
        }
        int Incisors() {
            var m=new Mesh();
            for(int side=-1;side<=1;side+=2){
                var tooth=new Mesh();
                tooth.Box(V.Zero,new V(side<0?19.1f:18.6f,side<0?22.7f:20.6f,11.1f),4.4f,0xfffdf6);
                for(int i=0;i<tooth.verts.Count;i++){
                    var a=tooth.verts[i];
                    a.p.X*=1-a.p.Y*.005f;
                    a.p.Z-=.012f*a.p.X*a.p.X+.005f*a.p.Y*a.p.Y;
                    a.n=V.Normalize(a.n+new V(a.p.X*.032f,a.p.Y*.013f,0));
                    tooth.verts[i]=a;
                }
                m.Add(tooth,M.CreateRotationY(side*.34f)*R(side<0?.204f:-.107f)*T(side*17.35f,3.9f+side*.76f,48.2f));
            }
            return m.Upload(gpu);
        }
        int Shell() {
            var m=new Mesh();
            m.Grid(88,78,(u,v)=>{
                float a=u*2*Mesh.Pi,k=Sin((v-.5f)*Mesh.Pi);
                float r=Pow(Math.Max(0,1-k*k),.452f);
                float x=r*Sin(a),z=r*Cos(a);
                float rim=Mesh.Clamp(1-(x*x+(k+.025f)*(k+.025f))*1.42f);
                float cavity=rim*rim*(3-2*rim);
                return new V(x*(21.35f-6.45f*k)+1.45f*Sin(k*3),-38+51*k,
                    15.6f*z-10*k*k+4*k-(z>0?10.7f*cavity:0));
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
