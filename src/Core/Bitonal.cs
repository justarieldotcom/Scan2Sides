using System;
using System.IO;
using System.IO.Compression;

namespace Scan2Sides.Core
{
    /// <summary>
    /// 1-bit black-and-white page storage. Pages scanned in B&amp;W are kept as packed bits,
    /// zlib-compressed, and embedded in the PDF as-is (/BitsPerComponent 1 /FlateDecode).
    /// A text page comes out several times smaller than the same page as a JPEG, and edges stay sharp.
    ///
    /// File layout: "S2SB", width (int32 LE), height (int32 LE), zlib stream of rows.
    /// Each row is ceil(width/8) bytes, most significant bit first, 1 = white, 0 = black
    /// (the PDF DeviceGray convention).
    /// </summary>
    public static class Bitonal
    {
        public const int HeaderSize = 12;
        static readonly byte[] Magic = { (byte)'S', (byte)'2', (byte)'S', (byte)'B' };

        public static bool IsBitonal(byte[] data)
        {
            return data != null && data.Length >= HeaderSize && data[0] == Magic[0] && data[1] == Magic[1] && data[2] == Magic[2] && data[3] == Magic[3];
        }

        public static void ReadHeader(byte[] data, out int width, out int height)
        {
            width = BitConverter.ToInt32(data, 4);
            height = BitConverter.ToInt32(data, 8);
        }

        /// <summary>Packs greyscale pixels into rows of bits: values above the threshold become white.</summary>
        public static byte[] Pack(byte[] grey, int width, int height, int threshold)
        {
            int stride = (width + 7) / 8;
            var rows = new byte[stride * height];
            for (int y = 0; y < height; y++)
            {
                int src = y * width, dst = y * stride;
                for (int x = 0; x < width; x++)
                    if (grey[src + x] > threshold) rows[dst + (x >> 3)] |= (byte)(0x80 >> (x & 7));
            }
            return rows;
        }

        /// <summary>
        /// Otsu's threshold, clamped to a sensible band. A scanner that already sent pure black and
        /// white gives a two-value histogram and lands inside the band, which keeps it exact; a
        /// driver that ignored B&amp;W mode and sent grey still gets a clean split between ink and paper.
        /// </summary>
        public static int Threshold(int[] histogram)
        {
            long total = 0, sumAll = 0;
            for (int i = 0; i < 256; i++) { total += histogram[i]; sumAll += (long)i * histogram[i]; }
            if (total == 0) return 128;
            long wB = 0, sumB = 0;
            double best = -1; int first = 128, last = 128;
            for (int i = 0; i < 256; i++)
            {
                wB += histogram[i];
                sumB += (long)i * histogram[i];
                if (wB == 0) continue;
                long wF = total - wB;
                if (wF == 0) break;
                double mB = sumB / (double)wB, mF = (sumAll - sumB) / (double)wF;
                double between = (double)wB * wF * (mB - mF) * (mB - mF);
                if (between > best * (1 + 1e-9)) { best = between; first = last = i; }
                else if (between >= best * (1 - 1e-9)) last = i;
            }
            // When a whole range of thresholds separates ink from paper equally well (an empty gap
            // in the histogram), take its middle rather than the edge, so faint strokes survive.
            int t = (first + last) / 2;
            return Math.Max(60, Math.Min(200, t));
        }

        public static void Write(string path, int width, int height, byte[] packedRows)
        {
            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write))
            {
                fs.Write(Magic, 0, 4);
                fs.Write(BitConverter.GetBytes(width), 0, 4);
                fs.Write(BitConverter.GetBytes(height), 0, 4);
                var z = Zlib(packedRows);
                fs.Write(z, 0, z.Length);
            }
        }

        /// <summary>zlib (RFC 1950) wrapper around Deflate, which is what PDF's FlateDecode expects.</summary>
        public static byte[] Zlib(byte[] raw)
        {
            using (var ms = new MemoryStream())
            {
                ms.WriteByte(0x78); ms.WriteByte(0x9C);
                using (var d = new DeflateStream(ms, CompressionMode.Compress, true)) d.Write(raw, 0, raw.Length);
                uint a = 1, b = 0;
                foreach (byte x in raw) { a = (a + x) % 65521; b = (b + a) % 65521; }
                uint adler = (b << 16) | a;
                ms.WriteByte((byte)(adler >> 24)); ms.WriteByte((byte)(adler >> 16)); ms.WriteByte((byte)(adler >> 8)); ms.WriteByte((byte)adler);
                return ms.ToArray();
            }
        }
    }
}
