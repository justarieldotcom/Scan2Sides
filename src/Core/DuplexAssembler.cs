using System;
using System.Collections.Generic;

namespace Scan2Sides.Core
{
    /// <summary>
    /// Turns two single-sided batches into an ordered duplex document.
    ///
    /// Fronts come out of the feeder as sheet 1, 2, 3 ... n.
    /// After the whole stack is flipped over, the backs come out as sheet n ... 3, 2, 1.
    /// So back number j in scan order belongs to sheet (n - j). With "reversed" off
    /// (e.g. a flatbed where you place the backs in order yourself) back j belongs to sheet j + 1.
    ///
    /// When the counts differ we anchor the backs to where the flipped stack starts:
    /// reversed backs are matched from the LAST sheet down (a back pass that stopped early is
    /// missing the first sheets' backs), forward backs from the FIRST sheet up.
    /// Extra backs with no front become back-only sheets at the end, so nothing is ever lost.
    /// </summary>
    public static class DuplexAssembler
    {
        public static List<Sheet> PairSheets(IList<ScannedPage> fronts, IList<ScannedPage> backs, bool backsReversed)
        {
            if (fronts == null) fronts = new ScannedPage[0];
            if (backs == null) backs = new ScannedPage[0];

            int n = fronts.Count;
            var sheets = new List<Sheet>(Math.Max(n, backs.Count));
            for (int i = 0; i < n; i++)
                sheets.Add(new Sheet { Number = i + 1, Front = fronts[i] });

            var extras = new List<ScannedPage>();
            for (int j = 0; j < backs.Count; j++)
            {
                int sheetIndex = backsReversed ? (n - 1 - j) : j;
                if (sheetIndex >= 0 && sheetIndex < n)
                    sheets[sheetIndex].Back = backs[j];
                else
                    extras.Add(backs[j]);
            }

            // Extras: for reversed backs they were scanned after sheet 1's back, i.e. they come
            // from below the stack; keep them in physical order (reverse scan order).
            if (backsReversed) extras.Reverse();
            foreach (var extra in extras)
                sheets.Add(new Sheet { Number = sheets.Count + 1, Back = extra });

            return sheets;
        }

        /// <summary>Final page order: front, back, front, back ... skipping missing pages and, optionally, blank ones.</summary>
        public static List<ScannedPage> PageOrder(IList<Sheet> sheets, bool dropBlankPages)
        {
            var pages = new List<ScannedPage>();
            foreach (var s in sheets)
            {
                if (Include(s.Front, dropBlankPages)) pages.Add(s.Front);
                if (Include(s.Back, dropBlankPages)) pages.Add(s.Back);
            }
            return pages;
        }

        static bool Include(ScannedPage p, bool dropBlank)
        {
            return p != null && !p.Excluded && !(dropBlank && p.IsBlank);
        }

        /// <summary>Plain-language description of a count mismatch, or null when the batches line up.</summary>
        public static string DescribeMismatch(int frontCount, int backCount)
        {
            if (frontCount == 0 || backCount == 0 || frontCount == backCount) return null;
            if (backCount < frontCount)
            {
                int d = frontCount - backCount;
                return string.Format(
                    "{0} fronts but {1} backs. {2} back{3} missing: two sheets may have fed together, or the back pass stopped early. Check the pairs below or rescan the backs.",
                    frontCount, backCount, d, d == 1 ? " is" : "s are");
            }
            else
            {
                int d = backCount - frontCount;
                return string.Format(
                    "{0} fronts but {1} backs. {2} extra back{3}: a sheet may have fed together with another during the front pass. Check the pairs below or rescan.",
                    frontCount, backCount, d, d == 1 ? "" : "s");
            }
        }
    }
}
