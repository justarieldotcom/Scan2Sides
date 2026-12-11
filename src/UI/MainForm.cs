using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using Scan2Sides.Core;
using Scan2Sides.Scanning;

namespace Scan2Sides.UI
{
    public class MainForm : Form
    {
        readonly IScanSource _source;
        readonly AppSettings _settings;
        DuplexSession _session;
        CancellationTokenSource _cancel;
        bool _busy;
        Side _busySide;
        string _lastSavedPath;
        string _error;

        // Sidebar
        readonly Panel _sidebar = new Panel();
        readonly ComboBox _devices = new ComboBox();
        readonly FlatButton _refresh = new FlatButton { Kind = ButtonKind.Dark, Icon = Glyph.Refresh };
        readonly Segmented _sourceSeg = new Segmented { Items = new[] { "Feeder", "Flatbed" } };
        readonly Segmented _dpiSeg = new Segmented { Items = new[] { "150", "200", "300", "600" } };
        readonly Segmented _colourSeg = new Segmented { Items = new[] { "Colour", "Grey", "B&W" } };
        readonly Segmented _paperSeg = new Segmented { Items = new[] { "A4", "Letter", "Legal", "Auto" } };
        readonly Toggle _reversed = new Toggle { Text = "Backs come out in reverse", Description = "On when you flip the whole stack" };
        readonly Toggle _rotateBacks = new Toggle { Text = "Turn backs upside down", Description = "If you flipped it top-to-bottom" };
        readonly Toggle _dropBlank = new Toggle { Text = "Leave out blank pages", Description = "Skips empty sides in mixed stacks" };
        readonly Toggle _driverDialog = new Toggle { Text = "Use the scanner's own dialog", Description = "Try if your settings are ignored" };
        readonly Toggle _openAfter = new Toggle { Text = "Open the PDF after saving" };

        // Main area
        readonly Panel _main = new Panel();
        readonly Panel _steps = new Panel();
        readonly StepCard _fronts = new StepCard { Number = 1, Title = "Fronts", Accent = Theme.Front, AccentSoft = Theme.FrontSoft };
        readonly StepCard _backs = new StepCard { Number = 2, Title = "Backs", Accent = Theme.Back, AccentSoft = Theme.BackSoft };
        readonly StepCard _save = new StepCard { Number = 3, Title = "PDF", Accent = Theme.Done, AccentSoft = Theme.DoneSoft };
        readonly Banner _banner = new Banner();
        readonly Panel _bannerHost = new Panel();
        readonly FlowLayoutPanel _flow = new FlowLayoutPanel();
        readonly EmptyState _empty = new EmptyState();
        readonly StatusBar _status = new StatusBar();
        readonly Panel _previewHeader = new Panel();

        public MainForm(IScanSource source, AppSettings settings)
        {
            _source = source;
            _settings = settings;
            _session = NewSession();

            Text = "Scan2Sides";
            Font = Theme.Body.Value;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Theme.Desk;
            ClientSize = new Size(Theme.D(1240), Theme.D(800));
            MinimumSize = new Size(Theme.D(1020), Theme.D(700));
            StartPosition = FormStartPosition.CenterScreen;
            KeyPreview = true;
            var appIcon = Icons.AppIcon();
            if (appIcon != null) Icon = appIcon;
            else try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            BuildSidebar();
            BuildMain();
            LoadSettingsIntoControls();
            WireEvents();

            Controls.Add(_main);
            Controls.Add(_sidebar);
            Shown += (s, e) => RefreshDevices();
            // Remove pages left behind by an earlier crash, in the background.
            string keep = _session.WorkDir;
            ThreadPool.QueueUserWorkItem(_ => DuplexSession.CleanStaleSessions(Path.Combine(Path.GetTempPath(), "Scan2Sides"), TimeSpan.FromHours(6), keep));
            UpdateUi();
        }

        DuplexSession NewSession()
        {
            var root = Path.Combine(Path.GetTempPath(), "Scan2Sides");
            var session = new DuplexSession(root);
            session.BacksReversed = _settings.BacksReversed;
            session.DropBlankPages = _settings.DropBlankPages;
            session.RotateBacks = _settings.RotateBacks;
            return session;
        }

