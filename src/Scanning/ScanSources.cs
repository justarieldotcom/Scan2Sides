using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Scan2Sides.Core;

namespace Scan2Sides.Scanning
{
    /// <summary>Raised with a message that can be shown to the user as-is.</summary>
    public class ScanException : Exception
    {
        public ScanException(string message, Exception inner = null) : base(message, inner) { }
    }

    public interface IScanSource
    {
        List<ScannerInfo> ListDevices();

        /// <summary>
        /// Scans until the feeder is empty (or one page on a flatbed). For each page the scanner
        /// delivers, <paramref name="onPageFile"/> is called with a raw image file path. Runs on
        /// the calling thread; the caller provides an STA background thread.
        /// </summary>
        void Scan(ScanSettings settings, Side side, string workDir, Action<string> onPageFile, CancellationToken cancel);

        /// <summary>COM apartment the scan thread should use for these settings.</summary>
        ApartmentState ApartmentFor(ScanSettings settings);
    }

    /// <summary>
    /// Windows Image Acquisition through the WIA Automation library (wiaaut.dll), which ships with
    /// Windows. Late-bound COM so no interop assembly is needed. Property IDs and error codes are
    /// from wiadef.h; the feeder loop follows the approach used by NAPS2's WIA driver.
    /// </summary>
    public class WiaScanSource : IScanSource
    {
        const string FormatBmp = "{B96B3CAB-0728-11D3-9D7B-0000F81EF32E}";

        // Device properties
        const int DOCUMENT_HANDLING_SELECT = 3088;
        const int DOCUMENT_HANDLING_STATUS = 3087;
        const int PAGES = 3096;
        // Item properties
        const int CURRENT_INTENT = 6146;
        const int HORIZONTAL_RES = 6147;
        const int VERTICAL_RES = 6148;
        const int HORIZONTAL_START = 6149;
        const int VERTICAL_START = 6150;
        const int HORIZONTAL_EXTENT = 6151;
        const int VERTICAL_EXTENT = 6152;

        const int FEEDER = 1, FLATBED = 2, FEED_READY = 1;

        const uint WIA_ERROR_GENERAL = 0x80210001;
        const uint WIA_ERROR_PAPER_JAM = 0x80210002;
        const uint WIA_ERROR_PAPER_EMPTY = 0x80210003;
        const uint WIA_ERROR_PAPER_PROBLEM = 0x80210004;
        const uint WIA_ERROR_OFFLINE = 0x80210005;
        const uint WIA_ERROR_BUSY = 0x80210006;
        const uint WIA_ERROR_WARMING_UP = 0x80210007;
        const uint WIA_ERROR_DEVICE_COMMUNICATION = 0x8021000A;
        const uint WIA_ERROR_COVER_OPEN = 0x80210016;
        const uint WIA_ERROR_LAMP_OFF = 0x80210017;
        const uint WIA_S_NO_DEVICE_AVAILABLE = 0x80210015;
        const uint WIA_ERROR_DEVICE_LOCKED = 0x8021000D;
        const uint USER_CANCELLED = 0x80210064;
        const uint E_NOTIMPL = 0x80004001;
        const uint E_INVALIDARG = 0x80070057;

        static dynamic CreateCom(string progId)
        {
            var t = Type.GetTypeFromProgID(progId);
            if (t == null)
                throw new ScanException("Windows scanning (WIA) isn't available on this PC. Check that the \"Windows Image Acquisition\" service is running.");
            return Activator.CreateInstance(t);
        }

        // ------------------------------------------------------------------------------------
        // WIA 2.0 (preferred). One Download() call returns every page in the feeder.
        // ------------------------------------------------------------------------------------

        public ApartmentState ApartmentFor(ScanSettings s)
        {
            // The scanner's own dialog is UI and needs an STA thread; native WIA 2.0 transfers run on
            // an MTA thread like NAPS2 does, so driver callbacks never wait on a message pump.
            return s.UseDriverDialog ? ApartmentState.STA : ApartmentState.MTA;
        }

