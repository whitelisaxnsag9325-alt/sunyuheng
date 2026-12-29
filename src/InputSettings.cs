using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Bwaa
{
    // A modeless window: the pet keeps moving, and the user can type in
    // another app to try a new sound without first closing this page.
    internal sealed class InputSettings : Form
    {
        const int W=552,H=508;
        static readonly Color Paper=HintSprite.Ink(0xF6F5FD), Ink=HintSprite.Ink(0x30294E),
            Muted=HintSprite.Ink(0x69637F), Accent=HintSprite.Ink(0x6851C5), Track=HintSprite.Ink(0xE7E4F4);
        readonly Font title=Type(19,true), body=Type(14,true), small=Type(13,false), bold=Type(13,true);
        readonly Feedback feedback;
        readonly InputOptions opt;
        readonly HintArt art=new HintArt();
        readonly Timer save=new Timer { Interval=280 };
        Form credits;
        float scale;
        string note="";
        bool failed;
        static Font Type(int px,bool heavy)
        {
            return new Font("Microsoft YaHei UI",px,heavy?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);
        }
        internal InputSettings(Feedback model,Icon icon,Rectangle area)
        {
            feedback=model; opt=model.Options;
            Icon=icon;
            Text="疯狂的兔子 · 输入提示与音效";
            BackColor=Paper;
            FormBorderStyle=FormBorderStyle.FixedSingle;
            AutoScaleMode=AutoScaleMode.None;
            DoubleBuffered=true;
            StartPosition=FormStartPosition.Manual;
            MaximizeBox=false;
            art.Key.Set("A",0,0); art.Mouse.Set("",4,38);
            Add("showKeys","按键名称",24,55,246,77);
            Add("showMouse","鼠标操作",282,55,246,77);
            Add("sound","键鼠与拖动音效",365,150,163,34);
            Add("volume","音量",44,206,337,40);
            Add("mute","静音",407,206,101,40);
            Add("keyTone","键盘音色",44,302,464,40);
            Add("previewKey","试听键盘音色",431,264,77,32);
            Add("mouseTone","鼠标音色",44,397,464,40);
            Add("previewMouse","试听鼠标音色",431,359,77,32);
            Add("credits","音效来源",432,466,96,31);
            save.Tick+=delegate { Commit(); };
            SizeFor(area,Native.Dpi(new Point(area.Left+area.Width/2,area.Top+area.Height/2)));
            Location=new Point(area.Left+(area.Width-Width)/2,area.Top+(area.Height-Height)/2);
            RefreshOptions();
        }
        void Add(string key,string text,int x,int y,int w,int h)
        {
            Controls.Add(new Setting(this,key,text,new Rectangle(x,y,w,h)){TabIndex=Controls.Count});
        }
        int Px(int v) { return (int)Math.Round(v*scale); }
        void SizeFor(Rectangle area,int dpi)
        {
            scale=Math.Min(dpi/96f,Math.Min((area.Width-30f)/W,(area.Height-86f)/H));
            scale=Math.Max(.65f,scale);
            ClientSize=new Size(Px(W),Px(H));
            foreach(Setting c in Controls)
            {
                Rectangle r=c.LayoutBox;
                c.Bounds=new Rectangle(Px(r.X),Px(r.Y),Px(r.Width),Px(r.Height));
            }
            Invalidate(true);
        }
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if(m.Msg==0x02e0 && !IsDisposed)
                SizeFor(Screen.FromControl(this).WorkingArea,(int)m.WParam&65535);
        }
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd,uint flags);
        internal bool OwnsFocus { get { return ContainsFocus || (credits!=null && credits.ContainsFocus); } }
        internal bool OverSettings(Point p)
        {
            var root=GetAncestor(WindowFromPoint(p),2);
            return (IsHandleCreated && root==Handle) || (credits!=null && credits.IsHandleCreated && root==credits.Handle);
        }
        internal void RefreshOptions()
        {
            note="";
            foreach(Setting c in Controls) c.RefreshValue();
            Invalidate(true);
        }
        void Commit()
        {
            save.Stop();
            failed=!opt.Save();
            Invalidate();
        }
        void Change(string key,int value)
        {
            bool preview=key.StartsWith("preview") || key.EndsWith("Tone");
            switch(key)
            {
                case "showKeys": opt.ShowKeys=!opt.ShowKeys; break;
                case "showMouse": opt.ShowMouse=!opt.ShowMouse; break;
                case "sound": opt.Sound=!opt.Sound; break;
                case "mute": opt.Mute=!opt.Mute; break;
                case "volume": opt.Volume=Math.Max(0,Math.Min(100,value)); break;
                case "keyTone": opt.KeyTone=value; break;
                case "mouseTone": opt.MouseTone=value; break;
                case "credits": Sources(); return;
            }
            if(!key.StartsWith("preview"))
            {
                feedback.Apply();
                save.Stop(); save.Start();
            }
            RefreshOptions();
            if(!preview) return;
            bool keys=key=="keyTone" || key=="previewKey";
            if(opt.Mute) note="已静音，关闭静音后可试听。";
            else if(opt.Volume==0) note="音量为 0，请先调高音量。";
            else
            {
                note=(keys?"键盘音色已选「"+InputOptions.Keys[opt.KeyTone]:"鼠标音色已选「"+InputOptions.Buttons[opt.MouseTone])+"」";
                if(feedback.Audio!=null)
                {
                    if(keys) feedback.Audio.PreviewKey();
                    else feedback.Audio.PreviewMouse();
                }
            }
        }
        void Sources()
        {
            using(var box=new Form { Text="音效来源与许可",Icon=Icon,ShowInTaskbar=false,
                StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(Px(520),Px(400)) })
            using(var copy=new Font("Microsoft YaHei UI",10))
            {
                credits=box;
                var text=new RichTextBox { Dock=DockStyle.Fill,BorderStyle=BorderStyle.None,
                    ReadOnly=true,BackColor=Color.White,ForeColor=Ink,Font=copy,DetectUrls=false,Text=InputAudio.Credits };
                box.Padding=new Padding(Px(18)); box.BackColor=Color.White;
                box.Controls.Add(text);
                box.ShowDialog(this);
                credits=null;
            }
        }
        protected override bool ProcessCmdKey(ref Message m,Keys keyData)
        {
            if(keyData==Keys.Escape) { Close(); return true; }
            return base.ProcessCmdKey(ref m,keyData);
        }
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if(save.Enabled) Commit();
            base.OnFormClosing(e);
        }
        static void Fill(Graphics g,Color color,float x,float y,float w,float h,float r)
        {
            using(var path=HintSprite.Round(x,y,w,h,r))
            using(var brush=new SolidBrush(color)) g.FillPath(brush,path);
        }
        static void Label(Graphics g,string text,Font font,Color ink,float x,float y,float w,float h,
                          StringAlignment align=StringAlignment.Near)
        {
            using(var brush=new SolidBrush(ink))
            using(var fmt=new StringFormat { Alignment=align,LineAlignment=StringAlignment.Center,FormatFlags=StringFormatFlags.NoWrap })
                g.DrawString(text,font,brush,new RectangleF(x,y,w,h),fmt);
        }
        void Prepare(Graphics g)
        {
            g.ScaleTransform(scale,scale);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.TextRenderingHint=TextRenderingHint.AntiAliasGridFit;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g=e.Graphics;
            Prepare(g);
            Label(g,"输入提示",title,Ink,24,13,140,34);
            Label(g,"共享屏幕或输入密码前，请关闭「键鼠联动」。",small,Muted,155,15,373,32,StringAlignment.Far);
            Label(g,"声音",title,Ink,24,149,140,34);
            Fill(g,Color.White,24,193,504,264,18);
            using(var line=new Pen(Track)) g.DrawLine(line,44,257,508,257);
            Label(g,"键盘音色",body,Ink,44,264,227,32);
            Label(g,"鼠标音色",body,Ink,44,359,227,32);
            string info=failed?"设置仅本次生效，请检查本地目录写入权限。":
                note!=""?note:opt.Mute?"已静音，试听也已关闭。":
                !opt.Sound?"已关闭键鼠与拖动音效，仍可试听。":"选择音色即可试听，设置自动保存。";
            Label(g,info,small,failed?HintSprite.Ink(0xB53166):Muted,24,465,400,32);
        }
        protected override void Dispose(bool disposing)
        {
            if(disposing)
            {
                save.Dispose(); art.Dispose();
                title.Dispose(); body.Dispose(); small.Dispose(); bold.Dispose();
            }
            base.Dispose(disposing);
        }

        sealed class Setting : Control
        {
            readonly InputSettings ui;
            readonly InputOptions opt;
            internal readonly Rectangle LayoutBox;
            bool hover;
            int item=-1;
            bool Tone { get { return Name.EndsWith("Tone"); } }
            bool Preview { get { return Name.StartsWith("preview"); } }
            bool Tile { get { return Name.StartsWith("show"); } }
            bool Slider { get { return Name=="volume"; } }
            string[] Tones { get { return Name=="keyTone"?InputOptions.Keys:InputOptions.Buttons; } }
            int Value
            {
                get
                {
                    switch(Name)
                    {
                        case "showKeys": return opt.ShowKeys?1:0;
                        case "showMouse": return opt.ShowMouse?1:0;
                        case "sound": return opt.Sound?1:0;
                        case "mute": return opt.Mute?1:0;
                        case "volume": return opt.Volume;
                        case "keyTone": return opt.KeyTone;
                        case "mouseTone": return opt.MouseTone;
                        default: return 0;
                    }
                }
            }
            internal Setting(InputSettings owner,string name,string text,Rectangle rect)
            {
                ui=owner; opt=owner.opt; LayoutBox=rect;
                Name=name; Text=text; TabStop=true; Cursor=Cursors.Hand;
                SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|
                    ControlStyles.OptimizedDoubleBuffer|ControlStyles.Selectable,true);
                AccessibleRole=Slider?AccessibleRole.Slider:Tone?AccessibleRole.List:
                    Preview||Name=="credits"?AccessibleRole.PushButton:AccessibleRole.CheckButton;
            }
            internal void RefreshValue()
            {
                AccessibleName=Text+(Tone?" "+Tones[Value]:Slider?" "+Value+"%":
                    Preview||Name=="credits"?"":Value==1?" 开":" 关");
            }
            protected override void OnEnter(EventArgs e) { base.OnEnter(e); Invalidate(); }
            protected override void OnLeave(EventArgs e) { base.OnLeave(e); Invalidate(); }
            protected override void OnMouseEnter(EventArgs e) { hover=true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { hover=false; item=-1; Invalidate(); base.OnMouseLeave(e); }
            int Part(int x) { return Math.Min(3,Math.Max(0,x*4/Width)); }
            void Volume(int x)
            {
                int v=Math.Max(0,Math.Min(100,(int)Math.Round((x/ui.scale-59)/2.12)));
                if(v!=Value) ui.Change(Name,v);
            }
            protected override void OnMouseDown(MouseEventArgs e)
            {
                base.OnMouseDown(e);
                if(e.Button!=MouseButtons.Left) return;
                Focus();
                if(Slider && e.X/ui.scale>=48 && e.X/ui.scale<=282) { Capture=true; Volume(e.X); }
            }
            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                if(Slider && Capture && e.Button==MouseButtons.Left) Volume(e.X);
                if(Tone && Part(e.X)!=item) { item=Part(e.X); Invalidate(); }
            }
            protected override void OnMouseUp(MouseEventArgs e)
            {
                base.OnMouseUp(e);
                if(e.Button!=MouseButtons.Left) return;
                if(Slider) { Capture=false; return; }
                if(ClientRectangle.Contains(e.Location)) ui.Change(Name,Tone?Part(e.X):0);
            }
            protected override bool IsInputKey(Keys key)
            {
                return ((Slider || Tone) && (key==Keys.Left || key==Keys.Right || key==Keys.Up || key==Keys.Down))
                    || base.IsInputKey(key);
            }
            protected override void OnKeyDown(KeyEventArgs e)
            {
                base.OnKeyDown(e);
                int step=e.KeyCode==Keys.Right||e.KeyCode==Keys.Up?1:e.KeyCode==Keys.Left||e.KeyCode==Keys.Down?-1:0;
                if(step!=0 && (Slider || Tone))
                    ui.Change(Name,Slider?Value+step:Math.Max(0,Math.Min(3,Value+step)));
                else if(e.KeyCode==Keys.Space || e.KeyCode==Keys.Enter) ui.Change(Name,Value);
                else if(Slider && (e.KeyCode==Keys.Home||e.KeyCode==Keys.End)) ui.Change(Name,e.KeyCode==Keys.Home?0:100);
                else return;
                e.SuppressKeyPress=true;
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g=e.Graphics;
                ui.Prepare(g);
                float w=LayoutBox.Width,h=LayoutBox.Height;
                g.Clear(Tile || Name=="sound" || Name=="credits" ? Paper : Color.White);
                if(Tone)
                {
                    Fill(g,Paper,0,0,w,h,12);
                    for(int i=0;i<4;i++)
                    {
                        float x=i*w/4;
                        bool selected=Value==i;
                        if(selected || i==item)
                            Fill(g,selected?Accent:Track,x+2,2,w/4-4,h-4,10);
                        Label(g,Tones[i],selected?ui.body:ui.small,selected?Color.White:Ink,x,0,w/4,h,StringAlignment.Center);
                    }
                }
                else if(Slider)
                {
                    Label(g,Text,ui.body,Ink,0,0,52,h);
                    float x=59+Value*2.12f;
                    Fill(g,Track,56,17,218,6,3);
                    Color ink=opt.Mute?Muted:Accent;
                    Fill(g,ink,56,17,x-53,6,3);
                    using(var pen=new Pen(ink,2.8f))
                    {
                        g.FillEllipse(Brushes.White,x-7,13,14,14);
                        g.DrawEllipse(pen,x-7,13,14,14);
                    }
                    Label(g,Value+"%",ui.body,ink,278,0,58,h,StringAlignment.Far);
                }
                else if(Preview || Name=="credits")
                {
                    if(Preview)
                    {
                        Fill(g,hover?Track:Paper,0,1,w,30,15);
                        using(var b=new SolidBrush(Accent))
                            g.FillPolygon(b,new[] {new Point(16,10),new Point(25,16),new Point(16,22)});
                    }
                    Label(g,Preview?"试听":Text,ui.bold,hover?Ink:Accent,Preview?21:0,0,Preview?w-21:w-2,h,
                          Preview?StringAlignment.Center:StringAlignment.Far);
                }
                else
                {
                    float margin=Tile?18:1;
                    if(Tile)
                    {
                        Fill(g,hover?HintSprite.Ink(0xEFEBFF):Color.White,0,0,w,h,17);
                        (Name=="showKeys"?ui.art.Key:ui.art.Mouse).Paint(g,48,42,.86f,1);
                    }
                    float left=Tile?88:0, right=w-margin;
                    Label(g,Text,ui.body,Ink,left,0,right-left-42,h);
                    bool on=Value!=0;
                    Fill(g,on?Accent:HintSprite.Ink(0xC9C5D9),right-40,h/2-12,40,24,12);
                    g.FillEllipse(Brushes.White,right-(on?21:37),h/2-9,18,18);
                }
                if(Focused && ShowFocusCues)
                {
                    using(var pen=new Pen(Accent,1){DashStyle=DashStyle.Dot})
                    using(var path=HintSprite.Round(1,1,w-2,h-2,9)) g.DrawPath(pen,path);
                }
            }
        }
    }
}
