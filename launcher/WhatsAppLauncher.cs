using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;

namespace WhatsAppLauncher
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string configFile = Path.Combine(baseDir, "browser_path.txt");
            string browserPath = "";

            if (File.Exists(configFile))
            {
                browserPath = File.ReadAllText(configFile).Trim();
            }

            if (string.IsNullOrEmpty(browserPath) || !File.Exists(browserPath))
            {
                string[] candidates = new string[]
                {
                    @"C:\Program Files\Eclipse Community\r3dfox\r3dfox.exe",
                    @"C:\Program Files (x86)\Eclipse Community\r3dfox\r3dfox.exe",
                    @"C:\Program Files\Eclipse Community\r3dfox\r3dfox_esr.exe",
                    @"C:\Program Files (x86)\Eclipse Community\r3dfox\r3dfox_esr.exe",
                    @"C:\Program Files\Mozilla Firefox\firefox.exe",
                    @"C:\Program Files (x86)\Mozilla Firefox\firefox.exe"
                };

                for (int i = 0; i < candidates.Length; i++)
                {
                    if (File.Exists(candidates[i]))
                    {
                        browserPath = candidates[i];
                        break;
                    }
                }
            }

            if (string.IsNullOrEmpty(browserPath) || !File.Exists(browserPath))
            {
                MessageBox.Show(
                    "Could not locate r3dfox.exe.\nPlease re-run WhatsApp-r3dfox-Setup.exe and select your r3dfox folder.",
                    "WhatsApp for r3dfox",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning
                );
                return;
            }

            bool startMinimized = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i].Equals("--minimized", StringComparison.OrdinalIgnoreCase))
                {
                    startMinimized = true;
                }
            }

            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = browserPath;
            psi.Arguments = "https://web.whatsapp.com";
            psi.UseShellExecute = true;
            if (startMinimized)
            {
                psi.WindowStyle = ProcessWindowStyle.Minimized;
            }

            try
            {
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Failed to launch r3dfox:\n" + ex.Message, "WhatsApp for r3dfox", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
