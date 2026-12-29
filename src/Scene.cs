using System;
using System.IO;
using System.Reflection;
using V=System.Numerics.Vector3;
using M=System.Numerics.Matrix4x4;

namespace Bwaa
{
    internal sealed class Scene : IDisposable
    {
        readonly Gpu gpu;
        readonly Desk desk;
        readonly int head,lip,throat,teeth,tongue,eye,ear,body,palm,thumb,shadow,arm,sole,glint;
        const int White=0xfffefe;
        const int Peach=0xffcab7;
        static float Sin(float v){return (float)Math.Sin(v);}
        static float Cos(float v){return (float)Math.Cos(v);}
        static float Pow(float v,float p){return (float)Math.Pow(Math.Abs(v),p);}
        static float Signed(float v,float p){return Math.Sign(v)*Pow(v,p);}
        static M T(float x,float y,float z){return M.CreateTranslation(x,y,z);}
        static M S(float x,float y,float z){return M.CreateScale(x,y,z);}
        static M R(float a){return M.CreateRotationZ(a);}
        static string Read(string name) {
            using(var reader=new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream(name)))return reader.ReadToEnd();
        }
        internal string Info{get{return gpu.Info;}}
        int Ball(V radii,int color) {
            var m=new Mesh();m.Ball(V.Zero,radii,color,52,32);return m.Upload(gpu);
        }
        internal Scene(){
            gpu=new Gpu(Read("bwaa.vert"),Read("bwaa.frag"));
            try {
                head=Skull(); lip=Muzzle(false); throat=Muzzle(true);
                teeth=Incisors();tongue=Ball(new V(20,10.3f,11.5f),0xe24e62);
                eye=Ball(new V(14.9f),Peach); ear=Shell();
                body=Torso();
                var tube=new Mesh();
                tube.Grid(28,32,(u,v)=>new V(Cos(u*Mesh.Pi*2),v,Sin(u*Mesh.Pi*2)),(u,v)=>White);
                arm=tube.Upload(gpu);
                palm=Ball(new V(21.3f,18.1f,23.5f),White);
                thumb=Ball(new V(8.25f,10.5f,12.5f),White);
                sole=Ball(new V(21,20,30),White);
                var plane=new Mesh();
                plane.Grid(1,1,(u,v)=>new V(u-.5f,0,v-.5f),(u,v)=>0x3c2939);
                shadow=plane.Upload(gpu);
                var flash=new Mesh();
                flash.Grid(4,14,(u,v)=>new V((u-.5f)*12*Pow(Sin(Mesh.Pi*v),.65f),v*35-17,0),(u,v)=>0xffa32d);
                glint=flash.Upload(gpu);
                desk=new Desk(gpu);
            }catch { gpu.Dispose(); throw; }
        }
        // Transverse sections measured in the face's frontal coordinate system.
        // Top, temples and lower jaw use different slopes to keep the pear silhouette.
        static float Radius(float y){
            float h=y<0 ? 69 : 74;
            return Pow(Math.Max(0,1-Pow(y/h,y<0?2.3f:2.85f)),y<0?.46f:.41f);
        }
        static float Width(float y){return (55.6f-.096f*y)*Radius(y);}
        static float Front(float x,float y) {
            float u=x/Math.Max(.1f,Width(y));
            return 56*Radius(y)*Pow(Math.Max(0,1-u*u),.5f);
        }
        int Skull(){
            var m=new Mesh();
            m.Grid(104,74,(u,v)=>{
                float a=u*2*Mesh.Pi,y=2.5f+71.5f*Sin(Mesh.Pi*(v-.5f));
                return new V(Width(y)*Sin(a),y,56*Radius(y)*Cos(a));
            },(u,v)=>White);
            return m.Upload(gpu);
        }
        // A continuous rolled lip around an actual recess. The outer and inner
        // rings share a boundary with the inset, including when the jaw opens.
        static V Contour(float phase,float t,bool inside) {
            float a=phase*2*Mesh.Pi;
            float u=Signed(Sin(a),.71f),v=Signed(-Cos(a),.755f);
            float w=inside ? 44.7f*(1-t) : 44.7f+6.6f*t;
            float h=inside ? 18.1f*(1-t) : 18.1f+13*t;
            float x=u*w*(1-.10f*v);
            float y=18+v*h-6.8f*x*x/(44.7f*44.7f)-2.8f*Mesh.Clamp(v)*Cos(u*4.5f);
            float z=Front(x,y);
            if(inside)z+=2.9f-38*Pow(t,.50f);
            else z+=2.9f*(1-t)+4.2f*Sin((float)Math.PI*Pow(t,.68f))-.28f*t;
            return new V(x,y,z);
        }
        int Muzzle(bool inside) {
            var m=new Mesh();
            m.Grid(144,28,(u,v)=>Contour(u,v,inside),(u,v)=>inside ? 0x551822:Peach,!inside);
            return m.Upload(gpu);
        }
        int Incisors() {
            var m=new Mesh();
            for(int side=-1;side<=1;side+=2){
                var t=new Mesh();
                t.Box(V.Zero,new V(17.7f,20.6f,10.4f),3.9f,0xfffdf4);
                m.Add(t,M.CreateRotationY(side*.33f)*R(-side*.055f)*T(side*18,1.2f,47.0f));
            }
            return m.Upload(gpu);
        }
        int Shell() {
            var m=new Mesh();
            m.Grid(80,64,(u,v)=>{
                float a=u*2*Mesh.Pi,k=Sin((v-.5f)*Mesh.Pi);
                float r=Pow(Math.Max(0,1-k*k),.43f);
                float x=r*Sin(a),z=r*Cos(a);
                float hollow=Mesh.Clamp(1-(x*x+k*k)*1.55f);
                return new V(x*(21.5f-5.9f*k),-37+52*k,14*z-9*k*k-(z>0?14*hollow*hollow:0));
            },(u,v)=>White);
            return m.Upload(gpu);
        }
        int Torso(){
            var m=new Mesh();
            m.Grid(72,52,(u,v)=>{
                float a=u*2*Mesh.Pi,b=Sin((v-.5f)*Mesh.Pi);
                float f=Pow(1-Pow(b,2.68f),.425f);
                return new V(Sin(a)*f*(58+6*b),b*81,Cos(a)*f*52);
            },(u,v)=>White);
            return m.Upload(gpu);
        }
        internal void Render(IntPtr dst,int size,Pose p){
            gpu.Begin(size,size,2);
            float reach=p.Grip*(1-p.Joy);
            float cx=-18+p.Lean*41+reach*16, cy=207-2.4f*p.Breath-17*p.Bang+reach*2, cz=12;
            M face=S(1.235f,1.129f,1.235f)*M.CreateRotationY(p.Lean)*M.CreateRotationX(-p.Nod)*
                   R(p.Sway+.034f*reach)*M.CreateRotationX(.4145f)*T(cx,cy,cz);
            float ty=320-p.Breath-10*p.Bang;
            M bodyMx=S(1+.008f*p.Breath,1+.016f*p.Breath,1+.008f*p.Breath)*R(.095f*reach)*T(-18+p.Lean*13+reach*9,ty,-15);
            var data=new M(p.LookX,p.LookY,p.Blink,p.Joy, p.Bang,p.Flare,p.Breath,p.Time,
                           p.HandL.X,p.HandL.Y,p.HandL.Z,p.Grip, p.HandR.X,p.HandR.Y,p.HandR.Z,p.Ear);
            gpu.State(data);
            gpu.Blend(true);
            gpu.Draw(shadow,S(248,1,130)*T(-16,396,-10),3,.28f);
            gpu.Blend(false);
            gpu.Draw(body,bodyMx,12,0);
            for(int side=-1;side<=1;side+=2) {
                gpu.Draw(sole,M.CreateRotationY(.2f*side)*T(-18+side*31+reach*4,378,-1),5,0);
                float angle=side*(side<0?.242f:.39f)+p.Ear+.15f*side*p.Flare;
                M baseEar=M.CreateRotationY(side*.09f)*R(angle)*T(22*side,-58,-7)*face;
                gpu.Draw(ear,baseEar,11,side);
            }
            gpu.Draw(head,face,6,0);
            gpu.Draw(throat,face,8,0);
            gpu.Draw(lip,face,7,0);
            gpu.Draw(teeth,face,9,0);
            gpu.Draw(tongue,T(1,34.0f,35.1f)*face,10,0);
            for(int side=-1;side<=1;side+=2) {
                gpu.Draw(eye,T(side*37.7f,-23,45.5f)*face,13,side);
                if(p.Flare>.01f){
                    for(int i=0;i<3;i++){
                        float h=p.Flare*(i==1?1:.7f);
                        float a=side*(1.02f+.387f*i);
                        gpu.Draw(glint,S(h,h,1)*T(0,-76-23*p.Flare,0)*R(a)*T(cx,cy-11,0),17,0);
                    }
                }
            }
            desk.Draw(p);
            for(int side=-1;side<=1;side+=2) {
                V hand=side<0?p.HandL:p.HandR;
                V shoulder=V.Transform(new V(side*38,-30,3),bodyMx);
                gpu.Draw(arm,M.CreateTranslation(shoulder),14,side);
                float q=side>0?p.Grip:0;
                M hm=S(1-.04f*q,1-.045f*q,1+.07f*q)*M.CreateRotationX(.075f+p.Joy*1.75f)*
                    M.CreateRotationY(-side*.19f)*R(side*(.065f-p.Joy*.52f))*M.CreateTranslation(hand);
                gpu.Draw(palm,hm,15,side);
                gpu.Draw(thumb,R(side*.34f)*T(-side*18.8f,1,6)*hm,5,0);
            }
            gpu.End(dst);
        }
        public void Dispose(){gpu.Dispose();}
    }
}
