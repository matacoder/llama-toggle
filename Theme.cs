using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LlamaToggle
{
    // Native helpers (dark title bar on Windows 10 2004+/Windows 11).
    static class Native
    {
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);

        public static void DarkTitle(IntPtr hwnd)
        {
            int on = 1;
            // 20 = DWMWA_USE_IMMERSIVE_DARK_MODE; 19 is the pre-20H1 fallback.
            if (DwmSetWindowAttribute(hwnd, 20, ref on, 4) != 0)
                DwmSetWindowAttribute(hwnd, 19, ref on, 4);
        }
    }

    // Dark color palette.
    static class Theme
    {
        public static readonly Color Bg     = Color.FromArgb(30, 30, 32);
        public static readonly Color Card   = Color.FromArgb(42, 42, 46);
        public static readonly Color Text   = Color.FromArgb(238, 238, 240);
        public static readonly Color Subtle = Color.FromArgb(150, 150, 156);
        public static readonly Color Green  = Color.FromArgb(56, 176, 90);
        public static readonly Color Red    = Color.FromArgb(214, 78, 78);
        public static readonly Color Orange = Color.FromArgb(224, 158, 70);
        public static readonly Color Track  = Color.FromArgb(58, 58, 64);
    }

    // Rounded button with hover/press states.
    class AccentButton : Button
    {
        bool _hover, _press;
        public Color Base = Theme.Green;

        public AccentButton()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0;
            ForeColor = Color.White; Cursor = Cursors.Hand;
        }
        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { _press = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _press = false; Invalidate(); base.OnMouseUp(e); }

        static Color Shift(Color c, int d)
        {
            return Color.FromArgb(
                Math.Max(0, Math.Min(255, c.R + d)),
                Math.Max(0, Math.Min(255, c.G + d)),
                Math.Max(0, Math.Min(255, c.B + d)));
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            Color c = Enabled ? Base : Theme.Track;
            if (Enabled && _press) c = Shift(c, -25);
            else if (Enabled && _hover) c = Shift(c, 20);
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var path = Rounded(r, 12))
            using (var b = new SolidBrush(c))
                g.FillPath(b, path);
            TextRenderer.DrawText(g, Text, Font, r, ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
        public static GraphicsPath Rounded(Rectangle r, int rad)
        {
            var p = new GraphicsPath(); int d = rad * 2;
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            if (d < 2) d = 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure(); return p;
        }
    }

    // Rounded "card" panel for grouping content (Win11 look). Children should use
    // BackColor = Theme.Card so they blend into the card.
    class CardPanel : Panel
    {
        public CardPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Card;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            using (var path = AccentButton.Rounded(new Rectangle(0, 0, Width - 1, Height - 1), 12))
            using (var b = new SolidBrush(Theme.Card))
                g.FillPath(b, path);
        }
    }

    // Horizontal progress/usage bar (VRAM or download progress). Same units for Used/Total.
    class VramBar : Control
    {
        public long Used = -1;
        public long Total = 24576;

        public VramBar()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Bg);
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            using (var track = AccentButton.Rounded(r, Height / 2))
            using (var b = new SolidBrush(Theme.Track))
                g.FillPath(b, track);
            if (Used < 0 || Total <= 0) return;
            double frac = Math.Max(0, Math.Min(1.0, Used / (double)Total));
            int w = (int)(Width * frac);
            if (w < Height) w = Math.Min(Width, Height);
            var fr = new Rectangle(0, 0, w - 1, Height - 1);
            Color c = frac > 0.8 ? Theme.Red : (frac > 0.5 ? Theme.Orange : Theme.Green);
            using (var fp = AccentButton.Rounded(fr, Height / 2))
            using (var b = new SolidBrush(c))
                g.FillPath(b, fp);
        }
    }
}
