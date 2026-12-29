using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Runtime.InteropServices;

namespace Bwaa
{
    // At most one transient keycap. Its name comes from a fixed key legend,
    // never the typed text or IME. No history, timestamps of past keys or I/O.
    internal sealed class InputHints
    {
        const double Lifetime = .56;
        const int ES_PASSWORD = 0x20, GWL_STYLE = -16;
        [StructLayout(LayoutKind.Sequential)]
        struct GuiInfo
        {
            public int size, flags;
            public IntPtr active, focus, capture, menuOwner, moveSize, caret;
            public int left, top, right, bottom;
        }
        [DllImport("user32.dll")] static extern bool GetGUIThreadInfo(uint thread, ref GuiInfo info);
        static readonly int infoSize = Marshal.SizeOf(typeof(GuiInfo));

        internal static bool CanShow(IntPtr hwnd)
        {
            // Standard Win32/WinForms password fields. No cross-process
            // SendMessage or automation calls from the render thread.
            if (hwnd == IntPtr.Zero) return false;
            int style = Native.GetWindowLongW(hwnd, GWL_STYLE);
            return style != 0 && (style & ES_PASSWORD) == 0;
        }
        static IntPtr SafeFocus()
        {
            var info = new GuiInfo { size = infoSize };
            if (!GetGUIThreadInfo(0, ref info) || !CanShow(info.focus)) return IntPtr.Zero;
            return info.focus;
        }

        static readonly string[] Names = Legends();
        static readonly string[] Buttons = { "", "左键", "右键", "左右", "中键", "左中", "中右", "三键" };
        static string[] Legends()
        {
            string[] label = new string[256];
            for (int i=0; i<26; i++) label[0x41+i]=((char)('A'+i)).ToString();
            for (int i=0; i<10; i++) { label[0x30+i]=i.ToString(); label[0x60+i]=label[0x30+i]; }
            for (int i=0; i<24; i++) label[0x70+i]="F"+(i+1);
            label[8]="退格"; label[9]="Tab"; label[13]="回车"; label[19]="Pause"; label[20]="Caps";
            label[16]=label[0xa0]=label[0xa1]="Shift";
            label[17]=label[0xa2]=label[0xa3]="Ctrl";
            label[18]=label[0xa4]=label[0xa5]="Alt";
            label[27]="Esc"; label[32]="空格"; label[33]="PgUp"; label[34]="PgDn";
            label[35]="End"; label[36]="Home";
            label[37]="←"; label[38]="↑"; label[39]="→"; label[40]="↓";
            label[44]="PrtSc"; label[45]="Ins"; label[46]="Del";
            label[91]=label[92]="Win"; label[93]="菜单";
            label[106]="*"; label[107]="+"; label[109]="-"; label[110]="."; label[111]="/";
            label[144]="Num"; label[145]="ScrLk";
            label[0xba]=";"; label[0xbb]="="; label[0xbc]=","; label[0xbd]="-";
            label[0xbe]="."; label[0xbf]="/"; label[0xc0]=((char)96).ToString();
            label[0xdb]="["; label[0xdc]="\\"; label[0xdd]="]"; label[0xde]="'";
            label[0xad]="静音"; label[0xae]="音量−"; label[0xaf]="音量+";
            label[0xb0]="下一首"; label[0xb1]="上一首"; label[0xb3]="播放";
            return label;
        }

        readonly Func<IntPtr> focus;
        IntPtr owner;
        int current, buttons, held;
        bool synthetic;
        double keyIn, keyUntil, mouseIn, mouseUntil, wheelAt;
        internal int Direction { get; private set; }
        internal string KeyText { get { return Names[current]; } }
        internal string MouseText { get { return Buttons[buttons]; } }

        internal InputHints(Func<IntPtr> check=null) { focus=check ?? SafeFocus; }
        internal void Key(double t,int vk,bool down,bool demo)
        {
            if(!down)
            {
                if(current==vk) keyUntil=Math.Max(keyIn+Lifetime,t+.24);
                return;
            }
            owner=demo ? IntPtr.Zero : focus();
            if((!demo && owner==IntPtr.Zero) || vk<1 || vk>=Names.Length || Names[vk]==null)
            {
                Clear(true,false);
                return;
            }
            synthetic=demo;
            current=vk;
            keyIn=t;
            keyUntil=double.PositiveInfinity;
        }

