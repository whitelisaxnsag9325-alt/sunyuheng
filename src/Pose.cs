using System;
using V = System.Numerics.Vector3;

namespace Bwaa
{
    // Both input and the offline preview use this clock. All event data expires
    // with the action; there is no text conversion, input log or foreground query.
    internal sealed class Pose
    {
        internal readonly Acting Expression=new Acting();
        internal readonly float[] Keys = new float[Desk.Count];
        readonly bool[] held = new bool[256];
        readonly int[] count = new int[Desk.Count];
        readonly double[] until = new double[Desk.Count];
        readonly double[] impact = new double[Desk.Count];
        readonly double[] rebound = new double[Desk.Count];
        readonly float[] travel = new float[Desk.Count];
        readonly double[] tap = new double[3];
        readonly double[] click = new double[3];
        readonly float[] push = new float[3];
        readonly int[] rest = { Desk.KeyIndex('4'), Desk.KeyIndex(8) };
        readonly int[] target = { Desk.KeyIndex('4'), Desk.KeyIndex(8) };
        readonly double[] strike = { -10, -10 };
        readonly Flight left = new Flight(), right = new Flight();
        const int MouseSeat = -1, Raised = -2;
        const float Split = -64.5f;
        static readonly V Pad = new V(0,17,0);
        double rolled = -10;
        internal V MousePos, HandL, HandR;
        internal float ContactL=1, ContactR=1, HitL, HitR, Rolling;
        internal float Left, Right, Middle, Scroll, Breath, Bang, Joy, Flare, Blink, LidBias, Lean, Nod, Sway, Grip, Ear, LookX, LookY, Time;
        internal bool Busy { get { return demo || now < activeTo || now < surprised + 1.45
                                     || now < left.End || now < right.End; } }
        int buttons, step;
        float x,y, sx,sy, speed, wheel, energy, flick, shock;
        double now, lastMove=-10, surprised=-10, activeTo, origin, settle=-10;
        bool demo, leadRight, firstAim=true;
        static float Sin(double a) {return (float)Math.Sin(a);}
        static float Sat(double a){return (float)Math.Max(0,Math.Min(1,a));}
        static float Mix(float a,float b,float f){return a+(b-a)*f;}
        static float Smooth(double a){float f=Sat(a);return f*f*(3-2*f);}
        static float Follow(float a,float b,float rate,float dt){return Mix(a,b,1-(float)Math.Exp(-dt*rate));}
        static float Pulse(double t,double peak,double width){double f=(t-peak)/width;return (float)Math.Exp(-f*f);}
        // A quick downstroke, a sealed interval and a longer recovery.
        // At 30 Hz even a resting blink gets at least one fully closed frame.
        static float CloseLids(double t){
            return Smooth(t/.111)*(1-Smooth((t-.158)/.184));
        }
        internal Pose() {
            HandL=Desk.KeyPos(rest[0])-Pad;
            HandR=Desk.KeyPos(rest[1])-Pad;
            left.key=rest[0];right.key=rest[1];
            MousePos=new V(148,350,120);
        }
        internal void Aim(float a,float b) {
            if(demo) return;
            float move=Math.Abs(a-x)+Math.Abs(b-y);
            if(!firstAim && move>.00015f){
                lastMove=now;activeTo=now+1.25;
                speed=Math.Max(speed,Sat(move*6));
                if(move>.035f && now-surprised>.12)ResumeWork();
            }
            firstAim=false;x=a;y=b;
        }
        internal void Mouse(int state,int delta) {
            if (demo) return;
            for(int j=0;j<3;j++) if(((state&~buttons)&(1<<j))!=0) {
                click[j]=MouseArrival();
                tap[j]=click[j]+.093;shock=.65f;
            }
            if(state!=0 || delta!=0) ResumeWork();
            if(delta!=0) {
                wheel+=Math.Max(-6,Math.Min(6,delta/120f));
                flick=Math.Max(-1,Math.Min(1,flick+Math.Sign(delta)*.34f));
                rolled=MouseArrival();
            }
            buttons=state;lastMove=now;activeTo=now+1.5;
        }
        internal void Key(int vk,bool down){
            if(demo || vk<1 || vk>255 || held[vk]==down)return;
            int k=Desk.KeyIndex(vk);
            held[vk]=down;
            if(!down) {count[k]=Math.Max(0,count[k]-1);return;}
            count[k]++;
            ResumeWork();
            V at=Desk.KeyPos(k);
            int hand=at.X < Split || buttons!=0 ? 0 : 1;
            target[hand]=k;
            strike[hand]=now;
            impact[k]=now+KeyTime(hand,at-Pad);
            until[k]=impact[k]+.074;
            energy=Sat(energy+.35f);
            shock=1;
            activeTo=now+1.4;
        }
        internal void ResetInput(){
            Array.Clear(held,0,held.Length);Array.Clear(count,0,count.Length);
            Array.Clear(until,0,until.Length);Array.Clear(tap,0,3);
            buttons=0;demo=false;firstAim=true;lastMove=rolled=-10;surprised=-10;
            strike[0]=strike[1]=-10;energy=0;activeTo=now+.6;
            target[0]=rest[0];target[1]=rest[1];
        }
        void ResumeWork(){
            if(now<surprised+1.1 && settle<surprised)settle=now;
        }
        internal void Surprise(){
            if (now-surprised<.98)return;
            leadRight=Grip>.12f;
            surprised=now;settle=-10;activeTo=now+1.55;
        }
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
            // Once both palms have left the desk, the demo can land on
            // the home keys directly instead of making a last detour to the mouse.
            if(a>=5.59 && step<16){x=y=0;Surprise();lastMove=-10;step=16;}
            demo=true;
        }
        // A press has a finite contact time. The cap begins its travel at
        // touchdown, even when make and break arrive between rendered frames.
        float Switch(ref float phase,double start,double stop,bool heldDown,float dt,double travelTime) {
            double from=now-dt, a=Math.Max(from,Math.Min(now,start));
            double b=heldDown?now:Math.Max(a,Math.Min(now,stop));
            phase=Sat(phase-(a-from)/.049);
            phase=Sat(phase+(b-a)/travelTime);
            phase=Sat(phase-(now-b)/.049);
            return Smooth(phase);
        }
        float Press(int i,float dt) {
            return Switch(ref push[i],click[i],tap[i],(buttons&(1<<i))!=0,dt,.043);
        }
        double KeyTime(int side,V to) {
            V hand=side==0 ? HandL : HandR;
            float d=V.Distance(hand,to);
            if((side==0?left:right).key==Raised) return .129+.00016*d;
            if(side==1 && Grip>.12f)return .083+.00043*d;
            // Pace reaches by visible distance. A row change covers less
            // screen space than a sideways move of the same model length.
            d=((hand-to)*new V(.895f,1,.44f)).Length();
            return .043+.00031*d+.00019*Math.Max(0,d-68);
        }
        double MouseArrival() {
            if(right.key==MouseSeat)return Math.Max(now,right.End);
            return now+MouseTime();
        }
        double MouseTime() {
            double span=.091+.00044*V.Distance(HandR,MousePos-Pad);
            return right.key==Raised?Math.Max(.129,span):span;
        }

