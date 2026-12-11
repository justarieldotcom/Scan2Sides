using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Linq;

namespace Scan2Sides.UI
{
    /// <summary>
    /// Visual tokens. Fronts are always copier blue, backs always amber: the two colours carry
    /// meaning everywhere (buttons, counts, page tags), so a glance tells you which side is which.
    /// </summary>
    public static class Theme
    {
        // Sidebar ("ink" panel)
        public static readonly Color Ink = Hex("#1B2231");
        public static readonly Color InkRaised = Hex("#263046");
        public static readonly Color InkHover = Hex("#2F3A53");
        public static readonly Color InkSelected = Hex("#3E4A68");
        public static readonly Color InkLine = Hex("#323C54");
        public static readonly Color OnInk = Hex("#EEF1F6");
        public static readonly Color OnInkMuted = Hex("#98A2B5");

        // Desk (main area) and paper
        public static readonly Color Desk = Hex("#E6E9EE");
        public static readonly Color Paper = Color.White;
        public static readonly Color Text = Hex("#1B2231");
        public static readonly Color Muted = Hex("#5D6678");
        public static readonly Color Line = Hex("#D3D8E0");
        public static readonly Color Shadow = Color.FromArgb(28, 27, 34, 49);

        // Meaning
        public static readonly Color Front = Hex("#2457D6");
        public static readonly Color FrontSoft = Hex("#E4EBFC");
        public static readonly Color Back = Hex("#E8901F");
        public static readonly Color BackText = Hex("#8C5306");
        public static readonly Color BackSoft = Hex("#FDF0DC");
        public static readonly Color Done = Hex("#1D7A4C");
        public static readonly Color DoneSoft = Hex("#DFF2E8");
        public static readonly Color Error = Hex("#B42318");
        public static readonly Color ErrorSoft = Hex("#FDECEA");

        public static float S = 1f; // DPI scale
        public static int D(float px) { return (int)Math.Round(px * S); }

        static string _family;
        public static string Family
        {
            get
            {
                if (_family != null) return _family;
                string[] wanted = { "Segoe UI Variable Text", "Segoe UI", "Noto Sans", "DejaVu Sans" };
                using (var fonts = new InstalledFontCollection())
                {
                    var names = fonts.Families.Select(f => f.Name).ToList();
                    _family = wanted.FirstOrDefault(w => names.Contains(w)) ?? FontFamily.GenericSansSerif.Name;
                }
                return _family;
            }
        }

        static string _display;
        public static string DisplayFamily
        {
            get
            {
                if (_display != null) return _display;
                string[] wanted = { "Segoe UI Variable Display", "Segoe UI", "Noto Sans", "DejaVu Sans" };
                using (var fonts = new InstalledFontCollection())
                {
                    var names = fonts.Families.Select(f => f.Name).ToList();
                    _display = wanted.FirstOrDefault(w => names.Contains(w)) ?? Family;
                }
                return _display;
            }
        }

        public static readonly Lazy<Font> Body = new Lazy<Font>(() => new Font(Family, 9.5f));
        public static readonly Lazy<Font> Small = new Lazy<Font>(() => new Font(Family, 8.5f));
        public static readonly Lazy<Font> SmallBold = new Lazy<Font>(() => new Font(Family, 8.5f, FontStyle.Bold));
        public static readonly Lazy<Font> Label = new Lazy<Font>(() => new Font(Family, 9f, FontStyle.Bold));
        public static readonly Lazy<Font> Button = new Lazy<Font>(() => new Font(Family, 10f, FontStyle.Bold));
        public static readonly Lazy<Font> ButtonLarge = new Lazy<Font>(() => new Font(Family, 11f, FontStyle.Bold));
        public static readonly Lazy<Font> Title = new Lazy<Font>(() => new Font(DisplayFamily, 15f, FontStyle.Bold));
        public static readonly Lazy<Font> StepTitle = new Lazy<Font>(() => new Font(DisplayFamily, 12.5f, FontStyle.Bold));
        public static readonly Lazy<Font> Count = new Lazy<Font>(() => new Font(DisplayFamily, 22f, FontStyle.Regular));

        public static Color Hex(string h)
        {
            h = h.TrimStart('#');
            return Color.FromArgb(Convert.ToInt32(h.Substring(0, 2), 16), Convert.ToInt32(h.Substring(2, 2), 16), Convert.ToInt32(h.Substring(4, 2), 16));
        }

        public static Color Mix(Color a, Color b, float t)
        {
            return Color.FromArgb(
                (int)(a.A + (b.A - a.A) * t), (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
        }

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            var p = new GraphicsPath();
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d <= 0.5f) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void Smooth(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        }
    }

    public enum Glyph { None, Scan, Flip, Save, Refresh, Rotate, Remove, Restore, Plus, Check, Folder, Stop, NewDoc }

