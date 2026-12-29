using System;
using System.Drawing;
using System.IO;

namespace Bwaa
{
    // Deterministic, in-process packet fixtures. No window, input registration
    // or OS input injection. Only the hit test needs a memory-backed GDI surface.
    internal sealed class InputTests
    {
        static int passed;
        readonly Pose pose = new Pose();
        readonly Switches switches;
        int frame;
        double Now { get { return frame / 120.0; } }
        InputTests() { switches = new Switches(pose); pose.Tick(0); }
        void Advance(int frames = 48)
        {
            while (frames-- > 0) { frame++; pose.Tick(Now); }
        }
        static void Check(bool ok, string name)
        {
            if (!ok) throw new InvalidOperationException(name);
            passed++;
        }

        static unsafe int Decode(uint type, byte[] packet, out int vk, out int delta, out int physical)
        {
            fixed (byte* data = packet)
                return Native.DecodeAction(type, data, out vk, out delta, out physical);
        }
        static byte[] Keyboard(byte scan, byte flags, byte vk)
        {
            var packet = new byte[16];
            packet[0] = scan; packet[2] = flags; packet[6] = vk;
            return packet;
        }
        static void Modifiers()
        {
            int vk, delta, id;
            Check(Decode(1, Keyboard(0x36,0,16), out vk, out delta, out id) == Native.KeyMake && vk == 161, "RShift make");
            Check(Decode(1, Keyboard(0x36,1,16), out vk, out delta, out id) == Native.KeyBreak && vk == 161, "RShift break");
            Check(Decode(1, Keyboard(0x1d,2,17), out vk, out delta, out id) == Native.KeyMake && vk == 163, "RCtrl make");
            Check(Decode(1, Keyboard(0x1d,0,17), out vk, out delta, out id) == Native.KeyMake && vk == 162, "LCtrl make");
            Check(Decode(1, Keyboard(0xff,0,17), out vk, out delta, out id) == 0, "Ignore keyboard overrun");
        }
        void MouseButtons()
        {
            var packet = new byte[24];
            packet[4] = 1; packet[5] = 4; // left down and RI_MOUSE_WHEEL
            packet[6] = 136; packet[7] = 255; // signed -120
            int vk, delta, id;
            int flags = Decode(0, packet, out vk, out delta, out id);
            Check(flags == 0x401 && delta == -120, "Signed wheel delta");
            switches.Mouse(flags, delta, false, Now); Advance();
            Check(pose.Left > .99 && pose.Scroll < -.9, "Left and wheel");
            switches.Mouse(4 | 16, 0, false, Now); Advance();
            Check(pose.Left > .99 && pose.Right > .99 && pose.Middle > .99, "All buttons down");
            switches.Mouse(8, 0, true, Now); Advance();
            Check(pose.Left > .99 && pose.Right < .01 && pose.Middle > .99, "Release over menu");
            switches.Mouse(2 | 32, 0, false, Now); Advance();
            Check(pose.Left + pose.Right + pose.Middle < .01, "All buttons up");
            switches.Mouse(4, 120, true, Now); Advance();
            Check(pose.Right < .01 && pose.Scroll < -.9, "Ignore menu press and wheel");
            switches.Mouse(4, 0, false, Now); Advance(60);
            switches.Reconcile(Now, key => false); Advance();
            Check(pose.Right > .99, "Transient mouse miss");
            switches.Reconcile(Now, key => false); Advance();
            Check(pose.Right < .01, "Recover lost mouse release");
        }
        void HeldKeys()
        {
            IntPtr a = (IntPtr)1, b = (IntPtr)2;
            int k = Desk.KeyIndex('P');
            switches.Key(a, 25, 'P', true, false, Now);
            switches.Key(a, 25, 'P', true, false, Now);
            switches.Key(b, 25, 'P', true, false, Now); Advance();
            Check(pose.Keys[k] > .99, "Repeated key on two keyboards");
            switches.Key(a, 25, 'P', false, false, Now); Advance();
            Check(pose.Keys[k] > .99, "Second device still holds");
            switches.RemoveDevice(b); Advance();
            Check(pose.Keys[k] < .01, "Device removal clears last hold");
            switches.Key(a, 25, 'P', true, false, Now); Advance();
            switches.Key(a, 25, 'Q', false, false, Now); Advance();
            Check(pose.Keys[k] < .01, "Layout changed before break");
            switches.Key(a, 25, 'P', true, false, Now); Advance(60);
            switches.Reconcile(Now, key => false); Advance();
            switches.Reconcile(Now, key => false); Advance();
            Check(pose.Keys[k] < .01, "Recover lost key break");
            switches.Key(a, 25, 'P', true, true, Now); Advance(10);
            Check(pose.Keys[k] < .01, "Ignore menu key");
            switches.Key(a, 25, 'P', false, false, Now);
            switches.Key(a, 69, 0x13, true, false, Now); Advance(10);
            bool struck = pose.Keys[Desk.KeyIndex(0x13)] > .9;
            Advance();
            Check(struck && pose.Keys[Desk.KeyIndex(0x13)] < .01, "Pause without break is a tap");
        }
        static void HitTest()
        {
            using (var s = new Surface(28, 28))
            {
                s.G.Clear(Color.Transparent);
                s.G.FillRectangle(Brushes.DodgerBlue, 2, 3, 1, 1);
                s.G.Flush();
                Check(s.Solid(2, 3) && !s.Solid(3, 2) && !s.Solid(-1, 0) && !s.Solid(40, 1), "Alpha hit test");
            }
        }
        void Animation()
        {
            pose.Aim(0, 0);
            int vk, delta, id;
            int action = Decode(1, Keyboard(0x1e, 0, 65), out vk, out delta, out id);
            switches.Key((IntPtr)1, id, vk, action == Native.KeyMake, false, Now); Advance(90);
            int k = Desk.KeyIndex('A');
            Check(pose.Keys[k] > .99, "Held A cap");
            Check(Math.Abs(pose.HandL.X - Desk.KeyPos(k).X) < 1, "Left hand tracks A");
            action = Decode(1, Keyboard(0x1e, 1, 65), out vk, out delta, out id);
            switches.Key((IntPtr)1, id, vk, action == Native.KeyMake, false, Now); Advance();
            Check(pose.Keys[k] < .01, "Released A cap");
            pose.Aim(.95f, -.91f); Advance();
            Check(pose.LookX > .64 && pose.LookY < -.58 && pose.Lean > .07, "Eyes and head track cursor");
            Check(pose.Grip > .99 && pose.HandR.X < 136, "Mouse grip on mirrored desk");
            var packet = new byte[24];
            packet[4] = 1; packet[5] = 4; packet[6] = 120;
            action = Decode(0, packet, out vk, out delta, out id);
            switches.Mouse(action, delta, false, Now); Advance();
            Check(pose.Left > .99 && pose.Right < .01 && pose.Scroll > .9, "Left and positive wheel");
            switches.Mouse(2 | 4 | 16, 0, false, Now); Advance();
            Check(pose.Left < .01 && pose.Right > .99 && pose.Middle > .99, "Right plus middle");
            switches.Clear(); Advance();
            Check(pose.Right < .01 && pose.Middle < .01 && pose.Grip < .01, "Disable input");
        }