        public List<ScannerInfo> ListDevices()
        {
            try
            {
                var list = new List<ScannerInfo>();
                foreach (var d in Wia2.Wia2Api.ListDevices()) list.Add(new ScannerInfo { Id = d.Id, Name = d.Name });
                return list;
            }
            catch (Exception ex)
            {
                if (ex is ScanException) throw;
                return LegacyListDevices(); // WIA 2.0 unavailable: use the automation library
            }
        }

        public void Scan(ScanSettings s, Side side, string workDir, Action<string> onPageFile, CancellationToken cancel)
        {
            if (s.UseDriverDialog)
            {
                if (TryDriverDialogWia2(s, workDir, onPageFile)) return;
                RunOnSta(() => LegacyScan(s, side, workDir, onPageFile, cancel));
                return;
            }

            bool fallBack;
            ScanLog.Write("Scan " + side + " via WIA 2.0: device=" + s.DeviceId + " source=" + s.Source + " dpi=" + s.Dpi + " colour=" + s.Colour + " paper=" + s.Paper);
            Wia2Scan(s, workDir, onPageFile, cancel, out fallBack);
            if (fallBack)
            {
                ScanLog.Write("WIA 2.0 not usable for this device; falling back to WIA 1.0 automation");
                RunOnSta(() => LegacyScan(s, side, workDir, onPageFile, cancel));
            }
        }

        void Wia2Scan(ScanSettings s, string workDir, Action<string> onPageFile, CancellationToken cancel, out bool fallBackToLegacy)
        {
            fallBackToLegacy = false;
            bool feeder = s.Source == PaperSource.Feeder;
            Wia2.IWiaDevMgr2 manager;
            try { manager = Wia2.Wia2Api.Manager(); }
            catch (Exception) { fallBackToLegacy = true; return; }

            Wia2.IWiaItem2 root = null, item = null;
            try
            {
                try { root = manager.CreateDevice(0, s.DeviceId); }
                catch (COMException ex) { throw new ScanException("Couldn't connect to the scanner: " + Friendly(ex), ex); }

                bool exact;
                item = Wia2.Wia2Api.FindSourceItem(root, feeder, out exact);
                if (item == null) { fallBackToLegacy = true; return; }
                if (feeder && !exact)
                {
                    int caps;
                    if (Wia2.Props.TryGetInt(root, Wia2.Wia2Api.DPS_DOCUMENT_HANDLING_CAPABILITIES, out caps) && (caps & FEEDER) == 0)
                        throw new ScanException("This scanner doesn't have a document feeder that Windows can use. Choose Flatbed instead.");
                }

                ConfigureWia2Item(item, s, feeder);

                var callback = new Wia2.PageCollector(data =>
                {
                    string raw = Path.Combine(workDir, "raw_" + Guid.NewGuid().ToString("N") + ".img");
                    File.WriteAllBytes(raw, data);
                    onPageFile(raw);
                }, () => cancel.IsCancellationRequested);

                var transfer = (Wia2.IWiaTransfer)item;
                COMException failure = null;
                try { transfer.Download(0, callback); }
                catch (COMException ex) { failure = ex; }

                if (callback.PageError != null)
                {
                    if (callback.PageError is OperationCanceledException) throw callback.PageError;
                    throw new ScanException("A scanned page couldn't be read: " + callback.PageError.Message, callback.PageError);
                }
                if (cancel.IsCancellationRequested) throw new OperationCanceledException();

                int pages = callback.Pages;
                ScanLog.Write("WIA 2.0 download finished: pages=" + pages + (failure != null ? " hr=0x" + ((uint)failure.ErrorCode).ToString("X8") : " ok") +
                              (callback.DeviceStatus != 0 ? " deviceStatus=0x" + ((uint)callback.DeviceStatus).ToString("X8") : ""));
                if (failure != null)
                {
                    uint code = (uint)failure.ErrorCode;
                    if (code == WIA_ERROR_PAPER_EMPTY && pages > 0) return; // normal end of a batch
                    if (code == USER_CANCELLED) throw new OperationCanceledException();
                    if (pages > 0)
                        throw new PartialScanException(pages, "Scanned " + pages + " page" + (pages == 1 ? "" : "s") + ", then the scanner stopped: " + Friendly(failure), failure);
                    if (code == WIA_ERROR_PAPER_EMPTY)
                        throw new ScanException(feeder ? "The document feeder is empty. Load the stack and try again."
                                                       : "The scanner reported no paper. Place the page on the glass and try again.", failure);
                    if (code == E_INVALIDARG || code == E_NOTIMPL) { fallBackToLegacy = true; return; } // same fallback NAPS2 uses
                    throw new ScanException(Friendly(failure), failure);
                }
                if (pages == 0)
                {
                    if (callback.DeviceStatus != 0 && (uint)callback.DeviceStatus != WIA_ERROR_PAPER_EMPTY)
                        throw new ScanException(Friendly(new COMException("", callback.DeviceStatus)));
                    throw new ScanException(feeder ? "The document feeder is empty. Load the stack and try again."
                                                   : "The scanner didn't return a page. Try again.");
                }
            }
            finally
            {
                if (item != null) Marshal.ReleaseComObject(item);
                if (root != null) Marshal.ReleaseComObject(root);
                Marshal.ReleaseComObject(manager);
            }
        }