    /// <summary>Small line icons drawn with GDI+ so the app needs no icon font or image files.</summary>
    public static class Icons
    {
        public static void Draw(Graphics g, Glyph glyph, RectangleF r, Color color, float stroke = 1.7f)
        {
            if (glyph == Glyph.None) return;
            var st = g.Save();
            Theme.Smooth(g);
            float s = Math.Min(r.Width, r.Height) / 16f;
            g.TranslateTransform(r.X + (r.Width - 16 * s) / 2, r.Y + (r.Height - 16 * s) / 2);
            g.ScaleTransform(s, s);
            using (var pen = new Pen(color, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            using (var brush = new SolidBrush(color))
            {
                switch (glyph)
                {
                    case Glyph.Scan:
                        using (var p = Theme.Round(new RectangleF(3, 1.5f, 10, 13), 1.6f)) g.DrawPath(pen, p);
                        g.DrawLine(pen, 0.8f, 8, 15.2f, 8);
                        break;
                    case Glyph.Flip:
                        g.DrawArc(pen, 2, 2.5f, 12, 11, 200, 150);
                        g.DrawArc(pen, 2, 2.5f, 12, 11, 20, 150);
                        g.FillPolygon(brush, new[] { new PointF(13.9f, 3.2f), new PointF(14.6f, 7.6f), new PointF(10.6f, 6.4f) });
                        g.FillPolygon(brush, new[] { new PointF(2.1f, 12.8f), new PointF(1.4f, 8.4f), new PointF(5.4f, 9.6f) });
                        break;
                    case Glyph.Save:
                        g.DrawLine(pen, 8, 1.5f, 8, 10);
                        g.DrawLines(pen, new[] { new PointF(4.5f, 6.8f), new PointF(8, 10.3f), new PointF(11.5f, 6.8f) });
                        g.DrawLines(pen, new[] { new PointF(2, 10.5f), new PointF(2, 14.2f), new PointF(14, 14.2f), new PointF(14, 10.5f) });
                        break;
                    case Glyph.Refresh:
                    case Glyph.Rotate:
                        g.DrawArc(pen, 2.2f, 2.2f, 11.6f, 11.6f, -60, 300);
                        g.FillPolygon(brush, new[] { new PointF(14.6f, 0.9f), new PointF(14.4f, 6.4f), new PointF(9.4f, 4.6f) });
                        break;
                    case Glyph.Remove:
                        g.DrawLine(pen, 3.5f, 3.5f, 12.5f, 12.5f);
                        g.DrawLine(pen, 12.5f, 3.5f, 3.5f, 12.5f);
                        break;
                    case Glyph.Restore:
                        g.DrawArc(pen, 2.2f, 2.2f, 11.6f, 11.6f, 240, -300);
                        g.FillPolygon(brush, new[] { new PointF(1.4f, 0.9f), new PointF(1.6f, 6.4f), new PointF(6.6f, 4.6f) });
                        break;
                    case Glyph.Plus:
                        g.DrawLine(pen, 8, 3, 8, 13); g.DrawLine(pen, 3, 8, 13, 8);
                        break;
                    case Glyph.Check:
                        g.DrawLines(pen, new[] { new PointF(2.5f, 8.5f), new PointF(6.3f, 12.2f), new PointF(13.5f, 4) });
                        break;
                    case Glyph.Folder:
                        g.DrawLines(pen, new[] { new PointF(1.5f, 13.5f), new PointF(1.5f, 3), new PointF(6, 3), new PointF(7.5f, 5), new PointF(14.5f, 5), new PointF(14.5f, 13.5f), new PointF(1.5f, 13.5f) });
                        break;
                    case Glyph.Stop:
                        using (var p = Theme.Round(new RectangleF(3.5f, 3.5f, 9, 9), 1.5f)) g.FillPath(brush, p);
                        break;
                    case Glyph.NewDoc:
                        g.DrawLines(pen, new[] { new PointF(9.5f, 1.5f), new PointF(3, 1.5f), new PointF(3, 14.5f), new PointF(13, 14.5f), new PointF(13, 5), new PointF(9.5f, 1.5f) });
                        g.DrawLine(pen, 8, 7, 8, 12); g.DrawLine(pen, 5.5f, 9.5f, 10.5f, 9.5f);
                        break;
                }
            }
            g.Restore(st);
        }

        static Image _logo;
        static bool _logoLoaded;

        /// <summary>The app icon artwork embedded in the .exe (assets/logo.png), or null.</summary>
        public static Image LogoImage
        {
            get
            {
                if (_logoLoaded) return _logo;
                _logoLoaded = true;
                try
                {
                    var s = typeof(Icons).Assembly.GetManifestResourceStream("Scan2Sides.logo.png");
                    if (s != null) _logo = Image.FromStream(s);
                }
                catch { _logo = null; }
                return _logo;
            }
        }

        /// <summary>Multi-size window/taskbar icon embedded in the .exe (assets/app.ico), or null.</summary>
        public static Icon AppIcon()
        {
            try
            {
                var s = typeof(Icons).Assembly.GetManifestResourceStream("Scan2Sides.app.ico");
                return s == null ? null : new Icon(s);
            }
            catch { return null; }
        }

        /// <summary>The app mark. Uses the icon artwork; falls back to a drawn front-over-back sheet.</summary>
        public static void Logo(Graphics g, RectangleF r)
        {
            var img = LogoImage;
            if (img != null)
            {
                var st0 = g.Save();
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(img, r);
                g.Restore(st0);
                return;
            }
            var st = g.Save();
            Theme.Smooth(g);
            float u = r.Width / 32f;
            using (var back = Theme.Round(new RectangleF(r.X + 11 * u, r.Y + 2 * u, 18 * u, 24 * u), 3 * u))
            using (var front = Theme.Round(new RectangleF(r.X + 3 * u, r.Y + 6 * u, 18 * u, 24 * u), 3 * u))
            using (var bb = new SolidBrush(Theme.Back))
            using (var fb = new SolidBrush(Theme.Front))
            using (var line = new Pen(Color.FromArgb(200, 255, 255, 255), 1.6f * u) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                g.FillPath(bb, back);
                g.FillPath(fb, front);
                for (int i = 0; i < 3; i++)
                    g.DrawLine(line, r.X + 7 * u, r.Y + (13 + i * 5) * u, r.X + (i == 2 ? 13 : 17) * u, r.Y + (13 + i * 5) * u);
            }
            g.Restore(st);
        }
    }
}
