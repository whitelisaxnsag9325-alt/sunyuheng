using System;

namespace Bwaa
{
    // Only the upper body is choreographed. The wrist solver, live expression,
    // breathing clock, desk and foot supports never change ownership.
    internal sealed class Performance
    {
        internal enum Act { Rest, Wink, Cheer, Listen, Drowse }
        internal Act Action { get; private set; }
        internal bool Asleep { get { return Action==Act.Drowse && age>=10; } }
        // Eat additional taps through the two bounce peaks. Keyboard,
        // wheel and drag input still interrupt through Wake immediately.
        internal bool Cheering { get { return Action==Act.Cheer && age<.78; } }
        internal bool CanLookAway { get { return age>=.15; } }
        internal bool Interactive { get { return Action==Act.Wink || Action==Act.Cheer; } }
        double start, age, quiet=double.NaN, recovering;
        float side;

        // Exact critically damped step for a held target. Keep both value and
        // velocity when changing clips, including a second tap mid-wink.
        struct Channel
        {
            public float x;
            float v;
            public void Step(float target,float rate,float dt,float decay)
            {
                float delta=x-target, impulse=(v+rate*delta)*dt;
                x=target+(delta+impulse)*decay;
                v=(v-rate*impulse)*decay;
            }
        }
        struct Tracks
        {
            public float focus, eyeX, eyeY, lidL, lidR, muteBlink;
            public float lean, roll, pitch, height, shoulder;
            public float left, right, bendL, bendR, jaw, grin, joy, flare, sleep;
        }
        Channel focus,eyeX,eyeY,lidL,lidR,muteBlink,lean,roll,pitch,height,shoulder;
        Channel left,right,bendL,bendR,jaw,grin,joy,flare,sleep;
        internal float Focus { get { return focus.x; } }
        internal float EyeX { get { return eyeX.x; } }
        internal float EyeY { get { return eyeY.x; } }
        internal float LidL { get { return Seal(lidL.x); } }
        internal float LidR { get { return Seal(lidR.x); } }
        internal float NaturalBlink { get { return 1-Seal(muteBlink.x); } }
        internal float Lean { get { return lean.x; } }
        internal float Roll { get { return roll.x; } }
        internal float Pitch { get { return pitch.x; } }
        internal float Height { get { return height.x; } }
        internal float Shoulder { get { return shoulder.x; } }
        internal float Left { get { return left.x; } }
        internal float Right { get { return right.x; } }
        internal float BendL { get { return bendL.x; } }
        internal float BendR { get { return bendR.x; } }
        internal float Jaw { get { return jaw.x; } }
        internal float Grin { get { return grin.x; } }
        internal float Joy { get { return Seal(joy.x); } }
        internal float Flare { get { return Seal(flare.x); } }
        internal float Sleep { get { return sleep.x; } }

        static float Seal(float v){ return v<.0002f?0:v>.999f?1:v; }
        static float Sin(double t){ return (float)Math.Sin(t); }
        static float Ease(double x)
        {
            float f=(float)Math.Max(0,Math.Min(1,x));
            return f*f*f*(10+f*(-15+6*f));
        }
        // Enter, sustain, release. Overlapping envelopes form curved paths
        // without a stop at each intermediate key.
        static float Arc(double t,double begin,double peak,double leave,double end)
        {
            return Ease((t-begin)/(peak-begin))*Ease((end-t)/(end-leave));
        }
        static float Beat(double t,double peak,double width)
        {
            double x=(t-peak)/width;
            return (float)Math.Exp(-x*x);
        }

        Tracks Wink(double t)
        {
            Tracks a=new Tracks();
            float turn=Arc(t,.02,.32,.44,.98), spring=Beat(t,.72,.14);
            float blink=Arc(t,.12,.235,.39,.61);
            a.focus=Arc(t,0,.10,.50,.94);
            a.eyeX=side*(.78f-.46f*turn); a.eyeY=-.19f;
            a.muteBlink=Arc(t,0,.1,.56,.85);
            a.lidL=side<0?blink:.17f*blink;
            a.lidR=side>0?blink:.17f*blink;
            a.lean=side*(.126f*turn-.026f*spring);
            a.roll=side*(.133f*turn-.034f*spring);
            a.shoulder=side*.038f*Arc(t,.09,.41,.47,1.04);
            a.height=-.34f*Beat(t,.16,.11)+.42f*Beat(t,.41,.20)-.12f*spring;
            a.pitch=.061f*Beat(t,.16,.105)-.045f*turn;
            a.grin=side*2.6f*blink;
            a.jaw=-7*blink+2.4f*spring;
            float flick=.23f*Beat(t,.31,.13)-.14f*Beat(t,.55,.10)+.058f*spring;
            a.left=side<0?-flick:.10f*turn;
            a.right=side>0?flick:-.10f*turn;
            float bend=14*Beat(t,.41,.15)-7*Beat(t,.66,.15);
            if(side<0)a.bendL=bend;else a.bendR=bend;
            return a;
        }

