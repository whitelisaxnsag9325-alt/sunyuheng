using System;
using V = System.Numerics.Vector3;

namespace Bwaa
{
    // Both input and the offline preview use this clock. All event data expires
    // with the action; there is no text conversion, input log or foreground query.
    internal sealed class Pose
    {
        internal readonly float[] Keys = new float[Desk.Count];
        readonly bool[] held = new bool[256];
        readonly int[] count = new int[Desk.Count];
        readonly double[] until = new double[Desk.Count];
        readonly double[] tap = new double[3];
        readonly int[] rest = { Desk.KeyIndex(0x46), Desk.KeyIndex(0xba) };
        readonly int[] target = { Desk.KeyIndex(0x46), Desk.KeyIndex(0xba) };
        readonly double[] strike = { -10, -10 };
        readonly float[] lift = new float[2];
        internal V MousePos, HandL, HandR;
        internal float Left, Right, Middle, Scroll, Breath, Bang, Joy, Flare, Blink, Lean, Nod, Sway, Grip, Ear, LookX, LookY, Time;
        internal bool Busy { get { return demo || now < activeTo || now < surprised + 1.45; } }
        int buttons, step;
        float x,y, sx,sy, speed, wheel, energy, flick, shock;
        double now, lastMove=-10, lastKey=-10, surprised=-10, activeTo, origin, settle=-10;
        bool demo, firstAim=true;
        static float Sin(double a) {return (float)Math.Sin(a);}
        static float Sat(double a){return (float)Math.Max(0,Math.Min(1,a));}
        static float Mix(float a,float b,float f){return a+(b-a)*f;}
        static float Smooth(double a){float f=Sat(a);return f*f*(3-2*f);}
        static float Follow(float a,float b,float rate,float dt){return Mix(a,b,1-(float)Math.Exp(-dt*rate));}
        static float Pulse(double t,double peak,double width){double f=(t-peak)/width;return (float)Math.Exp(-f*f);}
        internal Pose() {
            HandL=Desk.KeyPos(rest[0])-new V(0,17,0);
            HandR=Desk.KeyPos(rest[1])-new V(0,17,0);
            MousePos=new V(148,350,120);
        }
        internal void Aim(float a,float b) {
            if(demo) return;
            float move=Math.Abs(a-x)+Math.Abs(b-y);
            if(!firstAim && move>.00015f){
                lastMove=now;activeTo=now+1.25;
                speed=Math.Max(speed,Sat(move*6));
            }
            firstAim=false;x=a;y=b;
        }
        internal void Mouse(int state,int delta) {
            if (demo) return;
            for(int j=0;j<3;j++) if(((state&~buttons)&(1<<j))!=0) {
                tap[j]=now+.093;shock=.65f;
            }
            if(state!=0 || delta!=0) ResumeWork();
            if(delta!=0) {wheel+=Math.Max(-6,Math.Min(6,delta/120f));flick+=Math.Sign(delta)*.34f;}
            buttons=state;lastMove=now+.08;activeTo=now+1.5;
        }
        internal void Key(int vk,bool down){
            if(demo || vk<1 || vk>255 || held[vk]==down)return;
            int k=Desk.KeyIndex(vk);
            held[vk]=down;
            if(!down) {count[k]=Math.Max(0,count[k]-1);return;}
            count[k]++;
            ResumeWork();
            V at=Desk.KeyPos(k);
            int hand=at.X < -49 || (buttons!=0 && at.X<0) ? 0 : 1;
            target[hand]=k;
            strike[hand]=now;
            until[k]=now+.125;
            energy=Sat(energy+.35f);
            shock=1;
            lastKey=now;activeTo=now+1.4;
        }
        internal void ResetInput(){
            Array.Clear(held,0,held.Length);Array.Clear(count,0,count.Length);
            Array.Clear(until,0,until.Length);Array.Clear(tap,0,3);
            buttons=0;demo=false;firstAim=true;lastMove=lastKey=-10;surprised=-10;
            strike[0]=strike[1]=-10;energy=0;activeTo=now+.6;
        }
        void ResumeWork(){
            if(now<surprised+1.1 && settle<surprised)settle=now;
        }
        internal void Surprise(){if (now-surprised<.98)return;surprised=now;settle=-10;activeTo=now+1.55;}
        internal void Demo(){ResetInput();origin=now;demo=true;step=0;}
        // Synthetic gestures are sent to the local rig only, never to Windows.
        static readonly int[] sequence={0x41,0x4b,0x53,0x4f,0x46,0x4a,0x32,0x4c,0x20,0x45,0x59,0x46,0x0d};
        void Play(double a) {
            demo=false;
            if (a>7.2){ResetInput();x=y=0;return;}
            if(a>=.53 && a<3.12){
                int n=(int)((a-.53)/.18);
                if(n>=step && n<sequence.Length) {
                    Key(sequence[n],true);
                    Key(sequence[n],false);
                    step=n+1;
                }
            }
            if(a>=3.12 && a<5.59) {
                double t=a-3.12;
                Aim(.88f*Sin(t*3.85)*Smooth(t*4),-.82f*Sin(t*5.35));
                int b=(t>.55&&t<.77) || (t>1.95&&t<2.10) ? 1 : t>1.36&&t<1.55?2:0;
                if(b!=buttons)Mouse(b,0);
                if(t>1.65 && step<15){Mouse(0,360);step=15;}
            }
            if(a>=5.59 && step<16){x=y=0;Surprise();step=16;}
            demo=true;
        }
        float Press(int mask,int i,float old,float dt){
            return Follow(old,(buttons&mask)!=0 || now<tap[i] ? 1 : 0,48,dt);
        }
        V Reach(int side,V current,float dt){
            int i=target[side];
            double age=now-strike[side];
            if(age>.85 && count[i]==0) i=rest[side];
            float k=Keys[i];
            V aim=Desk.KeyPos(i);
            float up=14*Pulse(age,.021,.024);
            lift[side]=Follow(lift[side],up,65,dt);
            aim.Y+=-16.8f+k*Desk.Travel-lift[side];
            float press=Math.Max(Left,Math.Max(Right,Middle));
            if(side==1) {
                V m=MousePos+new V(6*(Right-Left),-16.1f+3.3f*press,-6+3*press+flick*3);
                aim=V.Lerp(aim,m,Grip);
                aim.Y-=30*4*Grip*(1-Grip);
            }
            float rate=age<.2 ? 55 : 27;
            V v=V.Lerp(current,aim,1-(float)Math.Exp(-dt*rate));
            return v;
        }
        V armL, armR;
        internal void Tick(double time) {
            float dt=(float)Math.Max(0,Math.Min(.08,time-now));
            now=time; Time=(float)(time%3600);
            if(demo)Play(now-origin);
            if(armL==V.Zero){armL=HandL;armR=HandR;}
            Left=Press(1,0,Left,dt);Right=Press(2,1,Right,dt);Middle=Press(4,2,Middle,dt);
            Scroll=Follow(Scroll,wheel,17,dt);flick=Follow(flick,0,8,dt);
            for(int i=0;i<Keys.Length;i++)
                Keys[i]=Follow(Keys[i],count[i]>0 || now<until[i] ? 1 : 0,now<until[i]?46:21,dt);
            energy=Follow(energy,0,2.6f,dt);
            shock=Follow(shock,0,13,dt);
            speed=Follow(speed,0,6,dt);
            float gripping=buttons!=0 || (lastMove>lastKey && now-lastMove<2.8) ? 1 : 0;
            Grip=Follow(Grip,gripping,gripping>0?21:26,dt);
            double a=now-surprised;
            float free=settle>=surprised ? 1-Smooth((now-settle)/.18) : 1;
            Joy=Smooth(a/.18)*Smooth((1.09-a)/.35)*free;
            Flare=Smooth(a/.16)*Smooth((1.26-a)/.35)*free;
            Bang=(Pulse(a,.26,.185)+.52f*Pulse(a,.67,.16)-.22f*Pulse(a,1.04,.09))*free;
            double b=(now+1.36)%6.37;
            Blink=Math.Max(Pulse(b,3.49,.058),Math.Max(Pulse(b,5.95,.063),free*Pulse(a,1.025,.048)));
            Breath=Sin(now*2.54)+.13f*Sin(now*5.08);
            float glance=.12f*Sin(now*1.3);
            LookX=Follow(LookX,(x*.93f+glance)*(1-Joy),27,dt);
            LookY=Follow(LookY,(y*.91f+.07f+energy*.52f)*(1-Joy)-.33f*Joy,27,dt);
            sx=Follow(sx,x,11,dt);sy=Follow(sy,y,11,dt);
            MousePos=new V(148+23*sx,350,120+20*sy);
            Lean=Follow(Lean,sx*.208f+energy*.043f*Sin(now*16),8.5f,dt);
            Nod=sy*.131f+energy*.113f+.107f*shock-.1f*Bang;
            Sway=.057f+.034f*Sin(now*1.94)+.062f*sx+Joy*.139f*Sin(a*13.2);
            Ear=Sin(now*2.7)*.025f+.095f*speed+.075f*flick+.07f*shock+.18f*Joy*Sin(a*17);
            armL=Reach(0,armL,dt);armR=Reach(1,armR,dt);
            // Separate the palms on adjacent keys without changing which caps light up.
            float gap=43-(armR.X-armL.X);
            if(gap>0 && Math.Abs(armL.Z-armR.Z)<42) {
                float wt=strike[0]>strike[1] ? .16f : .84f;
                armL.X-=gap*wt; armR.X+=gap*(1-wt);
            }
            HandL=V.Lerp(armL,new V(-161-15*Sin(14*a),208-34*Bang,40),Joy);
            HandR=V.Lerp(armR,new V(132+12*Sin(14*a),213-41*Bang,38),Joy);
        }
    }
}
