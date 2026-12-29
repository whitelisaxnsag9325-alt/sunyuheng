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
        readonly int skin,lip,throat,teeth,tongue,eye,lid,ear,thumb,shadow,arm,glint,foot,tail;
        const int White=0xfffdf9;
        const int Peach=0xf4c7b9;
        // Shared with the vertex shader, so pads, pressed switches and their
        // occlusion planes always receive the same stage translation.
        const float DeskScale=.895f, DeskDrop=25;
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
                skin=Sculpt(); foot=Foot();tail=Ball(new V(14.7f,15.5f,14.7f),White); lip=Muzzle(false); throat=Muzzle(true);
                teeth=Incisors();tongue=Ball(new V(18.2f,9.8f,13.2f),0xb94850);
                eye=Ball(new V(12.68f),0xffffff); ear=Shell();lid=Parametric(64,32);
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
        M EarBase(int side){
            float angle=side*(side<0?.322f:.436f)+(side<0?earLeft:earRight);
            return M.CreateRotationY(side*.16f)*R(angle)*T(22*side,-57,-5);
        }
        float earLeft,earRight;
        // Support of the ear in screen Y. Allow for the raised outer rim,
        // asymmetric tips and forward flex, without scaling the whole model.
        static float EarTop(M m) {
            float x=m.M12+.44f*m.M13,y=m.M22+.44f*m.M23,z=m.M32+.44f*m.M33;
            float cap=(float)Math.Sqrt(625*x*x+2601*y*y+225*z*z);
            return m.M42+.44f*m.M43-38*y-cap-5*Math.Abs(x)-13*Math.Abs(z);
        }
        internal void Render(IntPtr dst,int size,Pose p,bool props=true,float orbit=0){
            gpu.Begin(size,size,2);
            Acting acting=p.Expression;
            float reach=acting.Reach;
            float beat=acting.Strike;
            float cx=-16+22*p.Lean+reach*14+acting.Push*8+acting.Shift*3;
            float cy=194-3.25f*p.Breath-14*p.Bang+reach*2+4*beat;
            float turn=p.Lean*(1.33f-.51f*acting.Typing)+.049f*Sin(p.Time*1.5f)+.026f;
            // Pivot below the jaw. Filtering the movement of this pivot separately
            // from the eyes keeps a quick look from translating the whole neck.
            M rest=S(1.177f,1.075f,1.15f);
            M view=M.CreateRotationX(.4145f);
            M rotate=M.CreateRotationY(turn)*M.CreateRotationX(-acting.Pitch-.058f*acting.Typing)*
                     R((p.Sway+acting.Tilt)*(1-.39f*acting.Typing)+.035f*reach);
            M face=rest*T(0,-40,0)*rotate*T(0,40,0)*view*
                   T(cx,cy*.8378f+56.38f,cy*.36863f-128.14f);
            earLeft=acting.EarL;earRight=acting.EarR;
            float edge=Math.Min(EarTop(EarBase(-1)*face),EarTop(EarBase(1)*face));
            float gap=10-edge;
            float shift=.5f*(gap+(float)Math.Sqrt(gap*gap+9));
            face.M42+=shift;cy+=shift;
            // Planted lower legs and a breathing chest share a bind pose.
            // Weights fade out across the hips; the feet never slide on turns.
            M pelvis=T(0,-136,0)*S(1.183f,1.07f,1.155f)*view*T(-16,344,2);
            float roll=.107f*reach+.065f*acting.Push+.048f*acting.Shift+.19f*p.Lean;
            M torso=T(0,-136,0)*S(1.183f+.012f*p.Breath,1.07f+.017f*p.Breath+.082f*p.Bang-.033f*beat,1.155f)*
                    M.CreateRotationY(.13f*reach+.24f*p.Lean)*R(roll)*view*
                    T(-16+5*reach+acting.Push*4,344-3*p.Bang,2);
            float glance=acting.Typing*.68f;
            float keys=(p.HandL.X+p.HandR.X+67)/205;
            gpu.State(new M(p.LookX*(1-glance)+keys*glance,p.LookY*(1-glance)+.66f*glance,p.Blink,p.Joy, p.Bang,p.Flare,p.Breath,p.Time,
                Cos(orbit),Sin(orbit),orbit==0?0:1,0,p.Wave(-1),p.Wave(1),DeskDrop,DeskScale));
            gpu.Rig(torso,acting.Values);
            gpu.Limb(pelvis);
            if(props){
                gpu.Blend(true);
                gpu.Draw(shadow,S(250,1,105)*T(-16,405-DeskDrop,0),3,.21f);
                for(int i=-1;i<=1;i+=2)
                    gpu.Draw(shadow,S(94,1,52)*T((-16+i*32)/DeskScale,405-DeskDrop,0),3,.46f);
                gpu.Blend(false);
            }
            gpu.Draw(skin,face,6,0);
            for(int i=-1;i<=1;i+=2)
                gpu.Draw(foot,S(i,1,1)*pelvis,12,i);
            gpu.Draw(tail,T(2+2*acting.Shift,132-1.4f*p.Breath,-64)*pelvis,16,0);
            for(int side=-1;side<=1;side+=2) {
                M baseEar=EarBase(side)*face;
                gpu.Draw(ear,baseEar,11,side);
            }
            gpu.Draw(throat,face,8,0);
            gpu.Draw(lip,face,7,0);
            gpu.Draw(teeth,face,9,0);
            gpu.Draw(tongue,M.CreateRotationX(-.19f)*R(.085f)*T(-1.6f,36.9f,32.8f)*face,10,0);
            for(int side=-1;side<=1;side+=2) {
                M center=side<0 ? S(.982f,.992f,.99f)*T(-38.42f,-25.05f,47.7f)*face
                                : T(39.04f,-24.18f,47.14f)*face;
                gpu.Draw(eye,center,13,side);
                gpu.Draw(lid,center,18,side);
                gpu.Draw(lid,center,19,side);
                if(props && p.Flare>.01f){
                    for(int i=0;i<3;i++){
                        float h=p.Flare*(i==1?1:.7f);
                        float a=side*(1.008f+.353f*i);
                        gpu.Draw(glint,S(h,h,1)*T(0,-78-23*p.Flare,0)*R(a)*T(cx,cy+55,-150),17,0);
                    }
                }
            }
            if(props)desk.Draw(p);
            Arm(p,torso,-1); Arm(p,torso,1);
            gpu.End(dst);
        }
        public void Dispose(){gpu.Dispose();}
    }
}
