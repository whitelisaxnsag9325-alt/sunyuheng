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

        void Interaction()
        {
            pose.Key('H', true); pose.Key('J', true); Advance(25);
            Check(pose.HandR.X-pose.HandL.X>=42.9f, "Adjacent keys keep palms separate");
            Check(pose.Keys[Desk.KeyIndex('H')]>.98 && pose.Keys[Desk.KeyIndex('J')]>.98, "Two held switches");
            pose.Key('H', false);pose.Key('J', false);Advance(110);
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
                Preferences();
                HitTest();
                new InputTests().Animation();
                new InputTests().Interaction();
                Cycles();
                Console.WriteLine("Passed {0} offline input and animation checks.", passed);
                return 0;
            }
            catch (Exception e) { Console.Error.WriteLine("Failed check {0}: {1}", passed + 1, e); return 1; }
        }
    }
}
