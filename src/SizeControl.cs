using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Bwaa
{
    // High-resolution wheels can send several partial packets per detent.
    // Keep independent remainders for the desktop and the menu.
    internal struct SizeWheel
    {
        int partial, last;
        internal int Change(int delta)
        {
            int now = Environment.TickCount;
            if (unchecked((uint)(now - last)) > 750 || Math.Sign(delta) != Math.Sign(partial)) partial = 0;
            last = now;
            partial += delta;
            int steps = partial / 120;
            partial %= 120;
            return steps * 5;
        }
    }

    internal sealed class SizeControl : Control
    {
        const int Low = 70, High = 200, Pad = 20, W = 244, H = 86, TrackY = 44;
        readonly Action<int> changed;
        int percent;
        SizeWheel wheel;

        internal SizeControl(int initial, Action<int> update)
        {
            changed = update;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            AccessibleRole = AccessibleRole.Slider;
            Cursor = Cursors.Hand;
            BackColor = Color.White;
            Size = new Size(W, H);
            percent = initial;
            AccessibleName = "大小 " + percent + "%";
        }
        internal void SizeFor(int dpi)
        {
            Size = new Size((W * dpi + 48) / 96, (H * dpi + 48) / 96);
            wheel = new SizeWheel();
        }
        internal int Percent
        {
            get { return percent; }
            set
            {
                int next = Math.Max(Low, Math.Min(High, value));
                if (percent == next) return;
                percent = next;
                AccessibleName = "大小 " + percent + "%";
                Invalidate();
                changed(percent);
            }
        }
        static float At(int value) { return Pad + (W - 2 * Pad) * (value - Low) / (float)(High - Low); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.ScaleTransform(Width / (float)W, Height / (float)H);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            using (var text = new Font("Microsoft YaHei UI", 13, GraphicsUnit.Pixel))
            using (var bold = new Font("Microsoft YaHei UI", 15, FontStyle.Bold, GraphicsUnit.Pixel))
            using (var tiny = new Font("Microsoft YaHei UI", 11, GraphicsUnit.Pixel))
            using (var muted = new SolidBrush(Color.FromArgb(105, 99, 127)))
            using (var accent = new SolidBrush(Color.FromArgb(104, 81, 197)))
            using (var rail = new Pen(Color.FromArgb(231, 228, 244), 6))
            using (var fill = new Pen(accent, 6))
            using (var align = new StringFormat { Alignment = StringAlignment.Far })
            {
                g.DrawString("拖动或滚轮调节", text, muted, 10, 8);
                g.DrawString(percent + "%", bold, accent, W - 10, 5, align);
                float x = At(percent);
                rail.StartCap = rail.EndCap = fill.StartCap = LineCap.Round;
                g.DrawLine(rail, Pad, TrackY, W - Pad, TrackY);
                if (percent > Low) g.DrawLine(fill, Pad, TrackY, x, TrackY);
                g.FillEllipse(accent, x - 9, TrackY - 9, 18, 18);
                g.FillEllipse(Brushes.White, x - 5, TrackY - 5, 10, 10);
                align.Alignment = StringAlignment.Center;
                foreach (int size in new[] { Low, 100, High })
                    g.DrawString(size + "%", tiny, size == 100 ? accent : muted, At(size), 60, align);
            }
        }
        void Slide(int x)
        {
            wheel = new SizeWheel();
            Percent = Low + (int)Math.Round((x * (double)W / Width - Pad) * (High - Low) / (W - 2 * Pad));
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Left) { Capture = true; Slide(e.X); }
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (Capture && e.Button == MouseButtons.Left) Slide(e.X);
        }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) Capture = false;
            base.OnMouseUp(e);
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            var handled = e as HandledMouseEventArgs;
            if (handled != null) handled.Handled = true;
            if (ClientRectangle.Contains(e.Location) && !Capture) Percent += wheel.Change(e.Delta);
        }
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            switch (keyData)
            {
                case Keys.Left: case Keys.Down: Percent--; return true;
                case Keys.Right: case Keys.Up: Percent++; return true;
                case Keys.Home: Percent = Low; return true;
                case Keys.End: Percent = High; return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }
}