        // ---------- Layout ----------

        void BuildSidebar()
        {
            _sidebar.Dock = DockStyle.Left;
            _sidebar.Width = Theme.D(296);
            _sidebar.BackColor = Theme.Ink;
            _sidebar.AutoScroll = true;
            _sidebar.Padding = new Padding(Theme.D(22), Theme.D(18), Theme.D(22), Theme.D(12));

            var brand = new BrandHeader { Height = Theme.D(66) };
            _devices.DropDownStyle = ComboBoxStyle.DropDownList;
            _devices.FlatStyle = FlatStyle.Flat;
            _devices.BackColor = Theme.InkRaised;
            _devices.ForeColor = Theme.OnInk;
            _devices.Font = Theme.Body.Value;
            _devices.DrawMode = DrawMode.OwnerDrawFixed;
            _devices.ItemHeight = Theme.D(24);
            _devices.DrawItem += DrawDeviceItem;
            _refresh.Width = Theme.D(36);
            _refresh.Height = Theme.D(32);

            var stack = new List<Control>
            {
                brand,
                new Caption("Scanner"), DeviceRow(),
                new Caption("Feed from"), _sourceSeg,
                new Caption("Resolution (dpi)"), _dpiSeg,
                new Caption("Colour"), _colourSeg,
                new Caption("Paper size"), _paperSeg,
                Divider(),
                new Caption("Page order"), _reversed, _rotateBacks, _dropBlank,
                Divider(),
                new Caption("More"), _driverDialog, _openAfter,
            };
            // Stack top to bottom with consistent rhythm.
            int y = _sidebar.Padding.Top;
            int w = _sidebar.Width - _sidebar.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth / 2;
            foreach (var c in stack)
            {
                if (c is Caption) y += Theme.D(4);
                c.SetBounds(_sidebar.Padding.Left, y, w, c.Height);
                c.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right;
                _sidebar.Controls.Add(c);
                y += c.Height + (c is Caption ? Theme.D(5) : c is Toggle ? Theme.D(4) : Theme.D(4));
            }
            var spacer = new Panel { Bounds = new Rectangle(0, y, 1, _sidebar.Padding.Bottom), BackColor = Theme.Ink };
            _sidebar.Controls.Add(spacer);
        }

        Control DeviceRow()
        {
            var row = new Panel { Height = Theme.D(32), BackColor = Theme.Ink };
            row.Controls.Add(_devices);
            row.Controls.Add(_refresh);
            row.Layout += (s, e) =>
            {
                _refresh.SetBounds(row.Width - _refresh.Width, 0, _refresh.Width, row.Height);
                _devices.SetBounds(0, (row.Height - _devices.Height) / 2, row.Width - _refresh.Width - Theme.D(6), row.Height);
            };
            return row;
        }

        static Control Divider()
        {
            return new DividerLine { Height = Theme.D(14) };
        }

