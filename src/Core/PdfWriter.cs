using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Scan2Sides.Core
{
    /// <summary>
    /// Minimal, dependency-free PDF writer: one JPEG image per page, embedded as-is (DCTDecode,
    /// no re-compression). Page size comes from pixel size and scan resolution; rotation is
    /// stored as the page's /Rotate so it is lossless.
    /// </summary>
    public static class PdfWriter
    {
        public class JpegInfo
        {
            public int Width, Height, Components;
            public bool Adobe; // Adobe APP14 marker (affects CMYK inversion)
        }

        public static void Write(string path, IList<ScannedPage> pages, string title)
        {
            string tmp = path + ".partial";
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write))
                Write(fs, pages, title);
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }

        public static void Write(Stream output, IList<ScannedPage> pages, string title)
        {
            if (pages == null || pages.Count == 0) throw new ArgumentException("There are no pages to save.");

            var w = new PdfStream(output);
            var offsets = new List<long>();
            // Object numbers: 1 catalog, 2 pages, 3 info, then per page: page, content, image.
            int firstPageObj = 4;
            var kids = new StringBuilder();
            for (int i = 0; i < pages.Count; i++) kids.Append(firstPageObj + i * 3).Append(" 0 R ");

            w.Raw("%PDF-1.4\n%âãÏÓ\n");

            offsets.Add(w.Position);
            w.Raw("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");

            offsets.Add(w.Position);
            w.Raw("2 0 obj\n<< /Type /Pages /Kids [ " + kids + "] /Count " + pages.Count + " >>\nendobj\n");

            offsets.Add(w.Position);
            w.Raw("3 0 obj\n<< /Producer (Scan2Sides) /Title " + PdfString(title ?? "Scan") +
                  " /CreationDate " + PdfString(PdfDate(DateTime.Now)) + " >>\nendobj\n");

            for (int i = 0; i < pages.Count; i++)
            {
                var p = pages[i];
                byte[] jpeg = File.ReadAllBytes(p.ImagePath);
                bool bitonal = Bitonal.IsBitonal(jpeg);
                JpegInfo info;
                if (bitonal)
                {
                    info = new JpegInfo { Components = 1 };
                    Bitonal.ReadHeader(jpeg, out info.Width, out info.Height);
                }
                else
                {
                    info = ReadJpegInfo(jpeg);
                    if (info == null) throw new InvalidDataException("Page " + (i + 1) + " is not a readable image.");
                }

                float dpi = p.Dpi > 1 ? p.Dpi : 300f;
                double wPt = info.Width * 72.0 / dpi;
                double hPt = info.Height * 72.0 / dpi;
                int pageObj = firstPageObj + i * 3, contentObj = pageObj + 1, imageObj = pageObj + 2;

                offsets.Add(w.Position);
                w.Raw(pageObj + " 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 " + Num(wPt) + " " + Num(hPt) + "]" +
                      (p.Rotation != 0 ? " /Rotate " + p.Rotation : "") +
                      " /Resources << /XObject << /Im0 " + imageObj + " 0 R >> /ProcSet [/PDF /ImageB /ImageC] >>" +
                      " /Contents " + contentObj + " 0 R >>\nendobj\n");

                string content = "q " + Num(wPt) + " 0 0 " + Num(hPt) + " 0 0 cm /Im0 Do Q\n";
                offsets.Add(w.Position);
                w.Raw(contentObj + " 0 obj\n<< /Length " + Encoding.ASCII.GetByteCount(content) + " >>\nstream\n" + content + "endstream\nendobj\n");

                offsets.Add(w.Position);
                if (bitonal)
                {
                    int len = jpeg.Length - Bitonal.HeaderSize;
                    w.Raw(imageObj + " 0 obj\n<< /Type /XObject /Subtype /Image /Width " + info.Width + " /Height " + info.Height +
                          " /ColorSpace /DeviceGray /BitsPerComponent 1 /Filter /FlateDecode /Length " + len + " >>\nstream\n");
                    w.Bytes(jpeg, Bitonal.HeaderSize, len);
                }
                else
                {
                    string cs = info.Components == 1 ? "/DeviceGray" : info.Components == 4 ? "/DeviceCMYK" : "/DeviceRGB";
                    string decode = (info.Components == 4 && info.Adobe) ? " /Decode [1 0 1 0 1 0 1 0]" : "";
                    w.Raw(imageObj + " 0 obj\n<< /Type /XObject /Subtype /Image /Width " + info.Width + " /Height " + info.Height +
                          " /ColorSpace " + cs + " /BitsPerComponent 8 /Filter /DCTDecode" + decode + " /Length " + jpeg.Length + " >>\nstream\n");
                    w.Bytes(jpeg);
                }
                w.Raw("\nendstream\nendobj\n");
            }

            long xref = w.Position;
            var sb = new StringBuilder();
            sb.Append("xref\n0 ").Append(offsets.Count + 1).Append("\n0000000000 65535 f \n");
            foreach (var o in offsets) sb.Append(o.ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
            sb.Append("trailer\n<< /Size ").Append(offsets.Count + 1).Append(" /Root 1 0 R /Info 3 0 R >>\nstartxref\n")
              .Append(xref.ToString(CultureInfo.InvariantCulture)).Append("\n%%EOF\n");
            w.Raw(sb.ToString());
            output.Flush();
        }

        /// <summary>Reads width, height and component count from a baseline or progressive JPEG.</summary>
        public static JpegInfo ReadJpegInfo(byte[] d)
        {
            if (d == null || d.Length < 4 || d[0] != 0xFF || d[1] != 0xD8) return null;
            var info = new JpegInfo();
            int i = 2;
            while (i + 4 <= d.Length)
            {
                if (d[i] != 0xFF) { i++; continue; }
                byte marker = d[i + 1];
                if (marker == 0xFF) { i++; continue; }
                if (marker == 0xD8 || marker == 0x01 || (marker >= 0xD0 && marker <= 0xD7)) { i += 2; continue; }
                if (marker == 0xD9 || marker == 0xDA) break;
                int len = (d[i + 2] << 8) | d[i + 3];
                if (len < 2 || i + 2 + len > d.Length) return null;
                if (marker == 0xEE && len >= 7 && d[i + 4] == 'A' && d[i + 5] == 'd' && d[i + 6] == 'o' && d[i + 7] == 'b' && d[i + 8] == 'e')
                    info.Adobe = true;
                bool isSof = marker >= 0xC0 && marker <= 0xCF && marker != 0xC4 && marker != 0xC8 && marker != 0xCC;
                if (isSof && len >= 8)
                {
                    info.Height = (d[i + 5] << 8) | d[i + 6];
                    info.Width = (d[i + 7] << 8) | d[i + 8];
                    info.Components = d[i + 9];
                    return info.Width > 0 && info.Height > 0 ? info : null;
                }
                i += 2 + len;
            }
            return null;
        }

        static string Num(double v) { return v.ToString("0.###", CultureInfo.InvariantCulture); }

        static string PdfDate(DateTime t) { return "D:" + t.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture); }

        static string PdfString(string s)
        {
            var sb = new StringBuilder("(");
            foreach (char c in s)
            {
                if (c == '(' || c == ')' || c == '\\') sb.Append('\\').Append(c);
                else if (c >= 32 && c < 127) sb.Append(c);
                else sb.Append('?');
            }
            return sb.Append(')').ToString();
        }

        class PdfStream
        {
            readonly Stream _s;
            public PdfStream(Stream s) { _s = s; _pos = 0; }
            long _pos;
            public long Position { get { return _pos; } }
            public void Raw(string text)
            {
                // Latin-1 so the binary-comment bytes in the header survive.
                var b = Encoding.GetEncoding(28591).GetBytes(text);
                _s.Write(b, 0, b.Length); _pos += b.Length;
            }
            public void Bytes(byte[] b) { _s.Write(b, 0, b.Length); _pos += b.Length; }
            public void Bytes(byte[] b, int offset, int count) { _s.Write(b, offset, count); _pos += count; }
        }
    }
}
