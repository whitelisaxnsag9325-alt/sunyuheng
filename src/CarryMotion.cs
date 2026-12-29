using System;

namespace Bwaa
{
    // The window always tracks its original grab point. Only the rig has
    // inertia, measured in fractions of the visible window per second.
    internal sealed class CarryMotion
    {
        struct Spring
        {
            internal float x;
            float v;
            internal void Step(float target,float rate,float dt)
            {
                v+=((target-x)*rate-1.32f*v)*rate*dt;
                x+=v*dt;
            }
        }

        Spring lean,trail,vertical;
        double start,release,contact;
        float initial,dx,dy,strength,amplitude;
        internal bool Active { get; private set; }
        internal bool Held { get; private set; }
        internal float Height { get; private set; }
        internal float Impact { get; private set; }
        internal float Swing { get { return lean.x; } }
        internal float Ears { get { return trail.x; } }
        internal float Bob { get { return vertical.x; } }

        static float Limit(float x) { return Math.Max(-1,Math.Min(1,x)); }

        // The release packet can carry all of a quick drag's travel.
        // Accumulate until the next frame, even when a last poll adds zero.
        internal bool Move(double t,float x,float y)
        {
            bool lift=!Held;
            if(lift)
            {
                Held=Active=true;
                start=t;
                initial=Height;
                contact=release=double.PositiveInfinity;
                strength=0;
                dx=dy=0;
            }
            dx+=x; dy+=y;
            return lift;
        }
        internal void Release(double t)
        {
            if(!Held) return;
            Held=false;
            // A flick between two paints still gets a short, visible arc.
            release=Math.Max(t,start+.085);
            contact=release+.092;
            float speed=Math.Max(Math.Abs(lean.x)*.55f,Math.Max(0,vertical.x));
            // Leave the whole sound range available, including a still,
            // soft drop. The cushion itself always has a small rebound.
            strength=Math.Min(1,Math.Max(speed,Math.Max(Math.Abs(dx)*14,dy*25)));
            amplitude=.794f+.246f*strength;
        }
        internal void Cancel()
        {
            Active=Held=false;
            Height=Impact=dx=dy=0;
            lean=trail=vertical=new Spring();
        }

        // A non-negative result is the one-shot contact edge, stamped by
        // the same clock as the first grounded frame, never by mouse-up.
        internal float Tick(double now,float dt)
        {
            if(!Active)return -1;
            float vx=Limit(dx/(2.6f*Math.Max(.004f,dt)));
            float vy=Limit(dy/(2.6f*Math.Max(.004f,dt)));
            dx=dy=0;
            // Substeps keep the head and softer ear tips stable at low FPS.
            int n=Math.Max(1,(int)Math.Ceiling(dt*240));
            for(int i=0;i<n;i++)
            {
                lean.Step(vx,31,dt/n);
                vertical.Step(vy,30,dt/n);
                trail.Step(lean.x,22,dt/n);
            }
            float up=Math.Max(0,Limit((float)((Math.Min(now,release)-start)/.115)));
            float down=(float)Math.Max(0,Math.Min(1,(now-release)/.092));
            Height=(1-(1-initial)*(1-up)*(1-up)*(1-up))*(1-down*down);
            double age=now-contact;
            if(age<0)
            {
                // Re-grabbing during the previous rebound absorbs its energy.
                Impact*=(float)Math.Exp(-dt*28);
                return -1;
            }
            float sound=strength;
            strength=-1;
            if(age>=.65) { Cancel(); return -1; }
            Impact=amplitude*1.76f*(float)(Math.Sin(age*23)*Math.Exp(-age*10));
            return sound;
        }
    }
}