        void BuildMain()
        {
            _main.Dock = DockStyle.Fill;
            _main.BackColor = Theme.Desk;

            _steps.Dock = DockStyle.Top;
            _steps.Height = Theme.D(196);
            _steps.Padding = new Padding(Theme.D(24), Theme.D(22), Theme.D(24), Theme.D(14));
            _steps.BackColor = Theme.Desk;
            _steps.Controls.Add(_fronts); _steps.Controls.Add(_backs); _steps.Controls.Add(_save);
            _steps.Layout += (s, e) =>
            {
                var p = _steps.Padding;
                int gap = Theme.D(14);
                int w = (_steps.Width - p.Horizontal - gap * 2) / 3;
                int h = _steps.Height - p.Vertical;
                _fronts.SetBounds(p.Left, p.Top, w, h);
                _backs.SetBounds(p.Left + w + gap, p.Top, w, h);
                _save.SetBounds(p.Left + (w + gap) * 2, p.Top, _steps.Width - p.Right - (p.Left + (w + gap) * 2), h);
            };

            _fronts.Primary.Accent = Theme.Front; _fronts.Primary.Icon = Glyph.Scan; _fronts.Primary.Hint = "Ctrl+1";
            _fronts.Secondary.Accent = Theme.Front; _fronts.Secondary.Text = "Clear";
            _backs.Primary.Accent = Theme.Back; _backs.Primary.FilledText = Theme.Text; _backs.Primary.Icon = Glyph.Flip; _backs.Primary.Hint = "Ctrl+2";
            _backs.Secondary.Accent = Theme.BackText; _backs.Secondary.Text = "Clear";
            _save.Primary.Accent = Theme.Done; _save.Primary.Icon = Glyph.Save; _save.Primary.Text = "Save PDF"; _save.Primary.Hint = "Ctrl+S";
            _save.Secondary.Accent = Theme.Muted; _save.Secondary.Text = "New"; _save.Secondary.Icon = Glyph.NewDoc;

            var bannerHost = _bannerHost;
            bannerHost.Dock = DockStyle.Top; bannerHost.Height = Theme.D(64); bannerHost.Visible = false;
            bannerHost.Padding = new Padding(Theme.D(24), 0, Theme.D(24), 0); bannerHost.BackColor = Theme.Desk;
            _banner.Dock = DockStyle.Fill; _banner.Visible = true;
            bannerHost.Controls.Add(_banner);

            _previewHeader.Dock = DockStyle.Top;
            _previewHeader.Height = Theme.D(30);
            _previewHeader.BackColor = Theme.Desk;
            _previewHeader.Paint += (s, e) =>
            {
                var g = e.Graphics;
                string t = _session.IsEmpty ? "" : "Preview, sheet by sheet";
                string hint = _session.IsEmpty ? "" : "Point at a page to rotate it or leave it out";
                TextRenderer.DrawText(g, t, Theme.Label.Value, new Point(Theme.D(24), Theme.D(6)), Theme.Text);
                var tw = TextRenderer.MeasureText(t, Theme.Label.Value).Width;
                TextRenderer.DrawText(g, hint, Theme.Small.Value, new Point(Theme.D(24) + tw + Theme.D(10), Theme.D(7)), Theme.Muted);
            };

            _flow.Dock = DockStyle.Fill;
            _flow.AutoScroll = true;
            _flow.BackColor = Theme.Desk;
            _flow.Padding = new Padding(Theme.D(16), Theme.D(2), Theme.D(16), Theme.D(16));
            _empty.Dock = DockStyle.Fill;

            _status.Dock = DockStyle.Bottom;

            // Dock order: last added docks first.
            _main.Controls.Add(_flow);
            _main.Controls.Add(_empty);
            _main.Controls.Add(_previewHeader);
            _main.Controls.Add(bannerHost);
            _main.Controls.Add(_steps);
            _main.Controls.Add(_status);
        }

