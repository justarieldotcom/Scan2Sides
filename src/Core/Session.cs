using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Scan2Sides.Core
{
    public enum Step { ScanFronts, ScanBacks, Save }

    /// <summary>The document being built: front batch, back batch and the options that pair them.</summary>
    public class DuplexSession : IDisposable
    {
        public readonly List<ScannedPage> Fronts = new List<ScannedPage>();
        public readonly List<ScannedPage> Backs = new List<ScannedPage>();
        public bool BacksReversed = true;
        public bool DropBlankPages;
        public bool RotateBacks;          // turn every back 180° (stack flipped top-to-bottom)
        public bool Saved;
        public readonly string WorkDir;

        public DuplexSession(string workRoot)
        {
            WorkDir = Path.Combine(workRoot, DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + "_" + Guid.NewGuid().ToString("N").Substring(0, 6));
            Directory.CreateDirectory(WorkDir);
        }

        /// <summary>
        /// Deletes session folders left behind by a crash or a restart mid-scan. Only folders untouched
        /// for 6 hours are removed, so a second copy of the app that is still scanning keeps its pages.
        /// </summary>
        public static int CleanStaleSessions(string workRoot, TimeSpan maxAge, string keep)
        {
            int removed = 0;
            try
            {
                if (!Directory.Exists(workRoot)) return 0;
                foreach (var dir in Directory.GetDirectories(workRoot))
                {
                    if (keep != null && string.Equals(Path.GetFullPath(dir), Path.GetFullPath(keep), StringComparison.OrdinalIgnoreCase)) continue;
                    try
                    {
                        var info = new DirectoryInfo(dir);
                        DateTime newest = info.LastWriteTimeUtc;
                        foreach (var f in info.GetFiles("*", SearchOption.AllDirectories))
                            if (f.LastWriteTimeUtc > newest) newest = f.LastWriteTimeUtc;
                        if (DateTime.UtcNow - newest < maxAge) continue;
                        info.Delete(true);
                        removed++;
                    }
                    catch { } // in use or locked: try again next launch
                }
            }
            catch { }
            return removed;
        }

        public List<ScannedPage> ListFor(Side side) { return side == Side.Front ? Fronts : Backs; }

        public void Add(ScannedPage page)
        {
            var list = ListFor(page.Side);
            page.ScanOrder = list.Count;
            list.Add(page);
            Saved = false;
        }

        public void Clear(Side side)
        {
            foreach (var p in ListFor(side)) DisposePage(p);
            ListFor(side).Clear();
            Saved = false;
        }

        public void Remove(ScannedPage page)
        {
            if (ListFor(page.Side).Remove(page)) { DisposePage(page); Saved = false; }
        }

        /// <summary>Rotation as it will appear in the PDF: the page's own rotation plus the "rotate backs" option.</summary>
        public int EffectiveRotation(ScannedPage p)
        {
            return ScannedPage.Normalize(p.Rotation + (p.Side == Side.Back && RotateBacks ? 180 : 0));
        }

        public List<Sheet> Sheets() { return DuplexAssembler.PairSheets(Fronts, Backs, BacksReversed); }

        public List<ScannedPage> PageOrder() { return DuplexAssembler.PageOrder(Sheets(), DropBlankPages); }

        public string Mismatch() { return DuplexAssembler.DescribeMismatch(Fronts.Count, Backs.Count); }

        public bool IsEmpty { get { return Fronts.Count == 0 && Backs.Count == 0; } }

        public bool HasUnsavedWork { get { return !IsEmpty && !Saved; } }

        public Step CurrentStep
        {
            get
            {
                if (Fronts.Count == 0) return Step.ScanFronts;
                if (Backs.Count == 0) return Step.ScanBacks;
                return Step.Save;
            }
        }

        public string NewPagePath() { return Path.Combine(WorkDir, "page_" + Guid.NewGuid().ToString("N") + ".jpg"); }

        public void SavePdf(string path)
        {
            var pages = PageOrder().Select(p => p.WithRotation(EffectiveRotation(p))).ToList();
            PdfWriter.Write(path, pages, Path.GetFileNameWithoutExtension(path));
            Saved = true;
        }

        static void DisposePage(ScannedPage p)
        {
            var d = p.Thumbnail as IDisposable;
            if (d != null) d.Dispose();
            try { if (p.ImagePath != null && File.Exists(p.ImagePath)) File.Delete(p.ImagePath); } catch { }
        }

        public void Dispose()
        {
            foreach (var p in Fronts.Concat(Backs)) { var d = p.Thumbnail as IDisposable; if (d != null) d.Dispose(); }
            try { if (Directory.Exists(WorkDir)) Directory.Delete(WorkDir, true); } catch { }
        }
    }
}