        // A finite wrist arc starts at the last rendered pose, carrying the
        // incoming velocity into a new target on interruption. The moving end
        // point is sampled every frame. At t=1 it owns the hand exactly.
        sealed class Flight
        {
            internal V velocity, follow;
            V origin, tangent;
            double start=-10, duration=.01, beat=-10;
            float offset, rise, bend, fromGrip, fromContact, fromHit, fromWave, fromLift;
            internal int key;
            internal double End {get{return start+duration;}}
            internal float contact=1, grip, hit, wave, lift;
            internal V Sample(int goal, double stamp, float bias, V current, V dest,
                              float pressure, double time, double previous, double span, int side) {
                if(goal!=key || stamp!=beat || Math.Abs(bias-offset)>.01f) {
                    bool large=goal==Raised || key==Raised;
                    bool carry=goal==MouseSeat || key==MouseSeat;
                    float d=V.Distance(current,dest);
                    bool yielding=goal==key && stamp==beat;
                    if(yielding)span=.049+.00024*d;
                    origin=current; tangent=velocity;
                    fromGrip=grip;fromContact=contact;fromHit=hit;fromWave=wave;fromLift=lift;
                    // Raise before crossing a rim; on the return from a
                    // celebration make a small outward sweep instead.
                    rise=large?12 : carry?26+.055f*d : yielding?5:Math.Min(28,11+.108f*d);
                    bend=side*(large?19:carry?7:yielding?0:Math.Min(8,d*.088f));
                    key=goal;beat=stamp;offset=bias;
                    start=previous;duration=Math.Max(.035,span);
                }
                float t=Sat((time-start)/duration);
                float q=Smooth(t),h=16*t*t*(1-t)*(1-t);
                float carryV=(float)((time-start)*Math.Exp(-(time-start)/.015))*(1-t)*(1-t);
                V p=V.Lerp(origin,dest,q)+tangent*carryV;
                p+=new V(bend,-rise,goal==Raised?-6:rise*.24f)*h;
                grip=Mix(fromGrip,goal==MouseSeat?1:0,q);
                wave=Mix(fromWave,goal==Raised?1:0,q);
                lift=fromLift*(1-q)+h*(1-t)*1.66f*(1-wave);
                float depart=1-Smooth(t/.27),land=goal==Raised?0:Smooth((t-.77)/.23);
                contact=fromContact*depart+land;
                hit=fromHit*depart+pressure*land;
                return p;
            }
        }

