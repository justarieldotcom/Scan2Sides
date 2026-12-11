using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using Scan2Sides.Core;
using Scan2Sides.Scanning;

namespace Scan2Sides.Tests
{
    static class Program
    {
        static int failures, passes;

        static void Check(bool ok, string name)
        {
            if (ok) { passes++; Console.WriteLine("  PASS  " + name); }
            else { failures++; Console.WriteLine("  FAIL  " + name); }
        }

        static List<ScannedPage> Pages(Side side, params string[] labels)
        {
            return labels.Select((l, i) => new ScannedPage { Side = side, ScanOrder = i, DebugLabel = l }).ToList();
        }

        static string Order(IEnumerable<ScannedPage> pages) { return string.Join(",", pages.Select(p => p.DebugLabel)); }

        static int Main(string[] args)
        {
            Console.WriteLine("Ordering logic");
            {
                var f = Pages(Side.Front, "F1", "F2", "F3", "F4", "F5");
                var b = Pages(Side.Back, "B5", "B4", "B3", "B2", "B1"); // stack flipped: last sheet's back first
                var order = DuplexAssembler.PageOrder(DuplexAssembler.PairSheets(f, b, true), false);
                Check(Order(order) == "F1,B1,F2,B2,F3,B3,F4,B4,F5,B5", "5 sheets, reversed backs -> " + Order(order));
            }
            {
                var f = Pages(Side.Front, "F1", "F2", "F3");
                var b = Pages(Side.Back, "B1", "B2", "B3");
                var order = DuplexAssembler.PageOrder(DuplexAssembler.PairSheets(f, b, false), false);
                Check(Order(order) == "F1,B1,F2,B2,F3,B3", "forward backs (flatbed) -> " + Order(order));
            }
            {
                var f = Pages(Side.Front, "F1");
                var b = Pages(Side.Back, "B1");
                Check(Order(DuplexAssembler.PageOrder(DuplexAssembler.PairSheets(f, b, true), false)) == "F1,B1", "single sheet");
            }
            {
                var f = Pages(Side.Front, "F1", "F2", "F3", "F4");
                var b = Pages(Side.Back, "B4", "B3", "B2"); // back pass stopped before sheet 1
                var sheets = DuplexAssembler.PairSheets(f, b, true);
                var order = DuplexAssembler.PageOrder(sheets, false);
                Check(Order(order) == "F1,F2,B2,F3,B3,F4,B4", "missing back keeps the others paired -> " + Order(order));
                Check(sheets[0].Back == null && sheets.Count == 4, "sheet 1 shown with no back");
            }
            {
                var f = Pages(Side.Front, "F1", "F2");
                var b = Pages(Side.Back, "Bx", "B2", "B1");
                var sheets = DuplexAssembler.PairSheets(f, b, true);
                var order = DuplexAssembler.PageOrder(sheets, false);
                Check(order.Count == 5 && sheets.Count == 3 && sheets[2].Front == null, "extra back is kept as a back-only sheet -> " + Order(order));
            }
            {
                var f = Pages(Side.Front, "F1", "F2", "F3");
                var order = DuplexAssembler.PageOrder(DuplexAssembler.PairSheets(f, new List<ScannedPage>(), true), false);
                Check(Order(order) == "F1,F2,F3", "fronts only (single-sided document)");
            }
            {
                var f = Pages(Side.Front, "F1", "F2", "F3");
                var b = Pages(Side.Back, "B3", "B2", "B1");
                b[0].IsBlank = true; b[2].IsBlank = true;
                var sheets = DuplexAssembler.PairSheets(f, b, true);
                Check(Order(DuplexAssembler.PageOrder(sheets, true)) == "F1,F2,B2,F3", "drop blank pages");
                Check(Order(DuplexAssembler.PageOrder(sheets, false)) == "F1,B1,F2,B2,F3,B3", "keep blank pages when option off");
            }
            {
                var f = Pages(Side.Front, "F1", "F2", "F3");
                var b = Pages(Side.Back, "B3", "B2", "B1");
                b[1].Excluded = true; // user leaves out sheet 2's back
                Check(Order(DuplexAssembler.PageOrder(DuplexAssembler.PairSheets(f, b, true), false)) == "F1,B1,F2,F3,B3", "leaving a page out doesn't shift the pairing");
            }
            Check(DuplexAssembler.DescribeMismatch(5, 5) == null, "no warning when counts match");
            Check(DuplexAssembler.DescribeMismatch(5, 0) == null, "no warning before backs are scanned");
            Check(DuplexAssembler.DescribeMismatch(5, 4) != null && DuplexAssembler.DescribeMismatch(4, 5) != null, "warning on mismatch");

            Console.WriteLine("Blank detection");
            {
                int w = 200, h = 280;
                var paper = Enumerable.Repeat((byte)238, w * h).ToArray();
                Check(BlankDetector.IsBlank(paper, w, h), "off-white empty page is blank");
                var shadow = (byte[])paper.Clone();
                for (int y = 0; y < h; y++) for (int x = 0; x < 6; x++) shadow[y * w + x] = 40; // feeder edge shadow
                Check(BlankDetector.IsBlank(shadow, w, h), "edge shadow ignored");
                var text = (byte[])paper.Clone();
                for (int line = 0; line < 8; line++) for (int x = 40; x < 160; x++) text[(60 + line * 18) * w + x] = 30;
                Check(!BlankDetector.IsBlank(text, w, h), "a few lines of text is not blank");
                var dot = (byte[])paper.Clone();
                for (int y = 140; y < 143; y++) for (int x = 100; x < 103; x++) dot[y * w + x] = 0;
                Check(BlankDetector.IsBlank(dot, w, h), "single speck is still blank");
            }

            Console.WriteLine("PDF writer");
            string tmp = Path.Combine(Path.GetTempPath(), "s2s_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            {
                string jp = Path.Combine(tmp, "c.jpg");
                using (var b = new Bitmap(123, 77)) { using (var g = Graphics.FromImage(b)) g.Clear(Color.Coral); ImageTools.SaveJpeg(b, jp, 80); }
                var info = PdfWriter.ReadJpegInfo(File.ReadAllBytes(jp));
                Check(info != null && info.Width == 123 && info.Height == 77 && info.Components == 3, "reads JPEG size and colour components");
                Check(PdfWriter.ReadJpegInfo(new byte[] { 1, 2, 3, 4 }) == null, "rejects non-JPEG data");
            }

            Console.WriteLine("End-to-end with the simulated feeder");
            {
                var demo = new DemoScanSource { SheetCount = 4, DelayMs = 0, BlankBackOnLast = true };
                using (var session = new DuplexSession(tmp))
                {
                    var settings = new ScanSettings { DeviceId = "demo", Dpi = 100 };
                    foreach (var side in new[] { Side.Front, Side.Back })
                    {
                        demo.Scan(settings, side, session.WorkDir, raw =>
                        {
                            var page = ImageTools.ProcessScan(raw, session.NewPagePath(), side, 0, settings.Dpi, 85);
                            File.Delete(raw);
                            session.Add(page);
                        }, CancellationToken.None);
                    }
                    Check(session.Fronts.Count == 4 && session.Backs.Count == 4, "scanned 4 fronts and 4 backs");
                    Check(session.Backs[0].IsBlank && !session.Backs.Skip(1).Any(p => p.IsBlank) && !session.Fronts.Any(p => p.IsBlank),
                        "blank back of last sheet detected, nothing else flagged");
                    Check(session.Mismatch() == null, "no mismatch warning");

                    string outPdf = args.Length > 0 ? args[0] : Path.Combine(tmp, "out.pdf");
                    session.SavePdf(outPdf);
                    Check(File.Exists(outPdf) && new FileInfo(outPdf).Length > 1000, "PDF written: " + outPdf);

                    session.DropBlankPages = true;
                    string outPdf2 = args.Length > 1 ? args[1] : Path.Combine(tmp, "out_noblank.pdf");
                    session.RotateBacks = true;
                    session.SavePdf(outPdf2);
                    Check(File.Exists(outPdf2), "PDF without blank pages, backs rotated: " + outPdf2);
                }

                var demo2 = new DemoScanSource { SheetCount = 5, DelayMs = 0, BlankBackOnLast = false, SkipBackOfSheet = 3 };
                using (var session = new DuplexSession(tmp))
                {
                    var settings = new ScanSettings { DeviceId = "demo", Dpi = 75 };
                    foreach (var side in new[] { Side.Front, Side.Back })
                        demo2.Scan(settings, side, session.WorkDir, raw => session.Add(ImageTools.ProcessScan(raw, session.NewPagePath(), side, 0, 75, 80)), CancellationToken.None);
                    Check(session.Mismatch() != null, "double-fed back sheet produces a warning: " + session.Mismatch());
                }
            }

            Console.WriteLine("Black & white pages");
            {
                int[] two = new int[256]; two[0] = 900; two[255] = 9100;
                int t2 = Bitonal.Threshold(two);
                Check(t2 >= 60 && t2 <= 200, "pure black/white input keeps an exact split (threshold " + t2 + ")");
                int[] grey = new int[256]; for (int i = 20; i < 60; i++) grey[i] = 50; for (int i = 200; i < 240; i++) grey[i] = 900;
                int tg = Bitonal.Threshold(grey);
                Check(tg > 60 && tg < 200, "grey input splits between ink and paper (threshold " + tg + ")");
                var packed = Bitonal.Pack(new byte[] { 0, 255, 255, 0, 0, 0, 0, 0, 255, 30 }, 10, 1, 128);
                Check(packed.Length == 2 && packed[0] == 0x60 && packed[1] == 0x80, "bit packing: 1 = white, MSB first, rows padded to a byte");
                var raw = new byte[5000]; new Random(1).NextBytes(raw);
                var z = Bitonal.Zlib(raw);
                byte[] back;
                using (var ms = new MemoryStream(z, 2, z.Length - 6))
                using (var d = new System.IO.Compression.DeflateStream(ms, System.IO.Compression.CompressionMode.Decompress))
                using (var outMs = new MemoryStream()) { d.CopyTo(outMs); back = outMs.ToArray(); }
                Check(z[0] == 0x78 && back.SequenceEqual(raw), "zlib stream round-trips");

                using (var session = new DuplexSession(tmp))
                {
                    var demo = new DemoScanSource { SheetCount = 2, DelayMs = 0, BlankBackOnLast = false };
                    var settings = new ScanSettings { DeviceId = "demo", Dpi = 150, Colour = ColourMode.BlackWhite };
                    long jpegBytes = 0;
                    foreach (var side in new[] { Side.Front, Side.Back })
                        demo.Scan(settings, side, session.WorkDir, raw2 =>
                        {
                            var colourCopy = ImageTools.ProcessScan(raw2, session.NewPagePath(), side, 0, 150, 85, false);
                            jpegBytes += new FileInfo(colourCopy.ImagePath).Length;
                            session.Add(ImageTools.ProcessScan(raw2, session.NewPagePath(), side, 0, 150, 85, true));
                        }, CancellationToken.None);
                    Check(session.Fronts.All(p => p.ImagePath.EndsWith(".s2sb")), "B&W pages stored as 1-bit");
                    long bwBytes = session.Fronts.Concat(session.Backs).Sum(p => new FileInfo(p.ImagePath).Length);
                    Check(bwBytes * 3 < jpegBytes, "1-bit pages are much smaller than JPEG (" + bwBytes / 1024 + " KB vs " + jpegBytes / 1024 + " KB)");
                    string bwPdf = args.Length > 2 ? args[2] : Path.Combine(tmp, "bw.pdf");
                    session.RotateBacks = true;
                    session.SavePdf(bwPdf);
                    Check(File.Exists(bwPdf), "B&W PDF written: " + bwPdf);
                }
            }

            Console.WriteLine("Housekeeping");
            {
                string root = Path.Combine(tmp, "stale_root");
                string old = Path.Combine(root, "old"), fresh = Path.Combine(root, "fresh"), current = Path.Combine(root, "current");
                foreach (var d in new[] { old, fresh, current }) { Directory.CreateDirectory(d); File.WriteAllText(Path.Combine(d, "p.jpg"), "x"); }
                var past = DateTime.UtcNow.AddDays(-2);
                foreach (var d in new[] { old, current }) { File.SetLastWriteTimeUtc(Path.Combine(d, "p.jpg"), past); Directory.SetLastWriteTimeUtc(d, past); }
                int removed = DuplexSession.CleanStaleSessions(root, TimeSpan.FromHours(6), current);
                Check(removed == 1 && !Directory.Exists(old) && Directory.Exists(fresh) && Directory.Exists(current),
                      "removes only stale leftovers, keeps recent and current sessions");

                var st = AppSettings.Load(); bool before = st.RotateBacks;
                st.RotateBacks = !before; st.Save();
                Check(AppSettings.Load().RotateBacks == !before, "\"Turn backs upside down\" is remembered");
                st.RotateBacks = before; st.Save();
            }

            Console.WriteLine();
            Console.WriteLine(passes + " passed, " + failures + " failed");
            return failures == 0 ? 0 : 1;
        }
    }
}