        void DrawDeviceItem(object sender, DrawItemEventArgs e)
        {
            var g = e.Graphics;
            bool selected = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
            using (var b = new SolidBrush(selected ? Theme.InkSelected : Theme.InkRaised)) g.FillRectangle(b, e.Bounds);
            string text = e.Index >= 0 ? _devices.Items[e.Index].ToString() : (_devices.Items.Count == 0 ? "No scanners found" : "");
            TextRenderer.DrawText(g, text, Theme.Body.Value, new Rectangle(e.Bounds.X + Theme.D(6), e.Bounds.Y, e.Bounds.Width - Theme.D(8), e.Bounds.Height),
                e.Index >= 0 ? Theme.OnInk : Theme.OnInkMuted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }

        // ---------- Settings ----------

        static readonly int[] DpiValues = { 150, 200, 300, 600 };

        void LoadSettingsIntoControls()
        {
            _sourceSeg.SelectedIndex = _settings.Source == PaperSource.Flatbed ? 1 : 0;
            int di = Array.IndexOf(DpiValues, _settings.Dpi); _dpiSeg.SelectedIndex = di < 0 ? 2 : di;
            _colourSeg.SelectedIndex = (int)_settings.Colour;
            _paperSeg.SelectedIndex = (int)_settings.Paper;
            _reversed.Checked = _settings.BacksReversed;
            _dropBlank.Checked = _settings.DropBlankPages;
            _rotateBacks.Checked = _settings.RotateBacks;
            _driverDialog.Checked = _settings.UseDriverDialog;
            _openAfter.Checked = _settings.OpenAfterSave;
        }

        void WireEvents()
        {
            _sourceSeg.SelectionChanged += (s, e) =>
            {
                _settings.Source = _sourceSeg.SelectedIndex == 1 ? PaperSource.Flatbed : PaperSource.Feeder;
                _settings.Save(); UpdateUi();
            };
            _dpiSeg.SelectionChanged += (s, e) => { _settings.Dpi = DpiValues[_dpiSeg.SelectedIndex]; _settings.Save(); };
            _colourSeg.SelectionChanged += (s, e) => { _settings.Colour = (ColourMode)_colourSeg.SelectedIndex; _settings.Save(); };
            _paperSeg.SelectionChanged += (s, e) => { _settings.Paper = (PaperSize)_paperSeg.SelectedIndex; _settings.Save(); };
            _reversed.CheckedChanged += (s, e) =>
            {
                _settings.BacksReversed = _session.BacksReversed = _reversed.Checked;
                _session.Saved = false; _settings.Save(); RebuildPreview(); UpdateUi();
            };
            _rotateBacks.CheckedChanged += (s, e) =>
            {
                _settings.RotateBacks = _session.RotateBacks = _rotateBacks.Checked;
                _session.Saved = false; _settings.Save(); RebuildPreview();
            };
            _dropBlank.CheckedChanged += (s, e) =>
            {
                _settings.DropBlankPages = _session.DropBlankPages = _dropBlank.Checked;
                _session.Saved = false; _settings.Save(); RebuildPreview(); UpdateUi();
            };
            _driverDialog.CheckedChanged += (s, e) => { _settings.UseDriverDialog = _driverDialog.Checked; _settings.Save(); };
            _openAfter.CheckedChanged += (s, e) => { _settings.OpenAfterSave = _openAfter.Checked; _settings.Save(); };
            _devices.SelectedIndexChanged += (s, e) =>
            {
                var d = _devices.SelectedItem as ScannerInfo;
                if (d != null) { _settings.DeviceId = d.Id; _settings.Save(); }
                UpdateUi();
            };
            _refresh.Click += (s, e) => RefreshDevices();

            _fronts.Primary.Click += (s, e) => StartScan(Side.Front);
            _backs.Primary.Click += (s, e) => StartScan(Side.Back);
            _fronts.Secondary.Click += (s, e) => ClearSide(Side.Front);
            _backs.Secondary.Click += (s, e) => ClearSide(Side.Back);
            _save.Primary.Click += (s, e) => SavePdf();
            _save.Secondary.Click += (s, e) => NewDocument();
            _status.Cancel.Click += (s, e) => CancelScan();
            _banner.Dismiss.Click += (s, e) => { _error = null; UpdateBanner(); };
            _banner.Action.Click += (s, e) => BannerAction();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.Control && e.KeyCode == Keys.D1) { StartScan(Side.Front); e.Handled = true; }
            else if (e.Control && e.KeyCode == Keys.D2) { StartScan(Side.Back); e.Handled = true; }
            else if (e.Control && e.KeyCode == Keys.S) { SavePdf(); e.Handled = true; }
            else if (e.Control && e.KeyCode == Keys.N) { NewDocument(); e.Handled = true; }
            else if (e.KeyCode == Keys.Escape && _busy) { CancelScan(); e.Handled = true; }
            else if (e.KeyCode == Keys.F5 && !_busy) { RefreshDevices(); e.Handled = true; }
            base.OnKeyDown(e);
        }

        // ---------- Devices ----------