        static void ConfigureWia2Item(Wia2.IWiaItem2 item, ScanSettings s, bool feeder)
        {
            // Settings a driver rejects are skipped rather than failing the scan, as NAPS2 does.
            if (feeder)
            {
                Wia2.Props.TrySetInt(item, Wia2.Wia2Api.IPS_PAGES, 0);                     // 0 = every sheet in the feeder
                Wia2.Props.TrySetInt(item, Wia2.Wia2Api.IPS_DOCUMENT_HANDLING_SELECT, Wia2.Wia2Api.FRONT_ONLY);
            }
            Wia2.Props.TrySetInt(item, Wia2.Wia2Api.IPA_DATATYPE, s.Colour == ColourMode.Colour ? 3 : s.Colour == ColourMode.Greyscale ? 2 : 0);
            int xres = Wia2.Props.SetClosest(item, Wia2.Wia2Api.IPS_XRES, s.Dpi);
            int yres = Wia2.Props.SetClosest(item, Wia2.Wia2Api.IPS_YRES, s.Dpi);
            if (xres <= 0) xres = s.Dpi;
            if (yres <= 0) yres = s.Dpi;
            if (s.Paper != PaperSize.Auto)
            {
                double wIn, hIn;
                PaperInches(s.Paper, out wIn, out hIn);
                int w = (int)Math.Round(wIn * xres), h = (int)Math.Round(hIn * yres);
                int maxW, maxH; // thousandths of an inch
                if (Wia2.Props.TryGetInt(item, Wia2.Wia2Api.IPS_MAX_HORIZONTAL_SIZE, out maxW) && maxW > 0) w = Math.Min(w, maxW * xres / 1000);
                if (Wia2.Props.TryGetInt(item, Wia2.Wia2Api.IPS_MAX_VERTICAL_SIZE, out maxH) && maxH > 0) h = Math.Min(h, maxH * yres / 1000);
                Wia2.Props.TrySetInt(item, Wia2.Wia2Api.IPS_XEXTENT, w);
                Wia2.Props.TrySetInt(item, Wia2.Wia2Api.IPS_XPOS, 0);
                Wia2.Props.TrySetInt(item, Wia2.Wia2Api.IPS_YEXTENT, h);
                Wia2.Props.TrySetInt(item, Wia2.Wia2Api.IPS_YPOS, 0);
            }
        }

        /// <summary>
        /// The scanner's own WIA 2.0 dialog. It saves files itself (possibly one multi-page TIFF);
        /// each page is handed on separately. Returns false if WIA 2.0 isn't available.
        /// </summary>
        bool TryDriverDialogWia2(ScanSettings s, string workDir, Action<string> onPageFile)
        {
            Wia2.IWiaDevMgr2 manager;
            try { manager = Wia2.Wia2Api.Manager(); }
            catch (Exception) { return false; }
            try
            {
                string folder = Path.Combine(workDir, "dialog_" + Guid.NewGuid().ToString("N").Substring(0, 8));
                Directory.CreateDirectory(folder);
                int count = 0;
                string[] paths = null;
                Wia2.IWiaItem2 item = null;
                int hr = manager.GetImageDlg(0, s.DeviceId, s.OwnerHandle, folder, "page", ref count, ref paths, ref item);
                if (item != null) Marshal.ReleaseComObject(item);
                if (hr == 1) throw new OperationCanceledException(); // S_FALSE: dialog cancelled
                if (hr < 0)
                {
                    if ((uint)hr == E_NOTIMPL || (uint)hr == E_INVALIDARG) return false;
                    throw new ScanException(Friendly(new COMException("", hr)));
                }
                var files = paths != null && paths.Length > 0 ? new List<string>(paths) : new List<string>(Directory.GetFiles(folder));
                files.Sort(StringComparer.OrdinalIgnoreCase);
                int pages = 0;
                foreach (var f in files)
                    foreach (var frame in SplitFrames(f, workDir)) { pages++; onPageFile(frame); }
                if (pages == 0) throw new ScanException("The scanner's dialog didn't return any pages.");
                return true;
            }
            finally { Marshal.ReleaseComObject(manager); }
        }