        static Tracks Cheer(double t)
        {
            Tracks a=new Tracks();
            float tuck=Beat(t,.078,.061), up=Beat(t,.277,.125);
            float land=Beat(t,.48,.107), echo=Beat(t,.69,.163), settle=Beat(t,1.02,.146);
            a.focus=Arc(t,0,.11,.77,1.26);
            a.joy=Arc(t,.08,.154,.74,1.12);
            a.flare=Arc(t,.110,.196,.41,.78)+.59f*Arc(t,.57,.70,.78,1.02);
            a.muteBlink=Arc(t,0,.09,1.03,1.32);
            a.lidL=.56f*tuck+.28f*land+Arc(t,.86,.976,1.044,1.24);
            a.lidR=.50f*tuck+.24f*land+Arc(t,.875,.983,1.051,1.25);
            a.eyeY=-.49f*up+.21f*land-.28f*echo;
            a.eyeX=-.31f*Beat(t,.36,.16)+.32f*echo;
            a.height=-.51f*tuck+1.07f*up-.40f*land+.66f*echo-.26f*settle+.08f*Beat(t,1.25,.09);
            a.pitch=.09f*tuck-.118f*up+.056f*land-.07f*echo+.045f*settle;
            a.roll=-.119f*Beat(t,.32,.162)+.129f*Beat(t,.65,.177)-.052f*settle;
            a.lean=.093f*Sin(10*t-1)*a.joy;
            a.shoulder=.048f*Sin(10*t-2)*a.joy;
            a.jaw=-6*tuck-6.7f*land-3.5f*settle;
            a.grin=1.68f*Sin(10*t)*a.joy;
            a.left=.118f*tuck-.17f*up+.16f*land-.12f*echo+.046f*settle;
            a.right=-.078f*tuck+.14f*up-.176f*land+.098f*echo-.051f*settle;
            a.bendL=-12*Beat(t,.30,.12)+12*Beat(t,.52,.14)-9*Beat(t,.75,.16)+6*settle;
            a.bendR=-10*Beat(t,.35,.12)+14*Beat(t,.57,.13)-8*Beat(t,.81,.16)+4*settle;
            return a;
        }

        static Tracks Listen(double t)
        {
            Tracks a=new Tracks();
            // Catch a sound in one ear, lean into the headphones, then
            // alternate two uneven phrases and finish with a small accent.
            float hear=Arc(t,.12,.87,1.31,2.44), groove=Arc(t,1.43,2.42,7.13,8.44);
            float encore=Beat(t,8.48,.41), ease=Arc(t,0,.62,8.82,9.90);
            double phase=4.69*(t-1.86)+.18*Sin(2.32*t);
            float swing=Sin(phase)*groove, lag=Sin(phase-.57)*groove;
            float nod=(.78f*Sin(2*phase-.47)+.22f*Sin(phase+.57))*groove;
            float hum=Arc(t,2.46,3.02,4.17,4.71)+Arc(t,5.66,6.14,7.33,7.97);
            a.focus=ease;
            a.eyeX=-.92f*Arc(t,.01,.30,1.12,1.88)+.44f*Sin(phase+.92)*groove+.68f*encore;
            a.eyeY=-.32f*hear+.22f*nod-.26f*encore;
            a.muteBlink=ease;
            a.lidL=hum+.34f*encore+Arc(t,1.48,1.59,1.68,1.89)+Arc(t,8.86,8.98,9.05,9.27);
            a.lidR=a.lidL;
            a.lean=-.173f*hear+.148f*swing+.11f*encore;
            a.roll=-.112f*hear+.149f*lag+.101f*encore;
            a.shoulder=-.036f*hear+.069f*Sin(phase+.44)*groove+.032f*encore;
            a.pitch=-.052f*hear+.083f*nod-.069f*encore;
            a.height=.26f*hear-.36f*nod+.36f*encore-.21f*Beat(t,8.88,.24);
            a.left=.19f*hear-.11f*lag-.092f*nod-.18f*Beat(t,1.14,.13);
            a.right=.15f*hear-.15f*swing+.095f*nod+.16f*encore;
            a.bendL=12*Sin(2*phase-1)*groove-9*hear;
            a.bendR=10*Sin(2*phase-1.61)*groove+11*encore;
            a.grin=2.2f*swing;
            a.jaw=-6*hum-3*nod+2.6f*encore;
            return a;
        }