        // The rabbit's debounced mask is left=1, right=2, middle=4.
        internal void Mouse(double t,int before,int after,int wheel,bool horizontal)
        {
            int down=after & ~before;
            held=(held | down) & after;
            if(wheel!=0)
            {
                int next=(horizontal?2:1)*Math.Sign(wheel);
                if(Direction!=next || t-wheelAt>.18) mouseIn=t;
                Direction=next;
                wheelAt=t;
                mouseUntil=t+Lifetime;
                buttons=0;
            }
            else if(down!=0)
            {
                buttons=held;
                Direction=0;
                mouseIn=t;
                mouseUntil=t+Lifetime;
            }
            else if(Direction==0 && buttons!=0)
            {
                if(held!=0) buttons=held;
                else mouseUntil=Math.Max(mouseUntil,t+.24);
            }
        }
        internal void Clear(bool key,bool mouse)
        {
            if(key) { current=0; owner=IntPtr.Zero; }
            if(mouse) { Direction=buttons=held=0; mouseUntil=-10; }
        }
        internal bool Visible(double t)
        {
            if(current!=0 && (t>=keyUntil || (!synthetic && owner!=focus()))) Clear(true,false);
            if(t>=mouseUntil) { Direction=0; buttons=held; }
            return current!=0 || buttons!=0 || Direction!=0;
        }
        static float Smooth(double x)
        {
            x=Math.Max(0,Math.Min(1,x));
            return (float)(x*x*(3-2*x));
        }

        // Put each label beside the hand doing the work. Facing the rabbit
        // reverses left and right. Treat the two exact profiles consistently.
        internal static float Anchor(int hand,int view)
        {
            float degrees=Scene.ViewDegrees(view);
            bool back=degrees>90 && degrees<270;
            return (hand==0)^back ? 270 : 50;
        }
        static void Pop(Graphics g,HintSprite sprite,float x,float baseline,double age,double remaining)
        {
            float rise=Smooth(age/.091), settle=Smooth((age-.091)/.068);
            float exit=Smooth(1-remaining/.19);
            float opacity=(.52f+.48f*Smooth(age/.045))*(1-exit);
            float scale=.78f+.28f*rise-.06f*settle-.07f*exit;
            float y=baseline+12-14*rise+2*settle-7*exit;
            float edge=sprite.HalfWidth*scale;
            x=Math.Max(edge,Math.Min(320-edge,x));
            sprite.Paint(g,x,y,scale,opacity);
        }
        internal void Draw(Graphics g,double t,Pose pose,int view,HintArt art)
        {
            if(current!=0)
            {
                float x=Anchor(pose.HandFor(Desk.KeyIndex(current)),view);
                art.Key.Set(Names[current],0,current>=37 && current<=40 ? current : 0);
                Pop(g,art.Key,x,94,t-keyIn,keyUntil-t);
            }
            if(buttons==0 && Direction==0) return;
            // A separate lower lane keeps a right-hand key and mouse visible
            // together without moving either sticker when the other expires.
            float mx=Anchor(1,view);
            double a=t-wheelAt;
            float pulse=2.6f*Smooth(a/.024)*(1-Smooth((a-.036)/.074));
            int arrow=Direction==-2?37:Direction==2?39:Direction==1?38:Direction==-1?40:0;
            art.Mouse.Set(Buttons[buttons],arrow==0 ? buttons : 4,arrow);
            float y=174+(Math.Abs(Direction)==1 ? -Direction*pulse : 0);
            Pop(g,art.Mouse,mx,y,t-mouseIn,held!=0 ? double.PositiveInfinity : mouseUntil-t);
        }
    }

    internal sealed class HintArt : IDisposable
    {
        internal readonly HintSprite Key=new HintSprite(), Mouse=new HintSprite();
        public void Dispose() { Key.Dispose(); Mouse.Dispose(); }
    }

