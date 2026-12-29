using System;
using System.IO;
using System.Reflection;
using V=System.Numerics.Vector3;
using M=System.Numerics.Matrix4x4;

namespace Bwaa
{
    internal sealed partial class Scene : IDisposable
    {
        readonly Gpu gpu;
        readonly Desk desk;
        readonly int skin,lip,throat,teeth,tongue,eye,lid,ear,thumb,shadow,arm,glint;
        const int White=0xfffefb;
        const int Peach=0xffc8b5;
        const float DeskScale=.895f;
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
            var m=new Mesh();m.Ball(V.Zero,radii,color,60,44);return m.Upload(gpu);
        }
        internal Scene(){
            gpu=new Gpu(Read("bwaa.vert"),Read("bwaa.frag"));
            try {
                skin=Sculpt(); lip=Muzzle(false); throat=Muzzle(true);
                teeth=Incisors();tongue=Ball(new V(18.6f,9.1f,12.6f),0xe35066);
                eye=Ball(new V(12.8f),0xffffff); ear=Shell();lid=Parametric(64,32);
                arm=Parametric(44,92);
                thumb=Ball(new V(7.6f,9.8f,14.6f),White);
                var plane=new Mesh();
                plane.Grid(1,1,(u,v)=>new V(u-.5f,0,v-.5f),(u,v)=>0x352934);
                shadow=plane.Upload(gpu);
                var flash=new Mesh();
                flash.Grid(4,14,(u,v)=>new V((u-.5f)*10*Pow(Sin(Mesh.Pi*v),.65f),v*30-15,0),(u,v)=>0xff9822);
                glint=flash.Upload(gpu);
                desk=new Desk(gpu);
            }catch { gpu.Dispose(); throw; }
        }
        void Arm(Pose p,M torso,int side){
            V hand=side<0?p.HandL:p.HandR;
            hand.X*=DeskScale;
            float joy=p.Joy, grip=side>0?p.Grip*(1-joy):0;
            float hit=side<0?p.HitL:p.HitR, touch=side<0?p.ContactL:p.ContactR;
            V shoulder=V.Transform(new V(side*23.5f,82,-11),torso);
            V delta=hand-shoulder;
            float yaw=Math.Max(-.72f,Math.Min(.72f,delta.X*.0053f))*(1-joy)*(.99f-grip*.78f);
            float pitch=.026f+joy*1.82f+hit*.045f+.11f*(1-touch);
            M hm=M.CreateRotationX(pitch)*M.CreateRotationY(yaw)*R(side*(joy*.71f+.023f))*
                     M.CreateTranslation(hand);
            V wrist=V.Transform(new V(0,-3.3f,-20),hm);
            float folded=Mesh.Clamp(1-(wrist-shoulder).Length()/162);
            V elbow=V.Lerp(shoulder,wrist,.48f);
            elbow.X+=side*(12+36*folded)*(1-.68f*joy);
            elbow.Y+=7+6*folded+12*joy;
            elbow.Z-=7+folded*7;
            // Keep the inside reach in front of the near flank. Solving only
            // in the image plane lets the wrist disappear behind the belly.
            V center=V.Transform(new V(0,102,0),torso);
            float inward=Mesh.Clamp((89-(wrist.X-center.X)*side)/70)*(1-joy);
            float outside=side*(elbow.X-center.X);
            elbow.X+=side*Math.Max(0,65-outside)*inward;
            elbow.Z+=Math.Max(0,48-elbow.Z)*inward;
            elbow.Y-=Math.Max(0,elbow.Z-22)*.19f*inward;
            gpu.Limb(new M(shoulder.X,shoulder.Y,shoulder.Z,grip,elbow.X,elbow.Y,elbow.Z,joy,
                           wrist.X,wrist.Y,wrist.Z,touch,hand.X,hand.Y,hand.Z,hit));
            gpu.Draw(arm,hm,14,side);
            M joint=M.CreateRotationY(-side*(.15f+grip*.25f))*R(-side*.18f)*T(-side*18.9f,-2.4f-joy*3.5f,6+grip*3);
            gpu.Draw(thumb,joint*hm,15,side);
        }
        M EarBase(int side){
            float angle=side*(side<0?.301f:.438f)+(side<0?earLeft:earRight);
            return M.CreateRotationY(side*.16f)*R(angle)*T(22*side,-58,-5);
        }
        float earLeft,earRight;
        // Support of the ear in screen Y. Allow for the raised outer rim,
        // asymmetric tips and forward flex, without scaling the whole model.
        static float EarTop(M m) {
            float x=m.M12+.44f*m.M13,y=m.M22+.44f*m.M23,z=m.M32+.44f*m.M33;
            float cap=(float)Math.Sqrt(625*x*x+2601*y*y+225*z*z);
            return m.M42+.44f*m.M43-38*y-cap-5*Math.Abs(x)-13*Math.Abs(z);
        }
        internal void Render(IntPtr dst,int size,Pose p){
            gpu.Begin(size,size,2);
            Acting acting=p.Expression;
            float reach=acting.Reach;
            float cx=-16+p.Lean*32+reach*18+acting.Push*8;
            float cy=201-2.15f*p.Breath-13*p.Bang+reach*2;
            float turn=p.Lean*(1.28f-.55f*acting.Typing)+.06f*Sin(p.Time*1.5f)+.026f;
            M rest=S(1.231f,1.108f,1.221f);
            M view=M.CreateRotationX(.4145f);
            M face=rest*M.CreateRotationY(turn)*M.CreateRotationX(-p.Nod*(.89f-.44f*acting.Typing)-.064f*acting.Typing)*
                   R((p.Sway+acting.Tilt)*(1-.53f*acting.Typing)+.042f*reach)*view*T(cx,cy+9.68f,-28);
            earLeft=acting.EarL;earRight=acting.EarR;
            float edge=Math.Min(EarTop(EarBase(-1)*face),EarTop(EarBase(1)*face));
            float gap=10-edge;
            float shift=.5f*(gap+(float)Math.Sqrt(gap*gap+9));
            face.M42+=shift;cy+=shift;
            // The pelvis remains behind the middle of the keyboard. The chest
            // pivots from that support as the shoulder carries the forearm.
            M torso=T(0,-136,0)*S(1.248f,1.121f+p.Breath*.006f,1.201f)*
                    M.CreateRotationY(-.15f*reach)*R(.12f*reach+.04f*acting.Push)*view*
                    T(-16+12*reach+acting.Push*9,365.1f-5*p.Bang,2);
            float glance=acting.Typing*.68f;
            float keys=(p.HandL.X+p.HandR.X+67)/205;
            gpu.State(new M(p.LookX*(1-glance)+keys*glance,p.LookY*(1-glance)+.66f*glance,p.Blink,p.Joy, p.Bang,p.Flare,p.Breath,p.Time,
                p.HandL.X,p.HandL.Y,p.HandL.Z,p.ContactL,p.HandR.X,p.HandR.Y,p.HandR.Z,p.ContactR));
            gpu.Rig(torso,acting.Values);
            gpu.Blend(true);
            gpu.Draw(shadow,S(260,1,130)*T(-13,388,-8),3,.26f);
            gpu.Blend(false);
            gpu.Draw(skin,face,6,0);
            for(int side=-1;side<=1;side+=2) {
                M baseEar=EarBase(side)*face;
                gpu.Draw(ear,baseEar,11,side);
            }
            gpu.Draw(throat,face,8,0);
            gpu.Draw(lip,face,7,0);
            gpu.Draw(teeth,face,9,0);
            gpu.Draw(tongue,M.CreateRotationX(-.19f)*R(.096f)*T(1.6f,35.5f,32.8f)*face,10,0);
            for(int side=-1;side<=1;side+=2) {
                M center=T(side*38.35f,-23.9f+side*.35f,45.9f)*face;
                gpu.Draw(eye,center,13,side);
                gpu.Draw(lid,center,18,side);
                gpu.Draw(lid,center,19,side);
                if(p.Flare>.01f){
                    for(int i=0;i<3;i++){
                        float h=p.Flare*(i==1?1:.7f);
                        float a=side*(1.008f+.353f*i);
                        gpu.Draw(glint,S(h,h,1)*T(0,-78-23*p.Flare,0)*R(a)*T(cx,cy+55,-150),17,0);
                    }
                }
            }
            desk.Draw(p);
            Arm(p,torso,-1); Arm(p,torso,1);
            gpu.End(dst);
        }
        public void Dispose(){gpu.Dispose();}
    }
}
