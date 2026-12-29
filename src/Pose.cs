using System;
using V = System.Numerics.Vector3;

namespace Bwaa
{
    // Both input and the offline preview use this clock. All event data expires
    // with the action; there is no text conversion or input log.
    internal sealed class Pose
    {
        internal readonly Performance Show=new Performance();
        internal readonly Acting Expression=new Acting();
        internal readonly CarryMotion Carry=new CarryMotion();
        internal Feedback Feedback;
        bool demoEvent;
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
        // Keep each wrist in front of its own shoulder on the home row.
        readonly int[] rest = { Desk.KeyIndex('F'), Desk.KeyIndex(13) };
        readonly int[] heldGoal = { -1, -1 };
        readonly int[] order = new int[Desk.Count];
        static readonly int Space = Desk.KeyIndex(32);
        int nextOrder, spaceHand=1;
        readonly int[] target = new int[2];
        readonly double[] strike = { -10, -10 };
        readonly Flight left = new Flight(), right = new Flight();
        const int MouseSeat = -1;
        static readonly V Pad = new V(0,17,0);
        double rolled = -10, mousePress = -10;
        internal V MousePos, HandL, HandR, LeftGoal;
        internal float ContactL=1, ContactR=1, HitL, HitR, Rolling;
        internal float Left, Right, Middle, Scroll, Breath, Bang, Joy, Flare, Blink, LidBias, Lean, Nod, Sway, Grip, Ear, LookX, LookY, Time;
        internal bool Busy { get { return Carry.Active || demo || now < activeTo || Show.Interactive
                                     || now < left.End || now < right.End; } }
        int buttons, step;
        float tapX,tapY,aimX,aimY,liveX,liveY,liveLean,x,y, sx,sy, speed, wheel, energy, flick, shock;
        double now, lastMove=-10, activeTo, origin;
        bool demo, firstAim=true;
        static float Sin(double a) {return (float)Math.Sin(a);}
        static float Sat(double a){return (float)Math.Max(0,Math.Min(1,a));}
        static float Mix(float a,float b,float f){return a+(b-a)*f;}
        static float Smooth(double a){float f=Sat(a);return f*f*(3-2*f);}
        static float Follow(float a,float b,float rate,float dt){return Mix(a,b,1-(float)Math.Exp(-dt*rate));}
        // A quick downstroke, a sealed interval and a longer recovery.
        // At 30 Hz even a resting blink gets at least one fully closed frame.
        static float CloseLids(double t){
            return Smooth(t/.111)*(1-Smooth((t-.158)/.184));
        }
        internal Pose() {
            target[0]=rest[0];target[1]=rest[1];
            LeftGoal=HandL=Desk.KeyPos(rest[0])-Pad;
            HandR=Desk.KeyPos(rest[1])-Pad;
            left.key=rest[0];right.key=rest[1];
            MousePos=new V(148,350,120);
        }
        internal bool Playing { get { return demo; } }
        internal bool NeedsAim { get { return firstAim; } }
        // A pointer sample at release replaces stale pre-click movement.
        // Subsequent movement is measured from the tap, not per frame.
        internal void Anchor(float a,float b) {
            if(demo)return;
            aimX=x=a;aimY=y=b;firstAim=false;
        }
        internal void Aim(float a,float b) {
            if(demo) return;
            float move=Math.Abs(a-x)+Math.Abs(b-y);
            if(!firstAim && move>.00015f){
                // Keep sub-pixel targeting for linked input, but a one-pixel
                // sensor oscillation alone must not keep a sleeping pet up.
                bool moved=Math.Abs(a-aimX)+Math.Abs(b-aimY)>.003f;
                if(moved) {
                    Show.Wake(now,Show.CanLookAway && Math.Abs(a-tapX)+Math.Abs(b-tapY)>.035f);
                    aimX=a;aimY=b;
                }
                if(moved || now-Math.Max(strike[0],strike[1])<.55){
                    lastMove=now;activeTo=now+1.25;
                    speed=Math.Max(speed,Sat(move*6));
                }
            }
            if(firstAim)Anchor(a,b);
            x=a;y=b;
        }
        internal void Mouse(int state,int delta,bool horizontal=false) {
            if (demo) return;
            if(Feedback!=null) Feedback.Mouse(now,buttons,state,delta,horizontal);
            for(int j=0;j<3;j++) if(((state&~buttons)&(1<<j))!=0) {
                mousePress=now;
                click[j]=MouseArrival();
                tap[j]=click[j]+.093;shock=.65f;
            }
            Show.Wake(now,state!=0 || delta!=0);
            if(delta!=0) {
                wheel+=Math.Max(-6,Math.Min(6,delta/120f));
                flick=Math.Max(-1,Math.Min(1,flick+Math.Sign(delta)*.34f));
                rolled=MouseArrival();
            }
            buttons=state;lastMove=now;activeTo=now+1.5;
        }
        internal int HandFor(int key){return key==Space ? spaceHand : Desk.KeyHand(key);}
        void Release(int k) {
            if(--count[k]!=0)return;
            order[k]=0;
            int side=HandFor(k);
            if(heldGoal[side]!=k)return;
            // Only keys still physically held may reclaim a returning hand.
            int newest=-1;
            for(int i=0;i<order.Length;i++)
                if(order[i]>0 && HandFor(i)==side && (newest<0 || order[i]>order[newest]))newest=i;
            heldGoal[side]=newest;
        }
        internal void Key(int vk,bool down){
            if(demo || vk<1 || vk>255 || held[vk]==down)return;
            int k=Desk.KeyIndex(vk);
            if(down && k==Space) {
                spaceHand=buttons!=0 || Grip>.2f || (heldGoal[1]>=0 && heldGoal[0]<0) ? 0 : 1;
                int other=1-spaceHand;
                if(target[other]==Space)target[other]=rest[other];
            }
            if(Feedback!=null) Feedback.Key(now,vk,down,demoEvent);
            held[vk]=down;
            if(!down) {Release(k);Show.Wake(now,false);return;}
            count[k]++;
            ResumeWork();
            int hand=HandFor(k);
            V at=Desk.Landing(k,hand);
            order[k]=++nextOrder;
            heldGoal[hand]=k;
            target[hand]=k;
            strike[hand]=now;
            impact[k]=now+KeyTime(hand,at-Pad);
            until[k]=impact[k]+.074;
            energy=Sat(energy+.35f);
            shock=1;
            activeTo=now+1.4;
        }
        internal void ResetInput(){
            if(Feedback!=null) Feedback.Clear();
            Array.Clear(held,0,held.Length);Array.Clear(count,0,count.Length);
            Array.Clear(order,0,order.Length);nextOrder=0;heldGoal[0]=heldGoal[1]=-1;
            Array.Clear(until,0,until.Length);Array.Clear(tap,0,3);
            buttons=0;demo=false;firstAim=true;lastMove=rolled=mousePress=-10;Show.Wake(now,true);
            strike[0]=strike[1]=-10;energy=0;activeTo=now+.6;
            target[0]=rest[0];target[1]=rest[1];
        }
        void ResumeWork(){Show.Wake(now,true);}
        internal void Touch(){Show.Wake(now,false);}
        internal void Pet(float side){Tap(side,false);}
        void Tap(float side,bool twice){
            if(demo)return;
            tapX=x;tapY=y;Show.Tap(now,side,twice);
        }
        internal void Surprise(){Tap(1,true);}
        internal void CarryBy(double t,float dx,float dy){
            if(!Carry.Move(t,dx,dy))return;
            ResumeWork();
            if(Feedback!=null)Feedback.Lift();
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
                if(t>2.19 && step<16){Mouse(0,-240);step=16;}
            }
            // Finish with an expression while the mouse hand comes home.
            if(a>=5.59 && step<17){x=y=0;Surprise();lastMove=-10;step=17;}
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
            if(side==1 && Grip>.12f)return .083+.00043*d;
            // Pace reaches by visible distance. A row change covers less
            // screen space than a sideways move of the same model length.
            d=((hand-to)*new V(Scene.DeskScale,Scene.DeskHeight,.44f)).Length();
            return .043+.00031*d+.00019*Math.Max(0,d-68);
        }
        double MouseArrival() {
            if(right.key==MouseSeat)return Math.Max(now,right.End);
            return now+MouseTime();
        }
        double MouseTime() {
            return .091+.00044*V.Distance(HandR,MousePos-Pad);
        }

