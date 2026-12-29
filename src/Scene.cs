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
        readonly int skin,lip,throat,teeth,tongue,eye,lid,ear,shadow,arm,glint,foot,tail,headset;
        const int White=0xfffdf9;
        const int Peach=0xf4c7b9;
        // Keep the original sixteen indices, plus a shallower three-quarter
        // view halfway between the former default and the front.
        internal const int DefaultView=16, ViewCount=17;
        static int ViewUnits(int index){return index==DefaultView ? 31 : 2*index;}
        internal static float ViewDegrees(int index){return ViewUnits(index)*11.25f;}
        internal static float Orbit(int index){return -ViewUnits(index)*Mesh.Pi/16;}
        // Desk coordinates follow the seated rabbit. Its right is screen
        // left in the front view. Share the signed scale with the shader.
        internal const float DeskScale=-.865f, DeskHeight=.86f, DeskDepth=.742f;
        internal const float KeyPlane=306.8f;
        internal static V OnDesk(V point) {
            return new V(point.X*DeskScale, KeyPlane+(point.Y-350)*DeskHeight, point.Z*DeskDepth);
        }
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
                skin=Sculpt(); foot=Foot();tail=Ball(new V(15.8f,17,16.3f),White); lip=Muzzle(false); throat=Muzzle(true);
                teeth=Incisors();tongue=Ball(new V(14.1f,9.7f,10.5f),0xc95764);
                eye=Ball(new V(12.68f),0xffffff); ear=Shell();lid=Parametric(64,32);headset=Headset();
                arm=Parametric(80,136);
                var plane=new Mesh();
                plane.Grid(1,1,(u,v)=>new V(u-.5f,0,v-.5f),(u,v)=>0x352934);
                shadow=plane.Upload(gpu);
                var flash=new Mesh();
                flash.Grid(4,14,(u,v)=>new V((u-.5f)*10*Pow(Sin(Mesh.Pi*v),.65f),v*30-15,0),(u,v)=>0xffad56);
                glint=flash.Upload(gpu);
                desk=new Desk(gpu);
            }catch { gpu.Dispose(); throw; }
        }
        static M EarBase(int side,float bias){
            float angle=side*.389f+bias;
            return M.CreateRotationY(side*.18f)*R(angle)*T(25.25f*side,-60.9f,-13);
        }
        // Bound the tips in world space before the camera moves. Switching
        // views must never change the pose or the skull's vertical motion.
        static float EarTop(M m) {
            float x=m.M12,y=m.M22,z=m.M32;
            float cap=(float)Math.Sqrt(676*x*x+3364*y*y+324*z*z);
            return m.M42-45*y-cap-5*Math.Abs(x)-22*Math.Abs(z);
        }
        internal static M Torso(Pose p){
            Acting acting=p.Expression;
            float reach=acting.Reach,beat=acting.Strike;
            float roll=-.065f*reach+.065f*acting.Push+.048f*acting.Shift+.19f*p.Lean+p.Show.Shoulder;
            float load=p.Carry.Impact-.4f*p.Carry.Height;
            return T(0,-136,0)*S(1.2f+.012f*p.Breath+.018f*load,1.026f+.017f*p.Breath+.082f*p.Bang-.033f*beat-.049f*load,1.205f)*
                    M.CreateRotationY(-.13f*reach+.24f*p.Lean)*R(roll)*
                    T(-6*reach+acting.Push*23,351-3*p.Bang,-9+7*reach+14*acting.Forward+5*acting.Push);
        }
        internal static M Head(Pose p,float orbit,out float earLeft,out float earRight)
        {
            Acting acting=p.Expression;
            float reach=acting.Reach;
            float beat=acting.Strike;
            float cx=22*p.Lean-reach*10+acting.Push*14+acting.Shift*3;
            float cy=214.5f-3.25f*p.Breath-14*p.Bang+reach*2+4*beat;
            float turn=p.Lean*(1.33f-.51f*acting.Typing)+.036f*(1-p.Show.Sleep)*Sin(p.Time*1.5f);
            CarryMotion carry=p.Carry;
            float up=carry.Height, load=carry.Impact;
            float c=Cos(orbit),s=Sin(orbit);
            cy+=12*load-5*up-4*carry.Bob;
            // Pivot below the jaw. Filtering the movement of this pivot separately
            // from the eyes keeps a quick look from translating the whole neck.
            M rest=S(1.2f,1.2f,1.255f);
            M rotate=M.CreateRotationY(turn)*M.CreateRotationX(.075f-acting.Pitch-.058f*acting.Typing+.05f*up-.09f*load)*
                     R((p.Sway+acting.Tilt)*(1-.39f*acting.Typing)-.035f*reach);
            // Roll about the neck in screen space. In a side view the desk
            // occupies most of one half, leaving less room for the ear tips.
            float room=1-.93f*Mesh.Clamp((Math.Abs(s)-.2f)/.5f);
            float swing=carry.Swing*(s*carry.Swing>0?room:1);
            if(carry.Active) rotate*=M.CreateFromAxisAngle(new V(-s,0,c),-.145f*swing);
            M face=rest*T(0,-45,0)*rotate*T(cx,cy+45,-24.5f+9*acting.Forward);
            float trail=-.134f*c*carry.Ears*(s*carry.Ears>0?room:1);
            float spread=room*(.082f*up+.17f*load+.055f*carry.Bob);
            earLeft=acting.EarL+trail-spread;earRight=acting.EarR+trail+spread;
            float edge=Math.Min(EarTop(EarBase(-1,earLeft)*face),EarTop(EarBase(1,earRight)*face));
            float gap=7+8*up-edge;
            float shift=.5f*(gap+(float)Math.Sqrt(gap*gap+9));
            face.M42+=shift;
            return face;
        }
        internal void Render(IntPtr dst,int size,Pose p,bool props=true,float orbit=0,bool deskView=false){
            gpu.Begin(size,size,2);
            Acting acting=p.Expression;
            CarryMotion carry=p.Carry;
            float up=carry.Height, load=carry.Impact, c=Cos(orbit), s=Sin(orbit);
            float earLeft,earRight;
            M face=Head(p,orbit,out earLeft,out earRight);
            V burst=V.Transform(new V(0,-3,0),face);
            // Planted lower legs and a breathing chest share a bind pose.
            // Weights fade out across the hips; the feet never slide on turns.
            M pelvis=T(0,-136,0)*S(1.225f,1.14f,1.205f)*T(0,351,-9);
            M torso=Torso(p);
            float glance=acting.Typing*.68f;
            float keys=-(p.HandL.X+p.HandR.X+3)/205;
            // All reference views use a common model scale,
            // projected at one unit per pixel in a 512 px comparison frame.
            float zoom=deskView?1:props?1.08f:1.12f;
            gpu.State(new M(p.LookX*(1-glance)+keys*glance,p.LookY*(1-glance)+.66f*glance,p.Blink,p.Joy, p.Bang,p.Flare,p.Breath,p.Time,
                c,s,deskView?.09f:props?.126f:0,zoom,-5*carry.Swing,-8*up-2*carry.Bob+2*load,KeyPlane,DeskScale));
            M mood=acting.Values;
            float bank=.031f*carry.Swing;
            mood.M31=Cos(bank); mood.M32=Sin(bank);
            mood.M11+=3*up;
            mood.M13=Math.Min(1,mood.M13+.34f*Math.Max(0,load));
            // Centre the live window between the character and the desk.
            // The comparison sheet is registered to the cushion instead.
            mood.M41=DeskHeight; mood.M42=DeskDepth;
            mood.M44=props && !deskView ? 46 : 0;
            // The chest and both arms need the same moving shoulder curves.
            ArmPath left=TraceArm(p,torso,-1),right=TraceArm(p,torso,1);
            gpu.Rig(torso,mood,face,left.Controls,right.Controls);
            gpu.Limb(pelvis);
            if(props){
                desk.DrawMat();
                gpu.Blend(true);
                gpu.Draw(shadow,S(256,1,224)*T(0,404.95f,-6),22,.39f);
                gpu.Draw(shadow,S(181,1,146)*T(0,404.9f,-22),22,.57f);
                for(int i=-1;i<=1;i+=2)
                    gpu.Draw(shadow,S(100,1,128)*T(i*45,404.85f,16),22,.67f);
                gpu.Blend(false);
            }
            gpu.Draw(skin,face,6,p.Show.Sleep);
            for(int i=-1;i<=1;i+=2)
                gpu.Draw(foot,S(i,1,1)*pelvis,12,i);
            gpu.Draw(tail,T(2*acting.Shift,151-1.4f*p.Breath,-61)*pelvis,16,0);
            for(int side=-1;side<=1;side+=2) {
                M baseEar=EarBase(side,side<0?earLeft:earRight)*face;
                gpu.Draw(ear,baseEar,11,side);
            }
            gpu.Draw(headset,face,20,0);
            gpu.Draw(throat,face,8,p.Show.Sleep);
            gpu.Draw(lip,face,7,p.Show.Sleep);
            gpu.Draw(teeth,face,9,p.Show.Sleep);
            gpu.Draw(tongue,M.CreateRotationX(-.08f)*R(.05f)*T(-.8f,28.4f,40.1f)*face,10,p.Show.Sleep);
            for(int side=-1;side<=1;side+=2) {
                M center=S(.968f,1.012f,1.006f)*T(side*37,-28f,53.7f)*face;
                gpu.Draw(eye,center,13,side);
                gpu.Draw(lid,center,18,side);
                gpu.Draw(lid,center,19,side);
                if(props && p.Flare>.01f){
                    for(int i=0;i<3;i++){
                        float h=p.Flare*(i==1?1:.7f);
                        float a=side*(.817f+.244f*i);
                        gpu.Draw(glint,S(h,h,1)*T(0,-105-21*p.Flare,0)*R(a)*
                                 M.CreateRotationY(-orbit)*T(burst.X,burst.Y,burst.Z),17,0);
                    }
                }
            }
            if(props)desk.Draw(p);
            gpu.Draw(arm,left.hand,14,1);
            gpu.Draw(arm,right.hand,14,-1);
            gpu.End(dst);
        }
        public void Dispose(){gpu.Dispose();}
    }
}
