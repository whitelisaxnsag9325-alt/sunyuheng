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
            if(m.Msg==FrameClock.Tick && window.Visible) { ticks++; if(p.Busy) active++; }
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
            Key('J',false);
            p.Surprise(); yield return 260;
            Check(p.Busy && p.Joy>.9f && p.ContactL==1 && p.ContactR==1,"double-click expression keeps both hands on desk");
            Save("08-surprise");
            Key('K',true); yield return 260;
            Check(p.Joy<.05 && At('K',true) && p.Keys[Desk.KeyIndex('K')]>.95,"resume typing interrupts gesture");
            Key('K',false); yield return 270;
            int before=Surface.Width;
            Item("大小").DropDownItems.OfType<ToolStripMenuItem>().Single(i=>i.Text=="125%").PerformClick();
            yield return 285;
            Rect r;
            Check(GetWindowRect(hwnd,out r) && Get<int>("logicalSize")==400 && Surface.Width>before &&
                  Surface.Width==r.right-r.left && Surface.Height==r.bottom-r.top,"resize surface and native window to 125%");
            Save("09-resize");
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
            hide.PerformClick(); yield return 145;
            Check(!window.Visible && !Registered(),"hide and release input");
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
            foreach(string size in new[]{"70%","150%","200%","100%"})
            {
                Item("大小").DropDownItems.OfType<ToolStripMenuItem>().Single(i=>i.Text==size).PerformClick();
                Key('H',true); Mouse(4); yield return 180;
                Check(Hints.Visible && Labels.KeyText=="H" && Labels.MouseText=="右键" &&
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