        static Tracks Drowse(double t)
        {
            Tracks a=new Tracks();
            float fade=Ease(t/.86), heavy=Arc(t,.15,1.22,1.57,2.43);
            float yawn=Arc(t,2.01,3.57,4.27,5.65), nod=Beat(t,6.27,.49);
            float recover=Beat(t,6.97,.38), nap=Ease((t-7.22)/2.58);
            float shut=Arc(t,2.25,3.11,4.42,5.37)+Arc(t,5.62,6.14,6.43,6.99)+Ease((t-7.21)/1.27);
            a.sleep=nap; a.focus=fade; a.muteBlink=fade;
            a.eyeY=.48f*heavy-.44f*yawn+.6f*nod+.36f*nap;
            a.eyeX=.32f*heavy-.19f*recover;
            a.lidL=shut+.75f*heavy; a.lidR=shut+.68f*heavy;
            a.pitch=.079f*heavy-.164f*yawn+.145f*nod-.036f*recover+.123f*nap;
            a.height=-.26f*heavy+.63f*yawn-.59f*nod+.17f*recover-.43f*nap;
            a.lean=.072f*heavy-.078f*yawn+.062f*nod-.098f*nap;
            a.roll=.08f*heavy-.079f*yawn+.059f*nod-.117f*nap;
            a.shoulder=-.036f*nap+.024f*nod;
            a.jaw=-6*heavy+12.6f*yawn-6.9f*nod-8*nap;
            a.grin=1.28f*yawn;
            float drop=.13f*heavy+.22f*nod+.32f*nap;
            a.left=-drop+.188f*yawn+.095f*recover;
            a.right=drop*.85f-.168f*yawn-.127f*recover;
            a.bendL=14*nod-10*yawn+17*nap;
            a.bendR=11*nod-12*yawn+13*nap;
            return a;
        }

        void Start(Act act,double time) { Action=act; start=time; age=0; }
        internal void Wake(double now,bool interrupt)
        {
            if(Action==Act.Drowse || Action==Act.Listen)recovering=now+.29;
            quiet=now;
            if(interrupt || !Interactive) Start(Act.Rest,now);
        }
        internal void Tap(double now,float dir,bool twice)
        {
            Wake(now,false);
            side=dir<0?-1:1;
            Start(twice?Act.Cheer:Act.Wink,now);
        }
        internal void Tick(double now,float dt,bool blocked)
        {
            if(double.IsNaN(quiet))quiet=now;
            if(blocked)Wake(now,false);
            age=now-start;
            if((Action==Act.Wink && age>=1.2) || (Action==Act.Cheer && age>=1.45))
                Start(Act.Rest,now);
            // Use the exact activity time, including fractional overrun
            // at a boundary. There is no accumulated frame-count drift.
            if(!Interactive && !blocked)
            {
                double idle=now-quiet;
                Action=idle>=30 ? Act.Drowse : idle>=10 && idle<20 ? Act.Listen : Act.Rest;
                age=idle-(Action==Act.Drowse?30:10);
            }
            Tracks a=Action==Act.Wink?Wink(age):Action==Act.Cheer?Cheer(age):
                     Action==Act.Listen?Listen(age):Action==Act.Drowse?Drowse(age):new Tracks();
            float rate=Interactive?55:Action==Act.Rest?45:44;
            float d=(float)Math.Exp(-rate*dt);
            eyeX.Step(a.eyeX,rate,dt,d); eyeY.Step(a.eyeY,rate,dt,d);
            lidL.Step(a.lidL,rate,dt,d); lidR.Step(a.lidR,rate,dt,d); muteBlink.Step(a.muteBlink,rate,dt,d);
            // Eyes can attend immediately. Heavy head, shoulders and pinnae
            // rise over a longer arc when coming out of a sleeping pose.
            joy.Step(a.joy,rate,dt,d); flare.Step(a.flare,rate,dt,d);
            if((sleep.x>.001f && Action!=Act.Drowse) || (now<recovering && !Interactive)) {
                rate=16;d=(float)Math.Exp(-rate*dt);
            }
            focus.Step(a.focus,rate,dt,d);
            lean.Step(a.lean,rate,dt,d); roll.Step(a.roll,rate,dt,d); pitch.Step(a.pitch,rate,dt,d);
            height.Step(a.height,rate,dt,d); shoulder.Step(a.shoulder,rate,dt,d);
            left.Step(a.left,rate,dt,d); right.Step(a.right,rate,dt,d);
            bendL.Step(a.bendL,rate,dt,d); bendR.Step(a.bendR,rate,dt,d);
            jaw.Step(a.jaw,rate,dt,d); grin.Step(a.grin,rate,dt,d);
            sleep.Step(a.sleep,rate,dt,d);
        }
    }
}