        /// <summary>Splits a multi-page TIFF into one file per page. Single images pass through.</summary>
        static IEnumerable<string> SplitFrames(string path, string workDir)
        {
            var result = new List<string>();
            using (var img = ImageTools.LoadAnyFrames(path))
            {
                int frames = 1;
                try { frames = img.GetFrameCount(System.Drawing.Imaging.FrameDimension.Page); } catch { }
                if (frames <= 1) { result.Add(path); return result; }
                for (int i = 0; i < frames; i++)
                {
                    img.SelectActiveFrame(System.Drawing.Imaging.FrameDimension.Page, i);
                    string outPath = Path.Combine(workDir, "raw_" + Guid.NewGuid().ToString("N") + ".png");
                    img.Save(outPath, System.Drawing.Imaging.ImageFormat.Png);
                    result.Add(outPath);
                }
            }
            return result;
        }

        static void RunOnSta(Action action)
        {
            if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA) { action(); return; }
            Exception error = null;
            var t = new Thread(() => { try { action(); } catch (Exception ex) { error = ex; } });
            t.SetApartmentState(ApartmentState.STA);
            t.IsBackground = true;
            t.Start();
            t.Join();
            if (error != null) throw error;
        }

        // ------------------------------------------------------------------------------------
        // WIA 1.0 Automation (wiaaut.dll) fallback for drivers without WIA 2.0 support.
        // ------------------------------------------------------------------------------------

        List<ScannerInfo> LegacyListDevices()
        {
            var list = new List<ScannerInfo>();
            try
            {
                dynamic manager = CreateCom("WIA.DeviceManager");
                foreach (dynamic info in manager.DeviceInfos)
                {
                    if ((int)info.Type != 1) continue; // 1 = scanner
                    string id = (string)info.DeviceID;
                    string name = GetPropertyByName(info.Properties, "Name") ?? id;
                    list.Add(new ScannerInfo { Id = id, Name = name });
                }
            }
            catch (ScanException) { throw; }
            catch (Exception ex) { throw new ScanException("Couldn't list scanners: " + Friendly(ex), ex); }
            return list;
        }