        // Check the actual loaded pad, not just a lit switch or a nearby idle paw.
        bool Touches(int vk, bool left, float tolerance = .001f)
        {
            int key = Desk.KeyIndex(vk);
            var cap = Desk.KeyPos(key);
            var hand = left ? pose.HandL : pose.HandR;
            return pose.Keys[key] > .99 && (left ? pose.HitL : pose.HitR) > .99 &&
                (left ? pose.ContactL : pose.ContactR) > .99 &&
                Math.Abs(hand.X - cap.X) <= tolerance && Math.Abs(hand.Z - cap.Z) < .001 &&
                Math.Abs(hand.Y + 17 - cap.Y - Desk.Travel * pose.Keys[key]) < .001;
        }
        static void KeyAssignments()
        {
            // Physical VK order and touch-typing boundaries are independent of the rig.
            int[][] rows = {
                new int[] { 27,'1','2','3','4','5', '6','7','8','9','0',189,187,8 },
                new int[] { 9,'Q','W','E','R','T', 'Y','U','I','O','P',219,221,220 },
                new int[] { 20,'A','S','D','F','G', 'H','J','K','L',186,222,13 },
                new int[] { 160,'Z','X','C','V','B', 'N','M',188,190,191,161,38,46 },
                new int[] { 162,91,164, 32,165,93,163,37,40,39 }
            };
            int index = 0;
            for (int row = 0; row < rows.Length; row++)
                for (int col = 0; col < rows[row].Length; col++, index++)
                {
                    int vk = rows[row][col];
                    bool left = col < (row == 4 ? 3 : 6);
                    var t = new InputTests();
                    t.pose.Key(vk, true);
                    t.Advance(36);
                    Check(Desk.KeyIndex(vk) == index && t.Touches(vk, left, vk == 32 ? 47 : .001f)
                          && (left ? t.pose.HitR : t.pose.HitL) < .01,
                          "Single VK " + vk + " on " + (left ? "left" : "right") + " hand, cap " + index);
                }
            Check(index == 65 && index == Desk.Count, "Full physical keyboard coverage");

            // Stagger the two presses in either order past the old 31 ms cutoff.
            foreach (string pair in new[] { "56", "TY", "GH", "BN" })
                foreach (int delay in new[] { 0, 4, -4, 12, -12 })
                {
                    var t = new InputTests();
                    t.pose.Key(pair[delay < 0 ? 1 : 0], true);
                    t.Advance(Math.Abs(delay));
                    t.pose.Key(pair[delay < 0 ? 0 : 1], true);
                    t.Advance(36);
                    Check(t.Touches(pair[0], true, 15) && t.Touches(pair[1], false, 15)
                          && t.pose.HandR.X - t.pose.HandL.X >= 42.9f,
                          "Both palms on " + pair + ", delay " + delay);
                }
        }
        void ResumeHeldKey(int held, int tap, bool left)
        {
            pose.Key(held, true); Advance(120);
            Check(Touches(held, left), "Long hold VK " + held);
            pose.Key(tap, true); pose.Key(tap, false);
            bool hit = false;
            for (int i = 0; i < 42; i++) // 350 ms including both flights
            {
                Advance(1);
                hit |= Touches(tap, left);
            }
            Check(hit && Touches(held, left) && pose.Keys[Desk.KeyIndex(tap)] < .01,
                  "Resume held VK " + held + " after tapping VK " + tap);
        }
        void HoldDuringYield()
        {
            pose.Key('G',true);
            Advance(14);
            pose.Key('H',true);
            for(int i=0;i<60;i++) {
                if(i==12)pose.Key('H',false);
                Advance(1);
                if(!Touches('G',true,15) || pose.Lift(-1)>.01f)
                    throw new Exception("Passive adjustment lifted the loaded G pad at frame "+i);
            }
            Check(Touches('G',true),"Left hand settles back on G without lifting");
        }
        void MovingMouse(bool button)
        {
            pose.Aim(0, 0); pose.Aim(.8f, -.3f);
            if (button) pose.Mouse(1, 0);
            Advance();
            Check(pose.Grip > .99, "Begin on mouse, button=" + button);
            pose.Key(32, true); Advance(30);
            Check(Touches(32, true, 47) && pose.Grip > .99, "Space with mouse, button=" + button);
            pose.Key(32, false); Advance();
            pose.Key('Y', true); pose.Key('Y', false);
            bool hit = false;
            for (int i = 0; i < 90; i++)
            {
                pose.Aim(.8f + .002f * (i % 2), -.3f);
                Advance(1);
                hit |= Touches('Y', false) && pose.Grip < .01;
            }
            Check(hit && pose.Grip > .99 && (!button || pose.Left > .99),
                  "Right hand strikes Y and returns despite cursor motion, button=" + button);
        }