        // A finite wrist arc starts at the last rendered pose, carrying the
        // incoming velocity into a new target on interruption. The moving end
        // point is sampled every frame. At t=1 it owns the hand exactly.
        sealed class Flight
        {
            internal V velocity, follow;
            V origin, tangent;
            double start=-10, duration=.01, beat=-10;
            float offset, rise, bend, fromGrip, fromContact, fromHit, fromLift, liftScale;
            bool sliding;
            internal int key;
            internal double End {get{return start+duration;}}
            internal float contact=1, grip, hit, lift;
            internal V Sample(int goal, double stamp, float bias, V current, V dest,
                              float pressure, bool heldDown, double time, double previous, double span, int side) {
                if(goal!=key || stamp!=beat || Math.Abs(bias-offset)>.01f) {
                    bool carry=goal==MouseSeat || key==MouseSeat;
                    float d=V.Distance(current,dest);
                    bool yielding=goal==key && stamp==beat;
                    // When another palm moves in, slide across the held
                    // switch with the pad loaded. This is not a new strike.
                    sliding=yielding && heldDown && contact>.999f && pressure>0;
                    liftScale=yielding?.32f:1;
                    if(yielding)span=End>previous ? End-previous : .049+.00024*d;
                    origin=current; tangent=velocity;
                    fromGrip=grip;fromContact=contact;fromHit=hit;fromLift=lift;
                    // A short lift clears the keys. Keep a rapid series of
                    // interrupted strokes from adding more height each time.
                    float clearance=carry?24+.033f*d : yielding?4:Math.Min(19,8+.076f*d);
                    rise=Math.Max(0,clearance-Math.Max(0,dest.Y-current.Y)*.58f);
                    bend=side*(carry?4:yielding?0:Math.Min(4,d*.048f));
                    key=goal;beat=stamp;offset=bias;
                    start=previous;duration=Math.Max(.035,span);
                }
                float t=Sat((time-start)/duration);
                float q=Smooth(t),h=16*t*t*(1-t)*(1-t);
                float carryV=(float)((time-start)*Math.Exp(-(time-start)/.015))*(1-t)*(1-t);
                V p=V.Lerp(origin,dest,q)+tangent*carryV;
                if(sliding) {
                    contact=1; hit=pressure; lift=grip=0;
                    p.Y=dest.Y;
                    return p;
                }
                p+=new V(bend,-rise,rise*.12f)*h;
                grip=Mix(fromGrip,goal==MouseSeat?1:0,q);
                lift=Sat(fromLift*(1-q)+h*(1-t)*1.5f*liftScale);
                float depart=1-Smooth(t/.27),land=Smooth((t-.77)/.23);
                contact=fromContact*depart+land;
                hit=fromHit*depart+pressure*land;
                return p;
            }
        }

