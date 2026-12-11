using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;

namespace Scan2Sides.Core
{
    public static class BlankDetector
    {
        /// <summary>
        /// A page is blank when, ignoring a 6% border (feeder shadows, punch holes), fewer than
        /// 0.25% of pixels are clearly darker than paper. Works on a small greyscale sample.
        /// </summary>
        public static bool IsBlank(byte[] grey, int w, int h)
        {
            if (grey == null || w < 10 || h < 10) return false;
            int mx = (int)(w * 0.06), my = (int)(h * 0.06);
            // Estimate paper brightness from the median-ish of the sample so off-white or
            // recycled paper isn't counted as ink.
            var hist = new int[256];
            int total = 0;
            for (int y = my; y < h - my; y++)
                for (int x = mx; x < w - mx; x++) { hist[grey[y * w + x]]++; total++; }
            if (total == 0) return false;
            int acc = 0, paper = 255;
            for (int v = 255; v >= 0; v--) { acc += hist[v]; if (acc >= total / 2) { paper = v; break; } }
            int threshold = Math.Max(0, paper - 70);
            int dark = 0;
            for (int v = 0; v < threshold; v++) dark += hist[v];
            return dark < total * 0.0025;
        }
    }

    public static class ImageTools
    {
        static readonly ImageCodecInfo JpegCodec =
            ImageCodecInfo.GetImageEncoders().FirstOrDefault(c => c.FormatID == ImageFormat.Jpeg.Guid);

        /// <summary>
        /// Converts the raw file the scanner produced (BMP/PNG/TIFF/JPEG) into a page:
        /// JPEG on disk, thumbnail in memory, blank detection.
        /// </summary>
        public static ScannedPage ProcessScan(string rawFile, string outputJpeg, Side side, int scanOrder, int requestedDpi, int jpegQuality, bool blackWhite = false)
        {
            using (var src = LoadUnlocked(rawFile))
            {
                float dpi = src.HorizontalResolution;
                if (dpi < 50 || dpi > 2400 || Math.Abs(dpi - 96) < 0.5f) dpi = requestedDpi; // 96 usually means "unknown"
                var page = new ScannedPage
                {
                    Side = side,
                    ScanOrder = scanOrder,
                    PixelWidth = src.Width,
                    PixelHeight = src.Height,
                    Dpi = dpi,
                };
                if (blackWhite)
                {
                    // 1-bit storage: sharper text and a much smaller PDF than a JPEG of a B&W page.
                    string path = Path.ChangeExtension(outputJpeg, ".s2sb");
                    int[] hist;
                    byte[] grey = Greyscale(src, out hist);
                    Bitonal.Write(path, src.Width, src.Height, Bitonal.Pack(grey, src.Width, src.Height, Bitonal.Threshold(hist)));
                    page.ImagePath = path;
                }
                else
                {
                    SaveJpeg(src, outputJpeg, jpegQuality);
                    page.ImagePath = outputJpeg;
                }
                page.Thumbnail = MakeThumbnail(src, 360);
                page.IsBlank = DetectBlank(src);
                return page;
            }
        }

        public static Bitmap LoadUnlocked(string path)
        {
            // Copy into memory so the temp file can be deleted and GDI+ doesn't lock it.
            var bytes = File.ReadAllBytes(path);
            using (var ms = new MemoryStream(bytes))
            using (var img = Image.FromStream(ms))
            {
                var bmp = new Bitmap(img.Width, img.Height, PixelFormat.Format24bppRgb);
                bmp.SetResolution(img.HorizontalResolution, img.VerticalResolution);
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.White);
                    g.DrawImage(img, new Rectangle(0, 0, img.Width, img.Height));
                }
                return bmp;
            }
        }

        /// <summary>Loads an image file into memory (all frames kept), without locking the file.</summary>
        public static Image LoadAnyFrames(string path)
        {
            var ms = new MemoryStream(File.ReadAllBytes(path));
            return Image.FromStream(ms); // the stream must stay open for multi-frame images; GC reclaims it
        }

        public static void SaveJpeg(Image img, string path, int quality)
        {
            using (var p = new EncoderParameters(1))
            {
                p.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, (long)quality);
                img.Save(path, JpegCodec, p);
            }
        }

        public static Bitmap MakeThumbnail(Image src, int maxSide)
        {
            double s = Math.Min(1.0, maxSide / (double)Math.Max(src.Width, src.Height));
            int w = Math.Max(1, (int)Math.Round(src.Width * s)), h = Math.Max(1, (int)Math.Round(src.Height * s));
            var bmp = new Bitmap(w, h, PixelFormat.Format24bppRgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.White);
                g.DrawImage(src, new Rectangle(0, 0, w, h));
            }
            return bmp;
        }

        /// <summary>Full-resolution greyscale copy of a 24-bit bitmap, plus its histogram.</summary>
        public static byte[] Greyscale(Bitmap src, out int[] histogram)
        {
            int w = src.Width, h = src.Height;
            var grey = new byte[w * h];
            histogram = new int[256];
            var data = src.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
            try
            {
                var row = new byte[data.Stride];
                for (int y = 0; y < h; y++)
                {
                    System.Runtime.InteropServices.Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, data.Stride);
                    int o = y * w;
                    for (int x = 0, i = 0; x < w; x++, i += 3)
                    {
                        byte v = (byte)((row[i + 2] * 299 + row[i + 1] * 587 + row[i] * 114) / 1000);
                        grey[o + x] = v;
                        histogram[v]++;
                    }
                }
            }
            finally { src.UnlockBits(data); }
            return grey;
        }

        public static bool DetectBlank(Bitmap src)
        {
            using (var small = MakeThumbnail(src, 400))
            {
                int w = small.Width, h = small.Height;
                var grey = new byte[w * h];
                var data = small.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
                try
                {
                    var row = new byte[data.Stride];
                    for (int y = 0; y < h; y++)
                    {
                        System.Runtime.InteropServices.Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, data.Stride);
                        for (int x = 0; x < w; x++)
                        {
                            int b = row[x * 3], g = row[x * 3 + 1], r = row[x * 3 + 2];
                            grey[y * w + x] = (byte)((r * 299 + g * 587 + b * 114) / 1000);
                        }
                    }
                }
                finally { small.UnlockBits(data); }
                return BlankDetector.IsBlank(grey, w, h);
            }
        }

        /// <summary>Thumbnail rotated for display.</summary>
        public static Image RotatedThumb(Image thumb, int rotation)
        {
            if (thumb == null) return null;
            var copy = new Bitmap(thumb);
            switch (rotation)
            {
                case 90: copy.RotateFlip(RotateFlipType.Rotate90FlipNone); break;
                case 180: copy.RotateFlip(RotateFlipType.Rotate180FlipNone); break;
                case 270: copy.RotateFlip(RotateFlipType.Rotate270FlipNone); break;
            }
            return copy;
        }
    }
}