        void Interaction()
        {
            pose.Key('G', true); pose.Key('H', true); Advance(25);
            Check(pose.HandR.X-pose.HandL.X>=42.9f, "Adjacent keys keep palms separate");
            Check(Touches('G', true, 15) && Touches('H', false, 15), "Two held switches");
            pose.Key('G', false);pose.Key('H', false);Advance(110);
            pose.Surprise();Advance(28);
            Check(pose.Joy>.98 && pose.ContactL==1 && pose.ContactR==1, "Double click keeps palms seated");
            pose.Key('F',true); Advance(25);
            Check(pose.Joy<.01 && pose.HandL.Y>310, "Typing interrupts expression");
            pose.Key('F',false); Advance(30);
            pose.Aim(0,0);Advance();
            Check(pose.Grip<.01, "First cursor sample does not count as movement");
            pose.Aim(-.94f, .73f);Advance();
            Check(pose.MousePos.X>167 && pose.MousePos.X<170 && pose.MousePos.Z>130,"Mouse moves on two axes");
            pose.Mouse(1,0);pose.Mouse(0,0);Advance(8);
            Check(pose.Left>.9,"Short mouse press remains visible");
            pose.Demo(); Advance(900);pose.Key('W', true);Advance(15);
            Check(pose.Keys[Desk.KeyIndex('W')]>.98 && pose.Grip<.025, "Demo gives control back");
            pose.Key('W',false);Advance(210);
            Check(!pose.Busy,"Return to idle animation");
        }

