using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace TailRemoteManager
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }

    #region Win32 Interop
    static class NativeMethods
    {
        public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool EnumWindows(EnumWindowsProc enumProc, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowText(IntPtr hWnd, StringBuilder strText, int maxCount);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        public static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll")]
        public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        public static extern IntPtr SetParent(IntPtr hWndChild, IntPtr hWndNewParent);

        [DllImport("user32.dll")]
        public static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        public static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll")]
        public static extern bool MoveWindow(IntPtr hWnd, int X, int Y, int nWidth, int nHeight, bool bRepaint);

        [DllImport("user32.dll")]
        public static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        public static extern bool PostMessage(IntPtr hWnd, uint Msg, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll")]
        public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        public static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        public static extern bool PrintWindow(IntPtr hwnd, IntPtr hdcBlt, uint nFlags);

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        public const int GWL_STYLE = -16;
        public const int WS_CAPTION = 0x00C00000;
        public const int WS_THICKFRAME = 0x00040000;
        public const int WS_MINIMIZEBOX = 0x00020000;
        public const int WS_MAXIMIZEBOX = 0x00010000;
        public const int WS_SYSMENU = 0x00080000;
        public const int WS_CHILD = 0x40000000;
        public const int WS_POPUP = unchecked((int)0x80000000);

        public const uint SWP_NOZORDER = 0x0004;
        public const uint SWP_FRAMECHANGED = 0x0020;
        public const uint SWP_SHOWWINDOW = 0x0040;

        public const uint WM_CLOSE = 0x0010;
        public const int SW_RESTORE = 9;
        public const uint PW_RENDERFULLCONTENT = 0x00000002;

        public static string GetTitle(IntPtr hWnd)
        {
            int len = GetWindowTextLength(hWnd);
            if (len <= 0) return string.Empty;
            var sb = new StringBuilder(len + 1);
            GetWindowText(hWnd, sb, sb.Capacity);
            return sb.ToString();
        }
    }
    #endregion

    #region Data Models
    public class AppConfig
    {
        public string BrowserPath { get; set; }
        public int DefaultPort { get; set; }
        public int SidebarWidth { get; set; }
        public List<MachineGroup> Groups { get; set; }

        public AppConfig()
        {
            BrowserPath = FindDefaultBrowserPath();
            DefaultPort = 7443;
            SidebarWidth = 280;
            Groups = new List<MachineGroup>();
        }

        public static string FindDefaultBrowserPath()
        {
            string[] candidates = new[]
            {
                @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
                @"C:\Program Files\Microsoft\Edge\Application\msedge.exe",
                @"C:\Program Files\Google\Chrome\Application\chrome.exe",
                @"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe",
                @"C:\Program Files\CocCoc\Browser\Application\browser.exe"
            };
            foreach (var p in candidates)
            {
                if (File.Exists(p)) return p;
            }
            return candidates[0];
        }
    }

    public class MachineGroup
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public List<MachineEntry> Machines { get; set; }

        public MachineGroup()
        {
            Id = Guid.NewGuid().ToString("N");
            Machines = new List<MachineEntry>();
        }
    }

    public class MachineEntry
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Url { get; set; }
        public string TailscaleIp { get; set; }
        public string Os { get; set; }
        public string Note { get; set; }

        public MachineEntry()
        {
            Id = Guid.NewGuid().ToString("N");
        }
    }
    #endregion

    public class SessionTabInfo
    {
        public MachineEntry Entry { get; set; }
        public TabPage TabPage { get; set; }
        public Panel HostPanel { get; set; }
        public Label StatusLabel { get; set; }
        public IntPtr EmbeddedHwnd { get; set; }
        public int OriginalStyle { get; set; }
        public bool IsConnecting { get; set; }
        public HashSet<IntPtr> SnapshotBeforeLaunch { get; set; }
        public DateTime LaunchTime { get; set; }
        public Timer PollTimer { get; set; }
        public Timer WatchTimer { get; set; }
    }

    public class MainForm : Form
    {
        private readonly string _configPath;
        private readonly string _profileDir;
        private readonly JavaScriptSerializer _serializer = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };
        private AppConfig _config;

        private SplitContainer _split;
        private TextBox _searchBox;
        private TreeView _tree;
        private TabControl _tabs;
        private ToolStrip _toolbar;
        private StatusStrip _statusStrip;
        private ToolStripStatusLabel _statusLabel;
        private ToolStripStatusLabel _browserStatus;

        private readonly Dictionary<TabPage, SessionTabInfo> _sessions = new Dictionary<TabPage, SessionTabInfo>();

        private const string AllGroupsTag = "ALL_GROUPS";
        private TabPage _groupViewTab;
        private FlowLayoutPanel _groupFlow;
        private Label _groupTitleLabel;
        private ComboBox _thumbSizeCombo;
        private Timer _thumbTimer;
        private MachineGroup _currentViewGroup;
        private int _thumbWidth = 280;
        private int _thumbHeight = 175;
        private readonly List<ThumbnailCard> _thumbCards = new List<ThumbnailCard>();

        private class ThumbnailCard
        {
            public MachineEntry Entry { get; set; }
            public Panel CardPanel { get; set; }
            public PictureBox PreviewBox { get; set; }
            public Label StatusBadge { get; set; }
            public Label OverlayLabel { get; set; }
        }

        public MainForm()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            _configPath = Path.Combine(baseDir, "tailremote_servers.json");
            _profileDir = Path.Combine(baseDir, "BrowserProfile");

            Text = "TailRemote Manager (RDCMan Style)";
            Width = 1320;
            Height = 820;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9.5f);

            LoadConfig();
            InitializeUi();
            PopulateTree();
            UpdateStatusBar();
        }

        private void LoadConfig()
        {
            if (File.Exists(_configPath))
            {
                try
                {
                    string json = File.ReadAllText(_configPath, Encoding.UTF8);
                    _config = _serializer.Deserialize<AppConfig>(json);
                }
                catch
                {
                    _config = null;
                }
            }

            if (_config == null)
            {
                _config = new AppConfig();
                var grp = new MachineGroup { Name = "Tailscale" };
                grp.Machines.Add(new MachineEntry
                {
                    Name = "Admin-PC (Máy hiện tại)",
                    Url = "https://admin-pc-1.tailee640a.ts.net:7443",
                    TailscaleIp = "100.114.237.28",
                    Os = "windows",
                    Note = "Bấm 'Đồng bộ Tailscale' để tự động cập nhật thêm máy khác"
                });
                _config.Groups.Add(grp);
                SaveConfig();
            }

            if (string.IsNullOrEmpty(_config.BrowserPath) || !File.Exists(_config.BrowserPath))
            {
                string detected = AppConfig.FindDefaultBrowserPath();
                if (File.Exists(detected)) _config.BrowserPath = detected;
            }
            if (_config.DefaultPort <= 0) _config.DefaultPort = 7443;
        }

        private void SaveConfig()
        {
            try
            {
                if (_split != null && _split.SplitterDistance >= 180)
                    _config.SidebarWidth = _split.SplitterDistance;
                string json = _serializer.Serialize(_config);
                File.WriteAllText(_configPath, json, Encoding.UTF8);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Không thể lưu cấu hình: " + ex.Message, "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void InitializeUi()
        {
            _toolbar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Padding = new Padding(4, 2, 4, 2) };

            var btnToggle = new ToolStripButton("Ẩn/Hiện Danh sách (F9)") { DisplayStyle = ToolStripItemDisplayStyle.Text };
            btnToggle.Click += (s, e) => _split.Panel1Collapsed = !_split.Panel1Collapsed;

            var btnSync = new ToolStripButton("🔄 Đồng bộ Tailscale") { DisplayStyle = ToolStripItemDisplayStyle.Text, Font = new Font(Font, FontStyle.Bold) };
            btnSync.Click += (s, e) => SyncTailscalePeers();

            var btnAddGroup = new ToolStripButton("+ Thêm Nhóm") { DisplayStyle = ToolStripItemDisplayStyle.Text };
            btnAddGroup.Click += (s, e) => AddGroup();

            var btnAddMachine = new ToolStripButton("+ Thêm Máy") { DisplayStyle = ToolStripItemDisplayStyle.Text };
            btnAddMachine.Click += (s, e) => AddMachineToSelectedGroup();

            var btnConnect = new ToolStripButton("▶ Kết nối") { DisplayStyle = ToolStripItemDisplayStyle.Text };
            btnConnect.Click += (s, e) => ConnectSelectedNode(false);

            var btnSettings = new ToolStripButton("⚙ Cài đặt") { DisplayStyle = ToolStripItemDisplayStyle.Text };
            btnSettings.Click += (s, e) => OpenSettings();

            _toolbar.Items.AddRange(new ToolStripItem[]
            {
                btnToggle,
                new ToolStripSeparator(),
                btnSync,
                new ToolStripSeparator(),
                btnAddGroup,
                btnAddMachine,
                btnConnect,
                new ToolStripSeparator(),
                btnSettings
            });

            _split = new SplitContainer
            {
                Dock = DockStyle.Fill,
                SplitterDistance = Math.Max(200, _config.SidebarWidth),
                FixedPanel = FixedPanel.Panel1
            };

            var leftPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(6) };
            _searchBox = new TextBox { Dock = DockStyle.Top };
            SendMessageCue(_searchBox, "Tìm theo tên, URL hoặc IP...");
            _searchBox.TextChanged += (s, e) => PopulateTree(_searchBox.Text);

            _tree = new TreeView
            {
                Dock = DockStyle.Fill,
                HideSelection = false,
                ShowLines = true,
                ShowPlusMinus = true,
                ShowRootLines = true,
                FullRowSelect = true
            };
            _tree.NodeMouseDoubleClick += (s, e) =>
            {
                if (e.Node != null && e.Node.Tag is MachineEntry)
                    ConnectEntry((MachineEntry)e.Node.Tag, false);
            };
            _tree.NodeMouseClick += (s, e) =>
            {
                if (e.Button == MouseButtons.Right)
                {
                    _tree.SelectedNode = e.Node;
                }
                else if (e.Button == MouseButtons.Left && e.Node != null)
                {
                    if (e.Node.Tag as string == AllGroupsTag)
                        ShowGroupThumbnailView(null);
                    else if (e.Node.Tag is MachineGroup)
                        ShowGroupThumbnailView((MachineGroup)e.Node.Tag);
                }
            };
            _tree.AfterSelect += (s, e) => UpdateStatusBar();
            _tree.ContextMenuStrip = BuildTreeContextMenu();

            leftPanel.Controls.Add(_tree);
            leftPanel.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 6 });
            leftPanel.Controls.Add(_searchBox);
            _split.Panel1.Controls.Add(leftPanel);

            _tabs = new TabControl
            {
                Dock = DockStyle.Fill,
                DrawMode = TabDrawMode.OwnerDrawFixed,
                Padding = new Point(16, 4)
            };
            _tabs.DrawItem += Tabs_DrawItem;
            _tabs.MouseDown += Tabs_MouseDown;
            _tabs.ContextMenuStrip = BuildTabContextMenu();
            _tabs.SelectedIndexChanged += (s, e) =>
            {
                if (_groupViewTab != null && _tabs.SelectedTab == _groupViewTab)
                    RefreshThumbnails();
            };

            _tabs.TabPages.Add(CreateWelcomeTab());
            _split.Panel2.Controls.Add(_tabs);

            _thumbTimer = new Timer { Interval = 1500 };
            _thumbTimer.Tick += (s, e) =>
            {
                if (_groupViewTab != null && _tabs.SelectedTab == _groupViewTab)
                    RefreshThumbnails();
            };
            _thumbTimer.Start();

            _statusStrip = new StatusStrip();
            _statusLabel = new ToolStripStatusLabel("Sẵn sàng") { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
            _browserStatus = new ToolStripStatusLabel();
            _statusStrip.Items.AddRange(new ToolStripItem[] { _statusLabel, _browserStatus });

            Controls.Add(_split);
            Controls.Add(_toolbar);
            Controls.Add(_statusStrip);

            KeyPreview = true;
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.F9)
                {
                    _split.Panel1Collapsed = !_split.Panel1Collapsed;
                    e.Handled = true;
                }
            };

            FormClosing += MainForm_FormClosing;
        }

        private TabPage CreateWelcomeTab()
        {
            var tab = new TabPage("Hướng dẫn");
            var label = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = Color.FromArgb(70, 70, 70),
                Font = new Font("Segoe UI", 10.5f),
                Text =
                    "TAILREMOTE MANAGER (RDCMan Style)\n\n" +
                    "1. Bấm '🔄 Đồng bộ Tailscale' trên thanh công cụ để tự động lấy toàn bộ máy từ Tailscale.\n" +
                    "2. Hoặc chuột phải vào danh sách bên trái để tự thêm Nhóm / Máy (URL Tailscale hoặc LAN/VPN).\n" +
                    "3. Double-click vào tên máy để mở giao diện TailRemote nhúng thẳng vào Tab trên cửa sổ này.\n" +
                    "4. Bấm vào 'Tất cả máy - Nhóm tổng' hoặc bất kỳ Nhóm nào để Xem thu nhỏ (Thumbnail View).\n" +
                    "5. Nhấn F9 để ẩn/hiện nhanh danh sách bên trái."
            };
            tab.Controls.Add(label);
            return tab;
        }

        private ContextMenuStrip BuildTreeContextMenu()
        {
            var menu = new ContextMenuStrip();
            menu.Opening += (s, e) =>
            {
                menu.Items.Clear();
                var node = _tree.SelectedNode;
                if (node == null)
                {
                    menu.Items.Add("Thêm Nhóm mới", null, (a, b) => AddGroup());
                    return;
                }

                if (node.Tag as string == AllGroupsTag)
                {
                    menu.Items.Add("Xem dạng thu nhỏ (Thumbnail)", null, (a, b) => ShowGroupThumbnailView(null));
                    menu.Items.Add("Đồng bộ máy từ Tailscale", null, (a, b) => SyncTailscalePeers());
                    menu.Items.Add("Thêm Nhóm mới", null, (a, b) => AddGroup());
                    menu.Items.Add(new ToolStripSeparator());
                    menu.Items.Add("Kết nối tất cả máy", null, (a, b) =>
                    {
                        foreach (var g in _config.Groups)
                            foreach (var m in g.Machines)
                                ConnectEntry(m, false);
                    });
                    return;
                }

                if (node.Tag is MachineGroup)
                {
                    var grp = (MachineGroup)node.Tag;
                    menu.Items.Add("Thêm Máy vào nhóm này", null, (a, b) => AddMachine(grp));
                    menu.Items.Add("Kết nối tất cả máy trong nhóm", null, (a, b) =>
                    {
                        foreach (var m in grp.Machines) ConnectEntry(m, false);
                    });
                    menu.Items.Add(new ToolStripSeparator());
                    menu.Items.Add("Đổi tên nhóm", null, (a, b) => RenameGroup(grp));
                    menu.Items.Add("Xóa nhóm", null, (a, b) => DeleteGroup(grp));
                }
                else if (node.Tag is MachineEntry)
                {
                    var m = (MachineEntry)node.Tag;
                    var parentGrp = node.Parent != null ? node.Parent.Tag as MachineGroup : null;
                    menu.Items.Add("Kết nối (Nhúng Tab)", null, (a, b) => ConnectEntry(m, false));
                    menu.Items.Add("Mở bằng trình duyệt mặc định", null, (a, b) => ConnectEntry(m, true));
                    menu.Items.Add(new ToolStripSeparator());
                    menu.Items.Add("Chỉnh sửa thông tin", null, (a, b) => EditMachine(m));
                    if (parentGrp != null)
                        menu.Items.Add("Nhân bản", null, (a, b) => DuplicateMachine(parentGrp, m));
                    menu.Items.Add("Xóa máy", null, (a, b) => DeleteMachine(parentGrp, m));
                }
            };
            return menu;
        }

        private ContextMenuStrip BuildTabContextMenu()
        {
            var menu = new ContextMenuStrip();
            menu.Opening += (s, e) =>
            {
                menu.Items.Clear();
                var tab = _tabs.SelectedTab;
                if (tab == null || !_sessions.ContainsKey(tab))
                {
                    e.Cancel = true;
                    return;
                }
                var session = _sessions[tab];
                menu.Items.Add("Kết nối lại", null, (a, b) => ReconnectSession(session));
                menu.Items.Add("Tách ra cửa sổ rời (Pop out)", null, (a, b) => PopOutSession(session));
                menu.Items.Add("Mở bằng trình duyệt ngoài", null, (a, b) =>
                {
                    if (!string.IsNullOrEmpty(session.Entry.Url))
                        Process.Start(new ProcessStartInfo(session.Entry.Url) { UseShellExecute = true });
                });
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add("Đóng Tab", null, (a, b) => CloseSessionTab(tab, true));
            };
            return menu;
        }

        private void Tabs_DrawItem(object sender, DrawItemEventArgs e)
        {
            var tab = _tabs.TabPages[e.Index];
            var rect = e.Bounds;
            bool isSelected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;

            using (var bg = new SolidBrush(isSelected ? Color.White : Color.FromArgb(238, 238, 242)))
            {
                e.Graphics.FillRectangle(bg, rect);
            }

            bool hasClose = _sessions.ContainsKey(tab);
            string title = tab.Text;
            var textRect = new Rectangle(rect.Left + 6, rect.Top + 4, rect.Width - (hasClose ? 24 : 12), rect.Height - 6);
            TextRenderer.DrawText(e.Graphics, title, Font, textRect, Color.Black, TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter);

            if (hasClose)
            {
                var closeRect = new Rectangle(rect.Right - 18, rect.Top + (rect.Height - 14) / 2, 14, 14);
                using (var closeFont = new Font("Segoe UI", 10f, FontStyle.Bold))
                {
                    TextRenderer.DrawText(e.Graphics, "×", closeFont, closeRect, Color.FromArgb(120, 120, 120), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }
            }
        }

        private void Tabs_MouseDown(object sender, MouseEventArgs e)
        {
            for (int i = 0; i < _tabs.TabPages.Count; i++)
            {
                var tab = _tabs.TabPages[i];
                var rect = _tabs.GetTabRect(i);
                if (!rect.Contains(e.Location)) continue;

                if (_sessions.ContainsKey(tab))
                {
                    var closeRect = new Rectangle(rect.Right - 20, rect.Top + 2, 18, rect.Height - 4);
                    if ((e.Button == MouseButtons.Left && closeRect.Contains(e.Location)) || e.Button == MouseButtons.Middle)
                    {
                        CloseSessionTab(tab, true);
                        return;
                    }
                }
                if (e.Button == MouseButtons.Right)
                    _tabs.SelectedIndex = i;
                break;
            }
        }

        private void PopulateTree(string filter = "")
        {
            string q = (filter ?? string.Empty).Trim().ToLowerInvariant();
            _tree.BeginUpdate();
            _tree.Nodes.Clear();

            int total = _config.Groups.Sum(g => g.Machines.Count);
            var rootNode = new TreeNode(string.Format("Tất cả máy - Nhóm tổng ({0})", total))
            {
                Tag = AllGroupsTag,
                NodeFont = new Font(Font, FontStyle.Bold)
            };
            _tree.Nodes.Add(rootNode);

            foreach (var grp in _config.Groups)
            {
                var grpNode = new TreeNode(string.Format("{0} ({1})", grp.Name, grp.Machines.Count)) { Tag = grp };
                foreach (var m in grp.Machines)
                {
                    if (!string.IsNullOrEmpty(q))
                    {
                        bool match = (m.Name ?? "").ToLowerInvariant().Contains(q)
                                  || (m.Url ?? "").ToLowerInvariant().Contains(q)
                                  || (m.TailscaleIp ?? "").ToLowerInvariant().Contains(q)
                                  || (m.Note ?? "").ToLowerInvariant().Contains(q)
                                  || (grp.Name ?? "").ToLowerInvariant().Contains(q);
                        if (!match) continue;
                    }
                    string label = string.IsNullOrWhiteSpace(m.Name) ? m.Url : m.Name;
                    var node = new TreeNode(label) { Tag = m, ToolTipText = m.Url };
                    grpNode.Nodes.Add(node);
                }
                if (string.IsNullOrEmpty(q) || grpNode.Nodes.Count > 0)
                {
                    rootNode.Nodes.Add(grpNode);
                    grpNode.Expand();
                }
            }

            rootNode.Expand();
            _tree.EndUpdate();
        }

        #region Tailscale Sync
        private void SyncTailscalePeers()
        {
            try
            {
                var psi = new ProcessStartInfo("tailscale", "status --json")
                {
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    StandardOutputEncoding = Encoding.UTF8
                };
                string json;
                using (var proc = Process.Start(psi))
                {
                    json = proc.StandardOutput.ReadToEnd();
                    proc.WaitForExit(5000);
                    if (proc.ExitCode != 0 || string.IsNullOrWhiteSpace(json))
                    {
                        MessageBox.Show("Không chạy được 'tailscale status --json'. Hãy kiểm tra Tailscale đã đăng nhập chưa.", "Lỗi Tailscale", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                }

                var root = _serializer.Deserialize<Dictionary<string, object>>(json);
                var tsGroup = _config.Groups.FirstOrDefault(g => g.Name.Equals("Tailscale", StringComparison.OrdinalIgnoreCase));
                if (tsGroup == null)
                {
                    tsGroup = new MachineGroup { Name = "Tailscale" };
                    _config.Groups.Insert(0, tsGroup);
                }

                var existingUrls = new HashSet<string>(
                    _config.Groups.SelectMany(g => g.Machines).Select(m => (m.Url ?? "").TrimEnd('/').ToLowerInvariant())
                );

                int added = 0;
                int updated = 0;

                Action<Dictionary<string, object>, bool> processNode = (nodeObj, isSelf) =>
                {
                    if (nodeObj == null) return;
                    string os = nodeObj.ContainsKey("OS") ? Convert.ToString(nodeObj["OS"]) : "";
                    if (os.Equals("iOS", StringComparison.OrdinalIgnoreCase) || os.Equals("android", StringComparison.OrdinalIgnoreCase))
                        return;

                    string dnsName = nodeObj.ContainsKey("DNSName") ? Convert.ToString(nodeObj["DNSName"]).TrimEnd('.') : "";
                    string hostName = nodeObj.ContainsKey("HostName") ? Convert.ToString(nodeObj["HostName"]) : "";
                    bool online = nodeObj.ContainsKey("Online") && Convert.ToBoolean(nodeObj["Online"]);
                    string ip = "";
                    if (nodeObj.ContainsKey("TailscaleIPs") && nodeObj["TailscaleIPs"] is ArrayList)
                    {
                        var ips = (ArrayList)nodeObj["TailscaleIPs"];
                        if (ips.Count > 0) ip = Convert.ToString(ips[0]);
                    }

                    if (string.IsNullOrWhiteSpace(dnsName)) return;
                    string url = string.Format("https://{0}:{1}", dnsName, _config.DefaultPort);
                    string key = url.ToLowerInvariant();

                    var existing = _config.Groups.SelectMany(g => g.Machines)
                        .FirstOrDefault(m => (m.Url ?? "").TrimEnd('/').ToLowerInvariant() == key);

                    string statusText = (online ? "Online" : "Offline") + (isSelf ? " (Máy này)" : "");
                    if (existing != null)
                    {
                        existing.TailscaleIp = ip;
                        existing.Os = os;
                        existing.Note = string.Format("{0} | {1} | {2}", os, ip, statusText);
                        updated++;
                    }
                    else if (!existingUrls.Contains(key))
                    {
                        string display = string.IsNullOrWhiteSpace(hostName) ? dnsName.Split('.')[0] : hostName;
                        if (isSelf) display += " (Máy này)";
                        tsGroup.Machines.Add(new MachineEntry
                        {
                            Name = display,
                            Url = url,
                            TailscaleIp = ip,
                            Os = os,
                            Note = string.Format("{0} | {1} | {2}", os, ip, statusText)
                        });
                        existingUrls.Add(key);
                        added++;
                    }
                };

                if (root.ContainsKey("Self") && root["Self"] is Dictionary<string, object>)
                    processNode((Dictionary<string, object>)root["Self"], true);

                if (root.ContainsKey("Peer") && root["Peer"] is Dictionary<string, object>)
                {
                    var peers = (Dictionary<string, object>)root["Peer"];
                    foreach (var kv in peers)
                    {
                        if (kv.Value is Dictionary<string, object>)
                            processNode((Dictionary<string, object>)kv.Value, false);
                    }
                }

                SaveConfig();
                PopulateTree(_searchBox.Text);
                if (_groupViewTab != null && !_groupViewTab.IsDisposed) RebuildGroupCards();
                MessageBox.Show(string.Format("Đồng bộ xong!\n- Thêm mới: {0} máy\n- Cập nhật: {1} máy", added, updated), "Tailscale Sync", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Lỗi khi đồng bộ Tailscale: " + ex.Message, "Lỗi", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
        #endregion

        #region CRUD
        private void AddGroup()
        {
            string name = PromptDialog.Show("Thêm Nhóm mới", "Tên nhóm:", "Nhóm mới");
            if (string.IsNullOrWhiteSpace(name)) return;
            _config.Groups.Add(new MachineGroup { Name = name.Trim() });
            SaveConfig();
            PopulateTree(_searchBox.Text);
        }

        private void RenameGroup(MachineGroup grp)
        {
            string name = PromptDialog.Show("Đổi tên Nhóm", "Tên nhóm:", grp.Name);
            if (string.IsNullOrWhiteSpace(name)) return;
            grp.Name = name.Trim();
            SaveConfig();
            PopulateTree(_searchBox.Text);
        }

        private void DeleteGroup(MachineGroup grp)
        {
            if (MessageBox.Show(string.Format("Xóa nhóm '{0}' và toàn bộ {1} máy bên trong?", grp.Name, grp.Machines.Count), "Xác nhận", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return;
            _config.Groups.Remove(grp);
            SaveConfig();
            PopulateTree(_searchBox.Text);
        }

        private void AddMachineToSelectedGroup()
        {
            MachineGroup target = null;
            if (_tree.SelectedNode != null)
            {
                if (_tree.SelectedNode.Tag is MachineGroup) target = (MachineGroup)_tree.SelectedNode.Tag;
                else if (_tree.SelectedNode.Parent != null && _tree.SelectedNode.Parent.Tag is MachineGroup) target = (MachineGroup)_tree.SelectedNode.Parent.Tag;
            }
            if (target == null)
            {
                if (_config.Groups.Count == 0) _config.Groups.Add(new MachineGroup { Name = "Mặc định" });
                target = _config.Groups[0];
            }
            AddMachine(target);
        }

        private void AddMachine(MachineGroup grp)
        {
            using (var dlg = new MachineEditDialog(null, _config.DefaultPort))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    grp.Machines.Add(dlg.Entry);
                    SaveConfig();
                    PopulateTree(_searchBox.Text);
                }
            }
        }

        private void EditMachine(MachineEntry m)
        {
            using (var dlg = new MachineEditDialog(m, _config.DefaultPort))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    SaveConfig();
                    PopulateTree(_searchBox.Text);
                }
            }
        }

        private void DuplicateMachine(MachineGroup grp, MachineEntry m)
        {
            grp.Machines.Add(new MachineEntry
            {
                Name = m.Name + " (Copy)",
                Url = m.Url,
                TailscaleIp = m.TailscaleIp,
                Os = m.Os,
                Note = m.Note
            });
            SaveConfig();
            PopulateTree(_searchBox.Text);
        }

        private void DeleteMachine(MachineGroup grp, MachineEntry m)
        {
            if (grp == null) return;
            if (MessageBox.Show(string.Format("Xóa máy '{0}'?", m.Name), "Xác nhận", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;
            grp.Machines.Remove(m);
            SaveConfig();
            PopulateTree(_searchBox.Text);
        }
        #endregion

        #region Connection & Embedding
        private void ConnectSelectedNode(bool externalBrowser)
        {
            if (_tree.SelectedNode != null && _tree.SelectedNode.Tag is MachineEntry)
                ConnectEntry((MachineEntry)_tree.SelectedNode.Tag, externalBrowser);
            else
                MessageBox.Show("Hãy chọn một máy tính trong danh sách bên trái để kết nối.", "Thông báo", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void ConnectEntry(MachineEntry entry, bool externalBrowser)
        {
            if (string.IsNullOrWhiteSpace(entry.Url))
            {
                MessageBox.Show("Máy này chưa có URL TailRemote.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (externalBrowser)
            {
                Process.Start(new ProcessStartInfo(entry.Url) { UseShellExecute = true });
                return;
            }

            if (!File.Exists(_config.BrowserPath))
            {
                MessageBox.Show("Không tìm thấy trình duyệt (Edge/Chrome). Vui lòng vào Cài đặt để chọn đường dẫn.", "Thiếu trình duyệt", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                OpenSettings();
                return;
            }

            foreach (var kv in _sessions)
            {
                if (kv.Value.Entry.Id == entry.Id)
                {
                    _tabs.SelectedTab = kv.Key;
                    return;
                }
            }

            string tabTitle = string.IsNullOrWhiteSpace(entry.Name) ? entry.Url : entry.Name;
            var tab = new TabPage(tabTitle);
            var hostPanel = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(24, 25, 29) };
            var statusLabel = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 11f),
                Text = string.Format("Đang kết nối tới {0}\n{1}...", tabTitle, entry.Url)
            };
            hostPanel.Controls.Add(statusLabel);
            tab.Controls.Add(hostPanel);

            string procName = Path.GetFileNameWithoutExtension(_config.BrowserPath);
            var session = new SessionTabInfo
            {
                Entry = entry,
                TabPage = tab,
                HostPanel = hostPanel,
                StatusLabel = statusLabel,
                IsConnecting = true,
                SnapshotBeforeLaunch = GetBrowserWindows(procName),
                LaunchTime = DateTime.Now
            };
            hostPanel.Resize += (s, e) => ResizeEmbeddedWindow(session);

            _sessions[tab] = session;
            _tabs.TabPages.Add(tab);
            _tabs.SelectedTab = tab;
            UpdateStatusBar();

            try
            {
                Directory.CreateDirectory(_profileDir);
                string args = string.Format(
                    "--app=\"{0}\" --user-data-dir=\"{1}\" --new-window --no-first-run --no-default-browser-check",
                    entry.Url, _profileDir);
                Process.Start(new ProcessStartInfo(_config.BrowserPath, args) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                statusLabel.Text = "Lỗi khởi chạy trình duyệt: " + ex.Message;
                session.IsConnecting = false;
                return;
            }

            session.PollTimer = new Timer { Interval = 350 };
            session.PollTimer.Tick += (s, e) => PollForNewWindow(session, procName);
            session.PollTimer.Start();
        }

        private HashSet<IntPtr> GetBrowserWindows(string procName)
        {
            var set = new HashSet<IntPtr>();
            var pids = new HashSet<uint>();
            foreach (var p in Process.GetProcessesByName(procName))
            {
                try { pids.Add((uint)p.Id); } catch { }
            }

            NativeMethods.EnumWindows((hWnd, lParam) =>
            {
                if (!NativeMethods.IsWindowVisible(hWnd)) return true;
                uint pid;
                NativeMethods.GetWindowThreadProcessId(hWnd, out pid);
                if (pids.Contains(pid)) set.Add(hWnd);
                return true;
            }, IntPtr.Zero);
            return set;
        }

        private void PollForNewWindow(SessionTabInfo session, string procName)
        {
            if (session.EmbeddedHwnd != IntPtr.Zero)
            {
                session.PollTimer.Stop();
                return;
            }

            if ((DateTime.Now - session.LaunchTime).TotalSeconds > 15)
            {
                session.PollTimer.Stop();
                session.IsConnecting = false;
                session.StatusLabel.Text = "Không bắt được cửa sổ trình duyệt trong 15 giây.\nHãy thử đóng Tab và kết nối lại, hoặc chọn 'Mở bằng trình duyệt mặc định'.";
                return;
            }

            var current = GetBrowserWindows(procName);
            foreach (var hWnd in current)
            {
                if (session.SnapshotBeforeLaunch.Contains(hWnd)) continue;
                NativeMethods.RECT rc;
                if (!NativeMethods.GetWindowRect(hWnd, out rc)) continue;
                if ((rc.Right - rc.Left) < 350 || (rc.Bottom - rc.Top) < 250) continue;
                string title = NativeMethods.GetTitle(hWnd);
                if (string.IsNullOrEmpty(title)) continue;

                session.PollTimer.Stop();
                session.IsConnecting = false;
                EmbedWindowIntoSession(session, hWnd);
                return;
            }
        }

        private void EmbedWindowIntoSession(SessionTabInfo session, IntPtr hWnd)
        {
            session.EmbeddedHwnd = hWnd;
            session.OriginalStyle = NativeMethods.GetWindowLong(hWnd, NativeMethods.GWL_STYLE);

            NativeMethods.ShowWindow(hWnd, NativeMethods.SW_RESTORE);

            int newStyle = session.OriginalStyle;
            newStyle &= ~NativeMethods.WS_CAPTION;
            newStyle &= ~NativeMethods.WS_THICKFRAME;
            newStyle &= ~NativeMethods.WS_MINIMIZEBOX;
            newStyle &= ~NativeMethods.WS_MAXIMIZEBOX;
            newStyle &= ~NativeMethods.WS_SYSMENU;
            newStyle &= ~NativeMethods.WS_POPUP;
            newStyle |= NativeMethods.WS_CHILD;

            NativeMethods.SetParent(hWnd, session.HostPanel.Handle);
            NativeMethods.SetWindowLong(hWnd, NativeMethods.GWL_STYLE, newStyle);
            NativeMethods.SetWindowPos(hWnd, IntPtr.Zero, 0, 0, session.HostPanel.Width, session.HostPanel.Height,
                NativeMethods.SWP_NOZORDER | NativeMethods.SWP_FRAMECHANGED | NativeMethods.SWP_SHOWWINDOW);

            session.StatusLabel.Visible = false;
            ResizeEmbeddedWindow(session);

            session.WatchTimer = new Timer { Interval = 1000 };
            session.WatchTimer.Tick += (s, e) =>
            {
                if (session.EmbeddedHwnd != IntPtr.Zero && !NativeMethods.IsWindow(session.EmbeddedHwnd))
                {
                    session.WatchTimer.Stop();
                    session.EmbeddedHwnd = IntPtr.Zero;
                    session.StatusLabel.Text = "Phiên đã đóng.\nChuột phải vào Tab -> 'Kết nối lại' hoặc đóng Tab.";
                    session.StatusLabel.Visible = true;
                }
            };
            session.WatchTimer.Start();
        }

        private void ResizeEmbeddedWindow(SessionTabInfo session)
        {
            if (session.EmbeddedHwnd != IntPtr.Zero && NativeMethods.IsWindow(session.EmbeddedHwnd))
                NativeMethods.MoveWindow(session.EmbeddedHwnd, 0, 0, session.HostPanel.Width, session.HostPanel.Height, true);
        }

        private void ReconnectSession(SessionTabInfo session)
        {
            if (session.EmbeddedHwnd != IntPtr.Zero && NativeMethods.IsWindow(session.EmbeddedHwnd))
                NativeMethods.PostMessage(session.EmbeddedHwnd, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
            var entry = session.Entry;
            CloseSessionTab(session.TabPage, false);
            ConnectEntry(entry, false);
        }

        private void PopOutSession(SessionTabInfo session)
        {
            if (session.EmbeddedHwnd != IntPtr.Zero && NativeMethods.IsWindow(session.EmbeddedHwnd))
            {
                if (session.WatchTimer != null) session.WatchTimer.Stop();
                NativeMethods.SetParent(session.EmbeddedHwnd, IntPtr.Zero);
                NativeMethods.SetWindowLong(session.EmbeddedHwnd, NativeMethods.GWL_STYLE, session.OriginalStyle);
                NativeMethods.SetWindowPos(session.EmbeddedHwnd, IntPtr.Zero, 80, 80, 1100, 750,
                    NativeMethods.SWP_NOZORDER | NativeMethods.SWP_FRAMECHANGED | NativeMethods.SWP_SHOWWINDOW);
                session.EmbeddedHwnd = IntPtr.Zero;
            }
            CloseSessionTab(session.TabPage, false);
        }

        private void CloseSessionTab(TabPage tab, bool closeWindow)
        {
            if (!_sessions.ContainsKey(tab)) return;
            var session = _sessions[tab];
            if (session.PollTimer != null) session.PollTimer.Stop();
            if (session.WatchTimer != null) session.WatchTimer.Stop();

            if (closeWindow && session.EmbeddedHwnd != IntPtr.Zero && NativeMethods.IsWindow(session.EmbeddedHwnd))
                NativeMethods.PostMessage(session.EmbeddedHwnd, NativeMethods.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);

            _sessions.Remove(tab);
            _tabs.TabPages.Remove(tab);
            tab.Dispose();
            UpdateStatusBar();
        }
        #endregion

        #region Group Thumbnail View
        private void EnsureGroupViewTab()
        {
            if (_groupViewTab != null && !_groupViewTab.IsDisposed) return;

            _groupViewTab = new TabPage("👁 Xem thu nhỏ");
            var header = new Panel
            {
                Dock = DockStyle.Top,
                Height = 42,
                BackColor = Color.FromArgb(245, 246, 248),
                Padding = new Padding(10, 6, 10, 6)
            };

            _groupTitleLabel = new Label
            {
                AutoSize = true,
                Location = new Point(12, 11),
                Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
                ForeColor = Color.FromArgb(30, 30, 35)
            };

            var btnConnectAll = new Button
            {
                Text = "▶ Kết nối tất cả chưa mở",
                AutoSize = true,
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Location = new Point(header.Width - 360, 7)
            };
            btnConnectAll.Click += (s, e) =>
            {
                foreach (var m in GetCurrentViewMachines())
                {
                    if (FindSessionByEntry(m) == null)
                        ConnectEntry(m, false);
                }
                if (_groupViewTab != null) _tabs.SelectedTab = _groupViewTab;
            };

            var lblSize = new Label
            {
                Text = "Cỡ ô:",
                AutoSize = true,
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Location = new Point(header.Width - 170, 11)
            };

            _thumbSizeCombo = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 95,
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Location = new Point(header.Width - 115, 8)
            };
            _thumbSizeCombo.Items.AddRange(new object[] { "Nhỏ", "Vừa", "Lớn" });
            _thumbSizeCombo.SelectedIndex = 1;
            _thumbSizeCombo.SelectedIndexChanged += (s, e) =>
            {
                if (_thumbSizeCombo.SelectedIndex == 0) { _thumbWidth = 210; _thumbHeight = 135; }
                else if (_thumbSizeCombo.SelectedIndex == 1) { _thumbWidth = 280; _thumbHeight = 175; }
                else { _thumbWidth = 380; _thumbHeight = 235; }
                RebuildGroupCards();
            };

            header.Controls.AddRange(new Control[] { _groupTitleLabel, btnConnectAll, lblSize, _thumbSizeCombo });

            _groupFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                BackColor = Color.FromArgb(38, 40, 46),
                Padding = new Padding(12)
            };

            _groupViewTab.Controls.Add(_groupFlow);
            _groupViewTab.Controls.Add(header);
            _tabs.TabPages.Insert(Math.Min(1, _tabs.TabPages.Count), _groupViewTab);
        }

        private List<MachineEntry> GetCurrentViewMachines()
        {
            if (_currentViewGroup != null) return _currentViewGroup.Machines.ToList();
            return _config.Groups.SelectMany(g => g.Machines).ToList();
        }

        private SessionTabInfo FindSessionByEntry(MachineEntry entry)
        {
            if (entry == null) return null;
            foreach (var kv in _sessions)
            {
                if (kv.Value.Entry != null && kv.Value.Entry.Id == entry.Id)
                    return kv.Value;
            }
            return null;
        }

        private void ShowGroupThumbnailView(MachineGroup group)
        {
            _currentViewGroup = group;
            EnsureGroupViewTab();

            string title = group == null ? "Nhóm tổng (Tất cả máy)" : group.Name;
            _groupViewTab.Text = "👁 " + title;
            _groupTitleLabel.Text = string.Format("{0}  ({1} máy)", title, GetCurrentViewMachines().Count);

            RebuildGroupCards();
            _tabs.SelectedTab = _groupViewTab;
            RefreshThumbnails();
        }

        private void RebuildGroupCards()
        {
            if (_groupFlow == null) return;
            _groupFlow.SuspendLayout();
            foreach (var c in _thumbCards)
            {
                if (c.PreviewBox != null && c.PreviewBox.Image != null)
                {
                    c.PreviewBox.Image.Dispose();
                    c.PreviewBox.Image = null;
                }
            }
            _thumbCards.Clear();
            _groupFlow.Controls.Clear();

            foreach (var m in GetCurrentViewMachines())
            {
                var card = new Panel
                {
                    Width = _thumbWidth,
                    Height = _thumbHeight + 48,
                    Margin = new Padding(8),
                    BackColor = Color.FromArgb(52, 55, 63),
                    Cursor = Cursors.Hand
                };

                var topBar = new Panel
                {
                    Dock = DockStyle.Top,
                    Height = 28,
                    BackColor = Color.FromArgb(44, 47, 54),
                    Padding = new Padding(6, 0, 6, 0)
                };

                var lblName = new Label
                {
                    Dock = DockStyle.Fill,
                    ForeColor = Color.White,
                    Font = new Font("Segoe UI", 9f, FontStyle.Bold),
                    TextAlign = ContentAlignment.MiddleLeft,
                    AutoEllipsis = true,
                    Text = string.IsNullOrWhiteSpace(m.Name) ? m.Url : m.Name
                };

                var statusBadge = new Label
                {
                    Dock = DockStyle.Right,
                    Width = 76,
                    Font = new Font("Segoe UI", 8f, FontStyle.Bold),
                    TextAlign = ContentAlignment.MiddleRight,
                    ForeColor = Color.LightGray,
                    Text = "Chưa mở"
                };

                topBar.Controls.Add(lblName);
                topBar.Controls.Add(statusBadge);

                var preview = new PictureBox
                {
                    Dock = DockStyle.Fill,
                    SizeMode = PictureBoxSizeMode.Zoom,
                    BackColor = Color.FromArgb(24, 25, 29)
                };

                var overlay = new Label
                {
                    Dock = DockStyle.Fill,
                    TextAlign = ContentAlignment.MiddleCenter,
                    ForeColor = Color.FromArgb(165, 170, 180),
                    BackColor = Color.Transparent,
                    Font = new Font("Segoe UI", 9f),
                    Text = "Chưa kết nối\n(Bấm để mở)"
                };
                preview.Controls.Add(overlay);

                var bottomNote = new Label
                {
                    Dock = DockStyle.Bottom,
                    Height = 20,
                    ForeColor = Color.FromArgb(180, 185, 195),
                    Font = new Font("Segoe UI", 8f),
                    TextAlign = ContentAlignment.MiddleLeft,
                    Padding = new Padding(6, 0, 6, 0),
                    AutoEllipsis = true,
                    Text = string.IsNullOrWhiteSpace(m.Note) ? m.Url : m.Note
                };

                card.Controls.Add(preview);
                card.Controls.Add(bottomNote);
                card.Controls.Add(topBar);

                EventHandler openAction = (s, e) =>
                {
                    var existing = FindSessionByEntry(m);
                    if (existing != null) _tabs.SelectedTab = existing.TabPage;
                    else ConnectEntry(m, false);
                };

                card.Click += openAction;
                topBar.Click += openAction;
                lblName.Click += openAction;
                statusBadge.Click += openAction;
                preview.Click += openAction;
                overlay.Click += openAction;
                bottomNote.Click += openAction;

                _thumbCards.Add(new ThumbnailCard
                {
                    Entry = m,
                    CardPanel = card,
                    PreviewBox = preview,
                    StatusBadge = statusBadge,
                    OverlayLabel = overlay
                });
                _groupFlow.Controls.Add(card);
            }

            _groupFlow.ResumeLayout();
        }

        private void RefreshThumbnails()
        {
            foreach (var card in _thumbCards)
            {
                var session = FindSessionByEntry(card.Entry);
                if (session == null)
                {
                    card.StatusBadge.Text = "Chưa mở";
                    card.StatusBadge.ForeColor = Color.Silver;
                    card.OverlayLabel.Text = "Chưa kết nối\n(Bấm để mở)";
                    card.OverlayLabel.Visible = true;
                    if (card.PreviewBox.Image != null)
                    {
                        card.PreviewBox.Image.Dispose();
                        card.PreviewBox.Image = null;
                    }
                    continue;
                }

                if (session.IsConnecting || session.EmbeddedHwnd == IntPtr.Zero || !NativeMethods.IsWindow(session.EmbeddedHwnd))
                {
                    card.StatusBadge.Text = "Đang nối...";
                    card.StatusBadge.ForeColor = Color.Gold;
                    card.OverlayLabel.Text = "Đang kết nối...\n(Bấm để chuyển Tab)";
                    card.OverlayLabel.Visible = true;
                    continue;
                }

                card.StatusBadge.Text = "● Đang mở";
                card.StatusBadge.ForeColor = Color.LimeGreen;

                Bitmap bmp = CaptureWindowThumbnail(session.EmbeddedHwnd, _thumbWidth, _thumbHeight);
                if (bmp != null)
                {
                    var old = card.PreviewBox.Image;
                    card.PreviewBox.Image = bmp;
                    if (old != null) old.Dispose();
                    card.OverlayLabel.Visible = false;
                }
            }
        }

        private static Bitmap CaptureWindowThumbnail(IntPtr hWnd, int targetW, int targetH)
        {
            try
            {
                NativeMethods.RECT rc;
                if (!NativeMethods.GetWindowRect(hWnd, out rc)) return null;
                int srcW = rc.Right - rc.Left;
                int srcH = rc.Bottom - rc.Top;
                if (srcW <= 10 || srcH <= 10) return null;

                using (var fullBmp = new Bitmap(srcW, srcH))
                {
                    using (var g = Graphics.FromImage(fullBmp))
                    {
                        IntPtr hdc = g.GetHdc();
                        bool ok = NativeMethods.PrintWindow(hWnd, hdc, NativeMethods.PW_RENDERFULLCONTENT);
                        if (!ok) ok = NativeMethods.PrintWindow(hWnd, hdc, 0);
                        g.ReleaseHdc(hdc);
                        if (!ok) return null;
                    }

                    var thumb = new Bitmap(targetW, targetH);
                    using (var gThumb = Graphics.FromImage(thumb))
                    {
                        gThumb.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.Bilinear;
                        gThumb.DrawImage(fullBmp, 0, 0, targetW, targetH);
                    }
                    return thumb;
                }
            }
            catch
            {
                return null;
            }
        }
        #endregion

        private void OpenSettings()
        {
            using (var dlg = new SettingsDialog(_config.BrowserPath, _config.DefaultPort))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _config.BrowserPath = dlg.BrowserPath;
                    _config.DefaultPort = dlg.DefaultPort;
                    SaveConfig();
                    UpdateStatusBar();
                }
            }
        }

        private void UpdateStatusBar()
        {
            string selectedText = "Chưa chọn máy";
            if (_tree != null && _tree.SelectedNode != null)
            {
                if (_tree.SelectedNode.Tag as string == AllGroupsTag)
                {
                    int total = _config.Groups.Sum(g => g.Machines.Count);
                    selectedText = string.Format("Nhóm tổng: {0} nhóm, {1} máy", _config.Groups.Count, total);
                }
                else if (_tree.SelectedNode.Tag is MachineEntry)
                {
                    var m = (MachineEntry)_tree.SelectedNode.Tag;
                    selectedText = string.Format("Đã chọn: {0} ({1})", m.Name, m.Url);
                }
                else if (_tree.SelectedNode.Tag is MachineGroup)
                {
                    var grp = (MachineGroup)_tree.SelectedNode.Tag;
                    selectedText = string.Format("Nhóm: {0} ({1} máy)", grp.Name, grp.Machines.Count);
                }
            }
            _statusLabel.Text = string.Format("{0}   |   Đang mở: {1} tab", selectedText, _sessions.Count);

            bool exists = !string.IsNullOrEmpty(_config.BrowserPath) && File.Exists(_config.BrowserPath);
            _browserStatus.Text = exists ? "Trình duyệt: " + Path.GetFileName(_config.BrowserPath) : "Chưa tìm thấy trình duyệt!";
            _browserStatus.ForeColor = exists ? Color.DarkGreen : Color.Red;
        }

        private void MainForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            SaveConfig();
            if (_sessions.Count > 0)
            {
                var res = MessageBox.Show(
                    string.Format("Đang có {0} tab TailRemote đang mở. Đóng toàn bộ và thoát?", _sessions.Count),
                    "Xác nhận thoát",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (res != DialogResult.Yes)
                {
                    e.Cancel = true;
                    return;
                }
                foreach (var tab in _sessions.Keys.ToList())
                    CloseSessionTab(tab, true);
            }
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, string lParam);
        private static void SendMessageCue(TextBox tb, string cue)
        {
            if (tb.IsHandleCreated) SendMessage(tb.Handle, 0x1501, 0, cue);
            else tb.HandleCreated += (s, e) => SendMessage(tb.Handle, 0x1501, 0, cue);
        }
    }

    #region Dialogs
    public static class PromptDialog
    {
        public static string Show(string title, string labelText, string defaultValue)
        {
            using (var form = new Form())
            {
                form.Text = title;
                form.Width = 380;
                form.Height = 155;
                form.FormBorderStyle = FormBorderStyle.FixedDialog;
                form.MaximizeBox = false;
                form.MinimizeBox = false;
                form.StartPosition = FormStartPosition.CenterParent;

                var lbl = new Label { Left = 14, Top = 14, Width = 330, Text = labelText };
                var txt = new TextBox { Left = 14, Top = 38, Width = 334, Text = defaultValue ?? "" };
                var ok = new Button { Text = "Lưu", Left = 188, Top = 76, Width = 75, DialogResult = DialogResult.OK };
                var cancel = new Button { Text = "Hủy", Left = 273, Top = 76, Width = 75, DialogResult = DialogResult.Cancel };

                form.Controls.AddRange(new Control[] { lbl, txt, ok, cancel });
                form.AcceptButton = ok;
                form.CancelButton = cancel;

                return form.ShowDialog() == DialogResult.OK ? txt.Text : null;
            }
        }
    }

    public class MachineEditDialog : Form
    {
        public MachineEntry Entry { get; private set; }
        private TextBox _txtName, _txtUrl, _txtNote;

        public MachineEditDialog(MachineEntry existing, int defaultPort)
        {
            Entry = existing ?? new MachineEntry();
            Text = existing == null ? "Thêm Máy mới" : "Chỉnh sửa Máy";
            Width = 460;
            Height = 250;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Segoe UI", 9.5f);

            int y = 16;
            Controls.Add(new Label { Left = 16, Top = y + 3, Width = 100, Text = "Tên gợi nhớ:" });
            _txtName = new TextBox { Left = 120, Top = y, Width = 310, Text = Entry.Name };
            Controls.Add(_txtName);

            y += 36;
            Controls.Add(new Label { Left = 16, Top = y + 3, Width = 100, Text = "URL TailRemote:" });
            _txtUrl = new TextBox { Left = 120, Top = y, Width = 310, Text = string.IsNullOrEmpty(Entry.Url) ? string.Format("https://ten-may.ts.net:{0}", defaultPort) : Entry.Url };
            Controls.Add(_txtUrl);

            y += 36;
            Controls.Add(new Label { Left = 16, Top = y + 3, Width = 100, Text = "Ghi chú:" });
            _txtNote = new TextBox { Left = 120, Top = y, Width = 310, Height = 54, Multiline = true, Text = Entry.Note };
            Controls.Add(_txtNote);

            var ok = new Button { Text = "Lưu", Left = 264, Top = 168, Width = 80 };
            ok.Click += (s, e) =>
            {
                string url = _txtUrl.Text.Trim();
                if (string.IsNullOrWhiteSpace(url))
                {
                    MessageBox.Show("Vui lòng nhập URL TailRemote.", "Thiếu thông tin", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (!url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) && !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                    url = "https://" + url;

                Entry.Name = _txtName.Text.Trim();
                Entry.Url = url;
                Entry.Note = _txtNote.Text.Trim();
                DialogResult = DialogResult.OK;
                Close();
            };

            var cancel = new Button { Text = "Hủy", Left = 350, Top = 168, Width = 80, DialogResult = DialogResult.Cancel };
            Controls.AddRange(new Control[] { ok, cancel });
            AcceptButton = ok;
            CancelButton = cancel;
        }
    }

    public class SettingsDialog : Form
    {
        public string BrowserPath { get; private set; }
        public int DefaultPort { get; private set; }
        private TextBox _txtPath;
        private NumericUpDown _numPort;

        public SettingsDialog(string currentPath, int currentPort)
        {
            Text = "Cài đặt TailRemote Manager";
            Width = 530;
            Height = 200;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Segoe UI", 9.5f);

            Controls.Add(new Label { Left = 16, Top = 16, Width = 480, Text = "Trình duyệt nhúng (Edge / Chrome / Cốc Cốc):" });
            _txtPath = new TextBox { Left = 16, Top = 40, Width = 395, Text = currentPath };
            var browse = new Button { Left = 418, Top = 38, Width = 80, Text = "Chọn..." };
            browse.Click += (s, e) =>
            {
                using (var ofd = new OpenFileDialog { Filter = "Executable (*.exe)|*.exe" })
                {
                    if (ofd.ShowDialog(this) == DialogResult.OK) _txtPath.Text = ofd.FileName;
                }
            };

            Controls.Add(new Label { Left = 16, Top = 80, Width = 160, Text = "Cổng TailRemote mặc định:" });
            _numPort = new NumericUpDown { Left = 180, Top = 77, Width = 90, Minimum = 1, Maximum = 65535, Value = currentPort > 0 ? currentPort : 7443 };

            var ok = new Button { Text = "Lưu", Left = 330, Top = 118, Width = 80 };
            ok.Click += (s, e) =>
            {
                BrowserPath = _txtPath.Text.Trim();
                DefaultPort = (int)_numPort.Value;
                DialogResult = DialogResult.OK;
                Close();
            };
            var cancel = new Button { Text = "Hủy", Left = 418, Top = 118, Width = 80, DialogResult = DialogResult.Cancel };

            Controls.AddRange(new Control[] { _txtPath, browse, _numPort, ok, cancel });
            AcceptButton = ok;
            CancelButton = cancel;
        }
    }
    #endregion
}
