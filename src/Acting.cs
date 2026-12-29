using System;
using M=System.Numerics.Matrix4x4;

namespace Bwaa
{
    // Independent response times keep the eyes ahead of the skull and let the
    // cheeks, jaw and ears settle after a key strike or a quick turn.
    internal sealed class Acting
    {
        float lastTime,lastX, focus, gasp, smile, attention, curl, lag, left, right, breath;
        internal float Jaw, Squint, Tilt, Reach, Push, EarL, EarR, Typing;
        internal M Values;
        static float F(float a,float b,float rate,float dt){return a+(b-a)*(1-(float)Math.Exp(-rate*dt));}
        static float Sat(float a){return Math.Max(0,Math.Min(1,a));}
        static float Sin(float a){return (float)Math.Sin(a);}
        internal void Sample(Pose p){
            float t=p.Time;
            float dt=Math.Min(.08f,Math.Max(0,t-lastTime));
            if(lastTime>t || t==0){focus=gasp=smile=attention=lag=left=right=breath=Reach=Push=Typing=curl=lastX=0;}
            lastTime=t;
            float click=Math.Max(p.Middle,Math.Max(p.Left,p.Right));
            float hit=0;
            for(int i=0;i<p.Keys.Length;i++)hit=Math.Max(hit,p.Keys[i]);
            float movement=Math.Min(1,Math.Abs(p.LookX-lastX)*.12f/Math.Max(.005f,dt));
            lastX=p.LookX;
            attention=F(attention,hit,hit>attention?17:5,dt);
            focus=F(focus,.77f*attention+.40f*p.Grip,7,dt);
            Typing=F(Typing,Sat(1.65f*attention)*(1-.8f*p.Grip),9,dt);
            smile=F(smile,.88f*click+.28f*movement,click>smile?18:5,dt);
            gasp=F(gasp,p.Bang,14,dt);
            curl=F(curl,p.Sway+.32f*(p.Lean-lag),6,dt);
            lag=F(lag,p.Lean,4.9f,dt);
            breath=F(breath,p.Breath,6,dt);
            Reach=F(Reach,p.Grip*(1-p.Joy),17,dt);
            Push=F(Push,Math.Max(0,p.HandR.X-60)*.0035f-Math.Max(0,-p.HandL.X-104)*.006f,13,dt);
            left=F(left,p.Ear+(p.Lean-lag)*.49f-.19f*p.Joy,12,dt);
            right=F(right,p.Ear*.89f+(p.Lean-lag)*.8f+.20f*p.Joy,8,dt);
            EarL=left-.022f*breath-.08f*(float)Math.Exp(-Math.Pow(((t+2.1)%5.4-2.5)/.104,2));
            EarR=right+.043f*breath;
            Jaw=breath*1.47f + Sin(t*3.16f)*1.15f-14.8f*focus+4.3f*smile
                +15.5f*p.Joy+4.8f*gasp+1.65f*attention*Sin(t*18);
            Squint=Sat(.59f*focus+.44f*smile-.65f*p.Joy);
            Tilt=curl*.39f+.041f*Sin(.86f*t+.41f);
            float smirk=.85f*Sin(t*1.75f)+.62f*p.LookX+1.12f*smile;
            Values=new M(Jaw,smirk,Squint,smile,
                p.Blink,Sat(p.Blink*.94f+.07f*Sin(p.Blink*3.14f)),attention,gasp,
                EarL,EarR,breath,Reach,
                focus,lag,p.Grip,click);
        }
    }
}