        void Hints()
        {
            var focus=(IntPtr)1;
            using(var feedback=new Feedback(new InputOptions(),()=>focus,false))
            {
                pose.Feedback=feedback;
                var hints=feedback.Hints;
                IntPtr d=(IntPtr)3;
                switches.Key(d,1,'A',true,false,Now);
                switches.Key(d,1,'A',false,false,Now);
                Check(hints.Visible(.55) && hints.KeyText=="A" && !hints.Visible(.57),"short label lifetime");
                Advance(120);
                switches.Key(d,2,'K',true,false,Now);
                Advance(180);
                Check(hints.Visible(Now) && hints.KeyText=="K","hold beyond normal expiry");
                switches.Key(d,2,'K',false,false,Now);
                Check(hints.Visible(Now+.23) && !hints.Visible(Now+.25),"long hold exit");
                Advance(40);
                switches.Key(d,3,'B',true,false,Now);
                switches.Key(d,4,'C',true,false,Now);
                switches.Key(d,3,'B',false,false,Now);
                Check(hints.Visible(Now+1) && hints.KeyText=="C","old release does not clear latest key");
                focus=(IntPtr)2;
                Check(!hints.Visible(Now+1),"focus change clears held letter");
                focus=IntPtr.Zero;
                switches.Key(d,5,'D',true,false,Now);
                Check(!hints.Visible(Now),"no label without safe focus");
                switches.Clear();
                switches.Mouse(1,0,false,Now);
                switches.Mouse(0x400,120,false,Now);
                Check(hints.Direction==1 && hints.Visible(Now),"wheel takes precedence over left hold");
                Advance(12);
                switches.Mouse(0x400,120,false,Now);
                Check(hints.Visible(Now+.54) && hints.Direction==1,"wheel repeat extends duration");
                Advance(70);
                Check(hints.Visible(Now) && hints.Direction==0 && hints.MouseText=="左键","return to held mouse");
                switches.Mouse(4,0,false,Now);
                Check(hints.MouseText=="左右","chord label");
                switches.Mouse(2,0,true,Now);
                Check(hints.MouseText=="右键","release through menu");
                switches.Mouse(8,0,false,Now);
                Check(!hints.Visible(Now+.57),"last button expires");
                switches.Mouse(0x800,-120,false,Now);
                Check(hints.Direction==-2,"horizontal wheel not confused with vertical");
                switches.Clear();
                Check(!hints.Visible(Now),"clear all cues");
                pose.Demo(); Advance(82);
                Check(hints.Visible(Now) && hints.KeyText=="A","built-in demo has an independent synthetic key");
            }
        }
        static void HintPositions()
        {
            // Test the composited pixels, including exact profiles, a camera
            // change while held, and keyboard + mouse in the same column.
            using(var feedback=new Feedback(new InputOptions(),()=>(IntPtr)1,false))
            using(var art=new HintArt())
            using(var bitmap=new System.Drawing.Bitmap(320,320))
            using(var g=System.Drawing.Graphics.FromImage(bitmap))
            {
                var p=new Pose{Feedback=feedback};
                p.Tick(0);
                foreach(int vk in new[]{(int)'A','L',32})
                {
                    p.ResetInput();
                    p.Mouse(1,0);
                    p.Key(vk,true);
                    for(int view=0;view<Scene.ViewCount;view++)
                    {
                        bool rear=view>=5 && view<=11;
                        int key=((vk=='L')^rear)?50:270;
                        int mouse=rear?270:50;
                        g.Clear(System.Drawing.Color.Transparent);
                        feedback.Hints.Draw(g,.2,p,view,art);
                        Check(bitmap.GetPixel(key,94).A>240 && bitmap.GetPixel(320-key,94).A==0 &&
                              bitmap.GetPixel(mouse,174).A>240 && bitmap.GetPixel(mouse,136).A==0,
                              "Separated hint anchors, VK "+vk+", view "+view);
                    }
                }
            }
        }
        static void Preferences()
        {
            var file=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")+".ini");
            try
            {
                var opt=new InputOptions(file);
                Check(opt.Volume==20 && opt.ShowMouse && opt.ShowKeys && opt.Sound && !opt.Mute,"first launch");
                opt.ShowMouse=opt.ShowKeys=opt.Sound=false;
                opt.Volume=67; opt.Mute=true; opt.MouseTone=2; opt.KeyTone=3;
                Check(opt.Save() && opt.Save(),"write and replace preferences");
                opt=new InputOptions(file);
                Check(!opt.ShowMouse && !opt.ShowKeys && !opt.Sound && opt.Mute && opt.Volume==67 &&
                      opt.KeyTone==3 && opt.MouseTone==2 && File.ReadAllLines(file).Length==7,"only preferences persist");
                File.WriteAllText(file,"volume=220\nkeyTone=-1\nmouseTone=4\n");
                opt=new InputOptions(file);
                Check(opt.Volume==20 && opt.KeyTone==0 && opt.MouseTone==0,"invalid preferences fall back safely");
            }
            finally { File.Delete(file); }
        }
        static void Carry()
        {
            foreach(int hz in new[]{30,60,90,120,240})
            {
                float dt=1f/hz;
                var motion=new CarryMotion();
                int pickups=0,landings=0;
                float peak=0,undershoot=0,fast=-1;
                for(int i=0;i<2*hz;i++)
                {
                    double t=i/(double)hz;
                    if(t<1) {
                        if(motion.Move(t,(t<.5?2:-2)*dt,2*dt))pickups++;
                    } else if(i==hz) motion.Release(t);
                    float sound=motion.Tick(t,dt);
                    if(sound>=0) {
                        Check(t>=1.092 && t<1.092+dt && motion.Height==0,"sound on first grounded frame");
                        landings++; fast=sound;
                    }
                    if(i==hz/3) Check(motion.Swing>.65 && motion.Ears>.65 && motion.Height==1,"rightward drag");
                    if(i==hz/2) Check(motion.Swing>0 && motion.Ears>motion.Swing,"ears trail a reversal");
                    if(i==hz-1) Check(motion.Swing<-.65 && motion.Bob>.65,"reversed drag and vertical lag");
                    peak=Math.Max(peak,motion.Impact);
                    undershoot=Math.Min(undershoot,motion.Impact);
                }
                Check(pickups==1 && landings==1 && peak>.72 && undershoot<-.12,"one pick-up, one cushioned landing");
                Check(!motion.Active && motion.Height==0 && motion.Swing==0 && motion.Ears==0 &&
                      motion.Bob==0 && motion.Impact==0,"carry rests without residual motion");
                motion.Move(2,.01f,0);
                motion.Release(2);
                motion.Release(2.001);
                motion.Tick(2.08,dt);
                Check(!motion.Held && motion.Height>.8f,"sub-frame flick still lifts");
                float soft=motion.Tick(2.18,dt);
                Check(soft>=0 && soft<fast && motion.Tick(2.19,dt)<0,"gentler flick, no duplicate landing");
                motion.Move(2.3,0,0);
                motion.Release(2.38);
                motion.Tick(2.42,dt);
                float previous=motion.Height;
                Check(motion.Move(2.42,0,0) && motion.Tick(2.42,0)<0 && Math.Abs(previous-motion.Height)<.001 &&
                      motion.Tick(2.50,dt)<0 && motion.Held,"re-grab interrupts fall continuously and silently");
                motion.Release(2.6);
                motion.Cancel();
                Check(!motion.Active && motion.Tick(2.75,dt)<0,"cancel clears pending contact");
                motion.Move(3,0,0);
                motion.Release(3.5);
                Check(motion.Tick(3.60,dt)==0 && motion.Tick(3.64,dt)<0 && motion.Impact>.7f,
                      "still release gets exactly one softest sound and keeps its rebound");
            }
        }
        static void Acts()
        {
            foreach(int hz in new[]{30,60,90,120,240})
            {
                var p=new Pose();
                p.Aim(1,0);
                for(int i=0;i<=hz*42;i++)
                {
                    p.Tick(i/(double)hz);
                    if(i%hz==0){
                        int s=i/hz;
                        var expected=s<10 || (s>=20 && s<30)?Performance.Act.Rest:
                            s<20?Performance.Act.Listen:Performance.Act.Drowse;
                        Check(p.Show.Action==expected && p.Show.Asleep==(s>=40),"idle timeline "+s+" at "+hz);
                    }
                    if(p.ContactL<.999f || p.ContactR<.999f || p.Grip>0)
                        throw new Exception("Act lifted a palm at "+i);
                    if(i>=hz*40 && (p.Blink<.999f || p.Show.Sleep<.99f))
                        throw new Exception("Sleeping pose did not settle");
                }
                float before=p.Sway;
                p.Aim(1,.001f);
                Check(p.Show.Asleep,"sensor jitter should not wake");
                p.Aim(1,.007f);p.Tick(42+1.0/hz);
                Check(p.Show.Action==Performance.Act.Rest && Math.Abs(before-p.Sway)<.048,"soft wake "+hz);
                p.Key('F',true);
                for(int i=2;i<=hz*11;i++)p.Tick(42+i/(double)hz);
                Check(p.Show.Action==Performance.Act.Rest && p.Keys[Desk.KeyIndex('F')]>.99,"held key blocks idle");
                p.Key('F',false);p.Tick(62.9);
                Check(p.Show.Action==Performance.Act.Rest,"release restarts quiet clock");
                p=new Pose(); p.Tick(0);p.Aim(-.91f,-.68f);
                p.Anchor(.72f,.4f); p.Pet(1);
                for(int i=1;i<=hz/3;i++){
                    p.Tick(i/(double)hz);
                    p.Aim(.72f+.0003f*(i%2),.4f);
                }
                Check(p.Show.Action==Performance.Act.Wink,"pointer jitter does not cancel a tap");
                for(int i=1;i<=hz/8;i++){
                    p.Tick(.34+i/(double)hz);
                    p.Aim(.72f+i*.93f/hz,.4f);
                }
                Check(!p.Show.Interactive,"cumulative movement interrupts at "+hz);
                p=new Pose();p.Tick(720);
                Check(p.Show.Action==Performance.Act.Rest,"late clock origin");
                p=new Pose();p.Tick(0);p.Tick(10.03);p.Tick(36);p.Tick(40.01);
                Check(p.Show.Asleep,"sparse frames preserve quiet timeline");
                p.ResetInput();p.Tick(41);
                Check(p.Show.Action==Performance.Act.Rest,"reset does not resume stale sleep");
                p.Mouse(1,0);p.Tick(54);
                Check(p.Show.Action==Performance.Act.Rest,"mouse hold keeps pet awake");
                p.Mouse(0,0);p.Tick(65);
                Check(p.Show.Action==Performance.Act.Listen,"second quiet interval starts from release");
                p.CarryBy(65,.01f,-.01f);p.Tick(65.02);
                Check(!p.Show.Interactive && p.Show.Action==Performance.Act.Rest,"carry interrupts listen");
                foreach(int dir in new[]{-1,1}){
                    p=new Pose(); p.Tick(0);p.Aim(-1,1);p.Pet(dir);
                    for(int i=1;i<=hz*.38;i++)p.Tick(i/(double)hz);
                    Check((dir<0?p.Show.LidL:p.Show.LidR)>.97 && p.Blink<.66,"unilateral wink "+hz);
                    float roll=p.Show.Roll;
                    p.Surprise();
                    Check(p.Show.Roll==roll && p.Show.Action==Performance.Act.Cheer,"promote from current pose");
                    int j=(int)(hz*.38);
                    for(int i=1;i<=hz*4/15;i++)p.Tick((i+j)/(double)hz);
                    Check(p.Joy>.98 && p.Flare>.98,"cheer onset "+hz);
                    p.Mouse(0,120);
                    for(int i=1;i<=hz/4;i++)p.Tick((i+j+hz*4/15)/(double)hz);
                    Check(p.Joy<.001f && p.Flare<.001f,"wheel takes over "+hz);
                }
            }
        }
        static void Cycles()
        {
            foreach (int rate in new[] { 30, 120 })
            {
                var p = new Pose();
                int closures=0;
                bool shut=false;
                for(int i=0; i<rate*11; i++){
                    p.Tick(i/(double)rate);
                    bool both=p.Expression.Values.M21==1 && p.Expression.Values.M22==1;
                    if(both && !shut) closures++;
                    shut=both;
                }
                Check(closures==3,"Both eyes seal on each resting blink");
            }
            var pet=new Pose();
            double wrap=200*Math.PI;
            for(int i=-240;i<0;i++)pet.Tick(wrap+i/120.0);
            float ear=pet.Expression.EarR, jaw=pet.Expression.Jaw;
            pet.Tick(wrap);
            Check(Math.Abs(ear-pet.Expression.EarR)<.02 && Math.Abs(jaw-pet.Expression.Jaw)<.2,
                  "Periodic clock does not reset the expression");
            pet=new Pose();pet.Tick(0);pet.Demo();
            for(int i=1;i<=852;i++)pet.Tick(i/120.0);
            Check(pet.Grip<.001 && pet.ContactL>.999 && pet.ContactR>.999,
                  "Both hands return to home keys before demo ends");
        }
        [STAThread]
        static int Main()
        {
            try
            {
                Modifiers();
                new InputTests().MouseButtons();
                new InputTests().HeldKeys();
                new InputTests().Hints();
                HintPositions();
                Preferences();
                HitTest();
                new InputTests().Animation();
                KeyAssignments();
                new InputTests().ResumeHeldKey('A', 'G', true);
                new InputTests().ResumeHeldKey('P', 'H', false);
                new InputTests().HoldDuringYield();
                new InputTests().MovingMouse(false);
                new InputTests().MovingMouse(true);
                new InputTests().Interaction();
                Carry();
                Acts();
                Cycles();
                Console.WriteLine("Passed {0} offline input and animation checks.", passed);
                return 0;
            }
            catch (Exception e) { Console.Error.WriteLine("Failed check {0}: {1}", passed + 1, e); return 1; }
        }
    }
}
