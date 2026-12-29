using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Bwaa
{
    // An independent process using the production STA form, frame clock, GPU and compositor.
    // No Host.Run singleton, no desktop capture, no generated OS keyboard/mouse input.
    internal sealed class InteractionProbe : IMessageFilter
    {
        [StructLayout(LayoutKind.Sequential)]
        struct Device { public ushort page,usage; public uint flags; public IntPtr target; }
        [StructLayout(LayoutKind.Sequential)]
        struct Rect { public int left,top,right,bottom; }
        [DllImport("user32.dll")] static extern uint GetRegisteredRawInputDevices([Out] Device[] dev, ref uint count, uint size);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
        [DllImport("user32.dll")] static extern IntPtr DefWindowProcW(IntPtr hwnd, int msg, IntPtr w, IntPtr l);

        readonly PetWindow window;
        readonly string output;
        readonly Pose p;
        readonly Switches inputs;
        readonly IntPtr hwnd;
        readonly Timer timer = new Timer { Interval=15 };
        readonly Stopwatch watch = new Stopwatch();
        IEnumerator<int> sequence;
        long next;
        int checks, ticks, active;
        bool success;
        double peakHeight, peakImpact;
        FieldInfo Field(string name) { return typeof(PetWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic); }
        T Get<T>(string name) { return (T)Field(name).GetValue(window); }
        Surface Surface { get { return Get<Surface>("surface"); } }
        HintLayer Hints { get { return Get<HintLayer>("hints"); } }
        InputHints Labels { get { return p.Feedback.Hints; } }
        InteractionProbe(PetWindow pet, string path)
        {
            window=pet; output=path;
            p=Get<Pose>("pose"); inputs=Get<Switches>("switches");
            // Ignore the physical cursor and suppress direct clicks on the test window.
            Field("muteUntil").SetValue(window, double.PositiveInfinity);
            Field("pass").SetValue(window, true);
            hwnd=window.Handle;
        }
        public bool PreFilterMessage(ref Message m)
        {
            if(m.HWnd!=hwnd) return false;
            if(m.Msg==0xff || m.Msg==0xfe) {
                // Keep registration real while discarding all physical packets before decoding.
                m.Result=DefWindowProcW(hwnd,m.Msg,m.WParam,m.LParam);
                return true;
            }
            if(m.Msg==FrameClock.Tick && window.Visible) {
                ticks++; if(p.Busy) active++;
                peakHeight=Math.Max(peakHeight,p.Carry.Height);
                peakImpact=Math.Max(peakImpact,p.Carry.Impact);
            }
            return false;
        }
        bool Registered()
        {
            uint n=16;
            var dev=new Device[n];
            uint count=GetRegisteredRawInputDevices(dev,ref n,(uint)Marshal.SizeOf(typeof(Device)));
            if(count>dev.Length) throw new Exception("GetRegisteredRawInputDevices failed");
            var devices=dev.Where(d=>d.target==hwnd && d.page==1 && (d.flags&0x100)!=0);
            return devices.Any(d=>d.usage==6) && devices.Any(d=>d.usage==2);
        }
        ToolStripMenuItem Item(string text) {
            return Get<ContextMenuStrip>("menu").Items.OfType<ToolStripMenuItem>().Single(i=>i.Text==text);
        }
        bool Selected(ToolStripMenuItem[] views,int index)
        {
            return Get<int>("viewIndex")==index && views[index].Checked && views.Count(v=>v.Checked)==1;
        }
        // Re-render the exact pose before another Tick. A checkmark alone
        // would not catch a missing or reversed camera angle in Present().
        unsafe bool MatchesView(int index)
        {
            int size=Surface.Width;
            using(var expected=new Surface(size,size)) {
                Get<Scene>("scene").Render(expected.Buffer,size,p,true,index==16?-31*Mesh.Pi/16:-index*Mesh.Pi/8);
                int* a=(int*)expected.Buffer, b=(int*)Surface.Buffer;
                for(int i=0;i<size*size;i++) if(a[i]!=b[i]) return false;
                return true;
            }
        }
        void Check(bool ok,string label)
        {
            if(!ok) throw new Exception("FAIL "+label);
            checks++; Console.WriteLine("OK {0,5} ms  {1}",watch.ElapsedMilliseconds,label);
        }
        void Save(string name)
        {
            // Exact premultiplied BGRA surface from the last submitted frame, never the screen.
            using(var frame=new Bitmap(Surface.Width,Surface.Height,PixelFormat.Format32bppPArgb))
            using(var g=Graphics.FromImage(frame))
            {
                g.DrawImageUnscaled(Surface.Image,0,0);
                if(Hints.Visible)
                    g.DrawImageUnscaled(Hints.Band.Image,0,(int)Math.Round(HintLayer.TopEdge*Surface.Width/320f));
                frame.Save(Path.Combine(output,name+".png"),ImageFormat.Png);
            }
        }
        unsafe void Packet(uint type, byte[] bytes)
        {
            int vk,delta,id,action;
            fixed(byte* data=bytes) action=Native.DecodeAction(type,data,out vk,out delta,out id);
            if(type==1) {
                if(action!=Native.KeyMake && action!=Native.KeyBreak) throw new Exception("Invalid keyboard fixture");
                inputs.Key((IntPtr)15,id,vk,action==Native.KeyMake,false,p.Time);
            } else inputs.Mouse(action,delta,false,p.Time);
        }
        void Key(char key,bool down)
        {
            var bytes=new byte[16];
            const string row="ASDFGHJKL";
            bytes[0]=(byte)(0x1e+row.IndexOf(key)); bytes[2]=(byte)(down ? 0 : 1); bytes[6]=(byte)key;
            Packet(1,bytes);
        }
        void Mouse(int buttons,int wheel=0)
        {
            var bytes=new byte[24];
            bytes[4]=(byte)buttons; bytes[5]=(byte)(wheel!=0 ? 4 : 0);
            bytes[6]=(byte)(wheel&255); bytes[7]=(byte)((wheel>>8)&255);
            Packet(0,bytes);
        }
        bool At(char vk,bool right)
        {
            var pos=Desk.KeyPos(Desk.KeyIndex(vk));
            var hand=right ? p.HandR : p.HandL;
            return Math.Abs(pos.X-hand.X)<11 && Math.Abs(pos.Z-hand.Z)<10;
        }
        // Exercise the pet's WndProc directly. No system events or real mouse movement.
        void PetWheel(Point pt,int delta,int flags=0)
        {
            var msg=Message.Create(hwnd,0x20a,new IntPtr((delta<<16)|flags),
                                   new IntPtr((pt.Y<<16)|(pt.X&65535)));
            typeof(PetWindow).GetMethod("WndProc",BindingFlags.Instance|BindingFlags.NonPublic)
                .Invoke(window,new object[]{msg});
        }
        bool WheelUi(Point pt,int flags=0x400)
        {
            return (bool)typeof(PetWindow).GetMethod("MouseUi",BindingFlags.Instance|BindingFlags.NonPublic)
                .Invoke(window,new object[]{flags,120,pt});
        }
        void SliderMouse(SizeControl slider,string method,MouseButtons buttons,int x)
        {
            typeof(SizeControl).GetMethod(method,BindingFlags.Instance|BindingFlags.NonPublic)
                .Invoke(slider,new object[]{new MouseEventArgs(buttons,0,x,slider.Height/2,0)});
        }
        void DrawMenu(ToolStripDropDown menu, ToolStripDropDown sizes)
        {
            Rectangle both=Rectangle.Union(menu.Bounds,sizes.Bounds);
            using(var bitmap=new Bitmap(both.Width,both.Height))
            {
                foreach(var level in new[]{menu,sizes})
                    level.DrawToBitmap(bitmap,new Rectangle(level.Left-both.Left,level.Top-both.Top,level.Width,level.Height));
                bitmap.Save(Path.Combine(output,"size-menu.png"),ImageFormat.Png);
            }
        }
        void MenuSizing(SizeControl slider)
        {
            var menu=Get<ContextMenuStrip>("menu");
            var sizes=Item("大小");
            menu.Show(window,new Point(20,20));
            sizes.ShowDropDown();
            try
            {
                Check(slider.Visible && slider.Width>=180 && slider.Height>=64 &&
                      slider.Percent==100 && slider.AccessibleName.Contains("100%"),"size slider shows current percentage");
                int x=slider.Width/2;
                SliderMouse(slider,"OnMouseDown",MouseButtons.Left,0);
                Check(slider.Percent==70 && Get<int>("logicalSize")==224,"slider low limit");
                SliderMouse(slider,"OnMouseMove",MouseButtons.Left,slider.Width);
                Check(slider.Percent==200 && Get<int>("logicalSize")==640,"drag to upper limit");
                SliderMouse(slider,"OnMouseMove",MouseButtons.Left,x);
                SliderMouse(slider,"OnMouseUp",MouseButtons.Left,x);
                Check(slider.Percent==135 && Get<int>("logicalSize")==432,"continuous slider midpoint");
                var at=slider.PointToScreen(new Point(x,slider.Height/2));
                var msg=Message.Create(slider.Handle,0x20a,new IntPtr(-240<<16),new IntPtr((at.Y<<16)|(at.X&65535)));
                typeof(SizeControl).GetMethod("WndProc",BindingFlags.Instance|BindingFlags.NonPublic)
                    .Invoke(slider,new object[]{msg});
                Check(slider.Percent==125 && slider.AccessibleName.Contains("125%") &&
                      !Registered(),"slider wheel with input linkage disabled");
                Check(menu.Visible && sizes.DropDown.Visible && slider.Parent==sizes.DropDown &&
                      sizes.DropDown.ClientRectangle.Contains(slider.Bounds) &&
                      !slider.Bounds.IntersectsWith(sizes.DropDownItems[1].Bounds),
                      "open slider and reset fit the submenu after adjusting");
                DrawMenu(menu,sizes.DropDown);
                using(var bitmap=new Bitmap(slider.Width,slider.Height))
                {
                    slider.DrawToBitmap(bitmap,new Rectangle(Point.Empty,slider.Size));
                    bitmap.Save(Path.Combine(output,"size-control.png"),ImageFormat.Png);
                }
            }
            finally { menu.Close(); Field("muteUntil").SetValue(window,double.PositiveInfinity); }
        }
        Point WheelSizing(SizeControl slider)
        {
            Point corner=Get<Point>("origin"), anchor=new Point(corner.X+Surface.Width*55/100,corner.Y+Surface.Height/2);
            int style=Native.GetWindowLongW(hwnd,-20);
            Field("muteUntil").SetValue(window,0.0);
            try
            {
                PetWheel(anchor,120);
                Check(slider.Percent==125 && !WheelUi(anchor),"click-through suppresses resizing");
                Field("pass").SetValue(window,false);
                Native.SetWindowLongW(hwnd,-20,style & ~0x20);
                PetWheel(corner,120);
                PetWheel(anchor,120,1);
                Field("pressing").SetValue(window,true);
            Field("pressedAt").SetValue(window,Get<Stopwatch>("time").Elapsed.TotalSeconds);
                PetWheel(anchor,120);
                Field("pressing").SetValue(window,false);
                Check(slider.Percent==125 && !WheelUi(corner),"transparent area, button and drag guards");
                using(var cover=new ToolStripDropDown {AutoClose=false})
                {
                    cover.Items.Add("遮挡测试");
                    cover.Show(new Point(anchor.X-10,anchor.Y-10));
                    PetWheel(anchor,120);
                    Check(cover.Bounds.Contains(anchor) && !WheelUi(anchor) && slider.Percent==125,
                          "another topmost window over the pet blocks zoom");
                    cover.Close();
                }
                var menu=Get<ContextMenuStrip>("menu");
                menu.Show(new Point(corner.X-150,corner.Y));
                PetWheel(anchor,120);
                Check(menu.Visible && !menu.Bounds.Contains(anchor) && !WheelUi(anchor) && slider.Percent==125,
                      "pet ignores wheels while the menu is open");
                menu.Close();
                Field("muteUntil").SetValue(window,0.0);
                Check(WheelUi(anchor) && !WheelUi(anchor,0x800),"only vertical raw wheel over pet is reserved for zoom");
                PetWheel(anchor,-30);
                PetWheel(anchor,-60);
                Check(slider.Percent==125,"precision wheel waits for one full detent");
                PetWheel(anchor,-30);
                Check(slider.Percent==120 && Get<int>("logicalSize")==384,"wheel decrements by five percent");
                PetWheel(anchor,240);
                Check(slider.Percent==130,"fast upward wheel applies both detents");
                PetWheel(anchor,-240);
            }
            finally
            {
                Field("muteUntil").SetValue(window,double.PositiveInfinity);
                Field("pass").SetValue(window,true);
                Native.SetWindowLongW(hwnd,-20,style);
            }
            return anchor;
        }

        // Seed the same grab offset as StartPress without acquiring capture.
        // Always release or cancel before yielding to the real desktop loop.
        Point BeginGrab()
        {
            int side=Get<int>("side");
            Point origin=Get<Point>("origin"), grab=new Point(side*43/100,side/2);
            Point press=new Point(origin.X+grab.X,origin.Y+grab.Y);
            Field("press").SetValue(window,press);
            Field("grab").SetValue(window,grab);
            Field("grabbedSize").SetValue(window,side);
            Field("pressing").SetValue(window,true);
            Field("pressedAt").SetValue(window,Get<Stopwatch>("time").Elapsed.TotalSeconds);
            return press;
        }
        void Gesture(string name,params object[] args)
        {
            typeof(PetWindow).GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(window,args);
        }
        Point QuickDrop()
        {
            Point origin=Get<Point>("origin"), press=BeginGrab();
            var time=Get<Stopwatch>("time");
            Gesture("Drag",new Point(press.X+4,press.Y-4));
            Check(!p.Carry.Held && !p.Carry.Active && Get<Point>("origin")==origin,
                  "four pixels on either axis remain a tap");
            Gesture("EndPress",true,time.Elapsed.TotalSeconds);
            Check(Get<double>("tapTime")>=0 && !p.Carry.Active,"small motion releases as a single tap");

            press=BeginGrab();
            Gesture("Drag",new Point(press.X-5,press.Y));
            Check(p.Carry.Active && p.Carry.Held,"fifth pixel starts the carry");
            Rectangle area=Screen.FromPoint(press).WorkingArea;
            Gesture("Drag",area.Location);
            Check(Get<Point>("origin")==area.Location,"grab respects the working-area corner");
            int side=Get<int>("side");
            var grab=Get<Point>("grab");
            var target=new Point(Math.Max(area.Left,origin.X-74),Math.Max(area.Top,origin.Y-37));
            Gesture("Drag",new Point(target.X+grab.X,target.Y+grab.Y));
            peakHeight=peakImpact=0;
            Gesture("EndPress",true,time.Elapsed.TotalSeconds);
            Check(!Get<bool>("pressing") && p.Carry.Active && !p.Carry.Held &&
                  Get<double>("tapTime")<0 && Get<int>("side")==side && Get<Point>("origin")==target,
                  "same-frame drag ends on the final grab anchor and cancels double-click");
            return target;
        }

        // Each yield lets the production render loop run for the indicated number of ms.
        IEnumerator<int> Exercise()
        {
            var hide=Item("隐藏桌宠");
            var sync=Item("键鼠联动");
            Get<NotifyIcon>("tray").Visible=false;
            yield return 260;
            Check(window.Visible && window.TopMost && ticks>0 && p.Time>0, "real desktop window and frame timer");
            Check((Native.GetWindowLongW(hwnd,-20)&0x8080020)==0x8080020, "layered, non-activating and click-through");
            Check(Get<bool>("listening") && Registered(),"Windows keyboard and mouse input sinks");
            Check(Surface.Solid(Surface.Width/2,Surface.Height/2) && !Surface.Solid(1,1),"face and transparent corner");
            var views=Item("视角").DropDownItems.Cast<ToolStripMenuItem>().ToArray();
            Check(Get<NotifyIcon>("tray").ContextMenuStrip==Get<ContextMenuStrip>("menu") &&
                  views.Length==17 && views[16].Text.StartsWith("348.75°") && Selected(views,16) && MatchesView(16),
                  "shared tray and window menu, 17 views, default 348.75 degrees");
            Check(views[15].Text.StartsWith("337.5°"),"previous 337.5 degree view still available");
            int beginIdle=ticks;
            double idleStart=watch.Elapsed.TotalSeconds;
            yield return 520;
            double idleRate=(ticks-beginIdle)/(watch.Elapsed.TotalSeconds-idleStart);
            Check(!p.Busy && idleRate>105 && idleRate<135,"visible idle window runs near 120 fps");
            sync.PerformClick();
            Check(!Registered() && !Get<bool>("listening"),"unregister via menu");
            sync.PerformClick();
            Check(Registered() && Get<bool>("listening"),"register again");
            p.Aim(0,0); yield return 130;
            Save("01-idle");
            foreach(char c in "AKSLDJ")
            {
                Key(c,true); yield return 112;
                Check(p.Busy && p.Keys[Desk.KeyIndex(c)]>.83f && At(c,"KLJ".Contains(c)), "typing "+c+" cap and palm");
                Check(Hints.Visible && Labels.KeyText==c.ToString(),"latest key label "+c);
                if(c=='L') Save("02-typing");
                Key(c,false);
            }
            // Hardware make repeats extend a single physical hold.
            for(int i=0;i<5;i++){ Key('A',true); yield return 165; }
            Check(p.Keys[Desk.KeyIndex('A')]>.97f && At('A',false),"sustained A and repeat suppression");
            Rect hintRect;
            Check(Hints.Visible && Labels.KeyText=="A" && (Native.GetWindowLongW(Hints.Handle,-20)&0x80800a0)==0x80800a0 &&
                GetWindowRect(Hints.Handle,out hintRect) && hintRect.left==Get<Point>("origin").X &&
                hintRect.top==Get<Point>("origin").Y+(int)Math.Round(HintLayer.TopEdge*Surface.Width/320f),
                "held letter on aligned, top-level click-through band");
            Save("03-hold");
            Key('A',false); yield return 230;
            Check(p.Keys.Max()<.06f,"caps rise after key-up");
            p.Aim(-.9f,.6f); yield return 270;
            Check(p.Grip>.93f && p.LookX<-.5f && p.MousePos.X>165,"grab and move mouse left");
            Save("04-left-motion");
            Check(!Hints.Visible,"mouse motion has no popup, released letter expired");
            for(int i=1;i<=14;i++) {
                float f=i/14f; p.Aim(-.9f+1.84f*f,.6f-1.49f*f); yield return 30;
            }
            yield return 200;
            Check(p.Busy && p.LookX>.55f && p.LookY<-.4f && p.Lean>.09f && p.MousePos.X<137 &&
                  Math.Abs(p.HandR.X-p.MousePos.X)<4, "eyes, head, palm and mouse track upper right");
            Mouse(1); yield return 150;
            Check(p.Left>.9f && p.Right<.1f && p.HandR.X<p.MousePos.X-3,"left click and hand pressure");
            Check(Hints.Visible && Labels.MouseText=="左键" && Scene.OnDesk(p.HandR).X>Scene.OnDesk(p.MousePos).X,
                  "left label matches rabbit-left half of mouse");
            Save("05-left-click");
            Mouse(2); yield return 125;
            Mouse(4); yield return 145;
            Check(p.Right>.9f && p.Left<.1f && p.HandR.X>p.MousePos.X+3,"right click and hand pressure");
            Check(Hints.Visible && Labels.MouseText=="右键" && Scene.OnDesk(p.HandR).X<Scene.OnDesk(p.MousePos).X,
                  "right label matches rabbit-right half of mouse");
            Save("06-right-click");
            Mouse(8); Mouse(0,360); yield return 180;
            Check(p.Right<.1f && p.Scroll>2.4f,"wheel forward and button release");
            Check(Hints.Visible && Labels.Direction==1,"wheel up hint");
            Save("06-up");
            Mouse(0,-240); yield return 185;
            Check(p.Scroll<1.4f && p.Scroll>.8f,"wheel reverse");
            Check(Hints.Visible && Labels.Direction==-1,"wheel down hint");
            Save("06-down");
            Key('J',true); yield return 240;
            Check(p.Grip<.08f && At('J',true) && p.Keys[Desk.KeyIndex('J')]>.9f,"return from mouse to keyboard");
            Check(Hints.Visible && Labels.Direction==-1 && Labels.KeyText=="J","two simultaneous hints");
            Save("07-return");
            Key('J',false); yield return 430; // Let the normal return to the home row finish first.
            var elapsed=Get<Stopwatch>("time");
            BeginGrab();
            Field("pressedAt").SetValue(window,elapsed.Elapsed.TotalSeconds-2);
            Gesture("EndPress",true,elapsed.Elapsed.TotalSeconds);
            Check(!p.Show.Interactive && Get<double>("tapTime")<0,"long hold is not a tap");
            BeginGrab(); Gesture("EndPress",true,elapsed.Elapsed.TotalSeconds);
            Check(p.Show.Action==Performance.Act.Wink && !p.Carry.Held,"first release starts wink immediately");
            yield return 142;
            Check(p.Show.Action==Performance.Act.Wink && p.Show.Focus>.6,"tap survives re-aim");
            BeginGrab(); Gesture("EndPress",true,elapsed.Elapsed.TotalSeconds);
            Check(p.Show.Action==Performance.Act.Cheer && Get<double>("tapTime")<0,"second release promotes to cheer");
            yield return 260;
            Check(p.Busy && p.Joy>.9f && p.ContactL==1 && p.ContactR==1,"double-click expression keeps both hands on desk");
            BeginGrab(); Gesture("EndPress",true,elapsed.Elapsed.TotalSeconds);
            Check(p.Show.Cheering && Get<double>("tapTime")<0,"third tap cannot restart a cheer as a wink");
            Save("08-surprise");
            Key('K',true); yield return 260;
            Check(p.Joy<.05 && At('K',true) && p.Keys[Desk.KeyIndex('K')]>.95,"resume typing interrupts gesture");
            Key('K',false); yield return 270;
            int before=Surface.Width;
            var slider=(SizeControl)Item("大小").DropDownItems.OfType<ToolStripControlHost>().Single().Control;
            sync.PerformClick();
            MenuSizing(slider);
            sync.PerformClick();
            yield return 285;
            Rect r;
            Check(GetWindowRect(hwnd,out r) && Get<int>("logicalSize")==400 && Surface.Width>before &&
                  Surface.Width==r.right-r.left && Surface.Height==r.bottom-r.top,"resize surface and native window to 125%");
            Save("09-resize");
            Point anchor=WheelSizing(slider);
            yield return 155;
            Point moved=Get<Point>("origin");
            Check(slider.Percent==120 && Math.Abs(anchor.X-moved.X-Surface.Width*.55)<1.6 &&
                  Math.Abs(anchor.Y-moved.Y-Surface.Height*.5)<1.6,"wheel preserves pointer anchor");
            Key('K',true); yield return 180;
            views[12].PerformClick(); yield return 120;
            Check(Hints.Visible && Hints.Band.Width==Surface.Width,"popup follows scale and view");
            Check(views[12].Text.StartsWith("270°") && Selected(views,12) && MatchesView(12) &&
                  Registered() && p.Keys[Desk.KeyIndex('K')]>.95 && At('K',true),"left view keeps held switch and palm");
            Save("10-left-side");
            Key('K',false);
            views[0].PerformClick(); yield return 135;
            Check(views[0].Text.StartsWith("0°") && Selected(views,0) && MatchesView(0) &&
                  p.Keys.Max()<.06f,"front view and switch release");
            Save("11-front");
            Point dropped=QuickDrop();
            yield return 310;
            Check(peakHeight>.5 && peakHeight<=1 && peakImpact>0 && p.Joy<.01 && !p.Carry.Held,
                  "quick drop produces a visible lift and impact without a double-click gesture");
            Check(GetWindowRect(hwnd,out r) && r.left==dropped.X && r.top==dropped.Y &&
                  Get<Point>("origin")==dropped,"published window stays at the drop point");
            yield return 620;
            Check(!p.Carry.Active && Math.Abs(p.Carry.Height)<.001 && Math.Abs(p.Carry.Impact)<.001 &&
                  Get<Point>("origin")==dropped,"carry and rebound settle without drifting");
            Point aborted=BeginGrab();
            Gesture("Drag",new Point(aborted.X,aborted.Y-12));
            Check(p.Carry.Held,"vertical movement also lifts the pet");
            Gesture("FinishPress",false);
            Check(!p.Carry.Active && !p.Carry.Held && !Get<bool>("pressing") &&
                  Get<double>("tapTime")<0,"cancel suppresses both drop and tap");
            Point hiding=BeginGrab();
            Gesture("Drag",new Point(hiding.X-12,hiding.Y));
            hide.PerformClick(); yield return 145;
            Check(!window.Visible && !Registered(),"hide and release input");
            Check(!Get<bool>("pressing") && !p.Carry.Held &&
                  !p.Carry.Active && p.Carry.Impact==0,"hide cancels an unfinished carry");
            PetWheel(anchor,120);
            Check(slider.Percent==120,"hidden window ignores pending wheel");
            Check(!Hints.Visible && Labels.KeyText==null,"hide clears popup and key state");
            float paused=p.Time;
            views[15].PerformClick(); yield return 110;
            Check(Selected(views,15) && !window.Visible && !Registered() && p.Time==paused &&
                  !Get<Stopwatch>("time").IsRunning,"changing view while hidden keeps input and clock paused");
            hide.PerformClick();
            Native.SetWindowLongW(hwnd,-20,Native.GetWindowLongW(hwnd,-20)|0x20);
            int oldTicks=ticks; yield return 240;
            Check(window.Visible && Registered() && ticks>oldTicks,"restore and restart frame timer");
            Check(Selected(views,15) && MatchesView(15) && p.Time>paused,"restore at selected angle");
            views[16].PerformClick(); yield return 110;
            Check(Selected(views,16) && MatchesView(16),"new default angle after restore");
            foreach(int pct in new[]{70,113,150,200,100})
            {
                if(pct==100) Item("大小").DropDownItems.OfType<ToolStripMenuItem>()
                    .Single(i=>i.Text.Contains("恢复默认")).PerformClick();
                else slider.Percent=pct;
                string size=pct+"%";
                Key('H',true); Mouse(4); yield return 180;
                Check(slider.Percent==pct && Get<int>("logicalSize")== (320*pct+50)/100 &&
                    Hints.Visible && Labels.KeyText=="H" && Labels.MouseText=="右键" &&
                    Hints.Band.Width==Surface.Width && GetWindowRect(Hints.Handle,out hintRect) &&
                    hintRect.right-hintRect.left==Surface.Width && hintRect.left==Get<Point>("origin").X,
                    "simultaneous key and button at "+size);
                Save("combo-"+size.TrimEnd('%'));
                Key('H',false); Mouse(8);
            }
            Item("输入提示与音效").PerformClick(); yield return 180;
            var panel=Get<InputSettings>("settings");
            Check(panel.Visible && panel.Controls.Count==10,"input and sound settings opened");
            using(var field=new TextBox())
            {
                Check(InputHints.CanShow(field.Handle),"ordinary native edit field allows a key label");
                field.PasswordChar='*';
                Check(!InputHints.CanShow(field.Handle),"standard password field suppresses key labels");
            }
            using(var bitmap=new Bitmap(panel.Width,panel.Height))
            {
                panel.DrawToBitmap(bitmap,new Rectangle(Point.Empty,panel.Size));
                bitmap.Save(Path.Combine(output,"12-settings.png"),ImageFormat.Png);
            }
            var change=typeof(InputSettings).GetMethod("Change",BindingFlags.Instance|BindingFlags.NonPublic);
            Action<string,int> apply=(name,v)=>change.Invoke(panel,new object[]{name,v});
            apply("keyTone",3); apply("mouseTone",2); apply("volume",73);
            var opt=p.Feedback.Options;
            Check(opt.KeyTone==3 && opt.MouseTone==2 && opt.Volume==73,"tone selectors and independent local volume");
            Item("静音").PerformClick();
            Check(opt.Mute && panel.Controls["mute"].AccessibleName.Contains("开"),"tray mute syncs with panel");
            apply("showKeys",0); Key('D',true); Mouse(1); yield return 180;
            Check(Labels.KeyText==null && Labels.MouseText=="左键" && p.Keys[Desk.KeyIndex('D')]>.9f,
                "hide keyboard labels without disabling movement or mouse label");
            Key('D',false); Mouse(2);
            apply("showMouse",0); Mouse(0,120); yield return 140;
            Check(!Hints.Visible,"mouse display independently disabled");
            panel.Close(); yield return 100;
            Check(Get<InputSettings>("settings")==null && window.Visible,"settings closed without exiting pet");
            Check(active>25 && ticks>=active,"active frames dispatched");
            Console.WriteLine("PASS checks={0} dispatched={1} active={2} size={3} durationMs={4}",
                              checks,ticks,active,Surface.Width,watch.ElapsedMilliseconds);
            success=true;
        }
        void Step(object sender,EventArgs e)
        {
            if(watch.ElapsedMilliseconds<next) return;
            try {
                if(sequence.MoveNext()) { next=watch.ElapsedMilliseconds+sequence.Current; return; }
            } catch(Exception ex) { Console.Error.WriteLine(ex); }
            timer.Stop(); window.Close();
        }
        int Run()
        {
            Application.AddMessageFilter(this);
            try {
                using(timer) using(sequence=Exercise()) {
                    timer.Tick+=Step;
                    window.Shown+=delegate { watch.Start(); timer.Start(); };
                    Application.Run(window);
                }
            } finally { Application.RemoveMessageFilter(this); }
            return success ? 0 : 1;
        }
        [STAThread] static int Main(string[] args)
        {
            try {
                int seconds=args.Length>1 ? int.Parse(args[1]) : 30;
                using(var deadline=new System.Threading.Timer(delegate {
                    Console.Error.WriteLine("Interaction probe timeout");
                    Environment.Exit(124);
                },null,seconds*1000,-1))
                {
                    string path=Directory.CreateDirectory(args[0]).FullName;
                    Native.SetProcessDpiAwarenessContext(new IntPtr(-4));
                    Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);
                    using(var pet=new PetWindow(new InputOptions(),()=>new IntPtr(1),false))
                        return new InteractionProbe(pet,path).Run();
                }
            } catch(Exception e) { Console.Error.WriteLine(e); return 2; }
        }
    }
}