    // Rasterise a new face only when its legend changes. Composite the whole
    // sticker at once so the shadow and the white rim fade at the same rate.
    internal sealed class HintSprite : IDisposable
    {
        readonly ImageAttributes alpha=new ImageAttributes();
        readonly ColorMatrix matrix=new ColorMatrix();
        Bitmap face;
        string label;
        int mask, arrow;
        const int Ratio=3;
        internal float HalfWidth { get { return face.Width/(2f*Ratio); } }
        internal static Color Ink(int rgb) { return Color.FromArgb(255,rgb>>16,(rgb>>8)&255,rgb&255); }
        internal static GraphicsPath Round(float x,float y,float w,float h,float radius)
        {
            var p=new GraphicsPath();
            float d=radius*2;
            p.AddArc(x,y,d,d,180,90); p.AddArc(x+w-d,y,d,d,270,90);
            p.AddArc(x+w-d,y+h-d,d,d,0,90); p.AddArc(x,y+h-d,d,d,90,90);
            p.CloseFigure();
            return p;
        }
        static void Ears(Graphics g,float at,Color rim,Color inner)
        {
            for(int s=-1;s<=1;s+=2)
            {
                var old=g.Save();
                g.TranslateTransform(at+4*s,-14);
                g.RotateTransform(s*16);
                using(var p=new Pen(rim,1.65f))
                using(var fill=new SolidBrush(inner))
                {
                    g.FillEllipse(Brushes.White,-4.7f,-16,9.4f,19);
                    g.DrawEllipse(p,-4.7f,-16,9.4f,19);
                    g.FillEllipse(fill,-2.25f,-13.6f,4.5f,12.3f);
                }
                g.Restore(old);
            }
        }
        static void MouseIcon(Graphics g,int pressed,Color ink)
        {
            using(var shell=Round(-8,-11,16,22,7.8f))
            using(var pen=new Pen(ink,1.8f))
            using(var hot=new SolidBrush(Ink(0xF14E94)))
            {
                g.FillPath(Brushes.White,shell);
                var state=g.Save();
                g.SetClip(shell,CombineMode.Intersect);
                if((pressed&1)!=0) g.FillRectangle(hot,-9,-12,9,11);
                if((pressed&2)!=0) g.FillRectangle(hot,0,-12,9,11);
                g.Restore(state);
                g.DrawPath(pen,shell);
                g.DrawLine(pen,-8,-.6f,8,-.6f);
                g.DrawLine(pen,0,-11,0,-.6f);
                if((pressed&4)!=0)
                {
                    using(var wheel=Round(-2.8f,-7.8f,5.6f,10,2.7f))
                    {
                        g.FillPath(hot,wheel);
                        g.DrawPath(pen,wheel);
                    }
                }
            }
        }
        static void DrawArrow(Graphics g,int direction,Color ink)
        {
            var old=g.Save();
            g.RotateTransform(90*(direction-39));
            using(var p=new Pen(ink,2.8f))
            {
                p.StartCap=p.EndCap=LineCap.Round;
                p.LineJoin=LineJoin.Round;
                g.DrawLine(p,-8,0,8,0);
                g.DrawLines(p,new[]{new PointF(1,-7),new PointF(8,0),new PointF(1,7)});
            }
            g.Restore(old);
        }
        internal void Set(string text,int pressed,int direction)
        {
            if(label==text && mask==pressed && arrow==direction && face!=null) return;
            if(face!=null) face.Dispose();
            label=text; mask=pressed; arrow=direction;
            bool mouse=pressed!=0;
            bool single=!mouse && text.Length==1;
            int w=mouse ? (arrow!=0 ? 60 : 68) : single ? 46 : text.Length>3 ? 76 : text.Length>2 ? 70 : 60;
            face=new Bitmap((w+12)*Ratio,76*Ratio,PixelFormat.Format32bppPArgb);
            Color rim=Ink(mouse?0xA14482:0x6353BE), ink=Ink(mouse?0x642552:0x352773);
            float h=w/2f;
            using(var g=Graphics.FromImage(face))
            using(var shell=Round(-h,-18,w,41,15))
            using(var top=Round(-h+1,-17,w-2,35.5f,14))
            using(var baseFill=new LinearGradientBrush(new PointF(-h,0),new PointF(h,0),
                Ink(mouse?0xFF98BA:0x79C8FF),Ink(mouse?0xD68AFB:0xB18AFF)))
            using(var cream=new LinearGradientBrush(new PointF(0,-18),new PointF(0,19),Color.White,
                Ink(mouse?0xFFDBEE:0xE0DEFF)))
            using(var shadow=new SolidBrush(Color.FromArgb(60,55,27,104)))
            using(var outline=new Pen(rim,1.7f))
            using(var glint=new Pen(Color.White,1.35f))
            using(var brush=new SolidBrush(ink))
            {
                g.SmoothingMode=SmoothingMode.AntiAlias;
                g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
                g.ScaleTransform(Ratio,Ratio);
                g.TranslateTransform(h+6,38);
                g.TranslateTransform(0,2.5f);
                g.FillPath(shadow,shell);
                g.TranslateTransform(0,-2.5f);
                Ears(g,0,rim,Ink(mouse?0xDFB7F8:0xFFA8CD));
                g.FillPath(baseFill,shell);
                g.FillPath(cream,top);
                g.DrawPath(glint,top);
                g.DrawPath(outline,shell);
                if(mouse)
                {
                    g.TranslateTransform(15-h,0);
                    MouseIcon(g,pressed,ink);
                    g.TranslateTransform(h-4,0);
                }
                if(arrow!=0) DrawArrow(g,arrow,ink);
                else
                {
                    using(var font=new Font(single ? "Segoe UI" : "Microsoft YaHei UI",
                        single?25:mouse?16:text.Length>=4?15:17,FontStyle.Bold,GraphicsUnit.Pixel))
                    using(var format=new StringFormat(StringFormat.GenericTypographic)
                        {Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap})
                        g.DrawString(text,font,brush,0,-.8f,format);
                }
            }
        }
        internal void Paint(Graphics g,float x,float y,float scale,float opacity)
        {
            float k=scale/Ratio;
            var box=new RectangleF(x-face.Width*k/2,y-face.Height*k/2,face.Width*k,face.Height*k);
            if(opacity>=.999f) g.DrawImage(face,box);
            else
            {
                matrix.Matrix33=opacity;
                alpha.SetColorMatrix(matrix);
                g.DrawImage(face,new[] {box.Location,new PointF(box.Right,box.Top),new PointF(box.Left,box.Bottom)},
                    new RectangleF(0,0,face.Width,face.Height),GraphicsUnit.Pixel,alpha);
            }
        }
        internal void Reset()
        {
            if(face!=null) { face.Dispose(); face=null; }
            label=null;
        }
        public void Dispose() { Reset(); alpha.Dispose(); }
    }

