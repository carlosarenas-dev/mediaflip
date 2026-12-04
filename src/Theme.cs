using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace MediaFlip
{
    /// <summary>Colores, fuentes y fabrica de controles con el estilo de MediaFlip.</summary>
    internal static class Theme
    {
        public static readonly Color Bg = Color.FromArgb(243, 244, 248);
        public static readonly Color CardBg = Color.White;
        public static readonly Color Border = Color.FromArgb(222, 226, 236);
        public static readonly Color Text = Color.FromArgb(31, 36, 48);
        public static readonly Color Muted = Color.FromArgb(107, 114, 128);
        public static readonly Color Accent = Color.FromArgb(109, 74, 255);
        public static readonly Color AccentHover = Color.FromArgb(129, 98, 255);
        public static readonly Color AccentDark = Color.FromArgb(84, 52, 224);
        public static readonly Color Accent2 = Color.FromArgb(14, 165, 233);
        public static readonly Color Disabled = Color.FromArgb(206, 210, 220);

        public static readonly Font Base = new Font("Segoe UI", 9f);
        public static readonly Font Bold = new Font("Segoe UI", 9f, FontStyle.Bold);
        public static readonly Font Small = new Font("Segoe UI", 8.25f);
        public static readonly Font Mono = new Font("Consolas", 8.5f);

        static Image logo;
        public static Image Logo
        {
            get
            {
                if (logo == null)
                {
                    try
                    {
                        using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("logo.png"))
                            if (s != null) logo = new Bitmap(s);
                    }
                    catch { }
                }
                return logo;
            }
        }

        public static GraphicsPath Round(Rectangle r, int radius)
        {
            int d = radius * 2;
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // ---------- fabrica de controles ----------
        public static Button Btn(string text, int x, int y, int w, int h, bool primary)
        {
            var b = new Button { Text = text, FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false, Cursor = Cursors.Hand };
            b.SetBounds(x, y, w, h);
            b.FlatAppearance.BorderSize = 1;
            if (primary) b.Font = Bold;
            Action restyle = delegate
            {
                if (!b.Enabled)
                {
                    b.BackColor = Color.FromArgb(238, 239, 244); b.ForeColor = Color.FromArgb(150, 155, 168);
                    b.FlatAppearance.BorderColor = Border; b.Cursor = Cursors.Default;
                }
                else if (primary)
                {
                    b.BackColor = Accent; b.ForeColor = Color.White; b.FlatAppearance.BorderColor = AccentDark;
                    b.FlatAppearance.MouseOverBackColor = AccentHover; b.FlatAppearance.MouseDownBackColor = AccentDark; b.Cursor = Cursors.Hand;
                }
                else
                {
                    b.BackColor = Color.White; b.ForeColor = Text; b.FlatAppearance.BorderColor = Color.FromArgb(200, 205, 218);
                    b.FlatAppearance.MouseOverBackColor = Color.FromArgb(240, 237, 255); b.FlatAppearance.MouseDownBackColor = Color.FromArgb(226, 220, 255); b.Cursor = Cursors.Hand;
                }
            };
            b.EnabledChanged += delegate { restyle(); };
            restyle();
            return b;
        }

        public static Label Lbl(string text, int x, int y, int w)
        {
            var l = new Label { Text = text };
            l.SetBounds(x, y, w, 20);
            return l;
        }

        public static Label Hint(string text, int x, int y, int w, int h)
        {
            var l = new Label { Text = text, ForeColor = Muted };
            l.SetBounds(x, y, w, h);
            return l;
        }

        public static NumericUpDown Num(int x, int y, int w, decimal min, decimal max, decimal val)
        {
            var n = new NumericUpDown { Minimum = min, Maximum = max, Value = val };
            n.SetBounds(x, y, w, 24);
            return n;
        }

        public static CheckBox Chk(string text, int x, int y, int w, bool on)
        {
            var c = new CheckBox { Text = text, Checked = on };
            c.SetBounds(x, y, w, 22);
            return c;
        }

        public static RadioButton Rad(string text, int x, int y, int w, bool on)
        {
            var r = new RadioButton { Text = text, Checked = on };
            r.SetBounds(x, y, w, 22);
            return r;
        }
    }

    /// <summary>Tarjeta blanca con borde redondeado y titulo.</summary>
    internal class Card : Panel
    {
        public string Title;

        public Card(string title, int x, int y, int w, int h)
        {
            Title = title;
            SetBounds(x, y, w, h);
            BackColor = Theme.CardBg;
            DoubleBuffered = true;
            ResizeRedraw = true;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Theme.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Theme.Round(new Rectangle(0, 0, Width - 1, Height - 1), 8))
            {
                using (var b = new SolidBrush(Theme.CardBg)) g.FillPath(b, path);
                using (var p = new Pen(Theme.Border)) g.DrawPath(p, path);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (string.IsNullOrEmpty(Title)) return;
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var b = new LinearGradientBrush(new Rectangle(12, 9, 4, 16), Theme.Accent, Theme.Accent2, 90f))
                g.FillRectangle(b, 12, 9, 4, 16);
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            using (var b = new SolidBrush(Theme.Text))
                g.DrawString(Title, Theme.Bold, b, 22, 7);
        }
    }

    /// <summary>Cabecera con degradado, logo, titulo y pestañas.</summary>
    internal class Header : Control
    {
        public const int BrandHeight = 46;
        public const int TabHeight = 30;
        readonly string[] tabs;
        int selected, hover = -1;
        public event EventHandler SelectedChanged;

        public Header(params string[] tabNames)
        {
            tabs = tabNames;
            Height = BrandHeight + TabHeight;
            Dock = DockStyle.Top;
            DoubleBuffered = true;
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        public int Selected
        {
            get { return selected; }
            set
            {
                if (value == selected) return;
                selected = value; Invalidate();
                if (SelectedChanged != null) SelectedChanged(this, EventArgs.Empty);
            }
        }

        Rectangle TabRect(int i)
        {
            int x = 20;
            for (int k = 0; k < i; k++) x += TabWidth(k) + 4;
            return new Rectangle(x, BrandHeight + 2, TabWidth(i), TabHeight - 2);
        }

        int TabWidth(int i)
        {
            return TextRenderer.MeasureText(tabs[i], Theme.Bold).Width + 36;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            using (var b = new LinearGradientBrush(ClientRectangle, Color.FromArgb(94, 60, 240), Color.FromArgb(14, 150, 226), 0f))
                g.FillRectangle(b, ClientRectangle);

            Image logo = Theme.Logo;
            if (logo != null)
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(logo, new Rectangle(16, 5, 38, 38));
            }
            using (var f = new Font("Segoe UI Semibold", 15f))
                TextRenderer.DrawText(g, "MediaFlip", f, new Point(60, 4), Color.White);
            TextRenderer.DrawText(g, "Convierte Flash y video, sin complicaciones", Theme.Small, new Point(62, 28), Color.FromArgb(215, 225, 255));

            for (int i = 0; i < tabs.Length; i++)
            {
                Rectangle r = TabRect(i);
                bool sel = i == selected;
                if (sel)
                {
                    using (var path = new GraphicsPath())
                    {
                        path.AddArc(r.X, r.Y, 12, 12, 180, 90);
                        path.AddArc(r.Right - 12, r.Y, 12, 12, 270, 90);
                        path.AddLine(r.Right, r.Bottom, r.X, r.Bottom);
                        path.CloseFigure();
                        using (var b = new SolidBrush(Theme.Bg)) g.FillPath(b, path);
                    }
                }
                else if (i == hover)
                {
                    using (var path = new GraphicsPath())
                    {
                        path.AddArc(r.X, r.Y + 4, 12, 12, 180, 90);
                        path.AddArc(r.Right - 12, r.Y + 4, 12, 12, 270, 90);
                        path.AddLine(r.Right, r.Bottom, r.X, r.Bottom);
                        path.CloseFigure();
                        using (var b = new SolidBrush(Color.FromArgb(40, 255, 255, 255))) g.FillPath(b, path);
                    }
                }
                TextRenderer.DrawText(g, tabs[i], sel ? Theme.Bold : Theme.Base, r, sel ? Theme.AccentDark : Color.White,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }

        int HitTab(Point p)
        {
            for (int i = 0; i < tabs.Length; i++) if (TabRect(i).Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = HitTab(e.Location);
            if (h != hover) { hover = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hover = -1; Invalidate(); base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            int h = HitTab(e.Location);
            if (h >= 0) Selected = h;
            base.OnMouseDown(e);
        }
    }
}