        void LegacyScan(ScanSettings s, Side side, string workDir, Action<string> onPageFile, CancellationToken cancel)
        {
            dynamic device = Connect(s.DeviceId);
            bool feeder = s.Source == PaperSource.Feeder;
            dynamic item;

            if (s.UseDriverDialog)
            {
                dynamic dialog = CreateCom("WIA.CommonDialog");
                SetProperty(device.Properties, DOCUMENT_HANDLING_SELECT, feeder ? FEEDER : FLATBED, required: false);
                dynamic items;
                try { items = dialog.ShowSelectItems(device, Intent(s.Colour), 131072 /* maximise quality */, true, true, false); }
                catch (COMException ex)
                {
                    if ((uint)ex.ErrorCode == USER_CANCELLED) throw new OperationCanceledException();
                    throw new ScanException("The scanner's dialog couldn't be opened: " + Friendly(ex), ex);
                }
                if (items == null || (int)items.Count == 0) throw new OperationCanceledException();
                item = items[1];
            }
            else
            {
                SetProperty(device.Properties, DOCUMENT_HANDLING_SELECT, feeder ? FEEDER : FLATBED, required: feeder);
                SetProperty(device.Properties, PAGES, 1, required: false);
                item = device.Items[1];
                // Intent first: some drivers reset resolution when the intent changes.
                SetProperty(item.Properties, CURRENT_INTENT, Intent(s.Colour), required: false);
                SetProperty(item.Properties, HORIZONTAL_RES, s.Dpi, required: false);
                SetProperty(item.Properties, VERTICAL_RES, s.Dpi, required: false);
                if (s.Paper != PaperSize.Auto)
                {
                    double wIn, hIn;
                    PaperInches(s.Paper, out wIn, out hIn);
                    SetProperty(item.Properties, HORIZONTAL_START, 0, required: false);
                    SetProperty(item.Properties, VERTICAL_START, 0, required: false);
                    SetProperty(item.Properties, HORIZONTAL_EXTENT, (int)Math.Round(wIn * s.Dpi), required: false, clamp: true);
                    SetProperty(item.Properties, VERTICAL_EXTENT, (int)Math.Round(hIn * s.Dpi), required: false, clamp: true);
                }
            }

            // Only trust the feeder's "paper ready" flag if the driver reports it before we start.
            bool statusReliable = feeder && !FeederStatusUnknownOrEmpty(device);
            int pageCount = 0;
            while (true)
            {
                cancel.ThrowIfCancellationRequested();
                dynamic image = null;
                COMException failed = null;
                for (int attempt = 0; attempt < 4; attempt++)
                {
                    failed = null;
                    try { image = item.Transfer(FormatBmp); break; }
                    catch (COMException ex)
                    {
                        uint c = (uint)ex.ErrorCode;
                        if ((c != WIA_ERROR_BUSY && c != WIA_ERROR_WARMING_UP) || attempt == 3) { failed = ex; break; }
                        Thread.Sleep(1500); // give the driver time to finish the previous page
                    }
                }
                try
                {
                    if (failed != null) { ScanLog.Write("WIA 1.0 transfer after " + pageCount + " pages: hr=0x" + ((uint)failed.ErrorCode).ToString("X8")); throw failed; }
                }
                catch (COMException ex)
                {
                    uint code = (uint)ex.ErrorCode;
                    if (code == WIA_ERROR_PAPER_EMPTY)
                    {
                        if (pageCount == 0)
                            throw new ScanException(feeder
                                ? "The document feeder is empty. Load the stack and try again."
                                : "The scanner reported no paper. Place the page on the glass and try again.", ex);
                        break; // normal end of a feeder batch
                    }
                    if (code == USER_CANCELLED) throw new OperationCanceledException();
                    if (pageCount > 0)
                        throw new PartialScanException(pageCount, "Scanned " + pageCount + " page" + (pageCount == 1 ? "" : "s") + ", then the scanner stopped: " + Friendly(ex), ex);
                    throw new ScanException(Friendly(ex), ex);
                }

                if (image == null) break;
                string raw = Path.Combine(workDir, "raw_" + Guid.NewGuid().ToString("N") + ".bmp");
                image.SaveFile(raw);
                Marshal.FinalReleaseComObject(image);
                pageCount++;
                onPageFile(raw);

                if (!feeder) break;
                if (pageCount >= 1000) break; // safety net for drivers that never report "empty"
                if (statusReliable && FeederStatusUnknownOrEmpty(device)) break;
            }
        }

        static bool FeederStatusUnknownOrEmpty(dynamic device)
        {
            try
            {
                object v = GetPropertyValue(device.Properties, DOCUMENT_HANDLING_STATUS);
                if (v == null) return true;
                return (Convert.ToInt32(v) & FEED_READY) == 0;
            }
            catch { return true; }
        }

        dynamic Connect(string deviceId)
        {
            try
            {
                dynamic manager = CreateCom("WIA.DeviceManager");
                foreach (dynamic info in manager.DeviceInfos)
                {
                    if (deviceId == null || (string)info.DeviceID == deviceId)
                        return info.Connect();
                }
            }
            catch (ScanException) { throw; }
            catch (Exception ex) { throw new ScanException("Couldn't connect to the scanner: " + Friendly(ex), ex); }
            throw new ScanException("The selected scanner isn't connected. Check it's switched on, then press refresh next to the scanner list.");
        }

        static int Intent(ColourMode c)
        {
            switch (c)
            {
                case ColourMode.Greyscale: return 2;
                case ColourMode.BlackWhite: return 4;
                default: return 1;
            }
        }