        internal float Lift(int side){return side<0?left.lift:right.lift;}
        internal V FollowThrough(int side){return side<0?left.follow:right.follow;}

        int KeyboardGoal(int side) {
            int i=target[side];
            if(now<until[i] || count[i]>0)return i;
            if(heldGoal[side]>=0) {
                target[side]=heldGoal[side];
                return target[side];
            }
            return now-strike[side]>.46 ? rest[side] : i;
        }
        // Measure pad separation in the rendered desk plane. A row change
        // already supplies some clearance. Keep wrists ordered even far apart.
        static float Clearance(float dz) {
            float z=dz*Scene.DeskDepth/Math.Abs(Scene.DeskScale);
            return (float)Math.Sqrt(Math.Max(24*24,45*45-z*z));
        }
        V Plan(Flight path, int side,int key,float bias,V hand,double previous) {
            V dest;
            double span,stamp=-10;
            float pressure=0;
            if(key==MouseSeat) {
                dest=Desk.MouseContact(this)-Pad;
                pressure=Math.Max(Left,Math.Max(Right,Middle));
                span=MouseTime();
            } else {
                pressure=Keys[key];
                dest=Desk.Landing(key,side)-Pad+new V(bias,Desk.Travel*pressure,0);
                if(side==0)LeftGoal=dest;
                if(key==target[side])stamp=strike[side];
                span=stamp>previous-.002 ? impact[key]-previous : .132;
                if(path.key==MouseSeat && stamp<previous-.002)span=.179;
            }
            V result=path.Sample(key,stamp,bias,hand,dest,pressure,key>=0 && count[key]>0,now,previous,span,2*side-1);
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
            // Gestures never override the hands. A right-hand
            // keystroke briefly takes priority over an existing mouse hold.
            // A mouse-to-key reach can take longer than 110 ms. Protect
            // actual touchdown from incidental motion, but honour a new click.
            double protectUntil=Math.Max(strike[1]+.22, impact[target[1]]+.085);
            bool keyStroke=mousePress<=strike[1] && strike[1]>=0 && now<protectUntil;
            bool grip=buttons!=0 ? !keyStroke :
                       !keyStroke && lastMove>strike[1] && now-lastMove<2.8;
            int l=KeyboardGoal(0);
            int r=grip ? MouseSeat : KeyboardGoal(1);
            float dxL=0,dxR=0;
            if(r>=0) {
                // Adjacent simultaneous switches are covered by the inward
                // edges of the pads. For alternating strokes the resting
                // hand yields so the striker can land on the switch centre.
                V delta=Desk.Landing(r,1)-Desk.Landing(l,0);
                float shortfall=Math.Max(0,Clearance(delta.Z)-delta.X);
                bool loadL=count[l]>0 || now<until[l], loadR=count[r]>0 || now<until[r];
                float share=loadL && loadR ? .5f : loadL ? 0 : loadR ? 1 : strike[0]>strike[1]?0:1;
                dxL=-shortfall*share;dxR=shortfall*(1-share);
            }
            V a=Plan(left,0,l,dxL,HandL,previous);
            V b=Plan(right,1,r,dxR,HandR,previous);
            float gap=Clearance(b.Z-a.Z)-(b.X-a.X);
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
            float contact=Carry.Tick(now,dt);
            if(contact>=0 && Feedback!=null)Feedback.Land(contact);
            Time=(float)(time%(200*Math.PI));
            if(demo) {
                demoEvent=true;
                Play(now-origin);
                demoEvent=false;
            }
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
            var act=Show;
            act.Tick(now,dt,demo || buttons!=0 || heldGoal[0]>=0 || heldGoal[1]>=0 || Carry.Active);
            Joy=act.Joy;Flare=act.Flare;Bang=act.Height;
            double b=now%10.72;
            double blinkAge=b<3.85?b-2.04:b<7.24?b-4.83:b-8.94;
            double delay=b<3.85?.0055:-.006;
            float leftLid=Math.Max(act.NaturalBlink*CloseLids(blinkAge),act.LidL);
            float rightLid=Math.Max(act.NaturalBlink*CloseLids(blinkAge-delay),act.LidR);
            Blink=.5f*(leftLid+rightLid);LidBias=.5f*(rightLid-leftLid);
            float awake=1-act.Sleep;
            Breath=Mix(Sin(now*2.54)+.13f*Sin(now*5.08),.82f*Sin(now*1.57),act.Sleep);
            float glance=.12f*Sin(now*1.3);
            liveX=Follow(liveX,x*.93f+glance,27,dt);
            liveY=Follow(liveY,y*.91f+.07f+energy*.52f,27,dt);
            LookX=Mix(liveX,act.EyeX,act.Focus);
            LookY=Mix(liveY,act.EyeY,act.Focus);
            sx=Follow(sx,x,11,dt);sy=Follow(sy,y,11,dt);
            // Cursor and gaze stay in screen space. Compensate for the
            // rabbit-facing desk so dragging right still moves right head-on.
            MousePos=new V(148-(sx<0?22:15)*sx,350,120+20*sy);
            liveLean=Follow(liveLean,sx*.208f+energy*.043f*Sin(now*16),8.5f,dt);
            Lean=liveLean*(1-act.Focus)+act.Lean;
            Nod=sy*.131f*(1-act.Focus)+act.Pitch+energy*.113f+.107f*shock;
            Sway=.034f*Sin(now*1.94)*awake+.062f*sx*(1-act.Focus)+act.Roll;
            Ear=Sin(now*2.7)*.041f*awake+.095f*speed+.075f*flick+.07f*shock;
            Hands(previous,dt);
            Expression.Sample(this,dt,now);
        }
    }
}
