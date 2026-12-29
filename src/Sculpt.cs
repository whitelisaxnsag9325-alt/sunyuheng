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
            {-70,0,1,1}, {-69,13,14,-11}, {-66,24,24,-22}, {-60,35,35,-35},
            {-51,45,44,-45}, {-39,52,51,-54}, {-24,55.4f,54.8f,-58},
            {-10,55.9f,56,-59},{3,54.2f,55,-58},{16,51.6f,52.6f,-57},
            {31,48,49,-55},{45,44.2f,43,-53},{54,41.2f,35,-51},{61,39.8f,27,-50},
            {67,40.8f,24.5f,-51},{77,45,25.8f,-55},{89,46.5f,27.5f,-62},
            {107,49,30.5f,-68},{123,52.2f,31.6f,-72},{138,51.1f,26,-72},
            {147,46.6f,18,-68},{156,35,7,-61},{162,12,-15,-40},{163,0,-28,-28}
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
            float belly=(float)Math.Exp(-Math.Pow(x/33,2)-Math.Pow((y-112)/37,2));
            return z+2.5f*cheek+4.1f*belly;
        }
        int Sculpt(){
            var m=new Mesh();
            m.Grid(128,152,(u,v)=>{
                float a=u*2*Mesh.Pi, y=46.5f+116.5f*Sin(Mesh.Pi*(v-.5f));
                float x=Section(y,1)*Sin(a), z=Front(x,y);
                if(Cos(a)<0)z=Section(y,3)+.5f*(Section(y,2)-Section(y,3))*(1+Cos(a));
                return new V(x,y,z);
            },(u,v)=>White);
            return m.Upload(gpu);
        }
        // The mouth wraps around the cheeks. Outer edge, vermilion, wet line
        // and inner wall all use the same curve at their shared boundaries.
        static V Contour(float phase,float t,bool cavity) {
            float a=phase*2*Mesh.Pi;
            float u=Signed(Sin(a),.685f),v=Signed(-Cos(a),.743f);
            float k=cavity?0:t;
            float w=(43.8f+6.45f*k)*(cavity?1-t:1);
            float h=(17.3f+12.7f*k)*(cavity?1-t:1);
            float x=w*u*(1-.117f*v);
            float y=19.25f+h*v-7.5f*x*x/(43.8f*43.8f)-2.6f*Mesh.Clamp(v)*Cos(u*4.56f);
            float z=Front(x,y);
            if(cavity)z+=4.4f-41*Pow(t,.49f);
            else {
                float roll=Sin(Mesh.Pi*Pow(t,.65f));
                z+=4.4f*(1-t)+(4.2f-1.85f*v)*roll-.32f*t;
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
                tooth.Box(V.Zero,new V(18.05f,21.7f,11.1f),4.4f,0xfffdf6);
                for(int i=0;i<tooth.verts.Count;i++){
                    var a=tooth.verts[i];
                    a.p.X*=1-a.p.Y*.005f;
                    a.p.Z-=.012f*a.p.X*a.p.X+.005f*a.p.Y*a.p.Y;
                    a.n=V.Normalize(a.n+new V(a.p.X*.032f,a.p.Y*.013f,0));
                    tooth.verts[i]=a;
                }
                m.Add(tooth,M.CreateRotationY(side*.34f)*R(side<0?.123f:-.05f)*T(side*17.5f,2.5f+side*.9f,47.2f));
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
                return new V(x*(20.1f-7.3f*k)+1.45f*Sin(k*3),-38+51*k,
                    14*z-7*k*k+3*k-(z>0?13.7f*cavity:0));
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
