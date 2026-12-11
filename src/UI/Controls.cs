using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Scan2Sides.Core;

namespace Scan2Sides.UI
{
    /// <summary>Base for owner-drawn controls: double-buffered, redraws on resize.</summary>
    public class Canvas : Control
    {
        public Canvas()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        }

        protected static void Draw(Graphics g, string s, Font f, Color c, Rectangle r, TextFormatFlags flags)
        {
            TextRenderer.DrawText(g, s, f, r, c, flags | TextFormatFlags.NoPrefix);
        }
    }

    public enum ButtonKind { Filled, Outline, Ghost, Dark }

    public class FlatButton : Canvas
    {
        public ButtonKind Kind = ButtonKind.Filled;
        public Color Accent = Theme.Front;
        public Color FilledText = Color.White;
        public Glyph Icon = Glyph.None;
        public bool Large;
        public string Hint; // keyboard shortcut shown on the right
        public Color Surface = Color.White; // colour of whatever the button sits on
        bool _hover, _down;

        public FlatButton()
        {
            SetStyle(ControlStyles.Selectable | ControlStyles.StandardClick, true);
            Cursor = Cursors.Hand;
            TabStop = true;
            Height = Theme.D(36);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _down = true; Focus(); Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { Cursor = Enabled ? Cursors.Hand : Cursors.Default; Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

        protected override bool IsInputKey(Keys k) { return k == Keys.Space || k == Keys.Enter || base.IsInputKey(k); }
        protected override void OnKeyUp(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { OnClick(EventArgs.Empty); e.Handled = true; }
            base.OnKeyUp(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Smooth(g);
            g.Clear(Kind == ButtonKind.Dark ? Theme.Ink : Surface);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            float radius = Theme.D(Large ? 9 : 7);
            Color fill, border, fore;
            switch (Kind)
            {
                case ButtonKind.Filled:
                    fill = !Enabled ? Theme.Mix(Accent, Color.White, 0.6f) : _down ? Theme.Mix(Accent, Color.Black, 0.18f) : _hover ? Theme.Mix(Accent, Color.Black, 0.08f) : Accent;
                    border = fill; fore = Enabled ? FilledText : Theme.Mix(FilledText, fill, 0.35f);
                    break;
                case ButtonKind.Outline:
                    fill = _down ? Theme.Mix(Color.White, Accent, 0.16f) : _hover ? Theme.Mix(Color.White, Accent, 0.08f) : Color.White;
                    border = Enabled ? Theme.Mix(Accent, Color.White, 0.35f) : Theme.Line;
                    fore = Enabled ? Accent : Theme.Mix(Theme.Muted, Color.White, 0.4f);
                    break;
                case ButtonKind.Dark:
                    fill = _down ? Theme.InkSelected : _hover ? Theme.InkHover : Theme.InkRaised;
                    border = fill; fore = Enabled ? Theme.OnInk : Theme.OnInkMuted;
                    break;
                default: // Ghost
                    fill = _down ? Color.FromArgb(40, Accent) : _hover ? Color.FromArgb(22, Accent) : Color.Transparent;
                    border = Color.Transparent; fore = Enabled ? Accent : Theme.Mix(Theme.Muted, Color.White, 0.4f);
                    break;
            }
            using (var path = Theme.Round(r, radius))
            {
                if (fill.A > 0) using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                if (border.A > 0 && Kind == ButtonKind.Outline) using (var p = new Pen(border, Theme.S)) g.DrawPath(p, path);
            }
            if (Focused && ShowFocusCues)
                using (var ring = Theme.Round(new RectangleF(2, 2, Width - 5, Height - 5), radius - 2))
                using (var p = new Pen(Kind == ButtonKind.Filled ? Color.FromArgb(200, Color.White) : Accent, 1.5f * Theme.S) { DashStyle = DashStyle.Dot })
                    g.DrawPath(p, ring);

            var font = Large ? Theme.ButtonLarge.Value : Theme.Button.Value;
            var textSize = TextRenderer.MeasureText(Text ?? "", font);
            int iconSize = Icon == Glyph.None ? 0 : Theme.D(Large ? 18 : 16);
            int gap = (Icon != Glyph.None && !string.IsNullOrEmpty(Text)) ? Theme.D(8) : 0;
            int contentW = iconSize + gap + (string.IsNullOrEmpty(Text) ? 0 : textSize.Width);
            int hintW = 0;
            if (!string.IsNullOrEmpty(Hint)) hintW = TextRenderer.MeasureText(Hint, Theme.Small.Value).Width;
            // Show the shortcut hint only when it fits beside the label without crowding it.
            if (hintW > 0 && contentW + hintW + Theme.D(44) > Width) hintW = 0;
            int x = (Width - contentW) / 2;
            if (hintW > 0 && x + contentW > Width - hintW - Theme.D(18)) x = Math.Max(Theme.D(12), Width - hintW - Theme.D(18) - contentW);
            if (Icon != Glyph.None)
                Icons.Draw(g, Icon, new RectangleF(x, (Height - iconSize) / 2f, iconSize, iconSize), fore, Large ? 1.9f : 1.7f);
            if (!string.IsNullOrEmpty(Text))
                Draw(g, Text, font, fore, new Rectangle(x + iconSize + gap, 0, textSize.Width + 2, Height), TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
            if (hintW > 0)
                Draw(g, Hint, Theme.Small.Value, Color.FromArgb(Kind == ButtonKind.Filled ? 170 : 140, fore),
                     new Rectangle(Width - hintW - Theme.D(12), 0, hintW + 2, Height), TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
        }
    }

    /// <summary>Segmented choice on the dark sidebar.</summary>
    public class Segmented : Canvas
    {
        public string[] Items = new string[0];
        int _selected, _hover = -1;
        public event EventHandler SelectionChanged;

        public Segmented()
        {
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true; Height = Theme.D(32); Cursor = Cursors.Hand;
        }

        public int SelectedIndex
        {
            get { return _selected; }
            set { value = Math.Max(0, Math.Min(Items.Length - 1, value)); if (value == _selected) return; _selected = value; Invalidate(); if (SelectionChanged != null) SelectionChanged(this, EventArgs.Empty); }
        }

        int IndexAt(int x) { return Items.Length == 0 ? -1 : Math.Min(Items.Length - 1, x * Items.Length / Math.Max(1, Width)); }
        protected override void OnMouseMove(MouseEventArgs e) { int h = IndexAt(e.X); if (h != _hover) { _hover = h; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { Focus(); if (Enabled) SelectedIndex = IndexAt(e.X); base.OnMouseDown(e); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Left) SelectedIndex--; else if (e.KeyCode == Keys.Right) SelectedIndex++;
            base.OnKeyDown(e);
        }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Theme.Smooth(g);
            g.Clear(Theme.Ink);
            using (var bg = Theme.Round(new RectangleF(0, 0, Width - 1, Height - 1), Theme.D(7)))
            using (var b = new SolidBrush(Theme.InkRaised)) g.FillPath(b, bg);
            if (Items.Length == 0) return;
            float w = (Width - 1) / (float)Items.Length;
            for (int i = 0; i < Items.Length; i++)
            {
                var cell = new RectangleF(i * w + Theme.D(3), Theme.D(3), w - Theme.D(6), Height - 1 - Theme.D(6));
                if (i == _selected)
                {
                    using (var p = Theme.Round(cell, Theme.D(5))) using (var b = new SolidBrush(Enabled ? Theme.InkSelected : Theme.InkHover)) g.FillPath(b, p);
                    if (Focused && ShowFocusCues) using (var p = Theme.Round(cell, Theme.D(5))) using (var pen = new Pen(Theme.OnInkMuted, Theme.S) { DashStyle = DashStyle.Dot }) g.DrawPath(pen, p);
                }
                else if (i == _hover && Enabled)
                    using (var p = Theme.Round(cell, Theme.D(5))) using (var b = new SolidBrush(Theme.InkHover)) g.FillPath(b, p);
                var color = !Enabled ? Theme.Mix(Theme.OnInkMuted, Theme.Ink, 0.4f) : i == _selected ? Color.White : Theme.OnInkMuted;
                Draw(g, Items[i], i == _selected ? Theme.SmallBold.Value : Theme.Small.Value, color, Rectangle.Round(cell),
                     TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }
        }
    }

    /// <summary>On/off switch with a title and one line of explanation, for the dark sidebar.</summary>
    public class Toggle : Canvas
    {
        bool _checked, _hover;
        public string Description;
        public event EventHandler CheckedChanged;

        public Toggle() { SetStyle(ControlStyles.Selectable, true); TabStop = true; Cursor = Cursors.Hand; Height = Theme.D(42); }

        public bool Checked
        {
            get { return _checked; }
            set { if (_checked == value) return; _checked = value; Invalidate(); if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty); }
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnClick(EventArgs e) { Focus(); Checked = !Checked; base.OnClick(e); }
        protected override bool IsInputKey(Keys k) { return k == Keys.Space || base.IsInputKey(k); }
        protected override void OnKeyUp(KeyEventArgs e) { if (e.KeyCode == Keys.Space) Checked = !Checked; base.OnKeyUp(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Theme.Smooth(g);
            g.Clear(Theme.Ink);
            int sw = Theme.D(34), sh = Theme.D(19);
            var track = new RectangleF(Width - sw - 1, Theme.D(3), sw, sh);
            using (var p = Theme.Round(track, sh / 2f))
            using (var b = new SolidBrush(_checked ? Theme.Front : (_hover ? Theme.InkHover : Theme.InkRaised)))
            {
                g.FillPath(b, p);
                if (!_checked) using (var pen = new Pen(Theme.InkLine, Theme.S)) g.DrawPath(pen, p);
                if (Focused && ShowFocusCues) using (var pen = new Pen(Theme.OnInkMuted, Theme.S) { DashStyle = DashStyle.Dot }) g.DrawRectangle(pen, Rectangle.Round(RectangleF.Inflate(track, 2, 2)));
            }
            float k = sh - Theme.D(6);
            float kx = _checked ? track.Right - k - Theme.D(3) : track.X + Theme.D(3);
            using (var b = new SolidBrush(_checked ? Color.White : Theme.OnInkMuted)) g.FillEllipse(b, kx, track.Y + Theme.D(3), k, k);

            int textW = Width - sw - Theme.D(12);
            Draw(g, base.Text, Theme.Body.Value, Theme.OnInk, new Rectangle(0, 0, textW, Theme.D(24)), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            if (!string.IsNullOrEmpty(Description))
                Draw(g, Description, Theme.Small.Value, Theme.OnInkMuted, new Rectangle(0, Theme.D(22), textW, Height - Theme.D(22)), TextFormatFlags.Left | TextFormatFlags.WordBreak);
        }
    }

    /// <summary>Small caption above a sidebar control.</summary>
    public class Caption : Canvas
    {
        public Caption(string text) { base.Text = text; Height = Theme.D(20); TabStop = false; }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Theme.Ink);
            Draw(e.Graphics, base.Text, Theme.SmallBold.Value, Theme.OnInkMuted, ClientRectangle, TextFormatFlags.Left | TextFormatFlags.Bottom);
        }
    }

    /// <summary>One of the three steps across the top. Shows what to do, what's done, and holds its buttons.</summary>
    public class StepCard : Canvas
    {
        public int Number;
        public string Title;
        public string Detail;
        public string CountText;          // e.g. "5 pages"
        public Color Accent;
        public Color AccentSoft;
        public bool Current, Done;
        public readonly FlatButton Primary = new FlatButton { Large = true };
        public readonly FlatButton Secondary = new FlatButton { Kind = ButtonKind.Ghost, Visible = false };

        public StepCard()
        {
            TabStop = false;
            Controls.Add(Primary);
            Controls.Add(Secondary);
            BackColor = Theme.Desk;
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int pad = Theme.D(16);
            int bh = Theme.D(42);
            int secW = Secondary.Visible ? Math.Max(Theme.D(72), TextRenderer.MeasureText(Secondary.Text ?? "", Theme.Button.Value).Width + Theme.D(44)) : 0;
            Primary.SetBounds(pad, Height - pad - bh, Width - pad * 2 - (secW > 0 ? secW + Theme.D(6) : 0), bh);
            if (Secondary.Visible) Secondary.SetBounds(Width - pad - secW, Height - pad - bh, secW, bh);
        }

        public void Refresh2() { PerformLayout(); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Theme.Smooth(g);
            g.Clear(Theme.Desk);
            var r = new RectangleF(0.5f, 0.5f, Width - 2, Height - 2);
            float rad = Theme.D(12);
            using (var shadow = Theme.Round(new RectangleF(r.X, r.Y + Theme.D(2), r.Width, r.Height), rad))
            using (var sb = new SolidBrush(Theme.Shadow)) g.FillPath(sb, shadow);
            using (var path = Theme.Round(r, rad))
            using (var b = new SolidBrush(Theme.Paper))
            {
                g.FillPath(b, path);
                using (var pen = new Pen(Current ? Accent : Theme.Line, Current ? 2f * Theme.S : Theme.S)) g.DrawPath(pen, path);
            }

            int pad = Theme.D(16);
            // Step marker: number, or a tick once the step is done.
            int m = Theme.D(28);
            var circle = new Rectangle(pad, pad, m, m);
            using (var b = new SolidBrush(Done ? Theme.Done : Current ? Accent : Theme.Desk)) g.FillEllipse(b, circle);
            if (Done) Icons.Draw(g, Glyph.Check, Rectangle.Inflate(circle, -Theme.D(7), -Theme.D(7)), Color.White, 2.2f);
            else Draw(g, Number.ToString(), Theme.Label.Value, Current ? (Accent == Theme.Back ? Theme.Text : Color.White) : Theme.Muted, circle,
                      TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            int tx = pad + m + Theme.D(10);
            int countW = 0;
            if (!string.IsNullOrEmpty(CountText))
            {
                var cs = TextRenderer.MeasureText(CountText, Theme.SmallBold.Value);
                countW = cs.Width + Theme.D(16);
                var chip = new RectangleF(Width - pad - countW, pad + Theme.D(3), countW, Theme.D(22));
                using (var p = Theme.Round(chip, Theme.D(11))) using (var b = new SolidBrush(AccentSoft)) g.FillPath(b, p);
                Draw(g, CountText, Theme.SmallBold.Value, Accent == Theme.Back ? Theme.BackText : Accent, Rectangle.Round(chip),
                     TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            Draw(g, Title, Theme.StepTitle.Value, Theme.Text, new Rectangle(tx, pad, Width - tx - pad - countW - Theme.D(6), m),
                 TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            int detailTop = pad + m + Theme.D(8);
            int detailBottom = Height - pad - Theme.D(42) - Theme.D(8);
            Draw(g, Detail ?? "", Theme.Body.Value, Theme.Muted, new Rectangle(pad, detailTop, Width - pad * 2, Math.Max(0, detailBottom - detailTop)),
                 TextFormatFlags.Left | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis);
        }
    }

    /// <summary>Full-width notice above the preview: warnings (count mismatch) and errors.</summary>
    public class Banner : Canvas
    {
        public bool IsError;
        public readonly FlatButton Action = new FlatButton { Kind = ButtonKind.Outline, Visible = false };
        public readonly FlatButton Dismiss = new FlatButton { Kind = ButtonKind.Ghost, Icon = Glyph.Remove, Visible = false };

        public Banner()
        {
            Controls.Add(Action); Controls.Add(Dismiss);
            Height = Theme.D(64); TabStop = false; BackColor = Theme.Desk;
        }

        public void Show(string message, bool error, string actionText, bool dismissable)
        {
            base.Text = message; IsError = error;
            var accent = error ? Theme.Error : Theme.BackText;
            Action.Accent = accent; Dismiss.Accent = accent;
            Action.Surface = Dismiss.Surface = error ? Theme.ErrorSoft : Theme.BackSoft;
            Action.Text = actionText; Action.Visible = actionText != null;
            Dismiss.Visible = dismissable;
            PerformLayout(); Invalidate();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int right = Width - Theme.D(14);
            int h = Theme.D(32);
            if (Dismiss.Visible) { Dismiss.SetBounds(right - h, (Height - Theme.D(8) - h) / 2, h, h); right -= h + Theme.D(6); }
            if (Action.Visible)
            {
                int w = TextRenderer.MeasureText(Action.Text ?? "", Theme.Button.Value).Width + Theme.D(28);
                Action.SetBounds(right - w, (Height - Theme.D(8) - h) / 2, w, h); right -= w + Theme.D(8);
            }
            Tag = right;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Theme.Smooth(g); g.Clear(Theme.Desk);
            var r = new RectangleF(0.5f, 0.5f, Width - 2, Height - 2 - Theme.D(8));
            var accent = IsError ? Theme.Error : Theme.Back;
            using (var p = Theme.Round(r, Theme.D(10)))
            using (var b = new SolidBrush(IsError ? Theme.ErrorSoft : Theme.BackSoft))
            using (var pen = new Pen(Theme.Mix(accent, Color.White, 0.45f), Theme.S))
            { g.FillPath(b, p); g.DrawPath(pen, p); }
            using (var b = new SolidBrush(accent)) g.FillRectangle(b, r.X, r.Y + Theme.D(10), Theme.D(4), r.Height - Theme.D(20));
            int right = Tag is int ? (int)Tag : Width - Theme.D(14);
            Draw(g, base.Text ?? "", Theme.Body.Value, IsError ? Theme.Error : Theme.Text,
                 new Rectangle(Theme.D(18), 0, right - Theme.D(26), (int)r.Height), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
        }
    }

    /// <summary>Bottom bar: status message, an activity indicator while scanning, and the page tally.</summary>
    public class StatusBar : Canvas
    {
        public string Message = "";
        public bool Busy, IsError;
        public int Fronts, Backs, Pages;
        public readonly FlatButton Cancel = new FlatButton { Kind = ButtonKind.Outline, Text = "Stop", Icon = Glyph.Stop, Accent = Theme.Error, Visible = false, Hint = "Esc" };
        readonly Timer _timer = new Timer { Interval = 33 };
        float _phase;

        public StatusBar()
        {
            Height = Theme.D(46); Controls.Add(Cancel); TabStop = false;
            _timer.Tick += (s, e) => { _phase = (_phase + 0.012f) % 1f; Invalidate(new Rectangle(0, 0, Width, Theme.D(3))); };
        }

        public void SetBusy(bool busy)
        {
            Busy = busy; Cancel.Visible = busy;
            if (busy) _timer.Start(); else _timer.Stop();
            PerformLayout(); Invalidate();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int h = Theme.D(30);
            Cancel.SetBounds(Theme.D(16), (Height - h) / 2 + 1, Theme.D(96), h);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Theme.Smooth(g);
            g.Clear(Theme.Paper);
            using (var pen = new Pen(Theme.Line)) g.DrawLine(pen, 0, 0, Width, 0);
            if (Busy)
            {
                // Indeterminate sweep, like a scanner's light bar moving across the glass.
                float w = Width * 0.28f, x = -w + (Width + w) * _phase;
                using (var b = new LinearGradientBrush(new RectangleF(x, 0, w, 3), Color.FromArgb(0, Theme.Front), Theme.Front, LinearGradientMode.Horizontal))
                    g.FillRectangle(b, x, 0, w, Theme.D(3));
            }

            int x0 = Busy ? Theme.D(124) : Theme.D(18);
            // Tally on the right.
            int right = Width - Theme.D(18);
            right = Chip(g, right, Pages + (Pages == 1 ? " page in PDF" : " pages in PDF"), Theme.DoneSoft, Theme.Done);
            right = Chip(g, right - Theme.D(8), Backs + (Backs == 1 ? " back" : " backs"), Theme.BackSoft, Theme.BackText);
            right = Chip(g, right - Theme.D(8), Fronts + (Fronts == 1 ? " front" : " fronts"), Theme.FrontSoft, Theme.Front);
            Draw(g, Message ?? "", Theme.Body.Value, IsError ? Theme.Error : Theme.Muted,
                 new Rectangle(x0, 0, right - x0 - Theme.D(12), Height), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }

        int Chip(Graphics g, int right, string text, Color bg, Color fg)
        {
            var size = TextRenderer.MeasureText(text, Theme.SmallBold.Value);
            int w = size.Width + Theme.D(16), h = Theme.D(24);
            var r = new RectangleF(right - w, (Height - h) / 2f, w, h);
            using (var p = Theme.Round(r, h / 2f)) using (var b = new SolidBrush(bg)) g.FillPath(b, p);
            Draw(g, text, Theme.SmallBold.Value, fg, Rectangle.Round(r), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return (int)r.X;
        }

        protected override void Dispose(bool disposing) { if (disposing) _timer.Dispose(); base.Dispose(disposing); }
    }

    /// <summary>
    /// One physical sheet in the preview: front and back side by side, each with its final page
    /// number. Hovering a page reveals rotate and leave-out buttons.
    /// </summary>
    public class SheetTile : Canvas
    {
        public Sheet Sheet;
        public Dictionary<ScannedPage, int> PageNumbers;
        public Func<ScannedPage, int> RotationOf;
        public bool DropBlank;
        public bool BackExpected = true;
        public event Action<ScannedPage> RotateRequested;
        public event Action<ScannedPage> ExcludeToggled;

        ScannedPage _hoverPage;
        int _hoverButton = -1; // 0 rotate, 1 exclude

        public static Size TileSize { get { return new Size(Theme.D(292), Theme.D(232)); } }

        public SheetTile() { Size = TileSize; Margin = new Padding(Theme.D(8)); TabStop = false; BackColor = Theme.Desk; }

        Rectangle PageRect(int index)
        {
            int pad = Theme.D(12), top = Theme.D(34), gap = Theme.D(10);
            int w = (Width - pad * 2 - gap) / 2, h = Height - top - Theme.D(40);
            return new Rectangle(pad + index * (w + gap), top, w, h);
        }

        Rectangle ButtonRect(int pageIndex, int button)
        {
            var pr = PageRect(pageIndex);
            int s = Theme.D(26);
            return new Rectangle(pr.Right - Theme.D(6) - s - button * (s + Theme.D(4)), pr.Y + Theme.D(6), s, s);
        }

        ScannedPage PageAt(int index) { return index == 0 ? Sheet.Front : Sheet.Back; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            ScannedPage hp = null; int hb = -1;
            for (int i = 0; i < 2; i++)
            {
                var p = PageAt(i);
                if (p == null || !PageRect(i).Contains(e.Location)) continue;
                hp = p;
                for (int b = 0; b < 2; b++) if (ButtonRect(i, b).Contains(e.Location)) hb = b;
            }
            if (hp != _hoverPage || hb != _hoverButton) { _hoverPage = hp; _hoverButton = hb; Cursor = hb >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { _hoverPage = null; _hoverButton = -1; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (_hoverPage != null && _hoverButton == 0 && !_hoverPage.Excluded && RotateRequested != null) RotateRequested(_hoverPage);
            else if (_hoverPage != null && _hoverButton == 1 && ExcludeToggled != null) ExcludeToggled(_hoverPage);
            base.OnMouseClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Theme.Smooth(g);
            g.Clear(Theme.Desk);
            var card = new RectangleF(0.5f, 0.5f, Width - 2, Height - 2);
            using (var shadow = Theme.Round(new RectangleF(card.X, card.Y + Theme.D(2), card.Width, card.Height), Theme.D(10)))
            using (var sb = new SolidBrush(Theme.Shadow)) g.FillPath(sb, shadow);
            using (var path = Theme.Round(card, Theme.D(10)))
            using (var b = new SolidBrush(Theme.Paper)) using (var pen = new Pen(Theme.Line, Theme.S))
            { g.FillPath(b, path); g.DrawPath(pen, path); }

            Draw(g, "Sheet " + Sheet.Number, Theme.Label.Value, Theme.Text, new Rectangle(Theme.D(12), 0, Width - Theme.D(24), Theme.D(32)),
                 TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

            for (int i = 0; i < 2; i++) DrawPage(g, i);
        }

        void DrawPage(Graphics g, int index)
        {
            var r = PageRect(index);
            var page = PageAt(index);
            bool isFront = index == 0;
            Color accent = isFront ? Theme.Front : Theme.Back;
            Color accentText = isFront ? Theme.Front : Theme.BackText;
            Color soft = isFront ? Theme.FrontSoft : Theme.BackSoft;

            // "Desk" well behind the page.
            using (var well = Theme.Round(r, Theme.D(6))) using (var b = new SolidBrush(Theme.Mix(Theme.Desk, Color.White, 0.55f))) g.FillPath(b, well);

            var label = new Rectangle(r.X, r.Bottom + Theme.D(6), r.Width, Theme.D(24));
            if (page == null)
            {
                using (var well = Theme.Round(Rectangle.Inflate(r, -1, -1), Theme.D(6)))
                using (var pen = new Pen(Theme.Line, 1.2f * Theme.S) { DashStyle = DashStyle.Dash }) g.DrawPath(pen, well);
                string msg = isFront ? "No front" : BackExpected ? "No back scanned" : "Back not scanned yet";
                Draw(g, msg, Theme.Small.Value, Theme.Muted, r, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
                Draw(g, isFront ? "Front" : "Back", Theme.Small.Value, Theme.Mix(Theme.Muted, Color.White, 0.3f), label, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                return;
            }

            bool leftOut = page.Excluded || (DropBlank && page.IsBlank);
            var thumb = page.Thumbnail as Image;
            int rot = RotationOf != null ? RotationOf(page) : page.Rotation;
            if (thumb != null)
            {
                bool sideways = rot == 90 || rot == 270;
                float iw = sideways ? thumb.Height : thumb.Width, ih = sideways ? thumb.Width : thumb.Height;
                float s = Math.Min((r.Width - Theme.D(12)) / iw, (r.Height - Theme.D(12)) / ih);
                float dw = iw * s, dh = ih * s;
                var dest = new RectangleF(r.X + (r.Width - dw) / 2, r.Y + (r.Height - dh) / 2, dw, dh);
                using (var sb = new SolidBrush(Color.FromArgb(30, 0, 0, 0))) g.FillRectangle(sb, dest.X + 1, dest.Y + 2, dw, dh);
                var st = g.Save();
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.TranslateTransform(dest.X + dw / 2, dest.Y + dh / 2);
                g.RotateTransform(rot);
                float tw = thumb.Width * s, th = thumb.Height * s;
                g.DrawImage(thumb, new RectangleF(-tw / 2, -th / 2, tw, th));
                g.Restore(st);
                using (var pen = new Pen(Color.FromArgb(40, 0, 0, 0), 1)) g.DrawRectangle(pen, dest.X, dest.Y, dw, dh);
                if (leftOut)
                {
                    using (var veil = new SolidBrush(Color.FromArgb(185, 255, 255, 255))) g.FillRectangle(veil, dest);
                    using (var hatch = new HatchBrush(HatchStyle.WideUpwardDiagonal, Color.FromArgb(40, Theme.Muted), Color.Transparent)) g.FillRectangle(hatch, dest);
                    string why = page.Excluded ? "Left out" : "Blank, left out";
                    Draw(g, why, Theme.SmallBold.Value, Theme.Muted, Rectangle.Round(dest), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }
                else if (page.IsBlank)
                {
                    var chip = new Rectangle((int)dest.X + Theme.D(6), (int)dest.Bottom - Theme.D(26), Theme.D(48), Theme.D(20));
                    using (var p = Theme.Round(chip, Theme.D(10))) using (var b = new SolidBrush(Color.FromArgb(230, Theme.Text))) g.FillPath(b, p);
                    Draw(g, "Blank", Theme.Small.Value, Color.White, chip, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }
            }

            // Side tag + final page number.
            var tag = new Rectangle(label.X, label.Y + Theme.D(2), Theme.D(52), Theme.D(20));
            using (var p = Theme.Round(tag, Theme.D(10))) using (var b = new SolidBrush(soft)) g.FillPath(b, p);
            Draw(g, isFront ? "Front" : "Back", Theme.SmallBold.Value, accentText, tag, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            int no;
            string pageText = PageNumbers != null && PageNumbers.TryGetValue(page, out no) ? "Page " + no : "Not in PDF";
            Draw(g, pageText, Theme.Small.Value, leftOut ? Theme.Mix(Theme.Muted, Color.White, 0.3f) : Theme.Muted,
                 new Rectangle(tag.Right + Theme.D(6), label.Y, label.Width - tag.Width - Theme.D(6), label.Height), TextFormatFlags.Left | TextFormatFlags.VerticalCenter);

            if (page == _hoverPage)
            {
                using (var pen = new Pen(accent, 2 * Theme.S)) using (var p = Theme.Round(r, Theme.D(6))) g.DrawPath(pen, p);
                for (int b = 0; b < 2; b++)
                {
                    if (b == 0 && page.Excluded) continue;
                    var br = ButtonRect(index, b);
                    using (var bg = new SolidBrush(b == _hoverButton ? Theme.Text : Color.FromArgb(225, Theme.Text))) g.FillEllipse(bg, br);
                    Icons.Draw(g, b == 0 ? Glyph.Rotate : (page.Excluded ? Glyph.Restore : Glyph.Remove), Rectangle.Inflate(br, -Theme.D(6), -Theme.D(6)), Color.White, 1.8f);
                }
            }
        }
    }

    /// <summary>What the preview shows before anything is scanned.</summary>
    public class EmptyState : Canvas
    {
        public EmptyState() { TabStop = false; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Theme.Smooth(g); g.Clear(Theme.Desk);
            int cx = Width / 2, cy = Height / 2 - Theme.D(30);
            // Illustration: a stack being flipped — front sheet, curved arrow, back sheet.
            int pw = Theme.D(64), ph = Theme.D(84), gap = Theme.D(70);
            var left = new Rectangle(cx - gap / 2 - pw, cy - ph / 2, pw, ph);
            var right = new Rectangle(cx + gap / 2, cy - ph / 2, pw, ph);
            DrawSheet(g, left, Theme.Front, Theme.FrontSoft, "1");
            DrawSheet(g, right, Theme.Back, Theme.BackSoft, "2");
            Icons.Draw(g, Glyph.Flip, new RectangleF(cx - Theme.D(18), cy - Theme.D(18), Theme.D(36), Theme.D(36)), Theme.Muted, 1.5f);

            var title = new Rectangle(0, right.Bottom + Theme.D(22), Width, Theme.D(28));
            Draw(g, "Load the stack face up in the feeder", Theme.StepTitle.Value, Theme.Text, title, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            var body = new Rectangle(Width / 2 - Theme.D(230), title.Bottom + Theme.D(4), Theme.D(460), Theme.D(60));
            Draw(g, "Press Scan fronts. When the fronts are done, flip the whole stack over without reordering it and press Scan backs. The pages are put back in order for you.",
                 Theme.Body.Value, Theme.Muted, body, TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak);
        }

        static void DrawSheet(Graphics g, Rectangle r, Color accent, Color soft, string n)
        {
            using (var sh = Theme.Round(new RectangleF(r.X, r.Y + Theme.D(3), r.Width, r.Height), Theme.D(5))) using (var b = new SolidBrush(Theme.Shadow)) g.FillPath(b, sh);
            using (var p = Theme.Round(r, Theme.D(5))) using (var b = new SolidBrush(Color.White)) using (var pen = new Pen(Theme.Line)) { g.FillPath(b, p); g.DrawPath(pen, p); }
            using (var pen = new Pen(Theme.Line, 2 * Theme.S))
                for (int i = 0; i < 4; i++) g.DrawLine(pen, r.X + Theme.D(10), r.Y + Theme.D(14 + i * 9), r.Right - Theme.D(i == 3 ? 26 : 10), r.Y + Theme.D(14 + i * 9));
            var badge = new Rectangle(r.X + (r.Width - Theme.D(26)) / 2, r.Bottom - Theme.D(34), Theme.D(26), Theme.D(26));
            using (var b = new SolidBrush(soft)) g.FillEllipse(b, badge);
            TextRenderer.DrawText(g, n, Theme.Label.Value, badge, accent == Theme.Back ? Theme.BackText : accent, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }
}
