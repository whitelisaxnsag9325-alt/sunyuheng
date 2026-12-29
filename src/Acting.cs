using System;
using M=System.Numerics.Matrix4x4;
using V=System.Numerics.Vector3;

namespace Bwaa
{
    // Independent response times keep the eyes ahead of the skull and let the
    // cheeks, jaw and ears settle after a key strike or a quick turn.
    internal sealed class Acting
    {
        float lastX, focus, gasp, smile, attention, curl, lag, left, right, breath;
        internal float Jaw, Squint, Tilt, Reach, Forward, Push, EarL, EarR, Typing, Strike, Shift, Pitch;
        internal float ExtendL, FoldL;
        float previousHit, recoil, loading;
        internal M Values;
        static float F(float a,float b,float rate,float dt){return a+(b-a)*(1-(float)Math.Exp(-rate*dt));}
        static float Sat(float a){return Math.Max(0,Math.Min(1,a));}
        static float Sin(float a){return (float)Math.Sin(a);}
        internal void Sample(Pose p,float dt,double now){
            float t=p.Time;
            var act=p.Show;
            float awake=1-act.Sleep;
            float click=Math.Max(p.Middle,Math.Max(p.Left,p.Right));
            float hit=0;
            for(int i=0;i<p.Keys.Length;i++)hit=Math.Max(hit,p.Keys[i]);
            float movement=Math.Min(1,Math.Abs(p.LookX-lastX)*.12f/Math.Max(.005f,dt));
            lastX=p.LookX;
            attention=F(attention,hit,hit>attention?17:5,dt);
            focus=F(focus,.77f*attention+.40f*p.Grip,7,dt);
            Typing=F(Typing,Sat(1.65f*attention)*(1-.8f*p.Grip),9,dt);
            smile=F(smile,.88f*click+.28f*movement,click>smile?18:5,dt);
            // Respond to contact edges. Holding a key cannot repeatedly
            // trigger a nod. A quick release drives a softer counter-motion.
            float pressure=Math.Max(click,Math.Max(p.HitL,p.HitR));
            loading=Sat(loading+Math.Max(0,pressure-previousHit));
            previousHit=pressure;
            loading=F(loading,0,12,dt);
            recoil=F(recoil,loading,6,dt);
            Strike=F(Strike,1.86f*loading-1.24f*recoil,28,dt);
            // Lateral body reactions follow the hands in world space.
            Shift=F(Shift,p.HitL-p.HitR+.49f*(p.Lift(-1)-p.Lift(1)),12,dt);
            Pitch=F(Pitch,p.Nod*(.92f-.48f*Typing)+.104f*Strike+.042f*p.Blink,15,dt);
            gasp=F(gasp,p.Bang,14,dt);
            curl=F(curl,p.Sway+.32f*(p.Lean-lag),6,dt);
            lag=F(lag,p.Lean,4.9f,dt);
            breath=F(breath,p.Breath,6,dt);
            // A double-click lifts the head but the mouse arm stays planted.
            Reach=F(Reach,p.Grip*(1-.2f*p.Joy),17,dt);
            // Both resting palms are on the home row. A resting arm
            // supports a small lean without masking the active hand's reach.
            float reachL=Sat((p.HandL.Z-108)/54)*(.33f+.67f*Sat(p.HitL+p.Lift(-1)));
            float reachR=Sat((p.HandR.Z-108)/54)*(.33f+.67f*Sat(p.HitR+p.Lift(1)+p.Grip));
            Forward=F(Forward,Math.Max(reachL,reachR),15,dt);
            // Share long reaches with the trunk. Limit the counter-lean
            // while the opposite hand is planted on the keyboard.
            float outward=Math.Max(0,-.55f*p.LeftGoal.X-.45f*p.HandL.X-71);
            // Transfer the load before the mouse hand reaches its stop,
            // especially when Ctrl was already down at the opposite edge.
            float share=Sat(1.5f*p.Grip)*(.52f+.16f*Sat((p.MousePos.X-148)/22));
            Push=F(Push,outward*.0135f*(1-share)-
                        Math.Max(0,p.HandR.X-83)*.0028f*(1-p.Grip),19,dt);
            // Start the shoulder towards the intended landing immediately,
            // then ease into it independently of the much faster key stroke.
            V pad=17*V.UnitY;
            V shoulder=V.Transform(Scene.LeftSocket,Scene.Torso(p));
            float span=V.Distance(shoulder,Scene.OnDesk(p.LeftGoal+pad)-pad);
            float stretch=Sat((span-92)/45),fold=Sat((101-span)/36);
            ExtendL=F(ExtendL,stretch*stretch*(3-2*stretch),28,dt);
            FoldL=F(FoldL,fold*fold*(3-2*fold),28,dt);
            left=F(left,p.Ear+(p.Lean-lag)*.59f-.084f*p.Joy-.22f*Strike,13,dt);
            right=F(right,p.Ear*.84f+(p.Lean-lag)*.88f+.09f*p.Joy+.195f*Strike,8,dt);
            EarL=left+act.Left-.04f*breath-.13f*awake*(float)Math.Exp(-Math.Pow(((now+2.1)%5.4-2.5)/.104,2));
            EarR=right+act.Right+.056f*breath+.034f*awake*Sin(3.7f*t);
            Jaw=act.Jaw+breath*1.84f+Sin(t*3.16f)*1.24f*awake-12.6f*focus+5.4f*smile
                +9.1f*p.Joy+3.6f*gasp-3.35f*Strike+1.85f*attention*Sin(t*18);
            Squint=Sat(.59f*focus+.44f*smile-.65f*p.Joy);
            Tilt=curl*.34f+.043f*awake*Sin(.86f*t)+.054f*Shift;
            float smirk=act.Grin+1.12f*awake*Sin(t*1.75f)+.93f*p.LookX+1.6f*smile+1.48f*Shift;
            Values=new M(Jaw,smirk,Squint,smile,
                p.Blink-p.LidBias,p.Blink+p.LidBias,act.BendL,act.BendR,
                EarL,EarR,breath,Reach,
                0,0,p.Grip,0);
        }
    }
}
