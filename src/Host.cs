using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace Bwaa
{
    internal static class Host
    {
        internal static void Run()
        {
            bool first;
            using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset,
                                                    @"Local\Bwaa.DesktopPet.Restore", out first))
            {
                if (!first) { signal.Set(); return; }
                using (var updates = PetUpdates.Open())
                {
                    if (updates != null && updates.ApplyPending()) return;
                    using (var pet = new PetWindow())
                    {
                        pet.Updates = updates;
                        IntPtr window = pet.Handle;
                        var wake = ThreadPool.RegisterWaitForSingleObject(signal, delegate {
                            Native.PostMessageW(window, PetWindow.RestoreMessage, IntPtr.Zero, IntPtr.Zero);
                        }, null, Timeout.Infinite, false);
                        try { Application.Run(pet); }
                        finally { wake.Unregister(null); }
                    }
                }
            }
        }
    }

    // Transient switch state only. No character conversion or keystroke history.
    internal sealed class Switches
    {
        struct Held
        {
            internal IntPtr Device;
            internal int Physical, Vk;
            internal double Check;
            internal bool Missing;
        }
        readonly List<Held> keys = new List<Held>(8);
        readonly Pose pose;
        int buttons, missing;
        double checkButtons;
        static readonly int[] mouseVk = { 1, 2, 4 };

        internal Switches(Pose pose) { this.pose = pose; }
        internal void Clear()
        {
            keys.Clear();
            buttons = missing = 0;
            pose.ResetInput();
        }
        internal bool Holding { get { return buttons!=0 || keys.Count!=0; } }
        bool HeldElsewhere(int vk)
        {
            for (int i = 0; i < keys.Count; i++) if (keys[i].Vk == vk) return true;
            return false;
        }
        void Release(int index)
        {
            int vk = keys[index].Vk;
            keys.RemoveAt(index);
            if (vk != 0 && !HeldElsewhere(vk)) pose.Key(vk, false);
        }
        internal void RemoveDevice(IntPtr device)
        {
            for (int i = keys.Count - 1; i >= 0; i--)
                if (keys[i].Device == device) Release(i);
        }
        internal void Key(IntPtr device, int physical, int vk, bool down, bool inMenu, double t)
        {
            for (int i = 0; i < keys.Count; i++)
            {
                var k = keys[i];
                if (k.Device != device || k.Physical != physical) continue;
                if (!down) { Release(i); return; }
                k.Check = t + .45;
                k.Missing = false;
                keys[i] = k;
                return; // hardware repeat
            }
            if (!down) return;
            // Pause may arrive without a matching break packet.
            if (vk == 0x13)
            {
                if (!inMenu) { pose.Key(vk, true); pose.Key(vk, false); }
                return;
            }
            if (!inMenu && !HeldElsewhere(vk)) pose.Key(vk, true);
            keys.Add(new Held { Device = device, Physical = physical, Vk = inMenu ? 0 : vk, Check = t + .45 });
        }
        internal void Mouse(int flags, int wheel, bool inMenu, double t)
        {
            // RAWMOUSE uses successive down/up bit pairs for left, right and middle.
            int down = (flags & 1) | ((flags >> 1) & 2) | ((flags >> 2) & 4);
            int up = ((flags >> 1) & 1) | ((flags >> 2) & 2) | ((flags >> 3) & 4);
            if (inMenu) down = wheel = 0;
            down &= ~buttons;
            if (down != 0 || wheel != 0)
            {
                buttons |= down;
                missing &= ~down;
                if (down != 0) checkButtons = t + .4;
                pose.Mouse(buttons, wheel, (flags & 0x800) != 0);
            }
            if ((buttons & up) != 0)
            {
                buttons &= ~up;
                missing &= buttons;
                pose.Mouse(buttons, 0);
            }
        }
        // Only check switches already down. Two misses recover from a lost break
        // after a secure desktop switch, disconnected device or other interruption.
        internal void Reconcile(double t, Func<int, bool> isDown)
        {
            for (int i = keys.Count - 1; i >= 0; i--)
            {
                var k = keys[i];
                if (t < k.Check) continue;
                bool up = k.Vk == 0 || !isDown(k.Vk);
                if (up && k.Missing) { Release(i); continue; }
                k.Missing = up;
                k.Check = t + .2;
                keys[i] = k;
            }
            if (buttons == 0 || t < checkButtons) return;
            int absent = 0;
            for (int i = 0; i < 3; i++)
                if ((buttons & (1 << i)) != 0 && !isDown(mouseVk[i])) absent |= 1 << i;
            if ((missing & absent) != 0)
            {
                buttons &= ~(missing & absent);
                pose.Mouse(buttons, 0);
            }
            missing = absent & buttons;
            checkButtons = t + .2;
        }
    }

    internal sealed class PetWindow : Form
    {
        internal PetUpdates Updates;
        const int Layered = 0x80000, NoActivate = 0x08000000, ToolWindow = 0x80, Transparent = 0x20;
        internal const int RestoreMessage = 0x8027;
        internal const int TargetRate = 120;
        static readonly Func<int, bool> isDown = Native.IsDown;
        readonly Pose pose = new Pose();
        readonly Feedback feedback;
        readonly HintLayer hints = new HintLayer();
        InputSettings settings;
        readonly Switches switches;
        readonly Stopwatch time = new Stopwatch();
        readonly Icon petIcon;
        FrameClock clock;
        Scene scene;
        Surface surface;
        NotifyIcon tray;
        ContextMenuStrip menu;
        SizeControl sizeControl;
        SizeWheel desktopWheel;
        Point? resizeAnchor;
        Font menuFont, titleFont;
        bool listening, linked = true, pass, stopped, arrange, pressing, aimed, idle, auxiliary;
        int logicalSize = 320, side, viewIndex = Scene.DefaultView;
        Point origin, previous, press, grab, tap;
        int grabbedSize;
        double tapTime = -5, muteUntil, pressedAt;

        internal PetWindow() : this(InputOptions.Load(),null,true) {}
        internal PetWindow(InputOptions options, Func<IntPtr> focus, bool audio)
        {
            switches = new Switches(pose);
            pose.Feedback = feedback = new Feedback(options,focus,audio);
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            Text = "疯狂的兔子";
            petIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? (Icon)SystemIcons.Application.Clone();
            Icon = petIcon;
            SetStyle(ControlStyles.Opaque | ControlStyles.AllPaintingInWmPaint, true);
            Home();
            ClientSize = new Size(side, side);
            Location = origin;
        }

        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams;
                p.ExStyle |= Layered | NoActivate | ToolWindow;
                if (pass) p.ExStyle |= Transparent;
                return p;
            }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            scene = new Scene();
            BuildMenu();
            tray = new NotifyIcon { Icon = petIcon, Text = "疯狂的兔子 · 左键唤回，右键菜单",
                                   ContextMenuStrip = menu, Visible = true };
            tray.MouseClick += delegate(object sender, MouseEventArgs a) {
                if (a.Button == MouseButtons.Left) RestorePet();
            };
            pose.Tick(0);
            Present();
        }
        protected override void OnShown(EventArgs e)
        {
            hints.Warm(this,origin,side,pose);
            time.Start();
            base.OnShown(e);
            clock = new FrameClock(Handle, TargetRate);
            SyncInput();
            if (Updates!=null) Updates.Start();
        }

        void SyncInput()
        {
            bool enable = linked && Visible && !stopped;
            if (enable == listening && enable) return;
            switches.Clear();
            hints.Clear();
            aimed = false;
            if (enable == listening) return;
            if (!Native.Listen(Handle, enable) && enable)
            {
                linked = false;
                tray.ShowBalloonTip(3000, "键鼠联动未启动", "可右键选择「键鼠联动」重试。", ToolTipIcon.Warning);
                return;
            }
            listening = enable;
        }
        void TogglePass()
        {
            desktopWheel = new SizeWheel();
            int style = Native.GetWindowLongW(Handle, -20);
            Native.SetWindowLongW(Handle, -20, pass ? style & ~Transparent : style | Transparent);
            pass = (Native.GetWindowLongW(Handle, -20) & Transparent) != 0;
            if (pass) tray.ShowBalloonTip(3000, Text, "已开启鼠标穿透。左击托盘兔子图标或重新运行程序可取消。", ToolTipIcon.Info);
        }
        void HidePet()
        {
            desktopWheel = new SizeWheel();
            FinishPress(false);
            if(settings!=null) settings.Close();
            time.Stop();
            Hide();
            SyncInput();
            clock.Set(0);
        }
        void RestorePet()
        {
            if (stopped || clock == null) return;
            if (pass) TogglePass();
            if (!Visible)
            {
                // Resume the same animation clock. A demo requested from the
                // hidden tray must not consume the time spent hidden.
                time.Start();
                Show();
            }
            arrange = true;
            SyncInput();
            clock.Set(TargetRate);
        }
        ToolStripMenuItem ViewMenu()
        {
            var views = new ToolStripMenuItem("视角");
            var directions = new[] { "正面", "右前方", "右侧", "右后方", "背面", "左后方", "左侧", "左前方" };
            for (int i = 0; i < Scene.ViewCount; i++)
            {
                int index = i;
                string text = Scene.ViewDegrees(i).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "°";
                if (i < 16 && i % 2 == 0) text += "　" + directions[i / 2];
                if (i == Scene.DefaultView) text += "　默认";
                var item = new ToolStripMenuItem(text) { Checked = i == viewIndex };
                item.Click += delegate {
                    // The next normal frame picks up this view, even after a hidden pause.
                    ((ToolStripMenuItem)views.DropDownItems[viewIndex]).Checked = false;
                    viewIndex = index;
                    item.Checked = true;
                };
                views.DropDownItems.Add(item);
            }
            return views;
        }
        void Settings()
        {
            if(settings!=null)
            {
                if(settings.WindowState==FormWindowState.Minimized) settings.WindowState=FormWindowState.Normal;
                settings.Activate();
                return;
            }
            switches.Clear();
            hints.Clear();
            settings=new InputSettings(feedback,petIcon,Screen.FromPoint(Cursor.Position).WorkingArea);
            settings.FormClosed+=delegate { settings=null; muteUntil=time.Elapsed.TotalSeconds+.08; };
            settings.Show();
            settings.Activate();
        }
        void BuildMenu()
        {
            menuFont = new Font("Microsoft YaHei UI", 9.5f);
            titleFont = new Font(menuFont, FontStyle.Bold);
            menu = new ContextMenuStrip { Font = menuFont };
            var title = menu.Items.Add("疯狂的兔子", petIcon.ToBitmap());
            title.Font = titleFont;
            title.ForeColor = Color.FromArgb(34, 100, 159);
            title.ToolTipText = "单击眨眼，双击欢呼，按住拖动，滚轮缩放";
            menu.Items.Add(new ToolStripSeparator());
            var sync = new ToolStripMenuItem("键鼠联动", null, delegate { linked = !linked; SyncInput(); });
            menu.Items.Add(sync);
            menu.Items.Add("输入提示与音效", null, delegate { Settings(); });
            var mute = new ToolStripMenuItem("静音", null, delegate {
                feedback.Options.Mute=!feedback.Options.Mute;
                feedback.Apply();
                if(settings!=null) settings.RefreshOptions();
                if(!feedback.Options.Save())
                    tray.ShowBalloonTip(2500,Text,"静音设置仅本次生效，请检查本地配置目录的写入权限。",ToolTipIcon.Warning);
            });
            menu.Items.Add(mute);
            menu.Items.Add("播放演示", null, delegate { RestorePet(); pose.Demo(); });
            menu.Items.Add(ViewMenu());
            var sizes = new ToolStripMenuItem("大小") { ToolTipText = "也可把鼠标移到兔子上滚动缩放" };
            sizeControl = new SizeControl((logicalSize * 100 + 160) / 320, delegate(int percent) {
                logicalSize = (320 * percent + 50) / 100;
                resizeAnchor = null;
                arrange = true;
            });
            var slider = new ToolStripControlHost(sizeControl) { Margin = Padding.Empty };
            sizes.DropDownItems.Add(slider);
            sizes.DropDownItems.Add("恢复默认大小（100%）", null, delegate { sizeControl.Percent = 100; });
            sizes.DropDownOpening += delegate { sizeControl.SizeFor(Native.Dpi(Cursor.Position)); };
            menu.Items.Add(sizes);
            var through = new ToolStripMenuItem("鼠标穿透", null, delegate { TogglePass(); });
            menu.Items.Add(through);
            menu.Items.Add("回到右下角", null, delegate { RestorePet(); Home(); });
            var hide = menu.Items.Add("隐藏桌宠", null, delegate { if (Visible) HidePet(); else RestorePet(); });
            menu.Items.Add(new ToolStripSeparator());
            if (Updates!=null) menu.Items.Add(Updates.CreateMenu());
            menu.Items.Add("退出", null, delegate { Close(); });
            menu.Opening += delegate {
                FinishPress(false);
                desktopWheel = new SizeWheel();
                sync.Checked = linked;
                mute.Checked = feedback.Options.Mute;
                through.Checked = pass;
                hide.Text = Visible ? "隐藏桌宠" : "显示桌宠";
            };
            menu.Closed += delegate { muteUntil = time.Elapsed.TotalSeconds + .08; };
        }

        static Point Center(Rectangle r) { return new Point(r.Left + r.Width / 2, r.Top + r.Height / 2); }
        void Fit(Rectangle area)
        {
            int target = (logicalSize * Native.Dpi(Center(area)) + 48) / 96;
            side = Math.Max(1, Math.Min(target, Math.Min(area.Width, area.Height)));
        }
        void Clamp(Rectangle area)
        {
            origin.X = Math.Max(area.Left, Math.Min(area.Right - side, origin.X));
            origin.Y = Math.Max(area.Top, Math.Min(area.Bottom - side, origin.Y));
        }
        void Home()
        {
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            Fit(area);
            origin = new Point(area.Right - side - side / 32, area.Bottom - side);
            Clamp(area);
        }
        void Reflow()
        {
            int old = side;
            Point center = resizeAnchor ?? new Point(origin.X + side / 2, origin.Y + side / 2);
            Rectangle area = Screen.FromPoint(center).WorkingArea;
            Fit(area);
            if (resizeAnchor.HasValue)
            {
                // Keep the same spot on the pet below the pointer until the
                // work-area boundary prevents further movement.
                double scale = (double)side / old;
                origin = new Point(center.X - (int)Math.Round((center.X - origin.X) * scale),
                                   center.Y - (int)Math.Round((center.Y - origin.Y) * scale));
                resizeAnchor = null;
            }
            else origin = new Point(center.X - side / 2, center.Y - side / 2);
            Clamp(area);
            arrange = aimed = false;
        }
        bool Hit(Point p)
        {
            return !pass && surface != null && surface.Solid(p.X - origin.X, p.Y - origin.Y, 56);
        }
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
        bool PetWheelTarget(Point p)
        {
            return Visible && !pressing && menu != null && !menu.Visible &&
                   time.Elapsed.TotalSeconds >= muteUntil && Hit(p) && WindowFromPoint(p) == Handle;
        }
        void Zoom(Point p, int delta)
        {
            if (!PetWheelTarget(p)) { desktopWheel = new SizeWheel(); return; }
            pose.Touch();
            int before = logicalSize;
            sizeControl.Percent += desktopWheel.Change(delta);
            if (logicalSize != before) resizeAnchor = p;
        }
        void AimAt(Point p,bool anchor)
        {
            if (!listening || pose.Playing) return;
            var r = Screen.FromPoint(p).Bounds;
            int x = Math.Min(r.Width - 1, Math.Max(0, p.X - r.Left));
            int y = Math.Min(r.Height - 1, Math.Max(0, p.Y - r.Top));
            float a=x * 2f / Math.Max(1, r.Width - 1) - 1f;
            float b=y * 2f / Math.Max(1, r.Height - 1) - 1f;
            if(anchor) pose.Anchor(a,b); else pose.Aim(a,b);
            previous=p;
            aimed=true;
        }
        void StartPress()
        {
            if (pass || pressing || !Native.GetCursorPos(out press)) return;
            desktopWheel = new SizeWheel();
            pose.Touch();
            pressedAt=time.Elapsed.TotalSeconds;
            pressing = true;
            grab = new Point(press.X - origin.X, press.Y - origin.Y);
            grabbedSize = side;
            Capture = true;
        }
        void Drag(Point p)
        {
            if (!pose.Carry.Held && Math.Abs(p.X - press.X) <= 4 && Math.Abs(p.Y - press.Y) <= 4) return;
            Point old = origin;
            int oldSize = side;
            Rectangle area = Screen.FromPoint(p).WorkingArea;
            Fit(area);
            origin = new Point(p.X - grab.X * side / grabbedSize, p.Y - grab.Y * side / grabbedSize);
            Clamp(area);
            // Clamped travel drives the swing. A monitor/DPI jump is not a throw.
            float dx = (origin.X - old.X) / (float)side, dy = (origin.Y - old.Y) / (float)side;
            if (oldSize != side || Math.Abs(dx) > .6f || Math.Abs(dy) > .6f) dx = dy = 0;
            pose.CarryBy(time.Elapsed.TotalSeconds, dx, dy);
        }
        void FinishPress(bool allowTap)
        {
            Point p;
            if (pressing && allowTap && Native.GetCursorPos(out p)) Drag(p);
            EndPress(allowTap, time.Elapsed.TotalSeconds);
        }
        void EndPress(bool allowTap, double t)
        {
            if (!allowTap) { pose.Carry.Cancel(); tapTime = -5; }
            if (!pressing) return;
            Size slop = SystemInformation.DoubleClickSize;
            if(allowTap && !pose.Carry.Held)
            {
                AimAt(press,true);
                if(t-pressedAt>.6 || pose.Show.Cheering) allowTap=false;
            }
            if (!allowTap || pose.Carry.Held)
            {
                if (allowTap) pose.Carry.Release(t);
                tapTime = -5;
            }
            else if ((t - tapTime) * 1000 <= SystemInformation.DoubleClickTime &&
                     Math.Abs(tap.X - press.X) <= slop.Width && Math.Abs(tap.Y - press.Y) <= slop.Height)
            {
                pose.Surprise();
                tapTime = -5;
            }
            else
            {
                tap = press; tapTime = t;
                float direction = grab.X * 2 < grabbedSize ? -1 : 1;
                if (Math.Cos(Scene.Orbit(viewIndex)) < -.01) direction = -direction;
                pose.Pet(direction);
            }
            pressing = false;
            Capture = false;
        }

        void Raw(IntPtr packet)
        {
            int vk, delta, physical;
            IntPtr device;
            int action = Native.Action(packet, out vk, out delta, out device, out physical);
            double t = time.Elapsed.TotalSeconds;
            bool ui = menu.Visible || t < muteUntil;
            if(settings!=null && settings.OwnsFocus && (action==Native.KeyMake || action==Native.KeyBreak))
                ui=true;
            if (idle && !ui)
            {
                // Start the first stroke at packet arrival, even if it lands
                // between two 120 Hz animation ticks.
                // Only advance once, even with a high polling rate mouse.
                idle = false;
                pose.Tick(t);
            }
            if (action == Native.KeyMake || action == Native.KeyBreak)
                switches.Key(device, physical, vk, action == Native.KeyMake, ui, t);
            else if (action != 0)
            {
                Point p;
                if (Native.GetCursorPos(out p)) ui |= MouseUi(action, delta, p);
                switches.Mouse(action, delta, ui || pressing, t);
            }
        }
        bool MouseUi(int action, int delta, Point p)
        {
            // Raw Input also reports scrolling in other applications. Only
            // a wheel message delivered to our own window may resize it.
            return (settings != null && settings.OverSettings(p)) || (delta == 0 && Hit(p)) ||
                   ((action & 0x400) != 0 && PetWheelTarget(p));
        }
        void Frame()
        {
            if (stopped || !Visible) return;
            if (arrange) Reflow();
            double t = time.Elapsed.TotalSeconds;
            Point p;
            if ((listening || pressing) && Native.GetCursorPos(out p))
            {
                if (pressing)
                {
                    Drag(p);
                    // Non-activating windows can lose capture outside the silhouette.
                    if (!Native.IsDown(SystemInformation.MouseButtonsSwapped ? 2 : 1)) FinishPress(true);
                }
                else if (listening && !menu.Visible && t >= muteUntil && (!aimed || pose.NeedsAim || p != previous))
                {
                    AimAt(p,false);
                }
            }
            if(auxiliary) auxiliary=Native.IsDown(SystemInformation.MouseButtonsSwapped ? 1 : 2) || Native.IsDown(4);
            if (pressing || menu.Visible || switches.Holding || auxiliary || (settings!=null && settings.OwnsFocus)) pose.Touch();
            if (listening) switches.Reconcile(t, isDown);
            pose.Tick(t);
            Present();
            hints.Present(this,origin,side,t,pose,viewIndex);
            idle = !pressing && !pose.Busy;
        }
        void Present()
        {
            if (surface == null || surface.Width != side)
            {
                var next = new Surface(side, side);
                if (surface != null) surface.Dispose();
                surface = next;
            }
            scene.Render(surface.Buffer, side, pose, true, Scene.Orbit(viewIndex));
            if (!surface.Show(Handle, origin.X, origin.Y)) throw new Win32Exception(Marshal.GetLastWin32Error());
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == FrameClock.Tick)
            {
                if (clock != null && !stopped) { clock.Received(); Frame(); }
                return;
            }
            if (m.Msg == RestoreMessage) { RestorePet(); return; }
            if (!stopped)
            {
                Point p;
                switch (m.Msg)
                {
                    case 0x21: m.Result = (IntPtr)3; return; // MA_NOACTIVATE
                    case 0x84: // Only opaque painted pixels handle pointer input.
                        int xy = unchecked((int)m.LParam.ToInt64());
                        p = new Point((short)xy, (short)(xy >> 16));
                        m.Result = (IntPtr)(Hit(p) ? 1 : -1);
                        return;
                    case 0xfe: // WM_INPUT_DEVICE_CHANGE
                        if (listening && m.WParam == (IntPtr)2) switches.RemoveDevice(m.LParam);
                        break;
                    case 0xff: // WM_INPUT must reach DefWindowProc after decoding.
                        if (listening && clock != null) Raw(m.LParam);
                        break;
                    case 0x201:
                    case 0x203: if (clock != null) StartPress(); return;
                    case 0x202: FinishPress(true); return;
                    case 0x1f: // WM_CANCELMODE, for example a system dialog
                        if (pressing) FinishPress(false);
                        break;
                    case 0x20a: // WM_MOUSEWHEEL, signed screen coordinates and signed delta
                        int packed = unchecked((int)m.LParam.ToInt64());
                        int wheel = unchecked((int)m.WParam.ToInt64());
                        if ((wheel & 0xffff) == 0)
                            Zoom(new Point((short)packed, (short)(packed >> 16)), (short)(wheel >> 16));
                        return;
                    case 0x204: // Right or middle click on the pet must also wake it.
                    case 0x207:
                        auxiliary=true; pose.Touch(); tapTime=-5; return;
                    case 0x208:
                        pose.Touch(); tapTime=-5; return;
                    case 0x205:
                        pose.Touch();
                        if (!pass && menu != null && Native.GetCursorPos(out p))
                        {
                            Native.SetForegroundWindow(Handle);
                            menu.Show(this, PointToClient(p));
                        }
                        return;
                    case 0x218: // suspend
                        if (m.WParam == (IntPtr)4 && switches != null)
                        {
                            FinishPress(false);
                            switches.Clear();
                            hints.Clear();
                            aimed = false;
                        }
                        break;
                    case 0x02e0: arrange = true; return; // DPI recalculated during next paint
                    case 0x7e:
                    case 0x1a: arrange = true; break;
                }
            }
            base.WndProc(ref m);
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing && !stopped)
            {
                stopped = true;
                if (listening && IsHandleCreated) Native.Listen(Handle, false);
                if (clock != null) clock.Dispose();
                if(settings!=null) settings.Close();
                hints.Dispose();
                feedback.Dispose();
                if (tray != null) { tray.Visible = false; tray.Dispose(); }
                if (menu != null)
                {
                    if (menu.Items.Count != 0 && menu.Items[0].Image != null) menu.Items[0].Image.Dispose();
                    menu.Dispose();
                }
                if (titleFont != null) titleFont.Dispose();
                if (menuFont != null) menuFont.Dispose();
                if (scene != null) scene.Dispose();
                if (surface != null) surface.Dispose();
                if (petIcon != null) petIcon.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
