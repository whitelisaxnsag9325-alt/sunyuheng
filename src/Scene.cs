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
        readonly int skin,lip,throat,teeth,tongue,eye,lid,ear,thumb,shadow,arm,glint,foot,tail,headset;
        const int White=0xfffdf9;
        const int Peach=0xf4c7b9;
        internal const int DefaultView=15;
        internal const float ViewStep=-Mesh.Pi/8;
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
                skin=Sculpt(); foot=Foot();tail=Ball(new V(15,15.5f,15.5f),White); lip=Muzzle(false); throat=Muzzle(true);
                teeth=Incisors();tongue=Ball(new V(23.7f,9.5f,11.5f),0xd57975);
                eye=Ball(new V(12.68f),0xffffff); ear=Shell();lid=Parametric(64,32);headset=Headset();
                arm=Parametric(44,92);
                thumb=Ball(new V(7.6f,9.8f,14.6f),White);
                var plane=new Mesh();
                plane.Grid(1,1,(u,v)=>new V(u-.5f,0,v-.5f),(u,v)=>0x352934);
                shadow=plane.Upload(gpu);
                var flash=new Mesh();
                flash.Grid(4,14,(u,v)=>new V((u-.5f)*10*Pow(Sin(Mesh.Pi*v),.65f),v*30-15,0),(u,v)=>0xffad56);
                glint=flash.Upload(gpu);
                desk=new Desk(gpu);
            }catch { gpu.Dispose(); throw; }
        }
        M EarBase(int side){
            float angle=side*(side<0?.325f:.227f)+(side<0?earLeft:earRight);
            return M.CreateRotationY(side*.13f)*R(angle)*T(22*side,-56,-17);
        }
        float earLeft,earRight;
        // Bound the tips in world space before the camera moves. Switching
        // views must never change the pose or the skull's vertical motion.
        static float EarTop(M m) {
            float x=m.M12,y=m.M22,z=m.M32;
            float cap=(float)Math.Sqrt(625*x*x+3364*y*y+225*z*z);
            return m.M42-45*y-cap-5*Math.Abs(x)-22*Math.Abs(z);
        }
        internal void Render(IntPtr dst,int size,Pose p,bool props=true,float orbit=0,bool deskView=false){
            gpu.Begin(size,size,2);
            Acting acting=p.Expression;
            float reach=acting.Reach;
            float beat=acting.Strike;
            float cx=-12+22*p.Lean+reach*14+acting.Push*8+acting.Shift*3;
            float cy=218-3.25f*p.Breath-14*p.Bang+reach*2+4*beat;
            float turn=p.Lean*(1.33f-.51f*acting.Typing)+.049f*Sin(p.Time*1.5f)+.026f;
            // Pivot below the jaw. Filtering the movement of this pivot separately
            // from the eyes keeps a quick look from translating the whole neck.
            M rest=S(1.285f,1.202f,1.247f);
            M rotate=M.CreateRotationY(turn)*M.CreateRotationX(.075f-acting.Pitch-.058f*acting.Typing)*
                     R((p.Sway+acting.Tilt)*(1-.39f*acting.Typing)+.035f*reach);
            M face=rest*T(0,-45,0)*rotate*T(cx,cy+45,7);
            earLeft=acting.EarL;earRight=acting.EarR;
            float edge=Math.Min(EarTop(EarBase(-1)*face),EarTop(EarBase(1)*face));
            float gap=19-edge;
            float shift=.5f*(gap+(float)Math.Sqrt(gap*gap+9));
            face.M42+=shift;cy+=shift;
            // Planted lower legs and a breathing chest share a bind pose.
            // Weights fade out across the hips; the feet never slide on turns.
            M pelvis=T(0,-136,0)*S(1.305f,1.14f,1.17f)*T(-12,351,-5);
            float roll=.107f*reach+.065f*acting.Push+.048f*acting.Shift+.19f*p.Lean;
            M torso=T(0,-136,0)*S(1.305f+.012f*p.Breath,.964f+.017f*p.Breath+.082f*p.Bang-.033f*beat,1.17f)*
                    M.CreateRotationY(.13f*reach+.24f*p.Lean)*R(roll)*
                    T(-12+5*reach+acting.Push*4,351-3*p.Bang,-5);
            float glance=acting.Typing*.68f;
            float keys=(p.HandL.X+p.HandR.X+67)/205;
            float c=Cos(orbit),s=Sin(orbit);
            // Fit the mat at oblique angles. The reference pass keeps a
            // constant magnification and shallower elevation for comparison.
            float extent=238*DeskScale*Math.Abs(c)+158.5f*Math.Abs(s);
            float zoom=deskView?.83f:props?Math.Min(1.06f,245/extent):1.18f;
            gpu.State(new M(p.LookX*(1-glance)+keys*glance,p.LookY*(1-glance)+.66f*glance,p.Blink,p.Joy, p.Bang,p.Flare,p.Breath,p.Time,
                c,s,deskView?.107f:props?.206f:0,zoom,p.Wave(-1),p.Wave(1),DeskDrop,DeskScale));
            gpu.Rig(torso,acting.Values);
            gpu.Limb(pelvis);
            if(props){
                desk.DrawMat();
                gpu.Blend(true);
                gpu.Draw(shadow,S(286,1,202)*T(-12,405-DeskDrop,-4),3,.35f);
                for(int i=-1;i<=1;i+=2)
                    gpu.Draw(shadow,S(117,1,113)*T((-12+i*32)/DeskScale,405-DeskDrop,3),3,.53f);
                gpu.Blend(false);
            }
            gpu.Draw(skin,face,6,0);
            for(int i=-1;i<=1;i+=2)
                gpu.Draw(foot,S(i,1,1)*pelvis,12,i);
            gpu.Draw(tail,T(2*acting.Shift,158-1.4f*p.Breath,-63)*pelvis,16,0);
            for(int side=-1;side<=1;side+=2) {
                M baseEar=EarBase(side)*face;
                gpu.Draw(ear,baseEar,11,side);
            }
            gpu.Draw(headset,face,20,0);
            gpu.Draw(throat,face,8,0);
            gpu.Draw(lip,face,7,0);
            gpu.Draw(teeth,face,9,0);
            gpu.Draw(tongue,M.CreateRotationX(-.08f)*R(.05f)*T(-1.6f,37.9f,29.3f)*face,10,0);
            for(int side=-1;side<=1;side+=2) {
                M center=side<0 ? S(.963f,.975f,.978f)*T(-36.2f,-21.6f,47.7f)*face
                                : S(.979f,.985f,.99f)*T(36.8f,-21.1f,47.45f)*face;
                gpu.Draw(eye,center,13,side);
                gpu.Draw(lid,center,18,side);
                gpu.Draw(lid,center,19,side);
                if(props && p.Flare>.01f){
                    for(int i=0;i<3;i++){
                        float h=p.Flare*(i==1?1:.7f);
                        float a=side*(.952f+.29f*i);
                        gpu.Draw(glint,S(h,h,1)*T(0,-105-21*p.Flare,0)*R(a)*
                                 M.CreateRotationY(-orbit)*T(cx,cy-3,3),17,0);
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