        void RefreshDevices()
        {
            if (_busy) return;
            Cursor = Cursors.WaitCursor;
            SetStatus("Looking for scanners…", false);
            List<ScannerInfo> list;
            try { list = _source.ListDevices(); }
            catch (ScanException ex) { list = new List<ScannerInfo>(); ShowError(ex.Message); }
            finally { Cursor = Cursors.Default; }

            _devices.BeginUpdate();
            _devices.Items.Clear();
            foreach (var d in list) _devices.Items.Add(d);
            _devices.EndUpdate();
            var match = list.FirstOrDefault(d => d.Id == _settings.DeviceId) ?? list.FirstOrDefault();
            if (match != null) _devices.SelectedItem = match;

            if (list.Count == 0 && _error == null)
                ShowError("No scanners found. Check the scanner is switched on and appears in Windows Settings > Bluetooth & devices > Printers & scanners, then press refresh.");
            else if (list.Count > 0)
            {
                if (_error != null && _error.StartsWith("No scanners found")) { _error = null; UpdateBanner(); }
                SetStatus(list.Count == 1 ? "Scanner ready." : list.Count + " scanners found.", false);
            }
            UpdateUi();
        }

        // ---------- Scanning ----------

        void StartScan(Side side)
        {
            if (_busy) return;
            if (side == Side.Back && _session.Fronts.Count == 0) { SetStatus("Scan the fronts first.", true); return; }
            var device = _devices.SelectedItem as ScannerInfo;
            if (device == null) { ShowError("Choose a scanner first. If the list is empty, switch the scanner on and press refresh."); return; }

            var scanSettings = _settings.ToScanSettings();
            scanSettings.DeviceId = device.Id;
            scanSettings.OwnerHandle = Handle;
            int quality = _settings.JpegQuality;
            var session = _session;
            _error = null;
            _busy = true; _busySide = side;
            _cancel = new CancellationTokenSource();
            var token = _cancel.Token;
            int before = session.ListFor(side).Count;
            string sideName = side == Side.Front ? "front" : "back";
            SetStatus("Scanning " + sideName + "s…", false);
            _status.SetBusy(true);
            UpdateUi();

            var thread = new Thread(() =>
            {
                string message = null; bool isError = false;
                int count = 0;
                try
                {
                    _source.Scan(scanSettings, side, session.WorkDir, raw =>
                    {
                        var page = ImageTools.ProcessScan(raw, session.NewPagePath(), side, 0, scanSettings.Dpi, quality, scanSettings.Colour == ColourMode.BlackWhite);
                        try { File.Delete(raw); } catch { }
                        count++;
                        int shown = before + count;
                        BeginInvoke((Action)(() =>
                        {
                            if (session != _session) return;
                            session.Add(page);
                            SetStatus("Scanning " + sideName + "s… " + shown + " so far", false);
                            RebuildPreview();
                            UpdateCounts();
                        }));
                    }, token);
                }
                catch (OperationCanceledException) { message = "Stopped. The pages already scanned are kept."; }
                catch (PartialScanException ex) { message = ex.Message; isError = true; }
                catch (ScanException ex) { message = ex.Message; isError = true; }
                catch (Exception ex) { message = "Unexpected problem while scanning: " + WiaScanSource.Friendly(ex); isError = true; }

                try { BeginInvoke((Action)(() => ScanFinished(side, count, message, isError))); } catch { }
            });
            thread.SetApartmentState(_source.ApartmentFor(scanSettings)); // COM threading model the scanner API expects
            thread.IsBackground = true;
            thread.Start();
        }

        void ScanFinished(Side side, int count, string message, bool isError)
        {
            _busy = false;
            _status.SetBusy(false);
            if (_cancel != null) { _cancel.Dispose(); _cancel = null; }

            if (isError) ShowError(message);
            else if (message != null) SetStatus(message, false);
            else if (count == 0) SetStatus("The scanner returned no pages.", true);
            else if (side == Side.Front)
                SetStatus(count + (count == 1 ? " front" : " fronts") + " scanned. Flip the whole stack over, put it back in the feeder, then press Scan backs.", false);
            else
            {
                string mismatch = _session.Mismatch();
                SetStatus(mismatch == null
                    ? "All " + _session.Fronts.Count + " sheets paired. Check the preview, then save."
                    : "Backs scanned, but the counts don't match. See the note above the preview.", mismatch != null);
            }
            RebuildPreview();
            UpdateUi();
            if (!isError)
            {
                if (side == Side.Front && _session.Backs.Count == 0) _backs.Primary.Focus();
                else if (side == Side.Back && _session.Mismatch() == null) _save.Primary.Focus();
            }
        }

