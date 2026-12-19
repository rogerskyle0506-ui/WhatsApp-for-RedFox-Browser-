using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Media;
using System.Reflection;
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
        public bool IsTyping = false;
    }

    class ReactionItem
    {
        public string Emoji = "";
        public int Count = 1;
    }

    class ChatMessage
    {
        public string Id = "";
        public bool FromMe = false;
        public string Sender = "";
        public string Text = "";
        public string Time = "";
        public string Receipt = "";
        public string MediaType = "";
        public string MediaId = "";
        public string MediaThumb = "";
        public List<ReactionItem> Reactions = new List<ReactionItem>();
    }

    class MediaTransferState
    {
        public string RequestId = "";
        public string MediaType = "photo";
        public string Mime = "image/jpeg";
        public int TotalChunks = 1;
        public string[] Chunks = null;
        public int ReceivedCount = 0;
        public Form ViewerForm = null;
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
            int d = Math.Min(CornerRadius * 2, Math.Min(rect.Width, rect.Height));
            if (d < 2) d = 2;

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

    class MediaPreviewBox : Control
    {
        public Image PreviewImage;
        public bool IsVideo = false;
        public string OverlayLabel = "";

        public MediaPreviewBox()
        {
            this.DoubleBuffered = true;
            this.Cursor = Cursors.Hand;
            this.BackColor = Color.FromArgb(14, 22, 28);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;

            Rectangle bounds = new Rectangle(0, 0, this.Width - 1, this.Height - 1);
            using (SolidBrush bg = new SolidBrush(Color.FromArgb(14, 22, 28)))
                g.FillRectangle(bg, bounds);

            if (PreviewImage != null)
            {
                // Draw image fitted cleanly inside the preview box
                float ratio = Math.Min((float)this.Width / PreviewImage.Width, (float)this.Height / PreviewImage.Height);
                int dw = Math.Max(1, (int)(PreviewImage.Width * ratio));
                int dh = Math.Max(1, (int)(PreviewImage.Height * ratio));
                int dx = (this.Width - dw) / 2;
                int dy = (this.Height - dh) / 2;
                g.DrawImage(PreviewImage, new Rectangle(dx, dy, dw, dh));
            }
            else
            {
                using (Font f = new Font("Segoe UI", 8.5f, FontStyle.Bold))
                {
                    TextRenderer.DrawText(
                        g,
                        IsVideo ? "Click to Play Video" : "Click to View Photo",
                        f,
                        bounds,
                        Color.FromArgb(180, 195, 205),
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix
                    );
                }
            }

            if (IsVideo)
            {
                // Center play button circle + white triangle
                int cx = this.Width / 2;
                int cy = this.Height / 2;
                int r = 20;
                using (SolidBrush darkCircle = new SolidBrush(Color.FromArgb(175, 11, 20, 26)))
                    g.FillEllipse(darkCircle, cx - r, cy - r, r * 2, r * 2);
                using (Pen ring = new Pen(Color.FromArgb(37, 211, 102), 2f))
                    g.DrawEllipse(ring, cx - r, cy - r, r * 2, r * 2);

                Point[] tri = new Point[]
                {
                    new Point(cx - 5, cy - 8),
                    new Point(cx - 5, cy + 8),
                    new Point(cx + 9, cy)
                };
                using (SolidBrush white = new SolidBrush(Color.White))
                    g.FillPolygon(white, tri);
            }

            if (!string.IsNullOrEmpty(OverlayLabel))
            {
                Rectangle tagRect = new Rectangle(6, this.Height - 22, Math.Min(this.Width - 12, 130), 17);
                using (SolidBrush pill = new SolidBrush(Color.FromArgb(185, 11, 20, 26)))
                    g.FillRectangle(pill, tagRect);
                using (Font tf = new Font("Segoe UI", 7.3f, FontStyle.Bold))
                {
                    TextRenderer.DrawText(
                        g,
                        OverlayLabel,
                        tf,
                        tagRect,
                        Color.FromArgb(37, 211, 102),
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix
                    );
                }
            }

            using (Pen border = new Pen(Color.FromArgb(52, 72, 82), 1))
                g.DrawRectangle(border, bounds);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && PreviewImage != null)
            {
                try { PreviewImage.Dispose(); } catch { }
                PreviewImage = null;
            }
            base.Dispose(disposing);
        }
    }

    class ReactionBadgePanel : Panel
    {
        private List<ReactionItem> items;
        private Dictionary<string, Image> emojiCache;

        public ReactionBadgePanel(List<ReactionItem> reactions, Dictionary<string, Image> iconCache)
        {
            this.items = reactions;
            this.emojiCache = iconCache;
            this.DoubleBuffered = true;
            this.BackColor = Color.Transparent;

            int w = 8;
            for (int i = 0; i < items.Count; i++)
            {
                w += 20;
                if (items[i].Count > 1) w += 14;
                w += 4;
            }
            this.Width = Math.Max(30, w);
            this.Height = 22;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;

            Rectangle rect = new Rectangle(0, 0, this.Width - 1, this.Height - 1);
            int d = 18;
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddArc(rect.X, rect.Y, d, d, 180, 90);
                path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
                path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
                path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
                path.CloseFigure();

                using (SolidBrush bg = new SolidBrush(Color.FromArgb(24, 34, 41)))
                    g.FillPath(bg, path);
                using (Pen border = new Pen(Color.FromArgb(62, 82, 94), 1))
                    g.DrawPath(border, path);
            }

            int x = 6;
            using (Font cf = new Font("Segoe UI", 7.8f, FontStyle.Bold))
            using (Font ef = new Font("Segoe UI Symbol", 9.5f, FontStyle.Regular))
            {
                for (int i = 0; i < items.Count; i++)
                {
                    ReactionItem r = items[i];
                    Image icon = null;
                    if (emojiCache != null && !string.IsNullOrEmpty(r.Emoji))
                    {
                        emojiCache.TryGetValue(r.Emoji, out icon);
                    }

                    if (icon != null)
                    {
                        g.DrawImage(icon, new Rectangle(x, 3, 16, 16));
                    }
                    else
                    {
                        TextRenderer.DrawText(
                            g,
                            r.Emoji,
                            ef,
                            new Rectangle(x - 1, 2, 18, 18),
                            Color.White,
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix
                        );
                    }
                    x += 18;

                    if (r.Count > 1)
                    {
                        TextRenderer.DrawText(
                            g,
                            r.Count.ToString(),
                            cf,
                            new Rectangle(x, 3, 16, 16),
                            Color.FromArgb(209, 215, 219),
                            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix
                        );
                        x += 14;
                    }
                    x += 4;
                }
            }
        }
    }


    class MessageFooterControl : Control
    {
        public string TimeText = "";
        public string Receipt = ""; // "pending", "sent", "delivered", "read"
        public bool FromMe = false;

        public MessageFooterControl()
        {
            this.DoubleBuffered = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            using (SolidBrush bg = new SolidBrush(this.BackColor))
                g.FillRectangle(bg, this.ClientRectangle);

            bool hasReceipt = FromMe && !string.IsNullOrEmpty(Receipt);
            int iconSpace = hasReceipt ? 20 : 0;

            Color timeColor = FromMe ? Color.FromArgb(172, 224, 212) : Color.FromArgb(142, 158, 168);
            Rectangle textRect = new Rectangle(0, 0, Math.Max(10, this.Width - iconSpace), this.Height);

            if (!string.IsNullOrEmpty(TimeText))
            {
                using (Font tf = new Font("Segoe UI", 7.3f, FontStyle.Regular))
                {
                    TextRenderer.DrawText(
                        g,
                        TimeText,
                        tf,
                        textRect,
                        timeColor,
                        TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix
                    );
                }
            }

            if (!hasReceipt) return;

            int ix = this.Width - 17;
            int iy = (this.Height - 10) / 2;

            if (Receipt == "pending")
            {
                using (Pen p = new Pen(Color.FromArgb(166, 218, 206), 1.3f))
                {
                    g.DrawEllipse(p, ix + 3, iy + 1, 9, 9);
                    g.DrawLine(p, ix + 7.5f, iy + 5.5f, ix + 7.5f, iy + 3f);
                    g.DrawLine(p, ix + 7.5f, iy + 5.5f, ix + 10f, iy + 6.5f);
                }
            }
            else if (Receipt == "sent")
            {
                using (Pen p = new Pen(Color.FromArgb(175, 222, 212), 1.6f))
                {
                    p.StartCap = LineCap.Round;
                    p.EndCap = LineCap.Round;
                    p.LineJoin = LineJoin.Round;
                    g.DrawLines(p, new PointF[]
                    {
                        new PointF(ix + 4f, iy + 5.5f),
                        new PointF(ix + 7f, iy + 8.5f),
                        new PointF(ix + 13f, iy + 2f)
                    });
                }
            }
            else
            {
                Color checkColor = (Receipt == "read")
                    ? Color.FromArgb(83, 189, 235)
                    : Color.FromArgb(175, 222, 212);

                using (Pen p = new Pen(checkColor, 1.6f))
                {
                    p.StartCap = LineCap.Round;
                    p.EndCap = LineCap.Round;
                    p.LineJoin = LineJoin.Round;

                    g.DrawLines(p, new PointF[]
                    {
                        new PointF(ix + 1f, iy + 5.5f),
                        new PointF(ix + 4f, iy + 8.5f),
                        new PointF(ix + 10f, iy + 2f)
                    });

                    g.DrawLines(p, new PointF[]
                    {
                        new PointF(ix + 6.5f, iy + 6.8f),
                        new PointF(ix + 8.5f, iy + 8.5f),
                        new PointF(ix + 14.5f, iy + 2f)
                    });
                }
            }
        }
    }

    // =========================================================================
    // EMBEDDED WINDOWS MEDIA PLAYER ACTIVEX HOST (Zero external DLLs on Win7!)
    // =========================================================================
    class WmpAxHost : AxHost
    {
        public WmpAxHost() : base("6bf52a52-394a-11d3-b153-00c04f79faa6") { }
    }

    // =========================================================================
    // SEPARATE POPUP PHOTO VIEWER WINDOW
    // =========================================================================
    class PhotoViewerForm : Form
    {
        private PictureBox picBox;
        private Label lblStatus;
        private Button btnSave;
        private string currentFilePath = "";

        public PhotoViewerForm(string senderTitle, Image placeholderThumb)
        {
            this.Text = string.IsNullOrEmpty(senderTitle) ? "WhatsApp Photo" : ("Photo - " + senderTitle);
            this.Size = new Size(760, 580);
            this.MinimumSize = new Size(360, 280);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = Color.FromArgb(11, 17, 21);
            this.ForeColor = Color.White;
            this.Font = new Font("Segoe UI", 9f);
            this.KeyPreview = true;

            try { this.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            Panel bottomBar = new Panel();
            bottomBar.Dock = DockStyle.Bottom;
            bottomBar.Height = 42;
            bottomBar.BackColor = Color.FromArgb(24, 34, 41);
            bottomBar.Padding = new Padding(10, 6, 10, 6);
            this.Controls.Add(bottomBar);

            btnSave = new Button();
            btnSave.Text = "Save Photo...";
            btnSave.Dock = DockStyle.Right;
            btnSave.Width = 105;
            btnSave.FlatStyle = FlatStyle.Flat;
            btnSave.FlatAppearance.BorderSize = 0;
            btnSave.BackColor = Color.FromArgb(37, 211, 102);
            btnSave.ForeColor = Color.FromArgb(11, 20, 26);
            btnSave.Font = new Font("Segoe UI", 8.8f, FontStyle.Bold);
            btnSave.Cursor = Cursors.Hand;
            btnSave.Enabled = false;
            btnSave.Click += OnSaveClick;
            bottomBar.Controls.Add(btnSave);

            lblStatus = new Label();
            lblStatus.Text = "Loading full-resolution photo...";
            lblStatus.Dock = DockStyle.Fill;
            lblStatus.ForeColor = Color.FromArgb(180, 195, 205);
            lblStatus.TextAlign = ContentAlignment.MiddleLeft;
            bottomBar.Controls.Add(lblStatus);
            lblStatus.BringToFront();

            picBox = new PictureBox();
            picBox.Dock = DockStyle.Fill;
            picBox.SizeMode = PictureBoxSizeMode.Zoom;
            picBox.BackColor = Color.FromArgb(11, 17, 21);
            if (placeholderThumb != null)
            {
                picBox.Image = (Image)placeholderThumb.Clone();
            }
            this.Controls.Add(picBox);
            picBox.BringToFront();

            this.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) this.Close();
            };
        }

        public void SetStatus(string text)
        {
            if (!this.IsDisposed) lblStatus.Text = text;
        }

        public void LoadImageFile(string filePath)
        {
            if (this.IsDisposed || !File.Exists(filePath)) return;
            try
            {
                byte[] bytes = File.ReadAllBytes(filePath);
                Image img = Image.FromStream(new MemoryStream(bytes));
                Image old = picBox.Image;
                picBox.Image = img;
                if (old != null) old.Dispose();

                currentFilePath = filePath;
                btnSave.Enabled = true;
                lblStatus.Text = string.Format("{0} x {1} px  •  Press Esc to close", img.Width, img.Height);
            }
            catch (Exception ex)
            {
                lblStatus.Text = "Could not display photo: " + ex.Message;
            }
        }

        private void OnSaveClick(object sender, EventArgs e)
        {
            if (string.IsNullOrEmpty(currentFilePath) || !File.Exists(currentFilePath)) return;
            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                string ext = Path.GetExtension(currentFilePath);
                if (string.IsNullOrEmpty(ext)) ext = ".jpg";
                sfd.FileName = "WhatsApp_Photo_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ext;
                sfd.Filter = "Image Files (*.jpg;*.png;*.webp)|*.jpg;*.png;*.webp|All Files (*.*)|*.*";
                if (sfd.ShowDialog() == DialogResult.OK)
                {
                    try
                    {
                        File.Copy(currentFilePath, sfd.FileName, true);
                        lblStatus.Text = "Saved to " + Path.GetFileName(sfd.FileName);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("Save failed: " + ex.Message, "Save Photo");
                    }
                }
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (picBox != null && picBox.Image != null)
            {
                try { picBox.Image.Dispose(); } catch { }
                picBox.Image = null;
            }
            base.OnFormClosed(e);
        }
    }

    // =========================================================================
    // SEPARATE POPUP VIDEO PLAYER WINDOW (Play/Pause + Seek + Volume Slider)
    // =========================================================================
    class VideoPlayerForm : Form
    {
        private Panel videoHostPanel;
        private WmpAxHost wmpHost;
        private object wmpOcx;
        private bool wmpReady = false;
        private bool wmpFailed = false;

        private Button btnPlayPause;
        private TrackBar seekBar;
        private Label lblTime;
        private Button btnMute;
        private TrackBar volumeBar;
        private Label lblVolPct;
        private Button btnSave;
        private Button btnExternal;
        private Label lblOverlayStatus;

        private System.Windows.Forms.Timer uiTimer;
        private bool isDraggingSeek = false;
        private bool isMuted = false;
        private int currentVolume = 80;
        private string currentFilePath = "";

        public VideoPlayerForm(string senderTitle)
        {
            this.Text = string.IsNullOrEmpty(senderTitle) ? "WhatsApp Video" : ("Video - " + senderTitle);
            this.Size = new Size(760, 520);
            this.MinimumSize = new Size(480, 340);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.BackColor = Color.Black;
            this.ForeColor = Color.White;
            this.Font = new Font("Segoe UI", 9f);
            this.KeyPreview = true;

            try { this.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            BuildControls();

            uiTimer = new System.Windows.Forms.Timer();
            uiTimer.Interval = 250;
            uiTimer.Tick += OnPlaybackTimerTick;
            uiTimer.Start();

            this.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Space)
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    TogglePlayPause();
                }
                else if (e.KeyCode == Keys.Escape)
                {
                    this.Close();
                }
            };
        }

        private void BuildControls()
        {
            // Bottom Control Bar (Seek + Play/Pause + Volume Slider + Save)
            Panel ctrlBar = new Panel();
            ctrlBar.Dock = DockStyle.Bottom;
            ctrlBar.Height = 76;
            ctrlBar.BackColor = Color.FromArgb(20, 29, 35);
            ctrlBar.Padding = new Padding(10, 4, 10, 6);
            this.Controls.Add(ctrlBar);

            // Row 1: Seek bar + time display
            Panel seekRow = new Panel();
            seekRow.Dock = DockStyle.Top;
            seekRow.Height = 28;
            ctrlBar.Controls.Add(seekRow);

            lblTime = new Label();
            lblTime.Text = "00:00 / 00:00";
            lblTime.Dock = DockStyle.Right;
            lblTime.Width = 96;
            lblTime.ForeColor = Color.FromArgb(170, 185, 195);
            lblTime.Font = new Font("Segoe UI", 8.2f);
            lblTime.TextAlign = ContentAlignment.MiddleRight;
            seekRow.Controls.Add(lblTime);

            seekBar = new TrackBar();
            seekBar.Dock = DockStyle.Fill;
            seekBar.Minimum = 0;
            seekBar.Maximum = 1000;
            seekBar.Value = 0;
            seekBar.TickStyle = TickStyle.None;
            seekBar.BackColor = Color.FromArgb(20, 29, 35);
            seekBar.Enabled = false;
            seekBar.MouseDown += delegate(object s, MouseEventArgs e) { isDraggingSeek = true; };
            seekBar.MouseUp += delegate(object s, MouseEventArgs e)
            {
                isDraggingSeek = false;
                SeekToBarValue();
            };
            seekRow.Controls.Add(seekBar);
            seekBar.BringToFront();

            // Row 2: Play/Pause | Volume Button + Volume Slider | Save + External
            Panel btnRow = new Panel();
            btnRow.Dock = DockStyle.Fill;
            btnRow.Padding = new Padding(0, 4, 0, 0);
            ctrlBar.Controls.Add(btnRow);
            btnRow.BringToFront();

            btnPlayPause = new Button();
            btnPlayPause.Text = "Play";
            btnPlayPause.SetBounds(0, 4, 86, 30);
            btnPlayPause.FlatStyle = FlatStyle.Flat;
            btnPlayPause.FlatAppearance.BorderSize = 0;
            btnPlayPause.BackColor = Color.FromArgb(37, 211, 102);
            btnPlayPause.ForeColor = Color.FromArgb(11, 20, 26);
            btnPlayPause.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            btnPlayPause.Cursor = Cursors.Hand;
            btnPlayPause.Enabled = false;
            btnPlayPause.Click += delegate(object s, EventArgs e) { TogglePlayPause(); };
            btnRow.Controls.Add(btnPlayPause);

            btnMute = new Button();
            btnMute.Text = "Vol";
            btnMute.SetBounds(98, 4, 52, 30);
            btnMute.FlatStyle = FlatStyle.Flat;
            btnMute.FlatAppearance.BorderColor = Color.FromArgb(52, 70, 82);
            btnMute.BackColor = Color.FromArgb(32, 44, 51);
            btnMute.ForeColor = Color.White;
            btnMute.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            btnMute.Cursor = Cursors.Hand;
            btnMute.Click += delegate(object s, EventArgs e) { ToggleMute(); };
            btnRow.Controls.Add(btnMute);

            volumeBar = new TrackBar();
            volumeBar.SetBounds(154, 4, 140, 30);
            volumeBar.Minimum = 0;
            volumeBar.Maximum = 100;
            volumeBar.Value = currentVolume;
            volumeBar.TickStyle = TickStyle.None;
            volumeBar.BackColor = Color.FromArgb(20, 29, 35);
            volumeBar.Scroll += delegate(object s, EventArgs e)
            {
                currentVolume = volumeBar.Value;
                if (isMuted && currentVolume > 0)
                {
                    isMuted = false;
                    ApplyMute();
                }
                ApplyVolume();
            };
            btnRow.Controls.Add(volumeBar);

            lblVolPct = new Label();
            lblVolPct.Text = currentVolume + "%";
            lblVolPct.SetBounds(296, 10, 44, 18);
            lblVolPct.ForeColor = Color.FromArgb(180, 195, 205);
            lblVolPct.Font = new Font("Segoe UI", 8.2f);
            btnRow.Controls.Add(lblVolPct);

            btnExternal = new Button();
            btnExternal.Text = "External";
            btnExternal.Width = 74;
            btnExternal.Dock = DockStyle.Right;
            btnExternal.FlatStyle = FlatStyle.Flat;
            btnExternal.FlatAppearance.BorderColor = Color.FromArgb(52, 70, 82);
            btnExternal.BackColor = Color.FromArgb(32, 44, 51);
            btnExternal.ForeColor = Color.White;
            btnExternal.Font = new Font("Segoe UI", 8.2f, FontStyle.Bold);
            btnExternal.Cursor = Cursors.Hand;
            btnExternal.Enabled = false;
            btnExternal.Click += delegate(object s, EventArgs e)
            {
                if (!string.IsNullOrEmpty(currentFilePath) && File.Exists(currentFilePath))
                {
                    try { Process.Start(currentFilePath); } catch { }
                }
            };
            btnRow.Controls.Add(btnExternal);

            Panel sp = new Panel();
            sp.Dock = DockStyle.Right;
            sp.Width = 6;
            btnRow.Controls.Add(sp);

            btnSave = new Button();
            btnSave.Text = "Save";
            btnSave.Width = 62;
            btnSave.Dock = DockStyle.Right;
            btnSave.FlatStyle = FlatStyle.Flat;
            btnSave.FlatAppearance.BorderColor = Color.FromArgb(52, 70, 82);
            btnSave.BackColor = Color.FromArgb(32, 44, 51);
            btnSave.ForeColor = Color.White;
            btnSave.Font = new Font("Segoe UI", 8.2f, FontStyle.Bold);
            btnSave.Cursor = Cursors.Hand;
            btnSave.Enabled = false;
            btnSave.Click += OnSaveVideoClick;
            btnRow.Controls.Add(btnSave);

            // Video surface area
            videoHostPanel = new Panel();
            videoHostPanel.Dock = DockStyle.Fill;
            videoHostPanel.BackColor = Color.Black;
            this.Controls.Add(videoHostPanel);
            videoHostPanel.BringToFront();

            lblOverlayStatus = new Label();
            lblOverlayStatus.Text = "Loading video from WhatsApp...";
            lblOverlayStatus.Dock = DockStyle.Fill;
            lblOverlayStatus.ForeColor = Color.FromArgb(209, 215, 219);
            lblOverlayStatus.BackColor = Color.Black;
            lblOverlayStatus.Font = new Font("Segoe UI", 10.5f);
            lblOverlayStatus.TextAlign = ContentAlignment.MiddleCenter;
            videoHostPanel.Controls.Add(lblOverlayStatus);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            EnsureWmpInitialized();
            if (!string.IsNullOrEmpty(currentFilePath))
            {
                StartPlayback(currentFilePath);
            }
        }

        private void EnsureWmpInitialized()
        {
            if (wmpReady || wmpFailed) return;
            try
            {
                wmpHost = new WmpAxHost();
                ((ISupportInitialize)wmpHost).BeginInit();
                wmpHost.Dock = DockStyle.Fill;
                wmpHost.Visible = false;
                videoHostPanel.Controls.Add(wmpHost);
                ((ISupportInitialize)wmpHost).EndInit();
                wmpHost.CreateControl();

                wmpOcx = wmpHost.GetOcx();
                if (wmpOcx == null) throw new Exception("Windows Media Player ActiveX returned null.");

                ComSet(wmpOcx, "uiMode", "none");
                ComSet(wmpOcx, "stretchToFit", true);
                ComSet(wmpOcx, "enableContextMenu", false);

                object settings = ComGet(wmpOcx, "settings");
                if (settings != null)
                {
                    ComSet(settings, "autoStart", true);
                    ComSet(settings, "volume", currentVolume);
                    ComSet(settings, "mute", false);
                }

                wmpReady = true;
            }
            catch
            {
                wmpFailed = true;
                wmpReady = false;
            }
        }

        private object ComGet(object target, string prop)
        {
            if (target == null) return null;
            return target.GetType().InvokeMember(prop, BindingFlags.GetProperty, null, target, null);
        }

        private void ComSet(object target, string prop, object value)
        {
            if (target == null) return;
            target.GetType().InvokeMember(prop, BindingFlags.SetProperty, null, target, new object[] { value });
        }

        private object ComCall(object target, string method, params object[] args)
        {
            if (target == null) return null;
            return target.GetType().InvokeMember(method, BindingFlags.InvokeMethod, null, target, args);
        }

        public void SetStatus(string text)
        {
            if (!this.IsDisposed && lblOverlayStatus != null)
            {
                lblOverlayStatus.Text = text;
                lblOverlayStatus.Visible = true;
            }
        }

        public void LoadVideoFile(string filePath)
        {
            if (this.IsDisposed || !File.Exists(filePath)) return;
            currentFilePath = filePath;
            btnSave.Enabled = true;
            btnExternal.Enabled = true;

            if (this.Visible)
            {
                EnsureWmpInitialized();
                StartPlayback(filePath);
            }
        }

        private void StartPlayback(string filePath)
        {
            if (wmpFailed || !wmpReady || wmpOcx == null)
            {
                lblOverlayStatus.Text = "Built-in Windows Media Player control unavailable.\nClick 'External' below to open the video in your default player.";
                lblOverlayStatus.Visible = true;
                return;
            }

            try
            {
                lblOverlayStatus.Visible = false;
                wmpHost.Visible = true;
                wmpHost.BringToFront();
                ComSet(wmpOcx, "URL", filePath);
                ApplyVolume();
                ApplyMute();

                btnPlayPause.Enabled = true;
                btnPlayPause.Text = "Pause";
                seekBar.Enabled = true;
            }
            catch (Exception ex)
            {
                lblOverlayStatus.Text = "Playback error: " + ex.Message + "\nTry clicking 'External' below.";
                lblOverlayStatus.Visible = true;
            }
        }

        private void TogglePlayPause()
        {
            if (!wmpReady || wmpOcx == null) return;
            try
            {
                int state = Convert.ToInt32(ComGet(wmpOcx, "playState"));
                object ctrls = ComGet(wmpOcx, "controls");
                if (ctrls == null) return;

                if (state == 3) // Playing
                {
                    ComCall(ctrls, "pause");
                    btnPlayPause.Text = "Play";
                }
                else
                {
                    ComCall(ctrls, "play");
                    btnPlayPause.Text = "Pause";
                }
            }
            catch { }
        }

        private void ToggleMute()
        {
            isMuted = !isMuted;
            ApplyMute();
        }

        private void ApplyMute()
        {
            btnMute.Text = isMuted ? "Muted" : "Vol";
            btnMute.ForeColor = isMuted ? Color.FromArgb(248, 113, 113) : Color.White;
            if (!wmpReady || wmpOcx == null) return;
            try
            {
                object settings = ComGet(wmpOcx, "settings");
                ComSet(settings, "mute", isMuted);
            }
            catch { }
        }

        private void ApplyVolume()
        {
            lblVolPct.Text = currentVolume + "%";
            if (!wmpReady || wmpOcx == null) return;
            try
            {
                object settings = ComGet(wmpOcx, "settings");
                ComSet(settings, "volume", currentVolume);
            }
            catch { }
        }

        private void SeekToBarValue()
        {
            if (!wmpReady || wmpOcx == null) return;
            try
            {
                object media = ComGet(wmpOcx, "currentMedia");
                if (media == null) return;
                double dur = Convert.ToDouble(ComGet(media, "duration"));
                if (dur <= 0) return;

                double targetSec = (seekBar.Value / 1000.0) * dur;
                object ctrls = ComGet(wmpOcx, "controls");
                ComSet(ctrls, "currentPosition", targetSec);
            }
            catch { }
        }

        private void OnPlaybackTimerTick(object sender, EventArgs e)
        {
            if (!wmpReady || wmpOcx == null || this.IsDisposed) return;
            try
            {
                int state = Convert.ToInt32(ComGet(wmpOcx, "playState"));
                btnPlayPause.Text = (state == 3) ? "Pause" : "Play";

                object ctrls = ComGet(wmpOcx, "controls");
                object media = ComGet(wmpOcx, "currentMedia");
                if (ctrls == null || media == null) return;

                double pos = Convert.ToDouble(ComGet(ctrls, "currentPosition"));
                double dur = Convert.ToDouble(ComGet(media, "duration"));
                string posStr = Convert.ToString(ComGet(ctrls, "currentPositionString")) ?? "00:00";
                string durStr = Convert.ToString(ComGet(media, "durationString")) ?? "00:00";
                if (string.IsNullOrEmpty(posStr)) posStr = "00:00";
                if (string.IsNullOrEmpty(durStr)) durStr = "00:00";

                lblTime.Text = posStr + " / " + durStr;

                if (!isDraggingSeek && dur > 0)
                {
                    int val = (int)Math.Round((pos / dur) * 1000.0);
                    if (val < 0) val = 0;
                    if (val > 1000) val = 1000;
                    seekBar.Value = val;
                }
            }
            catch { }
        }

        private void OnSaveVideoClick(object sender, EventArgs e)
        {
            if (string.IsNullOrEmpty(currentFilePath) || !File.Exists(currentFilePath)) return;
            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.FileName = "WhatsApp_Video_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".mp4";
                sfd.Filter = "MP4 Video (*.mp4)|*.mp4|All Files (*.*)|*.*";
                if (sfd.ShowDialog() == DialogResult.OK)
                {
                    try { File.Copy(currentFilePath, sfd.FileName, true); }
                    catch (Exception ex) { MessageBox.Show("Save failed: " + ex.Message, "Save Video"); }
                }
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (uiTimer != null)
            {
                uiTimer.Stop();
                uiTimer.Dispose();
                uiTimer = null;
            }
            if (wmpReady && wmpOcx != null)
            {
                try
                {
                    object ctrls = ComGet(wmpOcx, "controls");
                    if (ctrls != null) ComCall(ctrls, "stop");
                }
                catch { }
            }
            base.OnFormClosing(e);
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

            using (Pen sep = new Pen(Color.FromArgb(30, 42, 49), 1))
                g.DrawLine(sep, e.Bounds.Left + 8, e.Bounds.Bottom - 1, e.Bounds.Right - 8, e.Bounds.Bottom - 1);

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

            using (Font prevFont = new Font("Segoe UI", 8.2f, chat.IsTyping ? FontStyle.Bold : FontStyle.Regular))
            {
                string prev = string.IsNullOrEmpty(chat.Preview) ? "Click to load messages" : chat.Preview;
                Color prevCol = chat.IsTyping
                    ? Color.FromArgb(37, 211, 102)
                    : (chat.Unread > 0 ? Color.FromArgb(209, 215, 219) : Color.FromArgb(134, 150, 160));
                TextRenderer.DrawText(
                    g,
                    prev,
                    prevFont,
                    previewRect,
                    prevCol,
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
    // MSN / FACEBOOK MESSENGER STYLE FLOATING POPUP WINDOW (v3.0)
    // =========================================================================
    class MiniMessengerForm : Form
    {
        private Action onRequestSync;
        private Action<string> onSelectChat;
        private Action<string, string> onSendMessage;
        private Action<string, string, string, Image> onOpenMedia;
        private Action onOpenFullBrowser;
        private Action onOpenWhatsAppTab;
        private Action onUseHere;

        private ChatListBox chatList;
        private BufferedPanel messagesPanel;
        private Panel serverDot;
        private Label lblServerStatus;
        private Label lblActiveChat;
        private Panel contactStatusDot;
        private Label lblSubStatus;
        private TextBox txtReply;
        private Button btnSend;
        private Button btnOpenTab;
        private Button btnUseHere;
        private Label lblEmptyHint;
        private System.Windows.Forms.Timer pollTimer;

        private Dictionary<string, Image> emojiIconCache = new Dictionary<string, Image>();
        private Color serverDotColor = Color.FromArgb(37, 211, 102);
        private Color contactDotColor = Color.FromArgb(100, 116, 130);
        private bool showContactDot = false;

        private string currentActiveChat = "";
        private string lastMessagesSignature = "";
        private bool suppressListEvent = false;
        private bool hasPositionedOnce = false;

        public MiniMessengerForm(
            Action requestSyncCb,
            Action<string> selectChatCb,
            Action<string, string> sendMessageCb,
            Action<string, string, string, Image> openMediaCb,
            Action openFullBrowserCb,
            Action openWhatsAppTabCb,
            Action useHereCb)
        {
            this.onRequestSync = requestSyncCb;
            this.onSelectChat = selectChatCb;
            this.onSendMessage = sendMessageCb;
            this.onOpenMedia = openMediaCb;
            this.onOpenFullBrowser = openFullBrowserCb;
            this.onOpenWhatsAppTab = openWhatsAppTabCb;
            this.onUseHere = useHereCb;

            this.Text = "WhatsApp Mini Messenger";
            this.FormBorderStyle = FormBorderStyle.None;
            this.StartPosition = FormStartPosition.Manual;
            this.ShowInTaskbar = false;
            this.TopMost = true;
            this.Size = new Size(560, 520);
            this.MinimumSize = new Size(460, 380);
            this.BackColor = Color.FromArgb(11, 20, 26);
            this.ForeColor = Color.White;
            this.Font = new Font("Segoe UI", 9f);
            this.DoubleBuffered = true;

            try { this.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            BuildLayout();

            this.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Color.FromArgb(48, 66, 77), 1))
                    e.Graphics.DrawRectangle(p, 0, 0, this.Width - 1, this.Height - 1);
            };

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
            // 1. TOP TITLE BAR (Draggable, fixed right-button order: [Sync] [r3dfox] [_])
            Panel topBar = new Panel();
            topBar.Dock = DockStyle.Top;
            topBar.Height = 40;
            topBar.BackColor = Color.FromArgb(32, 44, 51);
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

            serverDot = new Panel();
            serverDot.SetBounds(12, 15, 10, 10);
            serverDot.Paint += delegate(object s, PaintEventArgs e)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.Clear(Color.FromArgb(32, 44, 51));
                using (SolidBrush b = new SolidBrush(serverDotColor))
                    e.Graphics.FillEllipse(b, 0, 0, 9, 9);
            };
            serverDot.MouseDown += dragHandler;
            topBar.Controls.Add(serverDot);

            Label lblBrand = new Label();
            lblBrand.Text = "WhatsApp Mini Messenger";
            lblBrand.Font = new Font("Segoe UI", 9.6f, FontStyle.Bold);
            lblBrand.ForeColor = Color.White;
            lblBrand.AutoSize = true;
            lblBrand.Location = new Point(28, 5);
            lblBrand.MouseDown += dragHandler;
            topBar.Controls.Add(lblBrand);

            lblServerStatus = new Label();
            lblServerStatus.Text = "Server: Online";
            lblServerStatus.Font = new Font("Segoe UI", 7.4f, FontStyle.Regular);
            lblServerStatus.ForeColor = Color.FromArgb(37, 211, 102);
            lblServerStatus.AutoSize = true;
            lblServerStatus.Location = new Point(28, 22);
            lblServerStatus.MouseDown += dragHandler;
            topBar.Controls.Add(lblServerStatus);

            // Explicitly anchored top-right buttons so order is always [Sync] [r3dfox] [_] and never clipped!
            Button btnClose = MakeHeaderButton("_", 32, Color.FromArgb(46, 62, 72));
            btnClose.SetBounds(topBar.Width - 38, 6, 32, 28);
            btnClose.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnClose.Click += delegate(object s, EventArgs e) { this.Hide(); };
            topBar.Controls.Add(btnClose);

            Button btnFullBrowser = MakeHeaderButton("r3dfox", 58, Color.FromArgb(46, 62, 72));
            btnFullBrowser.SetBounds(topBar.Width - 102, 6, 58, 28);
            btnFullBrowser.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnFullBrowser.Click += delegate(object s, EventArgs e)
            {
                if (this.onOpenFullBrowser != null) this.onOpenFullBrowser();
            };
            topBar.Controls.Add(btnFullBrowser);

            Button btnRefresh = MakeHeaderButton("Sync", 48, Color.FromArgb(46, 62, 72));
            btnRefresh.SetBounds(topBar.Width - 156, 6, 48, 28);
            btnRefresh.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            btnRefresh.Click += delegate(object s, EventArgs e)
            {
                lblSubStatus.Text = "Syncing with WhatsApp...";
                if (this.onRequestSync != null) this.onRequestSync();
            };
            topBar.Controls.Add(btnRefresh);

            // 2. MAIN CONTAINER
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

            // Active Chat Header (Name + Live Online/Last Seen Dot & Status)
            Panel chatHeader = new Panel();
            chatHeader.Dock = DockStyle.Top;
            chatHeader.Height = 48;
            chatHeader.BackColor = Color.FromArgb(24, 34, 41);
            rightPane.Controls.Add(chatHeader);

            lblActiveChat = new Label();
            lblActiveChat.Text = "Select a chat";
            lblActiveChat.Font = new Font("Segoe UI", 10.2f, FontStyle.Bold);
            lblActiveChat.ForeColor = Color.White;
            lblActiveChat.AutoEllipsis = true;
            lblActiveChat.SetBounds(12, 5, 355, 20);
            chatHeader.Controls.Add(lblActiveChat);

            contactStatusDot = new Panel();
            contactStatusDot.SetBounds(12, 29, 8, 8);
            contactStatusDot.Visible = false;
            contactStatusDot.Paint += delegate(object s, PaintEventArgs e)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.Clear(Color.FromArgb(24, 34, 41));
                using (SolidBrush b = new SolidBrush(contactDotColor))
                    e.Graphics.FillEllipse(b, 0, 0, 7, 7);
            };
            chatHeader.Controls.Add(contactStatusDot);

            lblSubStatus = new Label();
            lblSubStatus.Text = "Connected to background r3dfox";
            lblSubStatus.Font = new Font("Segoe UI", 8.1f);
            lblSubStatus.ForeColor = Color.FromArgb(134, 150, 160);
            lblSubStatus.AutoEllipsis = true;
            lblSubStatus.SetBounds(12, 26, 355, 17);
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
                if (!txtReply.Focused) messagesPanel.Focus();
            };
            rightPane.Controls.Add(messagesPanel);
            messagesPanel.BringToFront();

            lblEmptyHint = new Label();
            lblEmptyHint.Text = "Loading your recent WhatsApp chats...\nClick any chat on the left to read messages, view photos/videos, and reply.";
            lblEmptyHint.ForeColor = Color.FromArgb(134, 150, 160);
            lblEmptyHint.TextAlign = ContentAlignment.MiddleCenter;
            lblEmptyHint.SetBounds(20, 120, 330, 70);
            messagesPanel.Controls.Add(lblEmptyHint);

            btnOpenTab = new Button();
            btnOpenTab.Text = "Open WhatsApp in Background";
            btnOpenTab.FlatStyle = FlatStyle.Flat;
            btnOpenTab.FlatAppearance.BorderSize = 0;
            btnOpenTab.BackColor = Color.FromArgb(37, 211, 102);
            btnOpenTab.ForeColor = Color.FromArgb(11, 20, 26);
            btnOpenTab.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            btnOpenTab.SetBounds(80, 198, 210, 34);
            btnOpenTab.Visible = false;
            btnOpenTab.Cursor = Cursors.Hand;
            btnOpenTab.Click += delegate(object s, EventArgs e)
            {
                lblSubStatus.Text = "Opening WhatsApp tab...";
                if (this.onOpenWhatsAppTab != null) this.onOpenWhatsAppTab();
            };
            messagesPanel.Controls.Add(btnOpenTab);

            btnUseHere = new Button();
            btnUseHere.Text = "Use WhatsApp Here";
            btnUseHere.FlatStyle = FlatStyle.Flat;
            btnUseHere.FlatAppearance.BorderSize = 0;
            btnUseHere.BackColor = Color.FromArgb(37, 211, 102);
            btnUseHere.ForeColor = Color.FromArgb(11, 20, 26);
            btnUseHere.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
            btnUseHere.SetBounds(90, 198, 190, 34);
            btnUseHere.Visible = false;
            btnUseHere.Cursor = Cursors.Hand;
            btnUseHere.Click += delegate(object s, EventArgs e)
            {
                lblSubStatus.Text = "Reconnecting WhatsApp session here...";
                if (this.onUseHere != null) this.onUseHere();
            };
            messagesPanel.Controls.Add(btnUseHere);
        }

        private Button MakeHeaderButton(string text, int width, Color bg)
        {
            Button btn = new Button();
            btn.Text = text;
            btn.Width = width;
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderSize = 0;
            btn.BackColor = bg;
            btn.ForeColor = Color.FromArgb(225, 232, 236);
            btn.Font = new Font("Segoe UI", 8.2f, FontStyle.Bold);
            btn.Cursor = Cursors.Hand;
            return btn;
        }

        public void PositionAboveTray()
        {
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            int w = Math.Min(this.Width, area.Width - 16);
            int h = Math.Min(this.Height, area.Height - 16);
            if (w != this.Width || h != this.Height)
            {
                this.Size = new Size(w, h);
            }
            int x = Math.Max(area.Left + 8, area.Right - this.Width - 10);
            int y = Math.Max(area.Top + 8, area.Bottom - this.Height - 8);
            this.Location = new Point(x, y);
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

        public void MergeEmojiIcons(Dictionary<string, string> iconMap)
        {
            if (iconMap == null) return;
            bool addedAny = false;
            foreach (KeyValuePair<string, string> kv in iconMap)
            {
                if (string.IsNullOrEmpty(kv.Key) || string.IsNullOrEmpty(kv.Value)) continue;
                if (emojiIconCache.ContainsKey(kv.Key)) continue;
                try
                {
                    byte[] bytes = Convert.FromBase64String(kv.Value);
                    using (MemoryStream ms = new MemoryStream(bytes))
                    using (Bitmap temp = new Bitmap(ms))
                    {
                        bool hasPixels = false;
                        for (int py = 0; py < temp.Height && !hasPixels; py += 2)
                        {
                            for (int px = 0; px < temp.Width; px += 2)
                            {
                                if (temp.GetPixel(px, py).A > 24) { hasPixels = true; break; }
                            }
                        }
                        if (hasPixels)
                        {
                            emojiIconCache[kv.Key] = new Bitmap(temp);
                            addedAny = true;
                        }
                    }
                }
                catch { }
            }
            if (addedAny && messagesPanel != null && !messagesPanel.IsDisposed)
            {
                messagesPanel.Invalidate(true);
            }
        }

        private void UpdateServerBanner(string serverState, string serverLabel)
        {
            lblServerStatus.Text = string.IsNullOrEmpty(serverLabel) ? "Server: Online" : serverLabel;
            if (serverState == "offline")
            {
                serverDotColor = Color.FromArgb(239, 68, 68);
                lblServerStatus.ForeColor = Color.FromArgb(248, 113, 113);
            }
            else if (serverState == "warning" || serverState == "connecting")
            {
                serverDotColor = Color.FromArgb(245, 158, 11);
                lblServerStatus.ForeColor = Color.FromArgb(251, 191, 36);
            }
            else
            {
                serverDotColor = Color.FromArgb(37, 211, 102);
                lblServerStatus.ForeColor = Color.FromArgb(37, 211, 102);
            }
            serverDot.Invalidate();
        }

        private void UpdateContactHeaderStatus(string activeChat, string presenceText, bool isOnline, bool isTyping, int msgCount)
        {
            if (string.IsNullOrEmpty(activeChat))
            {
                lblActiveChat.Text = "Pick a Chat";
                showContactDot = false;
                contactStatusDot.Visible = false;
                lblSubStatus.Left = 12;
                lblSubStatus.ForeColor = Color.FromArgb(134, 150, 160);
                lblSubStatus.Text = "Click any contact on the left to read & reply";
                return;
            }

            currentActiveChat = activeChat;
            lblActiveChat.Text = activeChat;

            if (!string.IsNullOrEmpty(presenceText))
            {
                showContactDot = true;
                contactStatusDot.Visible = true;
                contactDotColor = (isOnline || isTyping) ? Color.FromArgb(37, 211, 102) : Color.FromArgb(134, 150, 160);
                contactStatusDot.Invalidate();

                lblSubStatus.Left = 24;
                lblSubStatus.ForeColor = (isOnline || isTyping) ? Color.FromArgb(37, 211, 102) : Color.FromArgb(165, 180, 190);
                lblSubStatus.Text = presenceText + "  •  " + msgCount + " msgs";
            }
            else
            {
                showContactDot = false;
                contactStatusDot.Visible = false;
                lblSubStatus.Left = 12;
                lblSubStatus.ForeColor = Color.FromArgb(134, 150, 160);
                lblSubStatus.Text = string.Format("Showing last {0} messages  •  Live", msgCount);
            }
        }

        public void UpdateState(
            bool whatsappOpen,
            bool loggedIn,
            bool sessionConflict,
            string serverState,
            string serverLabel,
            string activeChat,
            string activeChatStatus,
            bool activeChatOnline,
            bool activeChatTyping,
            List<ChatSummary> chats,
            List<ChatMessage> messages)
        {
            UpdateServerBanner(serverState, serverLabel);

            if (!whatsappOpen)
            {
                lblActiveChat.Text = "WhatsApp Not Open";
                contactStatusDot.Visible = false;
                lblSubStatus.Left = 12;
                lblSubStatus.ForeColor = Color.FromArgb(134, 150, 160);
                lblSubStatus.Text = "Click below to open WhatsApp Web in background";
                lblEmptyHint.Text = "WhatsApp Web isn't open in r3dfox yet.\nClick the button below to load it quietly in the background.";
                lblEmptyHint.Visible = true;
                btnOpenTab.Visible = true;
                btnUseHere.Visible = false;
                lastMessagesSignature = "";
                ClearMessageBubblesOnly();
                return;
            }

            if (!loggedIn && sessionConflict)
            {
                lblActiveChat.Text = "Open in Another Window";
                contactStatusDot.Visible = false;
                lblSubStatus.Left = 12;
                lblSubStatus.ForeColor = Color.FromArgb(251, 191, 36);
                lblSubStatus.Text = "WhatsApp is active in another tab or device";
                lblEmptyHint.Text = "WhatsApp paused here because it was opened somewhere else.\nClick below to switch it straight back here without reopening r3dfox.";
                lblEmptyHint.Visible = true;
                btnOpenTab.Visible = false;
                btnUseHere.Visible = true;
                lastMessagesSignature = "";
                ClearMessageBubblesOnly();
                return;
            }

            if (!loggedIn)
            {
                lblActiveChat.Text = "Sign In Required";
                contactStatusDot.Visible = false;
                lblSubStatus.Left = 12;
                lblSubStatus.ForeColor = Color.FromArgb(251, 191, 36);
                lblSubStatus.Text = "Click 'r3dfox' above to scan your WhatsApp QR code once";
                lblEmptyHint.Text = "WhatsApp Web is waiting for login.\nClick 'r3dfox' in the top bar to scan your QR code, then hide it again.";
                lblEmptyHint.Visible = true;
                btnOpenTab.Visible = false;
                btnUseHere.Visible = false;
                lastMessagesSignature = "";
                ClearMessageBubblesOnly();
                return;
            }

            btnOpenTab.Visible = false;
            btnUseHere.Visible = false;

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
            if (selectedIdx >= 0) chatList.SelectedIndex = selectedIdx;
            if (topIndex >= 0 && topIndex < chatList.Items.Count) chatList.TopIndex = topIndex;
            chatList.EndUpdate();
            suppressListEvent = false;

            UpdateContactHeaderStatus(activeChat, activeChatStatus, activeChatOnline, activeChatTyping, messages.Count);

            // Build signature including media thumb presence and reactions so updates always repaint cleanly
            StringBuilder sig = new StringBuilder();
            sig.Append(activeChat).Append("|").Append(messages.Count).Append("|e").Append(emojiIconCache.Count);
            for (int i = 0; i < messages.Count; i++)
            {
                ChatMessage m = messages[i];
                sig.Append("|").Append(m.FromMe ? "1" : "0")
                   .Append(":").Append(m.Time)
                   .Append(":").Append(m.Receipt)
                   .Append(":").Append(m.MediaType)
                   .Append(":").Append(m.MediaThumb != null ? m.MediaThumb.Length : 0)
                   .Append(":").Append(m.Text);
                for (int r = 0; r < m.Reactions.Count; r++)
                {
                    sig.Append("[").Append(m.Reactions[r].Emoji).Append(m.Reactions[r].Count).Append("]");
                }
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
                if (c != lblEmptyHint && c != btnOpenTab && c != btnUseHere)
                {
                    messagesPanel.Controls.RemoveAt(i);
                    c.Dispose();
                }
            }
        }

        private Image DecodeThumb(string base64)
        {
            if (string.IsNullOrEmpty(base64)) return null;
            try
            {
                byte[] bytes = Convert.FromBase64String(base64);
                return Image.FromStream(new MemoryStream(bytes));
            }
            catch
            {
                return null;
            }
        }

        private void RenderMessageBubbles(List<ChatMessage> messages)
        {
            messagesPanel.SuspendLayout();
            ClearMessageBubblesOnly();
            messagesPanel.AutoScrollPosition = new Point(0, 0);

            if (messages == null || messages.Count == 0)
            {
                lblEmptyHint.Text = string.IsNullOrEmpty(currentActiveChat)
                    ? "Click any contact on the left to read messages, view photos/videos, and reply."
                    : "No recent messages loaded yet.\nClick Sync above or select the chat again.";
                lblEmptyHint.Visible = true;
                messagesPanel.ResumeLayout();
                return;
            }

            lblEmptyHint.Visible = false;

            int availWidth = Math.Max(230, messagesPanel.ClientSize.Width - 26);
            int maxBubbleWidth = (int)(availWidth * 0.82);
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

                    bool hasVisualMedia = (m.MediaType == "photo" || m.MediaType == "video" || m.MediaType == "gif" || m.MediaType == "sticker");
                    Image thumbImg = hasVisualMedia ? DecodeThumb(m.MediaThumb) : null;

                    int previewW = 0;
                    int previewH = 0;
                    if (hasVisualMedia)
                    {
                        if (thumbImg != null)
                        {
                            int maxImgW = Math.Min(215, maxBubbleWidth - 20);
                            float scale = Math.Min((float)maxImgW / thumbImg.Width, 210f / thumbImg.Height);
                            if (scale > 1.0f) scale = 1.0f;
                            previewW = Math.Max(115, (int)(thumbImg.Width * scale));
                            previewH = Math.Max(85, (int)(thumbImg.Height * scale));
                        }
                        else
                        {
                            previewW = 190;
                            previewH = 110;
                        }
                    }

                    int innerMaxW = maxBubbleWidth - 20;
                    Size textSize = Size.Empty;
                    if (!string.IsNullOrEmpty(m.Text))
                    {
                        textSize = TextRenderer.MeasureText(
                            m.Text,
                            bodyFont,
                            new Size(innerMaxW, 10000),
                            TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix
                        );
                    }

                    int senderH = showSender ? 16 : 0;
                    int mediaBlockH = hasVisualMedia ? (previewH + 6) : 0;
                    int textBlockH = !string.IsNullOrEmpty(m.Text) ? (Math.Max(18, textSize.Height) + 2) : 0;
                    int timeW = string.IsNullOrEmpty(m.Time) ? 0 : (m.FromMe ? 76 : 54);

                    int contentW = Math.Max(Math.Max(textSize.Width, previewW), timeW + 12);
                    int bubbleW = Math.Max(Math.Min(maxBubbleWidth, contentW + 22), m.FromMe ? 104 : 92);
                    int bubbleH = 8 + senderH + mediaBlockH + textBlockH + 18;

                    RoundedBubblePanel bubble = new RoundedBubblePanel();
                    bubble.FillColor = m.FromMe ? Color.FromArgb(0, 92, 75) : Color.FromArgb(32, 44, 51);
                    bubble.BorderColor = m.FromMe ? Color.FromArgb(14, 118, 97) : Color.FromArgb(46, 62, 72);
                    bubble.CornerRadius = 9;
                    bubble.Width = bubbleW;
                    bubble.Height = bubbleH;

                    int x = m.FromMe ? Math.Max(10, availWidth - bubbleW + 4) : 10;
                    bubble.Location = new Point(x, y);

                    ContextMenu cm = new ContextMenu();
                    if (!string.IsNullOrEmpty(m.Text))
                    {
                        string copyText = m.Text;
                        cm.MenuItems.Add("Copy Message", delegate(object s, EventArgs e)
                        {
                            try { Clipboard.SetText(copyText); } catch { }
                        });
                    }
                    if (hasVisualMedia)
                    {
                        string capId = m.MediaId;
                        string capType = m.MediaType;
                        string capTitle = m.FromMe ? "You" : (string.IsNullOrEmpty(m.Sender) ? currentActiveChat : m.Sender);
                        cm.MenuItems.Add(m.MediaType == "video" || m.MediaType == "gif" ? "Play Video..." : "Open Photo...", delegate(object s, EventArgs e)
                        {
                            if (this.onOpenMedia != null) this.onOpenMedia(capId, capType, capTitle, null);
                        });
                    }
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

                    if (hasVisualMedia)
                    {
                        MediaPreviewBox mbox = new MediaPreviewBox();
                        mbox.PreviewImage = thumbImg;
                        mbox.IsVideo = (m.MediaType == "video" || m.MediaType == "gif");
                        mbox.OverlayLabel = m.MediaType == "video"
                            ? "VIDEO  •  PLAY"
                            : (m.MediaType == "gif" ? "GIF  •  PLAY" : "PHOTO  •  VIEW");
                        mbox.SetBounds(10, innerY, previewW, previewH);
                        mbox.ContextMenu = cm;

                        string capId = m.MediaId;
                        string capType = m.MediaType;
                        string capTitle = m.FromMe ? "You" : (string.IsNullOrEmpty(m.Sender) ? currentActiveChat : m.Sender);
                        MediaPreviewBox capBox = mbox;
                        mbox.Click += delegate(object s, EventArgs e)
                        {
                            if (this.onOpenMedia != null)
                            {
                                this.onOpenMedia(capId, capType, capTitle, capBox.PreviewImage);
                            }
                        };
                        bubble.Controls.Add(mbox);
                        innerY += previewH + 6;
                    }

                    if (!string.IsNullOrEmpty(m.Text))
                    {
                        Label lblBody = new Label();
                        lblBody.Text = m.Text;
                        lblBody.Font = bodyFont;
                        lblBody.ForeColor = Color.FromArgb(233, 237, 239);
                        lblBody.BackColor = Color.Transparent;
                        lblBody.SetBounds(10, innerY, bubbleW - 20, Math.Max(18, textSize.Height + 2));
                        lblBody.ContextMenu = cm;
                        bubble.Controls.Add(lblBody);
                    }

                    if (!string.IsNullOrEmpty(m.Time) || (m.FromMe && !string.IsNullOrEmpty(m.Receipt)))
                    {
                        MessageFooterControl footer = new MessageFooterControl();
                        footer.BackColor = bubble.FillColor;
                        footer.TimeText = m.Time ?? "";
                        footer.Receipt = m.Receipt ?? "";
                        footer.FromMe = m.FromMe;
                        footer.SetBounds(10, bubbleH - 18, bubbleW - 18, 14);
                        footer.ContextMenu = cm;
                        bubble.Controls.Add(footer);
                    }

                    messagesPanel.Controls.Add(bubble);

                    // Dock full-color reaction pills right under the bubble corner
                    int extraReactionSpace = 0;
                    if (m.Reactions != null && m.Reactions.Count > 0)
                    {
                        ReactionBadgePanel rBadge = new ReactionBadgePanel(m.Reactions, emojiIconCache);
                        int rx = m.FromMe ? Math.Max(10, x + bubbleW - rBadge.Width - 6) : (x + 8);
                        rBadge.Location = new Point(rx, y + bubbleH - 5);
                        messagesPanel.Controls.Add(rBadge);
                        rBadge.BringToFront();
                        extraReactionSpace = 18;
                    }

                    y += bubbleH + 8 + extraReactionSpace;
                }

                Panel padBottom = new Panel();
                padBottom.SetBounds(0, y, 10, 12);
                messagesPanel.Controls.Add(padBottom);
            }
            finally
            {
                senderFont.Dispose();
                bodyFont.Dispose();
                timeFont.Dispose();
            }

            messagesPanel.ResumeLayout();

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
            foreach (KeyValuePair<string, Image> kv in emojiIconCache)
            {
                try { kv.Value.Dispose(); } catch { }
            }
            emojiIconCache.Clear();
            base.OnFormClosing(e);
        }
    }

    // =========================================================================
    // CORNER TOAST POPUP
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

        private string mediaCacheDir;
        private Dictionary<string, MediaTransferState> pendingMedia = new Dictionary<string, MediaTransferState>();
        private int mediaReqCounter = 0;

        private uint browserPid = 0;
        private List<IntPtr> hiddenWindows = new List<IntPtr>();
        private List<ToastForm> activeToasts = new List<ToastForm>();
        private bool isHidden = false;
        private bool soundEnabled = true;
        private bool autoMinimizeToTray = true;
        private bool shuttingDown = false;

        public TrayHostContext()
        {
            serializer.MaxJsonLength = 16 * 1024 * 1024;

            mediaCacheDir = Path.Combine(Path.GetTempPath(), "WhatsAppMiniMedia");
            try
            {
                if (!Directory.Exists(mediaCacheDir)) Directory.CreateDirectory(mediaCacheDir);
            }
            catch { }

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
                delegate(string mediaId, string mediaType, string title, Image thumb) { OpenMediaPopup(mediaId, mediaType, title, thumb); },
                delegate() { ShowBrowserAndFocusWhatsApp(); },
                delegate() { SendSimpleCmd("ensure_whatsapp_tab"); },
                delegate() { SendSimpleCmd("use_here"); }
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
                ShowToast("WhatsApp Tray Test", "Click this toast to open Mini Messenger right above your tray!", soundEnabled);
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

        private void OpenMediaPopup(string mediaId, string mediaType, string senderTitle, Image placeholderThumb)
        {
            mediaReqCounter++;
            string reqId = "m_" + mediaReqCounter + "_" + Environment.TickCount;

            MediaTransferState st = new MediaTransferState();
            st.RequestId = reqId;
            st.MediaType = (mediaType == "video" || mediaType == "gif") ? "video" : "photo";

            if (st.MediaType == "video")
            {
                VideoPlayerForm vf = new VideoPlayerForm(senderTitle);
                st.ViewerForm = vf;
                vf.Show();
                vf.Activate();
            }
            else
            {
                PhotoViewerForm pf = new PhotoViewerForm(senderTitle, placeholderThumb);
                st.ViewerForm = pf;
                pf.Show();
                pf.Activate();
            }

            pendingMedia[reqId] = st;

            Dictionary<string, object> msg = new Dictionary<string, object>();
            msg["cmd"] = "request_media";
            msg["requestId"] = reqId;
            msg["mediaId"] = mediaId ?? "";
            msg["mediaType"] = mediaType ?? "photo";
            SendToExtension(msg);
        }

        private void HandleMediaStatus(string reqId, string status)
        {
            MediaTransferState st;
            if (!pendingMedia.TryGetValue(reqId, out st) || st.ViewerForm == null || st.ViewerForm.IsDisposed) return;

            PhotoViewerForm pf = st.ViewerForm as PhotoViewerForm;
            if (pf != null) pf.SetStatus(status);

            VideoPlayerForm vf = st.ViewerForm as VideoPlayerForm;
            if (vf != null) vf.SetStatus(status);
        }

        private void HandleMediaError(string reqId, string error)
        {
            MediaTransferState st;
            if (!pendingMedia.TryGetValue(reqId, out st)) return;
            pendingMedia.Remove(reqId);

            if (st.ViewerForm == null || st.ViewerForm.IsDisposed) return;
            PhotoViewerForm pf = st.ViewerForm as PhotoViewerForm;
            if (pf != null) pf.SetStatus(error);

            VideoPlayerForm vf = st.ViewerForm as VideoPlayerForm;
            if (vf != null) vf.SetStatus(error);
        }

        private string GetExtensionForMime(string mime, string mediaType)
        {
            string m = (mime ?? "").ToLowerInvariant();
            if (m.Contains("mp4")) return ".mp4";
            if (m.Contains("webm")) return ".webm";
            if (m.Contains("png")) return ".png";
            if (m.Contains("webp")) return ".webp";
            if (m.Contains("gif")) return ".gif";
            if (mediaType == "video" || mediaType == "gif") return ".mp4";
            return ".jpg";
        }

        private void HandleMediaChunk(string reqId, string mediaType, string mime, int index, int total, string data)
        {
            MediaTransferState st;
            if (!pendingMedia.TryGetValue(reqId, out st)) return;

            if (total < 1) total = 1;
            if (st.Chunks == null || st.Chunks.Length != total)
            {
                st.TotalChunks = total;
                st.Chunks = new string[total];
                st.ReceivedCount = 0;
            }
            if (!string.IsNullOrEmpty(mime)) st.Mime = mime;

            if (index >= 0 && index < total && st.Chunks[index] == null)
            {
                st.Chunks[index] = data ?? "";
                st.ReceivedCount++;
            }

            if (st.ReceivedCount < total)
            {
                int pct = (int)Math.Round((st.ReceivedCount * 100.0) / total);
                HandleMediaStatus(reqId, string.Format("Receiving media... {0}%", pct));
                return;
            }

            // All chunks received — assemble and save to temp file
            pendingMedia.Remove(reqId);
            try
            {
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < st.Chunks.Length; i++)
                {
                    if (st.Chunks[i] != null) sb.Append(st.Chunks[i]);
                }

                byte[] rawBytes = Convert.FromBase64String(sb.ToString());
                if (!Directory.Exists(mediaCacheDir)) Directory.CreateDirectory(mediaCacheDir);
                string ext = GetExtensionForMime(st.Mime, st.MediaType);
                string filePath = Path.Combine(mediaCacheDir, reqId + ext);
                File.WriteAllBytes(filePath, rawBytes);

                if (st.ViewerForm != null && !st.ViewerForm.IsDisposed)
                {
                    PhotoViewerForm pf = st.ViewerForm as PhotoViewerForm;
                    if (pf != null) pf.LoadImageFile(filePath);

                    VideoPlayerForm vf = st.ViewerForm as VideoPlayerForm;
                    if (vf != null) vf.LoadVideoFile(filePath);
                }
            }
            catch (Exception ex)
            {
                if (st.ViewerForm != null && !st.ViewerForm.IsDisposed)
                {
                    PhotoViewerForm pf = st.ViewerForm as PhotoViewerForm;
                    if (pf != null) pf.SetStatus("Decode error: " + ex.Message);

                    VideoPlayerForm vf = st.ViewerForm as VideoPlayerForm;
                    if (vf != null) vf.SetStatus("Decode error: " + ex.Message);
                }
            }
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
                    if (length <= 0 || length > 16 * 1024 * 1024) break;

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
                    else if (cmd == "media_status")
                    {
                        HandleMediaStatus(GetStr(data, "requestId"), GetStr(data, "status"));
                    }
                    else if (cmd == "media_error")
                    {
                        HandleMediaError(GetStr(data, "requestId"), GetStr(data, "error"));
                    }
                    else if (cmd == "media_chunk")
                    {
                        HandleMediaChunk(
                            GetStr(data, "requestId"),
                            GetStr(data, "mediaType"),
                            GetStr(data, "mime"),
                            GetInt(data, "index"),
                            GetInt(data, "total"),
                            GetStr(data, "data")
                        );
                    }
                    else if (cmd == "state_update")
                    {
                        bool waOpen = GetBool(data, "whatsappOpen", true);
                        bool loggedIn = GetBool(data, "loggedIn", false);
                        bool sessionConflict = GetBool(data, "sessionConflict", false);
                        string serverState = GetStr(data, "serverState");
                        string serverLabel = GetStr(data, "serverLabel");
                        string activeChat = GetStr(data, "activeChat");
                        string activeChatStatus = GetStr(data, "activeChatStatus");
                        bool activeChatOnline = GetBool(data, "activeChatOnline", false);
                        bool activeChatTyping = GetBool(data, "activeChatTyping", false);

                        // Merge color emoji PNG icons first
                        object emojiObj;
                        if (data.TryGetValue("emojiIcons", out emojiObj) && emojiObj is Dictionary<string, object>)
                        {
                            Dictionary<string, object> rawMap = (Dictionary<string, object>)emojiObj;
                            Dictionary<string, string> iconMap = new Dictionary<string, string>();
                            foreach (KeyValuePair<string, object> kv in rawMap)
                            {
                                if (kv.Value != null) iconMap[kv.Key] = Convert.ToString(kv.Value);
                            }
                            messengerForm.MergeEmojiIcons(iconMap);
                        }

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
                                cs.IsTyping = GetBool(item, "isTyping", false);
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
                                cm.Id = GetStr(item, "id");
                                cm.FromMe = GetBool(item, "fromMe", false);
                                cm.Sender = GetStr(item, "sender");
                                cm.Text = GetStr(item, "text");
                                cm.Time = GetStr(item, "time");
                                cm.Receipt = GetStr(item, "receipt");
                                cm.MediaType = GetStr(item, "mediaType");
                                cm.MediaId = GetStr(item, "mediaId");
                                cm.MediaThumb = GetStr(item, "mediaThumb");

                                object reactObj;
                                if (item.TryGetValue("reactions", out reactObj) && reactObj is ArrayList)
                                {
                                    ArrayList rArr = (ArrayList)reactObj;
                                    for (int r = 0; r < rArr.Count; r++)
                                    {
                                        Dictionary<string, object> rItem = rArr[r] as Dictionary<string, object>;
                                        if (rItem == null) continue;
                                        ReactionItem ri = new ReactionItem();
                                        ri.Emoji = GetStr(rItem, "emoji");
                                        ri.Count = Math.Max(1, GetInt(rItem, "count"));
                                        if (!string.IsNullOrEmpty(ri.Emoji)) cm.Reactions.Add(ri);
                                    }
                                }

                                msgs.Add(cm);
                            }
                        }

                        if (!messengerForm.Visible)
                        {
                            SetUnreadIndicator(totalUnread > 0);
                        }

                        messengerForm.UpdateState(
                            waOpen,
                            loggedIn,
                            sessionConflict,
                            serverState,
                            serverLabel,
                            activeChat,
                            activeChatStatus,
                            activeChatOnline,
                            activeChatTyping,
                            chats,
                            msgs
                        );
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

        private void CleanupMediaCache()
        {
            try
            {
                if (Directory.Exists(mediaCacheDir))
                {
                    string[] files = Directory.GetFiles(mediaCacheDir);
                    for (int i = 0; i < files.Length; i++)
                    {
                        try { File.Delete(files[i]); } catch { }
                    }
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

            CleanupMediaCache();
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