using System;
using System.Collections;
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

        public const int WM_NCLBUTTONDOWN = 0xA1;
        public const int HTCAPTION = 0x2;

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

        [DllImport("user32.dll")]
        public static extern bool ReleaseCapture();

        [DllImport("user32.dll")]
        public static extern IntPtr SendMessage(IntPtr hWnd, int Msg, int wParam, int lParam);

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

    class ChatSummary
    {
        public string Title = "";
        public string Preview = "";
        public int Unread = 0;
        public bool Selected = false;
    }

    class ChatMessage
    {
        public bool FromMe = false;
        public string Sender = "";
        public string Text = "";
        public string Time = "";
    }

    class BufferedPanel : Panel
    {
        public BufferedPanel()
        {
            this.DoubleBuffered = true;
            this.ResizeRedraw = true;
        }
    }

    class RoundedBubblePanel : Panel
    {
        public Color FillColor = Color.FromArgb(32, 44, 51);
        public Color BorderColor = Color.FromArgb(44, 60, 70);
        public int CornerRadius = 10;

        public RoundedBubblePanel()
        {
            this.DoubleBuffered = true;
            this.BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle rect = new Rectangle(0, 0, this.Width - 1, this.Height - 1);
            int d = CornerRadius * 2;

            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddArc(rect.X, rect.Y, d, d, 180, 90);
                path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
                path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
                path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
                path.CloseFigure();

                using (SolidBrush brush = new SolidBrush(FillColor))
                    e.Graphics.FillPath(brush, path);
                using (Pen pen = new Pen(BorderColor, 1))
                    e.Graphics.DrawPath(pen, path);
            }
        }
    }

    class ChatListBox : ListBox
    {
        public ChatListBox()
        {
            this.DrawMode = DrawMode.OwnerDrawFixed;
            this.ItemHeight = 54;
            this.BorderStyle = BorderStyle.None;
            this.BackColor = Color.FromArgb(17, 27, 33);
            this.ForeColor = Color.White;
            this.IntegralHeight = false;
            this.DoubleBuffered = true;
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= this.Items.Count) return;

            ChatSummary chat = this.Items[e.Index] as ChatSummary;
            if (chat == null) return;

            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            bool isSelected = ((e.State & DrawItemState.Selected) == DrawItemState.Selected) || chat.Selected;
            Color bg = isSelected ? Color.FromArgb(42, 57, 66) : Color.FromArgb(17, 27, 33);

            using (SolidBrush bgBrush = new SolidBrush(bg))
                g.FillRectangle(bgBrush, e.Bounds);

            // Subtle divider line
            using (Pen sep = new Pen(Color.FromArgb(30, 42, 49), 1))
                g.DrawLine(sep, e.Bounds.Left + 8, e.Bounds.Bottom - 1, e.Bounds.Right - 8, e.Bounds.Bottom - 1);

            // Left green selection bar
            if (isSelected)
            {
                using (SolidBrush bar = new SolidBrush(Color.FromArgb(37, 211, 102)))
                    g.FillRectangle(bar, e.Bounds.Left, e.Bounds.Top + 4, 3, e.Bounds.Height - 8);
            }

            int rightPad = chat.Unread > 0 ? 34 : 10;
            Rectangle titleRect = new Rectangle(e.Bounds.Left + 10, e.Bounds.Top + 7, Math.Max(40, e.Bounds.Width - rightPad - 10), 20);
            Rectangle previewRect = new Rectangle(e.Bounds.Left + 10, e.Bounds.Top + 28, Math.Max(40, e.Bounds.Width - rightPad - 10), 18);

            using (Font titleFont = new Font("Segoe UI", 9.2f, FontStyle.Bold))
            {
                TextRenderer.DrawText(
                    g,
                    chat.Title,
                    titleFont,
                    titleRect,
                    Color.White,
                    TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine
                );
            }

            using (Font prevFont = new Font("Segoe UI", 8.2f, FontStyle.Regular))
            {
                string prev = string.IsNullOrEmpty(chat.Preview) ? "Click to load messages" : chat.Preview;
                TextRenderer.DrawText(
                    g,
                    prev,
                    prevFont,
                    previewRect,
                    chat.Unread > 0 ? Color.FromArgb(209, 215, 219) : Color.FromArgb(134, 150, 160),
                    TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine
                );
            }

            if (chat.Unread > 0)
            {
                string badgeText = chat.Unread > 99 ? "99+" : chat.Unread.ToString();
                int bw = badgeText.Length > 2 ? 26 : 20;
                Rectangle badgeRect = new Rectangle(e.Bounds.Right - bw - 8, e.Bounds.Top + 17, bw, 20);
                using (SolidBrush badgeBrush = new SolidBrush(Color.FromArgb(37, 211, 102)))
                    g.FillEllipse(badgeBrush, badgeRect);
                using (Font bf = new Font("Segoe UI", 7.8f, FontStyle.Bold))
                {
                    TextRenderer.DrawText(
                        g,
                        badgeText,
                        bf,
                        badgeRect,
                        Color.FromArgb(11, 20, 26),
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix
                    );
                }
            }
        }
    }

    // =========================================================================
    // MSN / FACEBOOK MESSENGER STYLE FLOATING POPUP WINDOW (Above System Tray)
    // =========================================================================
    class MiniMessengerForm : Form
    {
        private Action onRequestSync;
        private Action<string> onSelectChat;
        private Action<string, string> onSendMessage;
        private Action onOpenFullBrowser;
        private Action onOpenWhatsAppTab;

        private ChatListBox chatList;
        private BufferedPanel messagesPanel;
        private Label lblActiveChat;
        private Label lblSubStatus;
        private TextBox txtReply;
        private Button btnSend;
        private Button btnOpenTab;
        private Label lblEmptyHint;
        private System.Windows.Forms.Timer pollTimer;

        private string currentActiveChat = "";
        private string lastMessagesSignature = "";
        private bool suppressListEvent = false;
        private bool hasPositionedOnce = false;

        public MiniMessengerForm(
            Action requestSyncCb,
            Action<string> selectChatCb,
            Action<string, string> sendMessageCb,
            Action openFullBrowserCb,
            Action openWhatsAppTabCb)
        {
            this.onRequestSync = requestSyncCb;
            this.onSelectChat = selectChatCb;
            this.onSendMessage = sendMessageCb;
            this.onOpenFullBrowser = openFullBrowserCb;
            this.onOpenWhatsAppTab = openWhatsAppTabCb;

            this.Text = "WhatsApp Mini Messenger";
            this.FormBorderStyle = FormBorderStyle.None;
            this.StartPosition = FormStartPosition.Manual;
            this.ShowInTaskbar = false;
            this.TopMost = true;
            this.Size = new Size(540, 500);
            this.MinimumSize = new Size(440, 380);
            this.BackColor = Color.FromArgb(11, 20, 26);
            this.ForeColor = Color.White;
            this.Font = new Font("Segoe UI", 9f);
            this.DoubleBuffered = true;

            try
            {
                this.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            }
            catch { }

            BuildLayout();

            // Subtle outer border
            this.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Color.FromArgb(48, 66, 77), 1))
                    e.Graphics.DrawRectangle(p, 0, 0, this.Width - 1, this.Height - 1);
            };

            // Live refresh every 4 seconds while the Mini Messenger is open
            pollTimer = new System.Windows.Forms.Timer();
            pollTimer.Interval = 4000;
            pollTimer.Tick += delegate(object s, EventArgs e)
            {
                if (this.Visible && this.onRequestSync != null)
                {
                    this.onRequestSync();
                }
            };
            pollTimer.Start();
        }

        private void BuildLayout()
        {
            // 1. TOP TITLE BAR (Draggable)
            Panel topBar = new Panel();
            topBar.Dock = DockStyle.Top;
            topBar.Height = 38;
            topBar.BackColor = Color.FromArgb(32, 44, 51);
            topBar.Padding = new Padding(10, 0, 8, 0);
            this.Controls.Add(topBar);

            MouseEventHandler dragHandler = delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left)
                {
                    NativeMethods.ReleaseCapture();
                    NativeMethods.SendMessage(this.Handle, NativeMethods.WM_NCLBUTTONDOWN, NativeMethods.HTCAPTION, 0);
                }
            };
            topBar.MouseDown += dragHandler;

            Panel dot = new Panel();
            dot.BackColor = Color.FromArgb(37, 211, 102);
            dot.SetBounds(12, 14, 10, 10);
            dot.Paint += delegate(object s, PaintEventArgs e)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.Clear(Color.FromArgb(32, 44, 51));
                using (SolidBrush b = new SolidBrush(Color.FromArgb(37, 211, 102)))
                    e.Graphics.FillEllipse(b, 0, 0, 9, 9);
            };
            dot.MouseDown += dragHandler;
            topBar.Controls.Add(dot);

            Label lblBrand = new Label();
            lblBrand.Text = "WhatsApp Mini Messenger";
            lblBrand.Font = new Font("Segoe UI", 9.8f, FontStyle.Bold);
            lblBrand.ForeColor = Color.White;
            lblBrand.AutoSize = true;
            lblBrand.Location = new Point(28, 9);
            lblBrand.MouseDown += dragHandler;
            topBar.Controls.Add(lblBrand);

            // Top-right buttons
            Button btnClose = MakeHeaderButton("_", 32, Color.FromArgb(42, 57, 66));
            btnClose.Dock = DockStyle.Right;
            btnClose.Click += delegate(object s, EventArgs e) { this.Hide(); };
            topBar.Controls.Add(btnClose);

            Button btnFullBrowser = MakeHeaderButton("r3dfox", 58, Color.FromArgb(42, 57, 66));
            btnFullBrowser.Dock = DockStyle.Right;
            btnFullBrowser.Click += delegate(object s, EventArgs e)
            {
                if (this.onOpenFullBrowser != null) this.onOpenFullBrowser();
            };
            topBar.Controls.Add(btnFullBrowser);

            Button btnRefresh = MakeHeaderButton("Sync", 48, Color.FromArgb(42, 57, 66));
            btnRefresh.Dock = DockStyle.Right;
            btnRefresh.Click += delegate(object s, EventArgs e)
            {
                lblSubStatus.Text = "Syncing with WhatsApp...";
                if (this.onRequestSync != null) this.onRequestSync();
            };
            topBar.Controls.Add(btnRefresh);

            // 2. MAIN CONTAINER (Left Chat List + Right Conversation Area)
            Panel body = new Panel();
            body.Dock = DockStyle.Fill;
            body.Padding = new Padding(1, 0, 1, 1);
            body.BackColor = Color.FromArgb(11, 20, 26);
            this.Controls.Add(body);
            body.BringToFront();

            // Left Sidebar
            Panel leftPane = new Panel();
            leftPane.Dock = DockStyle.Left;
            leftPane.Width = 178;
            leftPane.BackColor = Color.FromArgb(17, 27, 33);
            body.Controls.Add(leftPane);

            Panel leftHeader = new Panel();
            leftHeader.Dock = DockStyle.Top;
            leftHeader.Height = 32;
            leftHeader.BackColor = Color.FromArgb(24, 34, 41);
            leftPane.Controls.Add(leftHeader);

            Label lblChatsTitle = new Label();
            lblChatsTitle.Text = "RECENT CHATS";
            lblChatsTitle.Font = new Font("Segoe UI", 7.8f, FontStyle.Bold);
            lblChatsTitle.ForeColor = Color.FromArgb(37, 211, 102);
            lblChatsTitle.SetBounds(10, 8, 155, 16);
            leftHeader.Controls.Add(lblChatsTitle);

            chatList = new ChatListBox();
            chatList.Dock = DockStyle.Fill;
            chatList.SelectedIndexChanged += OnChatSelected;
            leftPane.Controls.Add(chatList);
            chatList.BringToFront();

            // Thin vertical divider
            Panel vSep = new Panel();
            vSep.Dock = DockStyle.Left;
            vSep.Width = 1;
            vSep.BackColor = Color.FromArgb(34, 46, 53);
            body.Controls.Add(vSep);
            vSep.BringToFront();

            // Right Conversation Pane
            Panel rightPane = new Panel();
            rightPane.Dock = DockStyle.Fill;
            rightPane.BackColor = Color.FromArgb(11, 20, 26);
            body.Controls.Add(rightPane);
            rightPane.BringToFront();

            // Active Chat Header
            Panel chatHeader = new Panel();
            chatHeader.Dock = DockStyle.Top;
            chatHeader.Height = 46;
            chatHeader.BackColor = Color.FromArgb(24, 34, 41);
            chatHeader.Padding = new Padding(12, 5, 10, 4);
            rightPane.Controls.Add(chatHeader);

            lblActiveChat = new Label();
            lblActiveChat.Text = "Select a chat";
            lblActiveChat.Font = new Font("Segoe UI", 10.2f, FontStyle.Bold);
            lblActiveChat.ForeColor = Color.White;
            lblActiveChat.AutoEllipsis = true;
            lblActiveChat.SetBounds(12, 5, 330, 20);
            chatHeader.Controls.Add(lblActiveChat);

            lblSubStatus = new Label();
            lblSubStatus.Text = "Connected to background r3dfox";
            lblSubStatus.Font = new Font("Segoe UI", 8f);
            lblSubStatus.ForeColor = Color.FromArgb(134, 150, 160);
            lblSubStatus.AutoEllipsis = true;
            lblSubStatus.SetBounds(12, 25, 330, 16);
            chatHeader.Controls.Add(lblSubStatus);

            // Bottom Reply Composer
            Panel replyBar = new Panel();
            replyBar.Dock = DockStyle.Bottom;
            replyBar.Height = 58;
            replyBar.BackColor = Color.FromArgb(32, 44, 51);
            replyBar.Padding = new Padding(8, 9, 8, 9);
            rightPane.Controls.Add(replyBar);

            btnSend = new Button();
            btnSend.Text = "Send";
            btnSend.Dock = DockStyle.Right;
            btnSend.Width = 64;
            btnSend.FlatStyle = FlatStyle.Flat;
            btnSend.FlatAppearance.BorderSize = 0;
            btnSend.BackColor = Color.FromArgb(37, 211, 102);
            btnSend.ForeColor = Color.FromArgb(11, 20, 26);
            btnSend.Font = new Font("Segoe UI", 9.2f, FontStyle.Bold);
            btnSend.Cursor = Cursors.Hand;
            btnSend.Click += delegate(object s, EventArgs e) { SendCurrentReply(); };
            replyBar.Controls.Add(btnSend);

            Panel spacer = new Panel();
            spacer.Dock = DockStyle.Right;
            spacer.Width = 7;
            replyBar.Controls.Add(spacer);

            txtReply = new TextBox();
            txtReply.Dock = DockStyle.Fill;
            txtReply.Multiline = true;
            txtReply.AcceptsReturn = false;
            txtReply.ScrollBars = ScrollBars.Vertical;
            txtReply.BackColor = Color.FromArgb(42, 57, 66);
            txtReply.ForeColor = Color.White;
            txtReply.BorderStyle = BorderStyle.FixedSingle;
            txtReply.Font = new Font("Segoe UI", 9.5f);
            txtReply.KeyDown += OnReplyKeyDown;
            replyBar.Controls.Add(txtReply);
            txtReply.BringToFront();

            // Scrollable Messages Area
            messagesPanel = new BufferedPanel();
            messagesPanel.Dock = DockStyle.Fill;
            messagesPanel.AutoScroll = true;
            messagesPanel.BackColor = Color.FromArgb(11, 20, 26);
            messagesPanel.MouseEnter += delegate(object s, EventArgs e)
            {
                // Allow mouse wheel scrolling immediately on Windows 7 without stealing typing focus unless hovering
                if (!txtReply.Focused) messagesPanel.Focus();
            };
            rightPane.Controls.Add(messagesPanel);
            messagesPanel.BringToFront();

            lblEmptyHint = new Label();
            lblEmptyHint.Text = "Loading your recent WhatsApp chats...\nClick any chat on the left to read your last 10+ messages and reply.";
            lblEmptyHint.ForeColor = Color.FromArgb(134, 150, 160);
            lblEmptyHint.TextAlign = ContentAlignment.MiddleCenter;
            lblEmptyHint.SetBounds(20, 120, 310, 70);
            messagesPanel.Controls.Add(lblEmptyHint);

            btnOpenTab = new Button();
            btnOpenTab.Text = "Open WhatsApp in Background";
            btnOpenTab.FlatStyle = FlatStyle.Flat;
            btnOpenTab.FlatAppearance.BorderSize = 0;
            btnOpenTab.BackColor = Color.FromArgb(37, 211, 102);
            btnOpenTab.ForeColor = Color.FromArgb(11, 20, 26);
            btnOpenTab.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            btnOpenTab.SetBounds(72, 198, 205, 34);
            btnOpenTab.Visible = false;
            btnOpenTab.Cursor = Cursors.Hand;
            btnOpenTab.Click += delegate(object s, EventArgs e)
            {
                lblSubStatus.Text = "Opening WhatsApp tab...";
                if (this.onOpenWhatsAppTab != null) this.onOpenWhatsAppTab();
            };
            messagesPanel.Controls.Add(btnOpenTab);
        }

        private Button MakeHeaderButton(string text, int width, Color bg)
        {
            Button btn = new Button();
            btn.Text = text;
            btn.Width = width;
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderSize = 0;
            btn.BackColor = bg;
            btn.ForeColor = Color.FromArgb(209, 215, 219);
            btn.Font = new Font("Segoe UI", 8.2f, FontStyle.Bold);
            btn.Cursor = Cursors.Hand;
            btn.Margin = new Padding(2);
            return btn;
        }

        public void PositionAboveTray()
        {
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            this.Location = new Point(
                Math.Max(area.Left + 8, area.Right - this.Width - 12),
                Math.Max(area.Top + 8, area.Bottom - this.Height - 10)
            );
            hasPositionedOnce = true;
        }

        public void ShowNearTray(string selectChatTitle)
        {
            if (!hasPositionedOnce)
            {
                PositionAboveTray();
            }

            if (!this.Visible)
            {
                this.Show();
            }
            if (this.WindowState == FormWindowState.Minimized)
            {
                this.WindowState = FormWindowState.Normal;
            }
            this.Activate();
            NativeMethods.SetForegroundWindow(this.Handle);

            if (!string.IsNullOrEmpty(selectChatTitle) &&
                !selectChatTitle.Equals("WhatsApp", StringComparison.OrdinalIgnoreCase) &&
                !selectChatTitle.Equals("WhatsApp Tray Test", StringComparison.OrdinalIgnoreCase))
            {
                lblActiveChat.Text = selectChatTitle;
                lblSubStatus.Text = "Opening conversation...";
                if (this.onSelectChat != null)
                {
                    this.onSelectChat(selectChatTitle);
                }
            }
            else if (this.onRequestSync != null)
            {
                this.onRequestSync();
            }

            txtReply.Focus();
        }

        private void OnChatSelected(object sender, EventArgs e)
        {
            if (suppressListEvent) return;
            ChatSummary selected = chatList.SelectedItem as ChatSummary;
            if (selected == null) return;

            currentActiveChat = selected.Title;
            lblActiveChat.Text = selected.Title;
            lblSubStatus.Text = "Loading messages...";
            lastMessagesSignature = "";

            if (this.onSelectChat != null)
            {
                this.onSelectChat(selected.Title);
            }
            txtReply.Focus();
        }

        private void OnReplyKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter && !e.Shift)
            {
                e.SuppressKeyPress = true;
                e.Handled = true;
                SendCurrentReply();
            }
        }

        private void SendCurrentReply()
        {
            string text = (txtReply.Text ?? "").Trim();
            if (string.IsNullOrEmpty(text)) return;

            if (string.IsNullOrEmpty(currentActiveChat))
            {
                lblSubStatus.Text = "Pick a chat on the left first.";
                return;
            }

            txtReply.Text = "";
            lblSubStatus.Text = "Sending reply...";
            if (this.onSendMessage != null)
            {
                this.onSendMessage(text, currentActiveChat);
            }
            txtReply.Focus();
        }

        public void ShowSendResult(bool ok, string error)
        {
            if (ok)
            {
                lblSubStatus.Text = "Sent! Syncing...";
            }
            else
            {
                lblSubStatus.Text = string.IsNullOrEmpty(error) ? "Could not send. Click Sync and try again." : error;
            }
        }

        public void UpdateState(bool whatsappOpen, bool loggedIn, string activeChat, List<ChatSummary> chats, List<ChatMessage> messages)
        {
            if (!whatsappOpen)
            {
                lblActiveChat.Text = "WhatsApp Not Open";
                lblSubStatus.Text = "Click below to open WhatsApp Web in background";
                lblEmptyHint.Text = "WhatsApp Web isn't open in r3dfox yet.\nClick the button below to load it quietly in the background.";
                lblEmptyHint.Visible = true;
                btnOpenTab.Visible = true;
                ClearMessageBubblesOnly();
                return;
            }

            if (!loggedIn)
            {
                lblActiveChat.Text = "Sign In Required";
                lblSubStatus.Text = "Click 'r3dfox' above to scan your WhatsApp QR code once";
                lblEmptyHint.Text = "WhatsApp Web is waiting for login.\nClick 'r3dfox' in the top bar to scan your QR code, then hide it again.";
                lblEmptyHint.Visible = true;
                btnOpenTab.Visible = false;
                ClearMessageBubblesOnly();
                return;
            }

            btnOpenTab.Visible = false;

            // Update left chat list without flickering selection
            suppressListEvent = true;
            int topIndex = chatList.TopIndex;
            chatList.BeginUpdate();
            chatList.Items.Clear();
            int selectedIdx = -1;
            for (int i = 0; i < chats.Count; i++)
            {
                chatList.Items.Add(chats[i]);
                if (!string.IsNullOrEmpty(activeChat) &&
                    chats[i].Title.Equals(activeChat, StringComparison.OrdinalIgnoreCase))
                {
                    selectedIdx = i;
                }
            }
            if (selectedIdx >= 0)
            {
                chatList.SelectedIndex = selectedIdx;
            }
            if (topIndex >= 0 && topIndex < chatList.Items.Count)
            {
                chatList.TopIndex = topIndex;
            }
            chatList.EndUpdate();
            suppressListEvent = false;

            if (!string.IsNullOrEmpty(activeChat))
            {
                currentActiveChat = activeChat;
                lblActiveChat.Text = activeChat;
                lblSubStatus.Text = string.Format("Showing last {0} messages  •  Live", messages.Count);
            }
            else
            {
                lblActiveChat.Text = "Pick a Chat";
                lblSubStatus.Text = "Click any contact on the left to read & reply";
            }

            // Build quick signature to avoid redrawing bubbles if nothing changed
            StringBuilder sig = new StringBuilder();
            sig.Append(activeChat).Append("|").Append(messages.Count);
            for (int i = 0; i < messages.Count; i++)
            {
                sig.Append("|").Append(messages[i].FromMe ? "1" : "0")
                   .Append(":").Append(messages[i].Time)
                   .Append(":").Append(messages[i].Text);
            }
            string newSig = sig.ToString();
            if (newSig == lastMessagesSignature)
            {
                return;
            }
            lastMessagesSignature = newSig;

            RenderMessageBubbles(messages);
        }

        private void ClearMessageBubblesOnly()
        {
            for (int i = messagesPanel.Controls.Count - 1; i >= 0; i--)
            {
                Control c = messagesPanel.Controls[i];
                if (c != lblEmptyHint && c != btnOpenTab)
                {
                    messagesPanel.Controls.RemoveAt(i);
                    c.Dispose();
                }
            }
        }

        private void RenderMessageBubbles(List<ChatMessage> messages)
        {
            messagesPanel.SuspendLayout();
            ClearMessageBubblesOnly();

            if (messages == null || messages.Count == 0)
            {
                lblEmptyHint.Text = string.IsNullOrEmpty(currentActiveChat)
                    ? "Click any contact on the left to read your last 10+ messages and reply right here."
                    : "No recent text messages loaded yet.\nClick Sync above or select the chat again.";
                lblEmptyHint.Visible = true;
                messagesPanel.ResumeLayout();
                return;
            }

            lblEmptyHint.Visible = false;

            int availWidth = Math.Max(220, messagesPanel.ClientSize.Width - 26);
            int maxBubbleWidth = (int)(availWidth * 0.80);
            int y = 10;

            Font senderFont = new Font("Segoe UI", 7.8f, FontStyle.Bold);
            Font bodyFont = new Font("Segoe UI", 9.1f, FontStyle.Regular);
            Font timeFont = new Font("Segoe UI", 7.2f, FontStyle.Regular);

            try
            {
                for (int i = 0; i < messages.Count; i++)
                {
                    ChatMessage m = messages[i];
                    bool showSender = !m.FromMe && !string.IsNullOrEmpty(m.Sender) &&
                        !m.Sender.Equals(currentActiveChat, StringComparison.OrdinalIgnoreCase);

                    int innerMaxW = maxBubbleWidth - 20;
                    Size textSize = TextRenderer.MeasureText(
                        m.Text,
                        bodyFont,
                        new Size(innerMaxW, 10000),
                        TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix
                    );

                    int senderH = showSender ? 16 : 0;
                    int timeW = string.IsNullOrEmpty(m.Time) ? 0 : 54;
                    int bubbleW = Math.Max(Math.Min(maxBubbleWidth, Math.Max(textSize.Width + 22, timeW + 24)), 86);
                    int bubbleH = 8 + senderH + Math.Max(18, textSize.Height) + 18;

                    RoundedBubblePanel bubble = new RoundedBubblePanel();
                    bubble.FillColor = m.FromMe ? Color.FromArgb(0, 92, 75) : Color.FromArgb(32, 44, 51);
                    bubble.BorderColor = m.FromMe ? Color.FromArgb(14, 118, 97) : Color.FromArgb(46, 62, 72);
                    bubble.CornerRadius = 9;
                    bubble.Width = bubbleW;
                    bubble.Height = bubbleH;

                    int x = m.FromMe ? Math.Max(10, availWidth - bubbleW + 4) : 10;
                    bubble.Location = new Point(x, y);

                    // Context menu to copy any message
                    ContextMenu cm = new ContextMenu();
                    string copyText = m.Text;
                    cm.MenuItems.Add("Copy Message", delegate(object s, EventArgs e)
                    {
                        try { Clipboard.SetText(copyText); } catch { }
                    });
                    bubble.ContextMenu = cm;

                    int innerY = 6;
                    if (showSender)
                    {
                        Label lblS = new Label();
                        lblS.Text = m.Sender;
                        lblS.Font = senderFont;
                        lblS.ForeColor = Color.FromArgb(37, 211, 102);
                        lblS.BackColor = Color.Transparent;
                        lblS.AutoEllipsis = true;
                        lblS.SetBounds(10, innerY, bubbleW - 20, 15);
                        lblS.ContextMenu = cm;
                        bubble.Controls.Add(lblS);
                        innerY += 16;
                    }

                    Label lblBody = new Label();
                    lblBody.Text = m.Text;
                    lblBody.Font = bodyFont;
                    lblBody.ForeColor = Color.FromArgb(233, 237, 239);
                    lblBody.BackColor = Color.Transparent;
                    lblBody.SetBounds(10, innerY, bubbleW - 20, Math.Max(18, textSize.Height + 2));
                    lblBody.ContextMenu = cm;
                    bubble.Controls.Add(lblBody);

                    if (!string.IsNullOrEmpty(m.Time))
                    {
                        Label lblTime = new Label();
                        lblTime.Text = m.Time;
                        lblTime.Font = timeFont;
                        lblTime.ForeColor = m.FromMe ? Color.FromArgb(166, 218, 206) : Color.FromArgb(134, 150, 160);
                        lblTime.BackColor = Color.Transparent;
                        lblTime.TextAlign = ContentAlignment.MiddleRight;
                        lblTime.SetBounds(10, bubbleH - 17, bubbleW - 18, 13);
                        lblTime.ContextMenu = cm;
                        bubble.Controls.Add(lblTime);
                    }

                    messagesPanel.Controls.Add(bubble);
                    y += bubbleH + 8;
                }

                // Bottom breathing room so scroll-to-bottom looks clean
                Panel padBottom = new Panel();
                padBottom.SetBounds(0, y, 10, 10);
                messagesPanel.Controls.Add(padBottom);
            }
            finally
            {
                senderFont.Dispose();
                bodyFont.Dispose();
                timeFont.Dispose();
            }

            messagesPanel.ResumeLayout();

            // Auto-scroll straight to the newest message at the bottom
            try
            {
                messagesPanel.AutoScrollPosition = new Point(0, Math.Max(0, y));
                if (messagesPanel.VerticalScroll.Visible)
                {
                    messagesPanel.VerticalScroll.Value = messagesPanel.VerticalScroll.Maximum;
                    messagesPanel.PerformLayout();
                }
            }
            catch { }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                this.Hide();
                return;
            }
            if (pollTimer != null)
            {
                pollTimer.Stop();
                pollTimer.Dispose();
            }
            base.OnFormClosing(e);
        }
    }

    // =========================================================================
    // CORNER TOAST POPUP (Clicking opens Mini Messenger directly to that chat!)
    // =========================================================================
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
            this.Height = 98;
            this.BackColor = Color.FromArgb(17, 27, 33);
            this.Cursor = Cursors.Hand;

            Panel accent = new Panel();
            accent.BackColor = Color.FromArgb(37, 211, 102);
            accent.Dock = DockStyle.Left;
            accent.Width = 6;
            this.Controls.Add(accent);

            this.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Color.FromArgb(42, 57, 66), 1))
                {
                    e.Graphics.DrawRectangle(p, 0, 0, this.Width - 1, this.Height - 1);
                }
            };

            Label lblClose = new Label();
            lblClose.Text = "X";
            lblClose.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            lblClose.ForeColor = Color.FromArgb(134, 150, 160);
            lblClose.BackColor = Color.Transparent;
            lblClose.TextAlign = ContentAlignment.MiddleCenter;
            lblClose.SetBounds(this.Width - 26, 6, 20, 20);
            lblClose.Cursor = Cursors.Hand;
            lblClose.Click += delegate(object s, EventArgs e) { CloseToast(); };
            lblClose.MouseEnter += delegate(object s, EventArgs e) { lblClose.ForeColor = Color.White; };
            lblClose.MouseLeave += delegate(object s, EventArgs e) { lblClose.ForeColor = Color.FromArgb(134, 150, 160); };
            this.Controls.Add(lblClose);

            Label lblApp = new Label();
            lblApp.Text = "WHATSAPP  •  CLICK TO REPLY";
            lblApp.Font = new Font("Segoe UI", 7.3f, FontStyle.Bold);
            lblApp.ForeColor = Color.FromArgb(37, 211, 102);
            lblApp.BackColor = Color.Transparent;
            lblApp.SetBounds(16, 8, this.Width - 48, 15);
            this.Controls.Add(lblApp);

            string safeTitle = string.IsNullOrEmpty(title) ? "WhatsApp" : title.Trim();
            if (safeTitle.Length > 45) safeTitle = safeTitle.Substring(0, 42) + "...";

            Label lblTitle = new Label();
            lblTitle.Text = safeTitle;
            lblTitle.Font = new Font("Segoe UI", 10f, FontStyle.Bold);
            lblTitle.ForeColor = Color.White;
            lblTitle.BackColor = Color.Transparent;
            lblTitle.AutoEllipsis = true;
            lblTitle.SetBounds(16, 25, this.Width - 46, 21);
            this.Controls.Add(lblTitle);

            string safeBody = string.IsNullOrEmpty(body) ? "New message received" : body.Replace("\r\n", " ").Replace("\n", " ").Trim();
            if (safeBody.Length > 140) safeBody = safeBody.Substring(0, 137) + "...";

            Label lblBody = new Label();
            lblBody.Text = safeBody;
            lblBody.Font = new Font("Segoe UI", 9f, FontStyle.Regular);
            lblBody.ForeColor = Color.FromArgb(209, 215, 219);
            lblBody.BackColor = Color.Transparent;
            lblBody.SetBounds(16, 48, this.Width - 28, 42);
            this.Controls.Add(lblBody);

            EventHandler clickHandler = delegate(object s, EventArgs e)
            {
                if (this.onToastClicked != null) this.onToastClicked();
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

            int elapsed = 0;
            autoCloseTimer = new System.Windows.Forms.Timer();
            autoCloseTimer.Interval = 500;
            autoCloseTimer.Tick += delegate(object s, EventArgs e)
            {
                if (!this.isHovered)
                {
                    elapsed += 500;
                    if (elapsed >= 7000) CloseToast();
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
            if (!this.IsDisposed) this.Close();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            if (this.onToastClosed != null) this.onToastClosed(this);
        }
    }

    // =========================================================================
    // MAIN TRAY HOST APPLICATION CONTEXT
    // =========================================================================
    class TrayHostContext : ApplicationContext
    {
        private Control uiInvoker;
        private NotifyIcon trayIcon;
        private Icon normalTrayIcon;
        private Icon unreadTrayIcon;
        private MiniMessengerForm messengerForm;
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
            serializer.MaxJsonLength = 4 * 1024 * 1024;

            uiInvoker = new Control();
            IntPtr handle = uiInvoker.Handle;

            browserPid = FindBrowserParentPid();
            stdoutStream = Console.OpenStandardOutput();

            normalTrayIcon = CreateTrayIcon(false);
            unreadTrayIcon = CreateTrayIcon(true);

            messengerForm = new MiniMessengerForm(
                delegate() { SendSimpleCmd("request_sync"); },
                delegate(string title) { SendSelectChat(title); },
                delegate(string text, string chatTitle) { SendReplyToExtension(text, chatTitle); },
                delegate() { ShowBrowserAndFocusWhatsApp(); },
                delegate() { SendSimpleCmd("ensure_whatsapp_tab"); }
            );

            ContextMenu menu = new ContextMenu();
            menu.MenuItems.Add("Open Mini Messenger", delegate(object s, EventArgs e) { ToggleMiniMessenger(null); });
            menu.MenuItems.Add("Show / Hide Full r3dfox", delegate(object s, EventArgs e)
            {
                if (isHidden) ShowBrowserAndFocusWhatsApp();
                else HideBrowserWindows();
            });
            menu.MenuItems.Add("-");
            menu.MenuItems.Add("Test Toast Notification", delegate(object s, EventArgs e)
            {
                ShowToast("WhatsApp Tray Test", "Click this toast to pop open Mini Messenger right above your tray!", soundEnabled);
            });

            trayIcon = new NotifyIcon();
            trayIcon.Icon = normalTrayIcon;
            trayIcon.Text = "WhatsApp Mini Messenger (Click to Chat)";
            trayIcon.ContextMenu = menu;
            trayIcon.Visible = true;
            trayIcon.MouseClick += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left)
                {
                    ToggleMiniMessenger(null);
                }
            };

            watchTimer = new System.Windows.Forms.Timer();
            watchTimer.Interval = 350;
            watchTimer.Tick += OnWatchTick;
            watchTimer.Start();

            stdinThread = new Thread(ReadStdinLoop);
            stdinThread.IsBackground = true;
            stdinThread.Start();
        }

        private Icon CreateTrayIcon(bool withUnreadDot)
        {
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

                if (withUnreadDot)
                {
                    using (SolidBrush ring = new SolidBrush(Color.White))
                        g.FillEllipse(ring, 9, 0, 7, 7);
                    using (SolidBrush red = new SolidBrush(Color.FromArgb(239, 68, 68)))
                        g.FillEllipse(red, 10, 1, 5, 5);
                }

                IntPtr hIcon = bmp.GetHicon();
                Icon clone = (Icon)Icon.FromHandle(hIcon).Clone();
                NativeMethods.DestroyIcon(hIcon);
                return clone;
            }
        }

        private void SetUnreadIndicator(bool hasUnread)
        {
            if (trayIcon == null) return;
            trayIcon.Icon = hasUnread ? unreadTrayIcon : normalTrayIcon;
            trayIcon.Text = hasUnread
                ? "WhatsApp Mini Messenger (New Message!)"
                : "WhatsApp Mini Messenger (Click to Chat)";
        }

        private void ToggleMiniMessenger(string selectChatTitle)
        {
            if (messengerForm.Visible && string.IsNullOrEmpty(selectChatTitle))
            {
                messengerForm.Hide();
            }
            else
            {
                SetUnreadIndicator(false);
                messengerForm.ShowNearTray(selectChatTitle);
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

            bool allMinimized = true;
            for (int i = 0; i < wins.Count; i++)
            {
                if (!NativeMethods.IsIconic(wins[i]))
                {
                    allMinimized = false;
                    break;
                }
            }

            if (allMinimized) HideBrowserWindows();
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
                        NativeMethods.ShowWindow(hWnd, NativeMethods.SW_RESTORE);
                    NativeMethods.SetForegroundWindow(hWnd);
                }
            }
            hiddenWindows.Clear();
            isHidden = false;

            List<IntPtr> wins = GetVisibleBrowserWindows();
            for (int i = 0; i < wins.Count; i++)
            {
                if (NativeMethods.IsIconic(wins[i]))
                    NativeMethods.ShowWindow(wins[i], NativeMethods.SW_RESTORE);
                NativeMethods.SetForegroundWindow(wins[i]);
            }
        }

        private void ShowBrowserAndFocusWhatsApp()
        {
            ShowBrowserWindows();
            SendSimpleCmd("focus_whatsapp");
        }

        private void ShowToast(string title, string body, bool playSound)
        {
            if (!messengerForm.Visible)
            {
                SetUnreadIndicator(true);
            }

            if (activeToasts.Count >= 4)
            {
                activeToasts[0].CloseToast();
            }

            string chatToOpen = title;
            ToastForm toast = new ToastForm(
                title,
                body,
                delegate()
                {
                    SetUnreadIndicator(false);
                    messengerForm.ShowNearTray(chatToOpen);
                },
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

        private void SendSimpleCmd(string cmd)
        {
            Dictionary<string, object> msg = new Dictionary<string, object>();
            msg["cmd"] = cmd;
            SendToExtension(msg);
        }

        private void SendSelectChat(string title)
        {
            Dictionary<string, object> msg = new Dictionary<string, object>();
            msg["cmd"] = "select_chat";
            msg["title"] = title ?? "";
            SendToExtension(msg);
        }

        private void SendReplyToExtension(string text, string chatTitle)
        {
            Dictionary<string, object> msg = new Dictionary<string, object>();
            msg["cmd"] = "send_message";
            msg["text"] = text ?? "";
            msg["chatTitle"] = chatTitle ?? "";
            SendToExtension(msg);
        }

        private void ReadStdinLoop()
        {
            try
            {
                Stream stdin = Console.OpenStandardInput();
                byte[] lenBuf = new byte[4];

                while (!shuttingDown)
                {
                    if (!ReadExact(stdin, lenBuf, 4)) break;

                    int length = BitConverter.ToInt32(lenBuf, 0);
                    if (length <= 0 || length > 4 * 1024 * 1024) break;

                    byte[] msgBuf = new byte[length];
                    if (!ReadExact(stdin, msgBuf, length)) break;

                    string json = Encoding.UTF8.GetString(msgBuf);
                    HandleIncomingJson(json);
                }
            }
            catch { }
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

        private string GetStr(Dictionary<string, object> d, string key)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v) && v != null)
                return Convert.ToString(v);
            return "";
        }

        private bool GetBool(Dictionary<string, object> d, string key, bool defVal)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v) && v != null)
            {
                try { return Convert.ToBoolean(v); } catch { }
            }
            return defVal;
        }

        private int GetInt(Dictionary<string, object> d, string key)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v) && v != null)
            {
                try { return Convert.ToInt32(v); } catch { }
            }
            return 0;
        }

        private void HandleIncomingJson(string json)
        {
            try
            {
                Dictionary<string, object> data = serializer.Deserialize<Dictionary<string, object>>(json);
                if (data == null || !data.ContainsKey("cmd")) return;

                string cmd = GetStr(data, "cmd");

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
                    else if (cmd == "open_messenger")
                    {
                        SetUnreadIndicator(false);
                        messengerForm.ShowNearTray(null);
                    }
                    else if (cmd == "config")
                    {
                        soundEnabled = GetBool(data, "sound", soundEnabled);
                        autoMinimizeToTray = GetBool(data, "autoMinimize", autoMinimizeToTray);
                    }
                    else if (cmd == "toast")
                    {
                        string title = GetStr(data, "title");
                        string body = GetStr(data, "body");
                        bool snd = GetBool(data, "sound", soundEnabled);
                        ShowToast(string.IsNullOrEmpty(title) ? "WhatsApp" : title, body, snd);
                    }
                    else if (cmd == "send_result")
                    {
                        messengerForm.ShowSendResult(GetBool(data, "ok", false), GetStr(data, "error"));
                    }
                    else if (cmd == "state_update")
                    {
                        bool waOpen = GetBool(data, "whatsappOpen", true);
                        bool loggedIn = GetBool(data, "loggedIn", false);
                        string activeChat = GetStr(data, "activeChat");

                        List<ChatSummary> chats = new List<ChatSummary>();
                        int totalUnread = 0;
                        object chatsObj;
                        if (data.TryGetValue("chats", out chatsObj) && chatsObj is ArrayList)
                        {
                            ArrayList arr = (ArrayList)chatsObj;
                            for (int i = 0; i < arr.Count; i++)
                            {
                                Dictionary<string, object> item = arr[i] as Dictionary<string, object>;
                                if (item == null) continue;
                                ChatSummary cs = new ChatSummary();
                                cs.Title = GetStr(item, "title");
                                cs.Preview = GetStr(item, "preview");
                                cs.Unread = GetInt(item, "unread");
                                cs.Selected = GetBool(item, "selected", false);
                                totalUnread += cs.Unread;
                                chats.Add(cs);
                            }
                        }

                        List<ChatMessage> msgs = new List<ChatMessage>();
                        object msgsObj;
                        if (data.TryGetValue("messages", out msgsObj) && msgsObj is ArrayList)
                        {
                            ArrayList arr = (ArrayList)msgsObj;
                            for (int i = 0; i < arr.Count; i++)
                            {
                                Dictionary<string, object> item = arr[i] as Dictionary<string, object>;
                                if (item == null) continue;
                                ChatMessage cm = new ChatMessage();
                                cm.FromMe = GetBool(item, "fromMe", false);
                                cm.Sender = GetStr(item, "sender");
                                cm.Text = GetStr(item, "text");
                                cm.Time = GetStr(item, "time");
                                msgs.Add(cm);
                            }
                        }

                        if (!messengerForm.Visible)
                        {
                            SetUnreadIndicator(totalUnread > 0);
                        }

                        messengerForm.UpdateState(waOpen, loggedIn, activeChat, chats, msgs);
                    }
                });
            }
            catch { }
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
            catch { }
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

            try { ShowBrowserWindows(); } catch { }

            for (int i = activeToasts.Count - 1; i >= 0; i--)
            {
                try { activeToasts[i].CloseToast(); } catch { }
            }

            if (messengerForm != null && !messengerForm.IsDisposed)
            {
                try { messengerForm.Dispose(); } catch { }
            }

            if (trayIcon != null)
            {
                trayIcon.Visible = false;
                trayIcon.Dispose();
            }
            if (normalTrayIcon != null) normalTrayIcon.Dispose();
            if (unreadTrayIcon != null) unreadTrayIcon.Dispose();

            Application.Exit();
        }
    }

    static class Program
    {
        [STAThread]
        static void Main()
        {
            IntPtr hIn = NativeMethods.GetStdHandle(NativeMethods.STD_INPUT_HANDLE);
            uint fileType = NativeMethods.GetFileType(hIn);
            if (fileType != NativeMethods.FILE_TYPE_PIPE)
            {
                MessageBox.Show(
                    "WhatsAppTrayHost.exe runs automatically in the background whenever r3dfox is open.\n\n" +
                    "Left-click the green 'W' icon in your bottom-right system tray to open the Mini Messenger!",
                    "WhatsApp Mini Messenger Helper",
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