        void CancelScan()
        {
            if (_cancel != null) { _cancel.Cancel(); SetStatus("Stopping after the current page…", false); }
        }

        void ClearSide(Side side)
        {
            if (_busy) return;
            int n = _session.ListFor(side).Count;
            if (n == 0) return;
            string what = side == Side.Front ? "fronts" : "backs";
            if (MessageBox.Show(this, "Remove the " + n + " scanned " + what + "?", "Clear " + what, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            _session.Clear(side);
            SetStatus(side == Side.Back ? "Backs cleared. Put the flipped stack in the feeder and press Scan backs." : "Fronts cleared.", false);
            RebuildPreview(); UpdateUi();
        }

        void BannerAction()
        {
            if (_error != null) { RefreshDevices(); return; }
            // Mismatch: start the back pass again.
            if (_session.Backs.Count > 0)
            {
                _session.Clear(Side.Back);
                SetStatus("Backs cleared. Put the flipped stack in the feeder and press Scan backs.", false);
                RebuildPreview(); UpdateUi();
                _backs.Primary.Focus();
            }
        }

        // ---------- Saving ----------

        void SavePdf()
        {
            if (_busy) return;
            var pages = _session.PageOrder();
            if (pages.Count == 0) { SetStatus("Nothing to save yet. Scan the fronts first.", true); return; }

            string mismatch = _session.Mismatch();
            if (mismatch != null &&
                MessageBox.Show(this, mismatch + "\n\nSave anyway?", "Fronts and backs don't match", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return;
            if (_session.Fronts.Count > 0 && _session.Backs.Count == 0 &&
                MessageBox.Show(this, "No backs have been scanned, so the PDF will only contain the front of each sheet.\n\nSave a single-sided PDF?", "Save without backs",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            string folder = string.IsNullOrEmpty(_settings.SaveFolder) || !Directory.Exists(_settings.SaveFolder) ? AppSettings.DefaultSaveFolder : _settings.SaveFolder;
            try { Directory.CreateDirectory(folder); } catch { folder = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments); }

            using (var dlg = new SaveFileDialog())
            {
                dlg.Title = "Save PDF";
                dlg.Filter = "PDF document (*.pdf)|*.pdf";
                dlg.InitialDirectory = folder;
                dlg.FileName = "Scan " + DateTime.Now.ToString("yyyy-MM-dd HHmm") + ".pdf";
                dlg.OverwritePrompt = true;
                dlg.AddExtension = true;
                if (dlg.ShowDialog(this) != DialogResult.OK) return;

                try
                {
                    Cursor = Cursors.WaitCursor;
                    _session.SavePdf(dlg.FileName);
                    _lastSavedPath = dlg.FileName;
                    _settings.SaveFolder = Path.GetDirectoryName(dlg.FileName);
                    _settings.Save();
                    long kb = new FileInfo(dlg.FileName).Length / 1024;
                    SetStatus("Saved " + Path.GetFileName(dlg.FileName) + ": " + pages.Count + (pages.Count == 1 ? " page, " : " pages, ") +
                              (kb > 2048 ? (kb / 1024.0).ToString("0.0") + " MB" : kb + " KB") + ".", false);
                    if (_settings.OpenAfterSave)
                        try { Process.Start(new ProcessStartInfo(dlg.FileName) { UseShellExecute = true }); } catch { }
                }
                catch (Exception ex)
                {
                    ShowError("Couldn't save the PDF: " + ex.Message);
                }
                finally { Cursor = Cursors.Default; }
            }
            UpdateUi();
        }

        void NewDocument()
        {
            if (_busy) return;
            if (_session.HasUnsavedWork &&
                MessageBox.Show(this, "Discard the pages you've scanned? They haven't been saved.", "Start a new document",
                    MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK)
                return;
            var old = _session;
            _session = NewSession();
            old.Dispose();
            _lastSavedPath = null; _error = null;
            SetStatus("Ready for a new document.", false);
            RebuildPreview(); UpdateUi();
            _fronts.Primary.Focus();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_busy)
            {
                if (MessageBox.Show(this, "A scan is in progress. Stop it and close?", "Scan2Sides", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK)
                { e.Cancel = true; return; }
                CancelScan();
            }
            else if (_session.HasUnsavedWork &&
                MessageBox.Show(this, "You have scanned pages that haven't been saved. Close anyway?", "Scan2Sides",
                    MessageBoxButtons.OKCancel, MessageBoxIcon.Warning) != DialogResult.OK)
            { e.Cancel = true; return; }
            _settings.Save();
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            try { _session.Dispose(); } catch { }
            base.OnFormClosed(e);
        }

        // ---------- View state ----------

        void SetStatus(string message, bool isError)
        {
            _status.Message = message; _status.IsError = isError; _status.Invalidate();
        }

        void ShowError(string message)
        {
            _error = message;
            SetStatus(message, true);
            UpdateBanner();
        }

        void UpdateBanner()
        {
            string mismatch = _session.Mismatch();
            if (_error != null)
                _banner.Show(_error, true, _error.StartsWith("No scanners") || _error.StartsWith("Choose a scanner") ? "Refresh" : null, true);
            else if (mismatch != null && !_busy)
                _banner.Show(mismatch, false, "Rescan backs", false);
            _bannerHost.Visible = _error != null || (mismatch != null && !_busy);
        }

        void UpdateCounts()
        {
            _status.Fronts = _session.Fronts.Count;
            _status.Backs = _session.Backs.Count;
            _status.Pages = _session.PageOrder().Count;
            _status.Invalidate();
        }

        void UpdateUi()
        {
            var step = _session.CurrentStep;
            if (step == Step.Save && _session.Mismatch() != null) step = Step.ScanBacks; // fix the backs before saving
            bool hasDevice = _devices.SelectedItem != null;
            int f = _session.Fronts.Count, b = _session.Backs.Count;
            bool flatbed = _settings.Source == PaperSource.Flatbed;

            // Step 1
            _fronts.Current = step == Step.ScanFronts;
            _fronts.Done = f > 0;
            _fronts.CountText = f > 0 ? f + (f == 1 ? " page" : " pages") : null;
            _fronts.Detail = f == 0
                ? (flatbed ? "Place the first sheet face down on the glass. Press once per sheet." : "Put the stack in the feeder face up, first sheet on top.")
                : (flatbed ? "Add the next sheet, or move on to the backs." : "Got more sheets than the feeder holds? Load the next batch and add them.");
            _fronts.Primary.Text = f == 0 ? "Scan fronts" : (flatbed ? "Scan next front" : "Scan more fronts");
            _fronts.Primary.Kind = _fronts.Current ? ButtonKind.Filled : ButtonKind.Outline;
            _fronts.Primary.Enabled = !_busy && hasDevice;
            _fronts.Secondary.Visible = f > 0;
            _fronts.Secondary.Enabled = !_busy;

            // Step 2
            _backs.Current = step == Step.ScanBacks;
            _backs.Done = b > 0 && _session.Mismatch() == null;
            _backs.CountText = b > 0 ? b + (b == 1 ? " page" : " pages") : null;
            if (b == 0)
                _backs.Detail = f == 0 ? "After the fronts, turn the whole stack over without reordering it."
                    : flatbed ? "Turn each sheet over. Scan the backs in the same order, then switch off \"Backs come out in reverse\"."
                    : "Take the stack out, turn it over as a whole, and load it again. Don't shuffle it.";
            else
                _backs.Detail = _session.Mismatch() == null ? "Every front has its back. Check the pairs below." : "The number of backs doesn't match the fronts.";
            _backs.Primary.Text = b == 0 ? "Scan backs" : "Scan more backs";
            _backs.Primary.Kind = _backs.Current ? ButtonKind.Filled : ButtonKind.Outline;
            _backs.Primary.Enabled = !_busy && hasDevice && f > 0;
            _backs.Secondary.Visible = b > 0;
            _backs.Secondary.Enabled = !_busy;

            // Step 3
            int pages = _session.PageOrder().Count;
            bool saved = _session.Saved && _lastSavedPath != null;
            _save.Current = step == Step.Save && !saved;
            _save.Done = saved;
            _save.CountText = pages > 0 ? pages + (pages == 1 ? " page" : " pages") : null;
            _save.Detail = saved ? "Saved to " + Path.GetFileName(_lastSavedPath) + ". Start a new document when you're ready."
                : pages == 0 ? "Fronts and backs are merged in the right order: 1, 2, 3, 4…"
                : "Fronts and backs are merged in the right order and saved as one PDF.";
            _save.Primary.Kind = _save.Current ? ButtonKind.Filled : ButtonKind.Outline;
            _save.Primary.Text = saved ? "Save again" : "Save PDF";
            _save.Primary.Enabled = !_busy && pages > 0;
            _save.Secondary.Visible = !_session.IsEmpty;
            _save.Secondary.Enabled = !_busy;

            foreach (var c in new[] { _fronts, _backs, _save }) c.Refresh2();

            foreach (Control c in new Control[] { _devices, _refresh, _sourceSeg, _dpiSeg, _colourSeg, _paperSeg, _driverDialog }) c.Enabled = !_busy;

            bool empty = _session.IsEmpty;
            _empty.Visible = empty;
            _flow.Visible = !empty;
            _previewHeader.Invalidate();
            UpdateCounts();
            UpdateBanner();
            Text = "Scan2Sides" + (empty ? "" : _session.Saved ? "" : "  (unsaved)");
        }

        void RebuildPreview()
        {
            var sheets = _session.Sheets();
            var order = _session.PageOrder();
            var numbers = new Dictionary<ScannedPage, int>();
            for (int i = 0; i < order.Count; i++) numbers[order[i]] = i + 1;
            bool backsStarted = _session.Backs.Count > 0 || (_busy && _busySide == Side.Back);

            _flow.SuspendLayout();
            int scroll = _flow.VerticalScroll.Value;
            var old = _flow.Controls.Cast<Control>().ToList();
            _flow.Controls.Clear();
            foreach (var c in old) c.Dispose();
            foreach (var sheet in sheets)
            {
                var tile = new SheetTile
                {
                    Sheet = sheet, PageNumbers = numbers, DropBlank = _session.DropBlankPages,
                    RotationOf = _session.EffectiveRotation, BackExpected = backsStarted,
                };
                tile.RotateRequested += p => { p.RotateClockwise(90); _session.Saved = false; RebuildPreview(); UpdateUi(); };
                tile.ExcludeToggled += p => { p.Excluded = !p.Excluded; _session.Saved = false; RebuildPreview(); UpdateUi(); };
                _flow.Controls.Add(tile);
            }
            _flow.ResumeLayout();
            if (_busy && _flow.Controls.Count > 0)
            {
                // While scanning, follow the newest page.
                var newest = _busySide == Side.Front ? _flow.Controls[_session.Fronts.Count - 1]
                    : _session.BacksReversed ? _flow.Controls[Math.Max(0, Math.Min(_flow.Controls.Count - 1, _session.Fronts.Count - _session.Backs.Count))]
                    : _flow.Controls[Math.Min(_flow.Controls.Count - 1, _session.Backs.Count - 1)];
                _flow.ScrollControlIntoView(newest);
            }
            else
            {
                try { _flow.AutoScrollPosition = new Point(0, scroll); } catch { }
            }
        }

        // ---------- Small sidebar pieces ----------

        class BrandHeader : Control
        {
            public BrandHeader() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; g.Clear(Theme.Ink);
                Icons.Logo(g, new RectangleF(0, 0, Theme.D(36), Theme.D(36)));
                TextRenderer.DrawText(g, "Scan2Sides", Theme.Title.Value, new Point(Theme.D(46), Theme.D(5)), Theme.OnInk);
                TextRenderer.DrawText(g, "Two-sided scans from a one-sided feeder", Theme.Small.Value, new Point(0, Theme.D(42)), Theme.OnInkMuted);
            }
        }

        class DividerLine : Control
        {
            public DividerLine() { SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true); }
            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.Clear(Theme.Ink);
                using (var p = new Pen(Theme.InkLine)) e.Graphics.DrawLine(p, 0, Height / 2, Width, Height / 2);
            }
        }
    }
}
