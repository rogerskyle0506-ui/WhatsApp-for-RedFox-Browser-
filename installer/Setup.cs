using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace WhatsAppTraySetup
{
    class SetupForm : Form
    {
        private TextBox txtBrowserPath;
        private CheckBox chkDesktopShortcut;
        private CheckBox chkStartup;
        private Button btnInstall;
        private Button btnUninstall;
        private Button btnOpenAddon;
        private Label lblStatus;

        private const string HOST_NAME = "whatsapp_tray_host";
        private const string ADDON_ID = "whatsapp-tray@r3dfox.local";
        private const string STARTUP_REG_NAME = "WhatsAppR3dfoxTray";

        private string InstallDir
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "WhatsAppR3dfoxTray"
                );
            }
        }

        public SetupForm()
        {
            this.Text = "WhatsApp Mini Messenger for r3dfox - Setup (v3.0)";
            this.ClientSize = new Size(510, 360);
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.MaximizeBox = false;
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = Color.FromArgb(17, 27, 33);
            this.ForeColor = Color.FromArgb(233, 237, 239);
            this.Font = new Font("Segoe UI", 9.5f);

            try
            {
                this.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch { }

            Panel header = new Panel();
            header.BackColor = Color.FromArgb(24, 34, 41);
            header.SetBounds(0, 0, 510, 68);
            this.Controls.Add(header);

            Label lblTitle = new Label();
            lblTitle.Text = "WhatsApp Mini Messenger for r3dfox (v3.0)";
            lblTitle.Font = new Font("Segoe UI", 13f, FontStyle.Bold);
            lblTitle.ForeColor = Color.FromArgb(37, 211, 102);
            lblTitle.SetBounds(18, 12, 470, 26);
            header.Controls.Add(lblTitle);

            Label lblSub = new Label();
            lblSub.Text = "Tray Chat, Photos & Video Player, Reactions, Online Status & r3dfox Add-on.";
            lblSub.Font = new Font("Segoe UI", 8.8f);
            lblSub.ForeColor = Color.FromArgb(160, 174, 184);
            lblSub.SetBounds(18, 40, 475, 20);
            header.Controls.Add(lblSub);

            Label lblBrowser = new Label();
            lblBrowser.Text = "r3dfox / Firefox Program Location:";
            lblBrowser.SetBounds(18, 84, 350, 20);
            this.Controls.Add(lblBrowser);

            txtBrowserPath = new TextBox();
            txtBrowserPath.SetBounds(18, 108, 386, 25);
            txtBrowserPath.BackColor = Color.FromArgb(32, 44, 51);
            txtBrowserPath.ForeColor = Color.White;
            txtBrowserPath.BorderStyle = BorderStyle.FixedSingle;
            txtBrowserPath.Text = DetectBrowserPath();
            this.Controls.Add(txtBrowserPath);

            Button btnBrowse = new Button();
            btnBrowse.Text = "Browse...";
            btnBrowse.SetBounds(412, 107, 80, 26);
            btnBrowse.FlatStyle = FlatStyle.Flat;
            btnBrowse.BackColor = Color.FromArgb(42, 57, 66);
            btnBrowse.ForeColor = Color.White;
            btnBrowse.FlatAppearance.BorderColor = Color.FromArgb(62, 82, 94);
            btnBrowse.Click += OnBrowseClick;
            this.Controls.Add(btnBrowse);

            chkDesktopShortcut = new CheckBox();
            chkDesktopShortcut.Text = "Create 'WhatsApp for r3dfox' shortcut on Desktop";
            chkDesktopShortcut.Checked = true;
            chkDesktopShortcut.SetBounds(18, 150, 460, 24);
            this.Controls.Add(chkDesktopShortcut);

            chkStartup = new CheckBox();
            chkStartup.Text = "Start WhatsApp in background when Windows 7 boots";
            chkStartup.Checked = false;
            chkStartup.SetBounds(18, 178, 460, 24);
            this.Controls.Add(chkStartup);

            lblStatus = new Label();
            lblStatus.Text = "Ready to install or upgrade to v3.0. No administrator password required.";
            lblStatus.BackColor = Color.FromArgb(24, 34, 41);
            lblStatus.ForeColor = Color.FromArgb(209, 215, 219);
            lblStatus.Padding = new Padding(10, 8, 10, 8);
            lblStatus.SetBounds(18, 216, 474, 64);
            this.Controls.Add(lblStatus);

            btnInstall = new Button();
            btnInstall.Text = "Install / Upgrade";
            btnInstall.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            btnInstall.SetBounds(18, 298, 185, 38);
            btnInstall.FlatStyle = FlatStyle.Flat;
            btnInstall.BackColor = Color.FromArgb(37, 211, 102);
            btnInstall.ForeColor = Color.FromArgb(11, 20, 26);
            btnInstall.FlatAppearance.BorderSize = 0;
            btnInstall.Cursor = Cursors.Hand;
            btnInstall.Click += OnInstallClick;
            this.Controls.Add(btnInstall);

            btnOpenAddon = new Button();
            btnOpenAddon.Text = "Re-Open Add-on";
            btnOpenAddon.SetBounds(213, 298, 138, 38);
            btnOpenAddon.FlatStyle = FlatStyle.Flat;
            btnOpenAddon.BackColor = Color.FromArgb(32, 44, 51);
            btnOpenAddon.ForeColor = Color.White;
            btnOpenAddon.FlatAppearance.BorderColor = Color.FromArgb(52, 70, 80);
            btnOpenAddon.Cursor = Cursors.Hand;
            btnOpenAddon.Enabled = File.Exists(Path.Combine(InstallDir, "whatsapp-r3dfox-addon.xpi"));
            btnOpenAddon.Click += OnOpenAddonClick;
            this.Controls.Add(btnOpenAddon);

            btnUninstall = new Button();
            btnUninstall.Text = "Uninstall";
            btnUninstall.SetBounds(361, 298, 131, 38);
            btnUninstall.FlatStyle = FlatStyle.Flat;
            btnUninstall.BackColor = Color.FromArgb(56, 30, 34);
            btnUninstall.ForeColor = Color.FromArgb(255, 180, 180);
            btnUninstall.FlatAppearance.BorderColor = Color.FromArgb(110, 48, 56);
            btnUninstall.Cursor = Cursors.Hand;
            btnUninstall.Click += OnUninstallClick;
            this.Controls.Add(btnUninstall);
        }

        private string DetectBrowserPath()
        {
            string savedCfg = Path.Combine(InstallDir, "browser_path.txt");
            if (File.Exists(savedCfg))
            {
                string saved = File.ReadAllText(savedCfg).Trim();
                if (File.Exists(saved)) return saved;
            }

            string[] candidates = new string[]
            {
                @"C:\Program Files\Eclipse Community\r3dfox\r3dfox.exe",
                @"C:\Program Files (x86)\Eclipse Community\r3dfox\r3dfox.exe",
                @"C:\Program Files\Eclipse Community\r3dfox\r3dfox_esr.exe",
                @"C:\Program Files (x86)\Eclipse Community\r3dfox\r3dfox_esr.exe",
                @"C:\r3dfox\r3dfox.exe",
                @"C:\Program Files\Mozilla Firefox\firefox.exe",
                @"C:\Program Files (x86)\Mozilla Firefox\firefox.exe"
            };

            for (int i = 0; i < candidates.Length; i++)
            {
                if (File.Exists(candidates[i])) return candidates[i];
            }
            return "";
        }

        private void OnBrowseClick(object sender, EventArgs e)
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Title = "Select r3dfox.exe (or firefox.exe)";
                ofd.Filter = "Browser Executable (*.exe)|*.exe|All Files (*.*)|*.*";
                if (ofd.ShowDialog() == DialogResult.OK)
                {
                    txtBrowserPath.Text = ofd.FileName;
                }
            }
        }

        private void ExtractResourceWithRetry(string resourceName, string destinationPath)
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            Exception lastErr = null;

            for (int attempt = 0; attempt < 4; attempt++)
            {
                try
                {
                    using (Stream s = asm.GetManifestResourceStream(resourceName))
                    {
                        if (s == null)
                            throw new Exception("Embedded resource missing: " + resourceName);

                        using (FileStream fs = new FileStream(destinationPath, FileMode.Create, FileAccess.Write))
                        {
                            byte[] buffer = new byte[8192];
                            int bytesRead;
                            while ((bytesRead = s.Read(buffer, 0, buffer.Length)) > 0)
                            {
                                fs.Write(buffer, 0, bytesRead);
                            }
                        }
                    }
                    return;
                }
                catch (IOException ex)
                {
                    lastErr = ex;
                    StopRunningHelper();
                    Thread.Sleep(350);
                }
            }

            if (lastErr != null) throw lastErr;
        }

        private void CreateShortcut(string shortcutPath, string targetPath, string arguments, string workingDir)
        {
            Type shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) return;
            object shell = Activator.CreateInstance(shellType);
            object shortcut = shellType.InvokeMember(
                "CreateShortcut",
                BindingFlags.InvokeMethod,
                null,
                shell,
                new object[] { shortcutPath }
            );
            Type scType = shortcut.GetType();
            scType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { targetPath });
            scType.InvokeMember("Arguments", BindingFlags.SetProperty, null, shortcut, new object[] { arguments });
            scType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, new object[] { workingDir });
            scType.InvokeMember("IconLocation", BindingFlags.SetProperty, null, shortcut, new object[] { targetPath + ",0" });
            scType.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, new object[] { "Open WhatsApp Mini Messenger for r3dfox" });
            scType.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
        }

        private void StopRunningHelper()
        {
            try
            {
                Process[] procs = Process.GetProcessesByName("WhatsAppTrayHost");
                for (int i = 0; i < procs.Length; i++)
                {
                    try { procs[i].Kill(); procs[i].WaitForExit(1500); } catch { }
                }
            }
            catch { }
        }

        private void OnInstallClick(object sender, EventArgs e)
        {
            string browserPath = txtBrowserPath.Text.Trim();
            if (string.IsNullOrEmpty(browserPath) || !File.Exists(browserPath))
            {
                MessageBox.Show(
                    "Please click 'Browse...' and select your r3dfox.exe (or firefox.exe) file first.",
                    "Browser Not Found",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning
                );
                return;
            }

            try
            {
                StopRunningHelper();

                if (!Directory.Exists(InstallDir))
                    Directory.CreateDirectory(InstallDir);

                string hostExe = Path.Combine(InstallDir, "WhatsAppTrayHost.exe");
                string launcherExe = Path.Combine(InstallDir, "WhatsAppLauncher.exe");
                string addonXpi = Path.Combine(InstallDir, "whatsapp-r3dfox-addon.xpi");
                string manifestPath = Path.Combine(InstallDir, "whatsapp_tray_host.json");
                string browserCfg = Path.Combine(InstallDir, "browser_path.txt");

                ExtractResourceWithRetry("WhatsAppTrayHost.exe", hostExe);
                ExtractResourceWithRetry("WhatsAppLauncher.exe", launcherExe);
                ExtractResourceWithRetry("whatsapp-r3dfox-addon.xpi", addonXpi);

                File.WriteAllText(browserCfg, browserPath);

                string escapedExe = hostExe.Replace("\\", "\\\\");
                string manifestJson =
                    "{\r\n" +
                    "  \"name\": \"" + HOST_NAME + "\",\r\n" +
                    "  \"description\": \"Windows 7 Mini Messenger, Media Viewer, Reactions & Toast Helper for WhatsApp on r3dfox\",\r\n" +
                    "  \"path\": \"" + escapedExe + "\",\r\n" +
                    "  \"type\": \"stdio\",\r\n" +
                    "  \"allowed_extensions\": [\"" + ADDON_ID + "\"]\r\n" +
                    "}\r\n";
                File.WriteAllText(manifestPath, manifestJson);

                string[] regRoots = new string[]
                {
                    @"Software\Mozilla\NativeMessagingHosts\" + HOST_NAME,
                    @"Software\Eclipse Community\NativeMessagingHosts\" + HOST_NAME
                };

                for (int i = 0; i < regRoots.Length; i++)
                {
                    using (RegistryKey key = Registry.CurrentUser.CreateSubKey(regRoots[i]))
                    {
                        if (key != null) key.SetValue("", manifestPath);
                    }
                }

                if (chkDesktopShortcut.Checked)
                {
                    string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                    string lnk = Path.Combine(desktop, "WhatsApp for r3dfox.lnk");
                    CreateShortcut(lnk, launcherExe, "", InstallDir);
                }

                using (RegistryKey runKey = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                {
                    if (runKey != null)
                    {
                        if (chkStartup.Checked)
                        {
                            runKey.SetValue(STARTUP_REG_NAME, "\"" + launcherExe + "\" --minimized");
                        }
                        else if (runKey.GetValue(STARTUP_REG_NAME) != null)
                        {
                            runKey.DeleteValue(STARTUP_REG_NAME, false);
                        }
                    }
                }

                btnOpenAddon.Enabled = true;
                lblStatus.ForeColor = Color.FromArgb(37, 211, 102);
                lblStatus.Text = "v3.0 installed! Opening the updated add-on in r3dfox — click 'Add', then refresh your WhatsApp Web tab.";

                LaunchAddonInBrowser(browserPath, addonXpi);
            }
            catch (Exception ex)
            {
                lblStatus.ForeColor = Color.FromArgb(255, 130, 130);
                lblStatus.Text = "Install error: " + ex.Message;
                MessageBox.Show("Installation failed:\n" + ex.Message, "Setup Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void LaunchAddonInBrowser(string browserPath, string addonXpi)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = browserPath;
                psi.Arguments = "\"" + addonXpi + "\"";
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Helper is installed, but could not auto-open r3dfox.\n\n" +
                    "Drag this file into your r3dfox window to update the add-on:\n" + addonXpi + "\n\n" + ex.Message,
                    "Manual Add-on Step",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information
                );
            }
        }

        private void OnOpenAddonClick(object sender, EventArgs e)
        {
            string browserPath = txtBrowserPath.Text.Trim();
            string addonXpi = Path.Combine(InstallDir, "whatsapp-r3dfox-addon.xpi");
            if (File.Exists(browserPath) && File.Exists(addonXpi))
            {
                LaunchAddonInBrowser(browserPath, addonXpi);
            }
        }

        private void OnUninstallClick(object sender, EventArgs e)
        {
            DialogResult res = MessageBox.Show(
                "Remove the WhatsApp Mini Messenger helper, startup entry, and desktop shortcut?\n\n" +
                "(You can also remove the add-on from r3dfox under Menu -> Add-ons and themes.)",
                "Uninstall WhatsApp Tray",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question
            );
            if (res != DialogResult.Yes) return;

            try
            {
                StopRunningHelper();

                string[] regRoots = new string[]
                {
                    @"Software\Mozilla\NativeMessagingHosts\" + HOST_NAME,
                    @"Software\Eclipse Community\NativeMessagingHosts\" + HOST_NAME
                };

                for (int i = 0; i < regRoots.Length; i++)
                {
                    try { Registry.CurrentUser.DeleteSubKeyTree(regRoots[i], false); } catch { }
                }

                try
                {
                    using (RegistryKey runKey = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true))
                    {
                        if (runKey != null && runKey.GetValue(STARTUP_REG_NAME) != null)
                            runKey.DeleteValue(STARTUP_REG_NAME, false);
                    }
                }
                catch { }

                try
                {
                    string lnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "WhatsApp for r3dfox.lnk");
                    if (File.Exists(lnk)) File.Delete(lnk);
                }
                catch { }

                try
                {
                    if (Directory.Exists(InstallDir))
                        Directory.Delete(InstallDir, true);
                }
                catch { }

                btnOpenAddon.Enabled = false;
                lblStatus.ForeColor = Color.FromArgb(251, 191, 36);
                lblStatus.Text = "Uninstalled cleanly. You can close this window.";
            }
            catch (Exception ex)
            {
                MessageBox.Show("Uninstall error:\n" + ex.Message, "Uninstall Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    static class Program
    {
        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new SetupForm());
        }
    }
}