        static void PaperInches(PaperSize p, out double w, out double h)
        {
            switch (p)
            {
                case PaperSize.Letter: w = 8.5; h = 11; break;
                case PaperSize.Legal: w = 8.5; h = 14; break;
                default: w = 210 / 25.4; h = 297 / 25.4; break;
            }
        }

        static string GetPropertyByName(dynamic props, string name)
        {
            foreach (dynamic p in props)
                if ((string)p.Name == name) return Convert.ToString(p.Value);
            return null;
        }

        static object GetPropertyValue(dynamic props, int id)
        {
            foreach (dynamic p in props)
                if ((int)p.PropertyID == id) return (object)p.Value;
            return null;
        }

        static void SetProperty(dynamic props, int id, int value, bool required, bool clamp = false)
        {
            foreach (dynamic p in props)
            {
                if ((int)p.PropertyID != id) continue;
                try
                {
                    int v = value;
                    if (clamp)
                    {
                        try
                        {
                            int max = (int)p.SubTypeMax;
                            if (max > 0 && v > max) v = max;
                        }
                        catch { }
                    }
                    p.Value = v;
                }
                catch (Exception ex)
                {
                    if (required) throw new ScanException(id == DOCUMENT_HANDLING_SELECT
                        ? "This scanner wouldn't switch to the document feeder. Choose Flatbed, or turn on \"Use the scanner's own dialog\"."
                        : "The scanner rejected a setting (" + id + "): " + Friendly(ex), ex);
                }
                return;
            }
            if (required && id == DOCUMENT_HANDLING_SELECT)
                throw new ScanException("This scanner doesn't report a document feeder. Choose Flatbed instead.");
        }