        internal float Wave(int side){return side<0?left.wave:right.wave;}
        internal float Lift(int side){return side<0?left.lift:right.lift;}
        internal V FollowThrough(int side){return side<0?left.follow:right.follow;}

        int KeyboardGoal(int side) {
            int i=target[side];
            if(now-strike[side]>.81 && count[i]==0)return rest[side];
            return i;
        }
        V Plan(Flight path, int side,int key,float bias,V hand,double previous) {
            V dest;
            double span,stamp=-10;
            float pressure=0;
            if(key==Raised) {
                double a=now-surprised;
                // The first beat lifts both palms, then they open to
                // different heights before returning to the desk in turn.
                float open=Smooth((a-.29)/.24);
                // Unproject the gesture at chest depth. A high palm must
                // also travel back or it crosses the mouth in profile.
                float y=side==0 ? 225-34*Bang+7*open : 239-37*Bang+82*open;
                float z=.369f*y-130+4*Sin(a*9+side)-(side==0?18*open:0);
                dest=new V(side==0?-154-10*Sin(14*a):119+15*Sin(12*a),y-.44f*z,z);
                span=side==0?.209:.198;stamp=surprised;
            } else if(key==MouseSeat) {
                dest=Desk.MouseContact(this)-Pad;
                pressure=Math.Max(Left,Math.Max(Right,Middle));
                span=MouseTime();
            } else {
                pressure=Keys[key];
                dest=Desk.KeyPos(key)-Pad+new V(bias,Desk.Travel*pressure,0);
                if(key==target[side])stamp=strike[side];
                span=stamp>previous-.002 ? impact[key]-previous : .132;
                if(path.key==MouseSeat && stamp<previous-.002)span=.179;
            }
            if(path.key==Raised && key!=Raised)
                span=settle>=surprised?Math.Max(span,.129):key==MouseSeat?.225:.309;
            V result=path.Sample(key,stamp,bias,hand,dest,pressure,now,previous,span,2*side-1);
            if(key>=0 && rebound[key]>0 && now<rebound[key]+.084 && pressure==0) {
                float t=Sat((now-rebound[key])/.084);
                float bounce=16*t*t*(1-t)*(1-t)*path.contact;
                result.Y-=2.55f*bounce;
                path.lift+=.32f*bounce;
                path.contact*=1-.58f*bounce;
            }
            return result;
        }
        void Hands(double previous,float dt) {
            // Unload the hand already reaching for the mouse first.
            // The supporting hand keeps its real contact for another beat.
            double age=now-surprised;
            bool raised=settle<surprised;
            bool raiseL=raised && age>=(leadRight?.045:0) && age<.782;
            bool raiseR=raised && age>=(leadRight?0:.045) && age<.725;
            bool grip=buttons!=0 || (lastMove>strike[1] && now-lastMove<2.8
                                    && (now-strike[1]>.11 || now<tap[0] || now<tap[1] || now<tap[2]));
            int l=raiseL ? Raised : KeyboardGoal(0);
            int r=raiseR ? Raised : grip ? MouseSeat : KeyboardGoal(1);
            if(l>=0 && r>=0 && Desk.KeyPos(l).X>=Split) l=rest[0];
            float dxL=0,dxR=0;
            if(l>=0 && r>=0) {
                // Adjacent simultaneous switches are covered by the inward
                // edges of the pads. For alternating strokes the resting
                // hand yields so the striker can land on the switch centre.
                float shortfall=Math.Max(0,45-(Desk.KeyPos(r).X-Desk.KeyPos(l).X));
                float share=Math.Abs(strike[0]-strike[1])<.031 ? .5f : strike[0]>strike[1]?0:1;
                dxL=-shortfall*share;dxR=shortfall*(1-share);
            }
            V a=Plan(left,0,l,dxL,HandL,previous);
            V b=Plan(right,1,r,dxR,HandR,previous);
            float gap=45-(b.X-a.X);
            if(gap>0) {
                float share=.5f+.5f*(right.contact-left.contact);
                a.X-=gap*share;b.X+=gap*(1-share);
            }
            if(dt>0) {
                // Carry a small, time-based lag into the elbow without
                // relaxing either palm's hard contact with its target.
                float decay=(float)Math.Exp(-dt*24);
                left.follow=(left.follow+HandL-a)*decay;
                right.follow=(right.follow+HandR-b)*decay;
                left.velocity=(a-HandL)/dt;right.velocity=(b-HandR)/dt;
            }
            HandL=a;HandR=b;
            ContactL=left.contact;ContactR=right.contact;
            HitL=left.hit;HitR=right.hit;Grip=right.grip;
        }
        internal void Tick(double time) {
            float dt=(float)Math.Max(0,Math.Min(.08,time-now));
            double previous=now;
            now=time; // All shader and expression frequencies are multiples of .01 rad/s.
            Time=(float)(time%(200*Math.PI));
            if(demo)Play(now-origin);
            Left=Press(0,dt);Right=Press(1,dt);Middle=Press(2,dt);
            Rolling=Follow(Rolling,now>=rolled && now-rolled<.12?1:0,25,dt);
            if(now>=rolled)Scroll=Follow(Scroll,wheel,17,dt);
            flick=Follow(flick,0,8,dt);
            for(int i=0;i<Keys.Length;i++) {
                float old=Keys[i];
                Keys[i]=Switch(ref travel[i],impact[i],until[i],count[i]>0,dt,.022);
                if(old>0 && Keys[i]==0)rebound[i]=now;
            }
            energy=Follow(energy,0,2.6f,dt);
            shock=Follow(shock,0,13,dt);
            speed=Follow(speed,0,6,dt);
            double a=now-surprised;
            float free=settle>=surprised ? 1-Smooth((now-settle)/.18) : 1;
            Joy=Smooth(a/.18)*Smooth((1.09-a)/.35)*free;
            Flare=Smooth(a/.16)*Smooth((1.26-a)/.35)*free;
            Bang=(Pulse(a,.26,.185)+.52f*Pulse(a,.67,.16)-.22f*Pulse(a,1.04,.09))*free;
            double b=now%10.72;
            double blinkAge=b<3.85?b-2.04:b<7.24?b-4.83:b-8.94;
            double delay=b<3.85?.0055:-.006;
            float leftLid=Math.Max(CloseLids(blinkAge),free*CloseLids(a-.901));
            float rightLid=Math.Max(CloseLids(blinkAge-delay),free*CloseLids(a-.906));
            Blink=.5f*(leftLid+rightLid);LidBias=.5f*(rightLid-leftLid);
            Breath=Sin(now*2.54)+.13f*Sin(now*5.08);
            float glance=.12f*Sin(now*1.3);
            LookX=Follow(LookX,(x*.93f+glance)*(1-Joy),27,dt);
            LookY=Follow(LookY,(y*.91f+.07f+energy*.52f)*(1-Joy)-.33f*Joy,27,dt);
            sx=Follow(sx,x,11,dt);sy=Follow(sy,y,11,dt);
            MousePos=new V(148+23*sx,350,120+20*sy);
            Lean=Follow(Lean,sx*.208f+energy*.043f*Sin(now*16),8.5f,dt);
            Nod=sy*.131f+energy*.113f+.107f*shock-.1f*Bang;
            Sway=.057f+.045f*Sin(now*1.94)+.062f*sx+Joy*.112f*Sin(a*10.6);
            Ear=Sin(now*2.7)*.041f+.095f*speed+.075f*flick+.07f*shock+.18f*Joy*Sin(a*17);
            Hands(previous,dt);
            Expression.Sample(this,dt,now);
        }
    }
}
