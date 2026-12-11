using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Scan2Sides.Core
{
    /// <summary>Remembers choices between sessions in %APPDATA%\Scan2Sides\settings.ini.</summary>
    public class AppSettings
    {
        public string DeviceId;
        public PaperSource Source = PaperSource.Feeder;
        public int Dpi = 300;
        public ColourMode Colour = ColourMode.Colour;
        public PaperSize Paper = PaperSize.A4;
        public bool BacksReversed = true;
        public bool DropBlankPages;
        public bool RotateBacks;
        public bool OpenAfterSave = true;
        public bool UseDriverDialog;
        public int JpegQuality = 85;
        public string SaveFolder;

        static string FilePath
        {
            get
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Scan2Sides");
                return Path.Combine(dir, "settings.ini");
            }
        }

        public static string DefaultSaveFolder
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Scans"); }
        }

        public static AppSettings Load()
        {
            var s = new AppSettings();
            try
            {
                if (!File.Exists(FilePath)) return s;
                var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (var line in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    int eq = line.IndexOf('=');
                    if (eq > 0) d[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
                }
                string v;
                if (d.TryGetValue("DeviceId", out v)) s.DeviceId = v;
                if (d.TryGetValue("Source", out v)) Enum.TryParse(v, out s.Source);
                if (d.TryGetValue("Dpi", out v)) int.TryParse(v, out s.Dpi);
                if (d.TryGetValue("Colour", out v)) Enum.TryParse(v, out s.Colour);
                if (d.TryGetValue("Paper", out v)) Enum.TryParse(v, out s.Paper);
                if (d.TryGetValue("BacksReversed", out v)) bool.TryParse(v, out s.BacksReversed);
                if (d.TryGetValue("DropBlankPages", out v)) bool.TryParse(v, out s.DropBlankPages);
                if (d.TryGetValue("RotateBacks", out v)) bool.TryParse(v, out s.RotateBacks);
                if (d.TryGetValue("OpenAfterSave", out v)) bool.TryParse(v, out s.OpenAfterSave);
                if (d.TryGetValue("UseDriverDialog", out v)) bool.TryParse(v, out s.UseDriverDialog);
                if (d.TryGetValue("JpegQuality", out v)) int.TryParse(v, out s.JpegQuality);
                if (d.TryGetValue("SaveFolder", out v)) s.SaveFolder = v;
                if (s.Dpi < 75 || s.Dpi > 1200) s.Dpi = 300;
                if (s.JpegQuality < 40 || s.JpegQuality > 100) s.JpegQuality = 85;
            }
            catch { }
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                var sb = new StringBuilder();
                sb.AppendLine("DeviceId=" + DeviceId);
                sb.AppendLine("Source=" + Source);
                sb.AppendLine("Dpi=" + Dpi);
                sb.AppendLine("Colour=" + Colour);
                sb.AppendLine("Paper=" + Paper);
                sb.AppendLine("BacksReversed=" + BacksReversed);
                sb.AppendLine("DropBlankPages=" + DropBlankPages);
                sb.AppendLine("RotateBacks=" + RotateBacks);
                sb.AppendLine("OpenAfterSave=" + OpenAfterSave);
                sb.AppendLine("UseDriverDialog=" + UseDriverDialog);
                sb.AppendLine("JpegQuality=" + JpegQuality);
                sb.AppendLine("SaveFolder=" + SaveFolder);
                File.WriteAllText(FilePath, sb.ToString(), Encoding.UTF8);
            }
            catch { }
        }

        public ScanSettings ToScanSettings()
        {
            return new ScanSettings { DeviceId = DeviceId, Source = Source, Dpi = Dpi, Colour = Colour, Paper = Paper, UseDriverDialog = UseDriverDialog };
        }
    }
}