    // A separate click-through band keeps the pet's hit mask and 3D buffer intact.
    internal sealed class HintLayer : Form
    {
        readonly HintArt art=new HintArt();
        internal Surface Band { get; private set; }
        internal const int TopEdge=36, HeightUnits=186;
        internal HintLayer()
        {
            FormBorderStyle=FormBorderStyle.None;
            StartPosition=FormStartPosition.Manual;
            ShowInTaskbar=false;
            AutoScaleMode=AutoScaleMode.None;
            TopMost=true;
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                var p=base.CreateParams;
                p.ExStyle|=0x080800A0; // NOACTIVATE | LAYERED | TOOLWINDOW | TRANSPARENT
                return p;
            }
        }
        internal void Clear()
        {
            if(Visible) Hide();
            if(Band!=null) Band.G.Clear(Color.Transparent);
            art.Key.Reset();
        }
        void SizeBand(int side)
        {
            float scale=side/320f;
            if(Band==null || Band.Width!=side)
            {
                if(Band!=null) Band.Dispose();
                Band=new Surface(side,(int)Math.Ceiling(HeightUnits*scale));
                Band.G.ScaleTransform(scale,scale);
                Band.G.TranslateTransform(0,-TopEdge);
                Band.G.InterpolationMode=InterpolationMode.HighQualityBilinear;
            }
        }
        internal void Warm(Form pet,Point origin,int side,Pose pose)
        {
            // Load Latin and CJK fonts, the vector wheel and the transparent
            // window before starting the 120 Hz clock. Never show sample data.
            SizeBand(side);
            var sample=new InputHints();
            sample.Key(0,'A',true,true);
            sample.Mouse(0,0,1,0,false);
            sample.Draw(Band.G,.025,pose,Scene.DefaultView,art);
            sample.Key(.1,32,true,true);
            sample.Mouse(.1,1,0,120,false);
            sample.Draw(Band.G,.3,pose,Scene.DefaultView,art);
            Band.G.Clear(Color.Transparent);
            Band.G.Flush();
            int top=origin.Y+(int)Math.Round(TopEdge*side/320f);
            Bounds=new Rectangle(origin.X,top,side,Band.Height);
            if(Band.Show(Handle,origin.X,top)) Show(pet);
            Clear();
        }
        internal void Present(Form pet,Point origin,int side,double t,Pose pose,int view)
        {
            var hints=pose.Feedback.Hints;
            if(!hints.Visible(t)) { if(Visible) Clear(); return; }
            if(hints.KeyText==null) art.Key.Reset();
            SizeBand(side);
            Band.G.Clear(Color.Transparent);
            hints.Draw(Band.G,t,pose,view,art);
            Band.G.Flush();
            int top=origin.Y+(int)Math.Round(TopEdge*side/320f);
            if(!Visible) Bounds=new Rectangle(origin.X,top,side,Band.Height);
            if(Band.Show(Handle,origin.X,top) && !Visible) Show(pet);
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing)
            {
                if(Band!=null) { Band.Dispose(); Band=null; }
                art.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
