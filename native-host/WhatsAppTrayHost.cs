using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace WhatsAppTrayHost
{
    static class NativeMethods
    {
        public const int SW_HIDE = 0;
        public const int SW_SHOWNOACTIVATE = 4;
        public const int SW_SHOW = 5;
        public const int SW_RESTORE = 9;

        public const int WS_EX_TOPMOST = 0x00000008;
        public const int WS_EX_TOOLWINDOW = 0x00000080;
        public const int WS_EX_NOACTIVATE = 0x08000000;

        public const int STD_INPUT_HANDLE = -10;
        public const uint FILE_TYPE_PIPE = 0x0003;
        public const uint TH32CS_SNAPPROCESS = 0x00000002;

        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        public static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool DestroyIcon(IntPtr handle);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr GetStdHandle(int nStdHandle);

        [DllImport("kernel32.dll")]
        public static extern uint GetFileType(IntPtr hFile);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern IntPtr CreateToolhelp32Snapshot(uint dwFlags, uint th32ProcessID);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        public static extern bool Process32First(IntPtr hSnapshot, ref PROCESSENTRY32 lppe);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        public static extern bool Process32Next(IntPtr hSnapshot, ref PROCESSENTRY32 lppe);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CloseHandle(IntPtr hObject);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        public struct PROCESSENTRY32
        {
            public uint dwSize;
            public uint cntUsage;
            public uint th32ProcessID;
            public IntPtr th32DefaultHeapID;
            public uint th32ModuleID;
            public uint cntThreads;
            public uint th32ParentProcessID;
            public int pcPriClassBase;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szExeFile;
        }
    }

    class ToastForm : Form
    {
        private System.Windows.Forms.Timer autoCloseTimer;
        private Action onToastClicked;
        private Action<ToastForm> onToastClosed;
        private bool isHovered = false;

        public ToastForm(string title, string body, Action onClickCallback, Action<ToastForm> onCloseCallback)
        {
            this.onToastClicked = onClickCallback;
            this.onToastClosed = onCloseCallback;

            this.FormBorderStyle = FormBorderStyle.None;
            this.ShowInTaskbar = false;
            this.TopMost = true;
            this.StartPosition = FormStartPosition.Manual;
            this.Width = 340;
            this.Height = 96;
            this.BackColor = Color.FromArgb(17, 27, 33);
            this.Cursor = Cursors.Hand;

            // Green accent bar on left
            Panel accent = new Panel();
            accent.BackColor = Color.FromArgb(37, 211, 102);
            accent.Dock = DockStyle.Left;
            accent.Width = 6;
            this.Controls.Add(accent);

            // Border panel for clean edges on Windows 7
            this.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Color.FromArgb(42, 57, 66), 1))
                {
                    e.Graphics.DrawRectangle(p, 0, 0, this.Width - 1, this.Height - 1);
                }
            };

            // Close 'X' button
            Label lblClose = new Label();
            lblClose.Text = "X";
            lblClose.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            lblClose.ForeColor = Color.FromArgb(134, 150, 160);
            lblClose.BackColor = Color.Transparent;
            lblClose.TextAlign = ContentAlignment.MiddleCenter;
            lblClose.SetBounds(this.Width - 26, 6, 20, 20);
            lblClose.Cursor = Cursors.Hand;
            lblClose.Click += delegate(object s, EventArgs e)
            {
                CloseToast();
            };
            lblClose.MouseEnter += delegate(object s, EventArgs e)
            {
                lblClose.ForeColor = Color.White;
            };
            lblClose.MouseLeave += delegate(object s, EventArgs e)
            {
                lblClose.ForeColor = Color.FromArgb(134, 150, 160);
            };
            this.Controls.Add(lblClose);

            // Header app label
            Label lblApp = new Label();
            lblApp.Text = "WHATSAPP MESSAGE";
            lblApp.Font = new Font("Segoe UI", 7.5f, FontStyle.Bold);
            lblApp.ForeColor = Color.FromArgb(37, 211, 102);
            lblApp.BackColor = Color.Transparent;
            lblApp.SetBounds(16, 8, this.Width - 48, 16);
            this.Controls.Add(lblApp);

            // Sender title
            string safeTitle = string.IsNullOrEmpty(title) ? "WhatsApp" : title.Trim();
            if (safeTitle.Length > 45) safeTitle = safeTitle.Substring(0, 42) + "...";

            Label lblTitle = new Label();
            lblTitle.Text = safeTitle;
            lblTitle.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            lblTitle.ForeColor = Color.White;
            lblTitle.BackColor = Color.Transparent;
            lblTitle.AutoEllipsis = true;
            lblTitle.SetBounds(16, 25, this.Width - 46, 22);
            this.Controls.Add(lblTitle);

            // Message body preview
            string safeBody = string.IsNullOrEmpty(body) ? "New message received" : body.Replace("\r\n", " ").Replace("\n", " ").Trim();
            if (safeBody.Length > 140) safeBody = safeBody.Substring(0, 137) + "...";

            Label lblBody = new Label();
            lblBody.Text = safeBody;
            lblBody.Font = new Font("Segoe UI", 9f, FontStyle.Regular);
            lblBody.ForeColor = Color.FromArgb(209, 215, 219);
            lblBody.BackColor = Color.Transparent;
            lblBody.SetBounds(16, 48, this.Width - 28, 40);
            this.Controls.Add(lblBody);

            // Wire click & hover across all content controls
            EventHandler clickHandler = delegate(object s, EventArgs e)
            {
                if (this.onToastClicked != null)
                {
                    this.onToastClicked();
                }
                CloseToast();
            };

            EventHandler enterHandler = delegate(object s, EventArgs e) { this.isHovered = true; };
            EventHandler leaveHandler = delegate(object s, EventArgs e) { this.isHovered = false; };

            Control[] clickable = new Control[] { this, accent, lblApp, lblTitle, lblBody };
            for (int i = 0; i < clickable.Length; i++)
            {
                clickable[i].Click += clickHandler;
                clickable[i].MouseEnter += enterHandler;
                clickable[i].MouseLeave += leaveHandler;
            }

            // Auto-close after 7 seconds (pauses while hovering)
            int elapsed = 0;
            autoCloseTimer = new System.Windows.Forms.Timer();
            autoCloseTimer.Interval = 500;
            autoCloseTimer.Tick += delegate(object s, EventArgs e)
            {
                if (!this.isHovered)
                {
                    elapsed += 500;
                    if (elapsed >= 7000)
                    {
                        CloseToast();
                    }
                }
            };
            autoCloseTimer.Start();
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= NativeMethods.WS_EX_TOPMOST | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE;
                return cp;
            }
        }

        public void ShowNoFocus()
        {
            NativeMethods.ShowWindow(this.Handle, NativeMethods.SW_SHOWNOACTIVATE);
        }

        public void CloseToast()
        {
            if (autoCloseTimer != null)
            {
                autoCloseTimer.Stop();
                autoCloseTimer.Dispose();
                autoCloseTimer = null;
            }
            if (!this.IsDisposed)
            {
                this.Close();
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            if (this.onToastClosed != null)
            {
                this.onToastClosed(this);
            }
        }
    }

    class TrayHostContext : ApplicationContext
    {
        private Control uiInvoker;
        private NotifyIcon trayIcon;
        private System.Windows.Forms.Timer watchTimer;
        private Thread stdinThread;

        private readonly object stdoutLock = new object();
        private Stream stdoutStream;
        private JavaScriptSerializer serializer = new JavaScriptSerializer();

        private uint browserPid = 0;
        private List<IntPtr> hiddenWindows = new List<IntPtr>();
        private List<ToastForm> activeToasts = new List<ToastForm>();
        private bool isHidden = false;
        private bool soundEnabled = true;
        private bool autoMinimizeToTray = true;
        private bool shuttingDown = false;

        public TrayHostContext()
        {
            // Invisible control purely to marshal calls onto the WinForms STA UI thread
            uiInvoker = new Control();
            IntPtr handle = uiInvoker.Handle; // force handle creation

            browserPid = FindBrowserParentPid();
            stdoutStream = Console.OpenStandardOutput();

            // System tray menu
            ContextMenu menu = new ContextMenu();
            menu.MenuItems.Add("Show / Open WhatsApp", delegate(object s, EventArgs e) { ShowBrowserAndFocusWhatsApp(); });
            menu.MenuItems.Add("Hide r3dfox to Tray", delegate(object s, EventArgs e) { HideBrowserWindows(); });
            menu.MenuItems.Add("-");
            menu.MenuItems.Add("Test Toast Notification", delegate(object s, EventArgs e) { ShowToast("WhatsApp Tray", "Test notification from the Windows 7 system tray.", soundEnabled); });

            trayIcon = new NotifyIcon();
            trayIcon.Icon = CreateTrayIcon();
            trayIcon.Text = "WhatsApp Tray (r3dfox)";
            trayIcon.ContextMenu = menu;
            trayIcon.Visible = true;
            trayIcon.MouseClick += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left)
                {
                    if (isHidden)
                    {
                        ShowBrowserAndFocusWhatsApp();
                    }
                    else
                    {
                        HideBrowserWindows();
                    }
                }
            };

            // Watch for user clicking Minimize on r3dfox
            watchTimer = new System.Windows.Forms.Timer();
            watchTimer.Interval = 350;
            watchTimer.Tick += OnWatchTick;
            watchTimer.Start();

            // Background thread reading Firefox Native Messaging stdin stream
            stdinThread = new Thread(ReadStdinLoop);
            stdinThread.IsBackground = true;
            stdinThread.Start();
        }

        private Icon CreateTrayIcon()
        {
            try
            {
                Icon exeIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (exeIcon != null) return exeIcon;
            }
            catch { }

            using (Bitmap bmp = new Bitmap(16, 16))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (SolidBrush green = new SolidBrush(Color.FromArgb(37, 211, 102)))
                    g.FillEllipse(green, 1, 1, 14, 14);
                using (Font f = new Font("Arial", 7.5f, FontStyle.Bold))
                using (SolidBrush white = new SolidBrush(Color.White))
                    g.DrawString("W", f, white, 1.5f, 2.5f);
                IntPtr hIcon = bmp.GetHicon();
                Icon clone = (Icon)Icon.FromHandle(hIcon).Clone();
                NativeMethods.DestroyIcon(hIcon);
                return clone;
            }
        }

        private uint FindBrowserParentPid()
        {
            Dictionary<uint, uint> parentMap = new Dictionary<uint, uint>();
            Dictionary<uint, string> nameMap = new Dictionary<uint, string>();

            IntPtr snap = NativeMethods.CreateToolhelp32Snapshot(NativeMethods.TH32CS_SNAPPROCESS, 0);
            if (snap != IntPtr.Zero && snap.ToInt64() != -1)
            {
                try
                {
                    NativeMethods.PROCESSENTRY32 pe = new NativeMethods.PROCESSENTRY32();
                    pe.dwSize = (uint)Marshal.SizeOf(typeof(NativeMethods.PROCESSENTRY32));
                    if (NativeMethods.Process32First(snap, ref pe))
                    {
                        do
                        {
                            parentMap[pe.th32ProcessID] = pe.th32ParentProcessID;
                            nameMap[pe.th32ProcessID] = (pe.szExeFile ?? "").ToLowerInvariant();
                        }
                        while (NativeMethods.Process32Next(snap, ref pe));
                    }
                }
                finally
                {
                    NativeMethods.CloseHandle(snap);
                }
            }

            // Walk up parent chain to locate exact r3dfox / firefox process
            uint cur = (uint)Process.GetCurrentProcess().Id;
            for (int depth = 0; depth < 6; depth++)
            {
                uint parent;
                if (!parentMap.TryGetValue(cur, out parent) || parent == 0) break;
                string pname;
                if (nameMap.TryGetValue(parent, out pname))
                {
                    if (pname.Contains("r3dfox") || pname.Contains("firefox") || pname.Contains("plasmafox"))
                    {
                        return parent;
                    }
                }
                cur = parent;
            }

            // Fallback: pick first running r3dfox/firefox process
            foreach (KeyValuePair<uint, string> kv in nameMap)
            {
                if (kv.Value.Contains("r3dfox") || kv.Value.Contains("firefox") || kv.Value.Contains("plasmafox"))
                {
                    return kv.Key;
                }
            }

            return 0;
        }

        private List<IntPtr> GetVisibleBrowserWindows()
        {
            List<IntPtr> list = new List<IntPtr>();
            if (browserPid == 0) browserPid = FindBrowserParentPid();
            if (browserPid == 0) return list;

            NativeMethods.EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
            {
                uint pid;
                NativeMethods.GetWindowThreadProcessId(hWnd, out pid);
                if (pid == browserPid && NativeMethods.IsWindowVisible(hWnd) && NativeMethods.GetWindowTextLength(hWnd) > 0)
                {
                    StringBuilder cls = new StringBuilder(64);
                    NativeMethods.GetClassName(hWnd, cls, cls.Capacity);
                    if (cls.ToString() == "MozillaWindowClass")
                    {
                        list.Add(hWnd);
                    }
                }
                return true;
            }, IntPtr.Zero);

            return list;
        }

        private void OnWatchTick(object sender, EventArgs e)
        {
            if (shuttingDown || !autoMinimizeToTray || isHidden) return;

            List<IntPtr> wins = GetVisibleBrowserWindows();
            if (wins.Count == 0) return;

            // Hide to tray only when all visible main windows of this browser instance are minimized
            bool allMinimized = true;
            for (int i = 0; i < wins.Count; i++)
            {
                if (!NativeMethods.IsIconic(wins[i]))
                {
                    allMinimized = false;
                    break;
                }
            }

            if (allMinimized)
            {
                HideBrowserWindows();
            }
        }

        private void HideBrowserWindows()
        {
            List<IntPtr> wins = GetVisibleBrowserWindows();
            if (wins.Count == 0) return;

            hiddenWindows.Clear();
            for (int i = 0; i < wins.Count; i++)
            {
                NativeMethods.ShowWindow(wins[i], NativeMethods.SW_HIDE);
                hiddenWindows.Add(wins[i]);
            }
            isHidden = true;
        }

        private void ShowBrowserWindows()
        {
            for (int i = 0; i < hiddenWindows.Count; i++)
            {
                IntPtr hWnd = hiddenWindows[i];
                if (NativeMethods.IsWindow(hWnd))
                {
                    NativeMethods.ShowWindow(hWnd, NativeMethods.SW_SHOW);
                    if (NativeMethods.IsIconic(hWnd))
                    {
                        NativeMethods.ShowWindow(hWnd, NativeMethods.SW_RESTORE);
                    }
                    NativeMethods.SetForegroundWindow(hWnd);
                }
            }
            hiddenWindows.Clear();
            isHidden = false;

            // If windows weren't hidden (just minimized or behind other apps), bring them forward too
            List<IntPtr> wins = GetVisibleBrowserWindows();
            for (int i = 0; i < wins.Count; i++)
            {
                if (NativeMethods.IsIconic(wins[i]))
                {
                    NativeMethods.ShowWindow(wins[i], NativeMethods.SW_RESTORE);
                }
                NativeMethods.SetForegroundWindow(wins[i]);
            }
        }

        private void ShowBrowserAndFocusWhatsApp()
        {
            ShowBrowserWindows();
            Dictionary<string, object> msg = new Dictionary<string, object>();
            msg["cmd"] = "focus_whatsapp";
            SendToExtension(msg);
        }

        private void ShowToast(string title, string body, bool playSound)
        {
            // Limit stacked toasts so screen never fills up
            if (activeToasts.Count >= 4)
            {
                ToastForm oldest = activeToasts[0];
                oldest.CloseToast();
            }

            ToastForm toast = new ToastForm(
                title,
                body,
                delegate() { ShowBrowserAndFocusWhatsApp(); },
                delegate(ToastForm closed)
                {
                    activeToasts.Remove(closed);
                    RepositionToasts();
                }
            );

            activeToasts.Add(toast);
            RepositionToasts();
            toast.ShowNoFocus();

            if (playSound)
            {
                try { SystemSounds.Asterisk.Play(); } catch { }
            }
        }

        private void RepositionToasts()
        {
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            int margin = 12;
            int y = area.Bottom - margin;

            for (int i = 0; i < activeToasts.Count; i++)
            {
                ToastForm t = activeToasts[i];
                if (t.IsDisposed) continue;
                y -= t.Height;
                t.Location = new Point(area.Right - t.Width - margin, y);
                y -= 8;
            }
        }

        private void ReadStdinLoop()
        {
            try
            {
                Stream stdin = Console.OpenStandardInput();
                byte[] lenBuf = new byte[4];

                while (!shuttingDown)
                {
                    if (!ReadExact(stdin, lenBuf, 4))
                    {
                        break; // EOF: browser closed or add-on unloaded
                    }

                    int length = BitConverter.ToInt32(lenBuf, 0);
                    if (length <= 0 || length > 1024 * 1024)
                    {
                        break;
                    }

                    byte[] msgBuf = new byte[length];
                    if (!ReadExact(stdin, msgBuf, length))
                    {
                        break;
                    }

                    string json = Encoding.UTF8.GetString(msgBuf);
                    HandleIncomingJson(json);
                }
            }
            catch
            {
                // Pipe closed
            }
            finally
            {
                SafeInvoke(delegate() { ShutdownCleanly(); });
            }
        }

        private bool ReadExact(Stream stream, byte[] buffer, int count)
        {
            int offset = 0;
            while (offset < count)
            {
                int read = stream.Read(buffer, offset, count - offset);
                if (read <= 0) return false;
                offset += read;
            }
            return true;
        }

        private void HandleIncomingJson(string json)
        {
            try
            {
                Dictionary<string, object> data = serializer.Deserialize<Dictionary<string, object>>(json);
                if (data == null || !data.ContainsKey("cmd")) return;

                string cmd = Convert.ToString(data["cmd"]);

                SafeInvoke(delegate()
                {
                    if (cmd == "hide")
                    {
                        HideBrowserWindows();
                    }
                    else if (cmd == "show")
                    {
                        ShowBrowserAndFocusWhatsApp();
                    }
                    else if (cmd == "config")
                    {
                        if (data.ContainsKey("sound"))
                            soundEnabled = Convert.ToBoolean(data["sound"]);
                        if (data.ContainsKey("autoMinimize"))
                            autoMinimizeToTray = Convert.ToBoolean(data["autoMinimize"]);
                    }
                    else if (cmd == "toast")
                    {
                        string title = data.ContainsKey("title") ? Convert.ToString(data["title"]) : "WhatsApp";
                        string body = data.ContainsKey("body") ? Convert.ToString(data["body"]) : "New message";
                        bool snd = data.ContainsKey("sound") ? Convert.ToBoolean(data["sound"]) : soundEnabled;
                        ShowToast(title, body, snd);
                    }
                });
            }
            catch
            {
                // Ignore malformed JSON
            }
        }

        private void SendToExtension(Dictionary<string, object> payload)
        {
            try
            {
                string json = serializer.Serialize(payload);
                byte[] bytes = Encoding.UTF8.GetBytes(json);
                byte[] lenBytes = BitConverter.GetBytes(bytes.Length);

                lock (stdoutLock)
                {
                    stdoutStream.Write(lenBytes, 0, 4);
                    stdoutStream.Write(bytes, 0, bytes.Length);
                    stdoutStream.Flush();
                }
            }
            catch
            {
                // Extension disconnected
            }
        }

        private void SafeInvoke(MethodInvoker action)
        {
            try
            {
                if (uiInvoker != null && !uiInvoker.IsDisposed && uiInvoker.IsHandleCreated)
                {
                    uiInvoker.BeginInvoke(action);
                }
            }
            catch { }
        }

        private void ShutdownCleanly()
        {
            if (shuttingDown) return;
            shuttingDown = true;

            if (watchTimer != null)
            {
                watchTimer.Stop();
                watchTimer.Dispose();
            }

            // Never leave r3dfox stranded hidden if the helper exits
            try { ShowBrowserWindows(); } catch { }

            for (int i = activeToasts.Count - 1; i >= 0; i--)
            {
                try { activeToasts[i].CloseToast(); } catch { }
            }

            if (trayIcon != null)
            {
                trayIcon.Visible = false;
                trayIcon.Dispose();
            }

            Application.Exit();
        }
    }

    static class Program
    {
        [STAThread]
        static void Main()
        {
            // Check if launched via Firefox Native Messaging pipe
            IntPtr hIn = NativeMethods.GetStdHandle(NativeMethods.STD_INPUT_HANDLE);
            uint fileType = NativeMethods.GetFileType(hIn);
            if (fileType != NativeMethods.FILE_TYPE_PIPE)
            {
                MessageBox.Show(
                    "WhatsAppTrayHost.exe runs automatically in the background whenever r3dfox is open.\n\n" +
                    "To open WhatsApp, use the 'WhatsApp for r3dfox' shortcut on your Desktop or open r3dfox directly.",
                    "WhatsApp Tray Helper",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information
                );
                return;
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new TrayHostContext());
        }
    }
}