        public static string Friendly(Exception ex)
        {
            var com = ex as COMException;
            if (com == null) return ex.Message;
            switch ((uint)com.ErrorCode)
            {
                case WIA_ERROR_PAPER_JAM: return "Paper jam. Clear the feeder, then rescan this side.";
                case WIA_ERROR_PAPER_EMPTY: return "The feeder is empty.";
                case WIA_ERROR_PAPER_PROBLEM: return "There's a problem with the paper in the feeder.";
                case WIA_ERROR_OFFLINE: return "The scanner is offline. Check it's switched on and connected.";
                case WIA_ERROR_BUSY: return "The scanner is busy. Wait a moment and try again.";
                case WIA_ERROR_WARMING_UP: return "The scanner is warming up. Try again in a few seconds.";
                case WIA_ERROR_DEVICE_COMMUNICATION: return "Windows lost contact with the scanner. Check the cable or network.";
                case WIA_ERROR_COVER_OPEN: return "The scanner cover is open.";
                case WIA_ERROR_LAMP_OFF: return "The scanner lamp is off.";
                case WIA_ERROR_DEVICE_LOCKED: return "The scanner is locked or in use by another program.";
                case WIA_S_NO_DEVICE_AVAILABLE: return "No scanner is available. Check it's switched on.";
                case E_NOTIMPL:
                case E_INVALIDARG: return "The scanner doesn't support one of the chosen settings. Try another resolution or paper size, or turn on \"Use the scanner's own dialog\".";
                case WIA_ERROR_GENERAL: return "The scanner reported a general error. Try again.";
                default: return com.Message + " (0x" + ((uint)com.ErrorCode).ToString("X8") + ")";
            }
        }
    }

    /// <summary>Plain-text log of scanner calls, for troubleshooting: %LOCALAPPDATA%\Scan2Sides\scan.log</summary>
    public static class ScanLog
    {
        static readonly object Gate = new object();
        public static string FilePath
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Scan2Sides", "scan.log"); }
        }
        public static void Write(string line)
        {
            try
            {
                lock (Gate)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                    var fi = new FileInfo(FilePath);
                    if (fi.Exists && fi.Length > 512 * 1024) fi.Delete();
                    File.AppendAllText(FilePath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + line + Environment.NewLine);
                }
            }
            catch { }
        }
    }

    public class PartialScanException : ScanException
    {
        public int PagesScanned;
        public PartialScanException(int pages, string message, Exception inner) : base(message, inner) { PagesScanned = pages; }
    }

    /// <summary>
    /// A pretend feeder holding a stack of numbered sheets. Fronts come out 1..n; after the
    /// "flip", backs come out n..1, exactly like a real single-sided feeder. Launch with --demo.
    /// </summary>
    public class DemoScanSource : IScanSource
    {
        public int SheetCount = 4;
        public int SkipBackOfSheet = 0;   // simulate a double feed on the back pass (1-based), 0 = none
        public bool BlankBackOnLast = true;
        public int DelayMs = 250;

        public List<ScannerInfo> ListDevices()
        {
            return new List<ScannerInfo> { new ScannerInfo { Id = "demo", Name = "Demo feeder (simulated)" } };
        }

        public ApartmentState ApartmentFor(ScanSettings settings) { return ApartmentState.STA; }

        public void Scan(ScanSettings s, Side side, string workDir, Action<string> onPageFile, CancellationToken cancel)
        {
            int n = SheetCount;
            for (int k = 0; k < n; k++)
            {
                cancel.ThrowIfCancellationRequested();
                int sheet = side == Side.Front ? k + 1 : n - k;
                if (side == Side.Back && sheet == SkipBackOfSheet) continue;
                Thread.Sleep(DelayMs);
                string path = Path.Combine(workDir, "raw_" + Guid.NewGuid().ToString("N") + ".png");
                bool blank = side == Side.Back && BlankBackOnLast && sheet == n;
                RenderPage(path, sheet, side, blank, s.Dpi > 150 ? 150 : s.Dpi);
                onPageFile(path);
                if (s.Source == PaperSource.Flatbed) break;
            }
        }

        public static void RenderPage(string path, int sheet, Side side, bool blank, int dpi)
        {
            int w = (int)(8.27 * dpi), h = (int)(11.69 * dpi);
            using (var bmp = new Bitmap(w, h))
            using (var g = Graphics.FromImage(bmp))
            {
                bmp.SetResolution(dpi, dpi);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias;
                g.Clear(Color.FromArgb(252, 252, 250));
                if (!blank)
                {
                    // Machine-readable marker for the automated tests: a grey square whose
                    // level encodes the page number. Sits inside the margin that blank detection ignores.
                    int marker = side == Side.Front ? sheet * 2 - 1 : sheet * 2;
                    using (var mb = new SolidBrush(Color.FromArgb(255 - marker * 20, 255 - marker * 20, 255 - marker * 20)))
                        g.FillRectangle(mb, 8, 8, 40, 40);
                    int pageNo = side == Side.Front ? sheet * 2 - 1 : sheet * 2;
                    float u = dpi / 150f;
                    using (var title = new Font(FontFamily.GenericSansSerif, 34 * u, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (var body = new Font(FontFamily.GenericSansSerif, 13 * u, FontStyle.Regular, GraphicsUnit.Pixel))
                    using (var big = new Font(FontFamily.GenericSansSerif, 260 * u, FontStyle.Bold, GraphicsUnit.Pixel))
                    using (var ink = new SolidBrush(Color.FromArgb(40, 44, 52)))
                    using (var faint = new SolidBrush(Color.FromArgb(150, 155, 165)))
                    using (var rule = new Pen(Color.FromArgb(205, 208, 214), 2 * u))
                    {
                        g.DrawString("Tenancy agreement", title, ink, 90 * u, 90 * u);
                        g.DrawString("Page " + pageNo + "  (sheet " + sheet + ", " + (side == Side.Front ? "front" : "back") + ")", body, faint, 92 * u, 150 * u);
                        for (int i = 0; i < 22; i++)
                        {
                            float y = 230 * u + i * 34 * u;
                            float len = (i % 5 == 4) ? 520 * u : 1000 * u - (i * 37 % 160) * u;
                            g.DrawLine(rule, 92 * u, y, 92 * u + len, y);
                        }
                        var sf = new StringFormat { Alignment = StringAlignment.Center };
                        using (var tint = new SolidBrush(side == Side.Front ? Color.FromArgb(60, 36, 87, 214) : Color.FromArgb(70, 224, 138, 30)))
                            g.DrawString(pageNo.ToString(), big, tint, w / 2f, h - 420 * u, sf);
                    }
                }
                bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            }
        }
    }
}
