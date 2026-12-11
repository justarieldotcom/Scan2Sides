using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Scan2Sides.Core;
using Scan2Sides.Scanning;
using Scan2Sides.UI;

[assembly: System.Reflection.AssemblyTitle("Scan2Sides")]
[assembly: System.Reflection.AssemblyProduct("Scan2Sides")]
[assembly: System.Reflection.AssemblyDescription("Double-sided scanning with a single-sided document feeder")]
[assembly: System.Reflection.AssemblyVersion("1.2.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.2.0.0")]

namespace Scan2Sides
{
    static class Program
    {
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        [STAThread]
        static void Main(string[] args)
        {
            bool demo = args.Any(a => a.Equals("--demo", StringComparison.OrdinalIgnoreCase));
            bool onWindows = Environment.OSVersion.Platform == PlatformID.Win32NT;

            if (onWindows)
            {
                // Crisp text on high-DPI screens. System-aware: the UI scales itself to the main
                // display's DPI (Theme.S); Windows handles monitors with a different scale.
                try { SetProcessDPIAware(); } catch { }
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) =>
                MessageBox.Show("Something went wrong: " + e.Exception.Message, "Scan2Sides", MessageBoxButtons.OK, MessageBoxIcon.Error);

            using (var g = Graphics.FromHwnd(IntPtr.Zero)) Theme.S = Math.Max(1f, g.DpiX / 96f);

            var settings = AppSettings.Load();
            IScanSource source;
            if (demo || !onWindows)
            {
                var d = new DemoScanSource();
                foreach (var a in args)
                {
                    int v;
                    if (a.StartsWith("--demo-sheets=") && int.TryParse(a.Substring(14), out v)) d.SheetCount = v;
                    if (a.StartsWith("--demo-skip=") && int.TryParse(a.Substring(12), out v)) d.SkipBackOfSheet = v;
                }
                source = d;
            }
            else source = new WiaScanSource();
            if (demo || !onWindows) settings.DeviceId = "demo";

            var form = new MainForm(source, settings);
            if (demo) form.Text += "  (demo)";
            Application.Run(form);
        }
    }
}
