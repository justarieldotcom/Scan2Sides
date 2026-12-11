using System;
using System.Collections.Generic;

namespace Scan2Sides.Core
{
    public enum Side { Front, Back }

    public enum PaperSource { Feeder, Flatbed }

    public enum ColourMode { Colour, Greyscale, BlackWhite }

    public enum PaperSize { A4, Letter, Legal, Auto }

    /// <summary>One scanned side of a sheet. The full-size image lives on disk as a JPEG.</summary>
    public class ScannedPage
    {
        public string ImagePath;          // JPEG on disk
        public int PixelWidth;
        public int PixelHeight;
        public float Dpi = 300f;
        public int Rotation;              // 0, 90, 180, 270 (clockwise), applied in the PDF
        public bool IsBlank;              // detected at scan time
        public bool Excluded;             // left out by the user; keeps its place so pairing doesn't shift
        public Side Side;
        public int ScanOrder;             // 0-based position in the batch as it came out of the scanner
        public object Thumbnail;          // System.Drawing.Image in the app; kept as object so Core has no UI dependency
        public string DebugLabel;         // used by tests and the demo scanner

        public void RotateClockwise(int degrees)
        {
            Rotation = Normalize(Rotation + degrees);
        }

        public static int Normalize(int degrees) { return ((degrees % 360) + 360) % 360; }

        public ScannedPage WithRotation(int rotation)
        {
            var copy = (ScannedPage)MemberwiseClone();
            copy.Rotation = Normalize(rotation);
            return copy;
        }
    }

    /// <summary>A physical sheet of paper: its front and (optionally) its back.</summary>
    public class Sheet
    {
        public int Number;                // 1-based sheet number in the original stack
        public ScannedPage Front;
        public ScannedPage Back;
    }

    public class ScanSettings
    {
        public string DeviceId;
        public PaperSource Source = PaperSource.Feeder;
        public int Dpi = 300;
        public ColourMode Colour = ColourMode.Colour;
        public PaperSize Paper = PaperSize.A4;
        public bool UseDriverDialog;
        public IntPtr OwnerHandle;        // parent window for the scanner's own dialog
    }

    public class ScannerInfo
    {
        public string Id;
        public string Name;
        public override string ToString() { return Name; }
    }
}
