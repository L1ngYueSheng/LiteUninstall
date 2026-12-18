using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace LiteUninstall
{
    internal sealed class BufferedListView : ListView
    {
        public BufferedListView()
        {
            DoubleBuffered = true;
        }
    }

    internal sealed class MainForm : Form
    {
        private readonly TrayAppContext _appContext;
        private readonly AppConfig _config;
        private List<InstalledApp> _allApps;
        private bool _suppressUiEvents;
        private int _scanGeneration;
        private bool _isScanning;
        private long _lastScanElapsedMs;

        private int _sortColumn = 0;
        private SortOrder _sortOrder = SortOrder.Ascending;

        // UI Controls
        private Panel _topPanel;
        private Panel _barPanel;
        private Panel _bottomPanel;

        private Label _lblSummary;
        private Label _lblBreakdown;
        private Label _lblMemory;
        private Label _lblAdminStatus;
        private Button _btnElevate;

        private ComboBox _cmbFilter;
        private TextBox _txtSearch;
        private Button _btnUninstall;
        private Button _btnForceUninstall;
        private Button _btnScanLeftovers;
        private Button _btnRefresh;

        private BufferedListView _listApps;
        private ImageList _itemImageList;
        private readonly List<Bitmap> _iconBitmaps = new List<Bitmap>();

        private CheckBox _chkAutoScanLeftovers;
        private CheckBox _chkMoveToRecycleBin;
        private CheckBox _chkShowSystem;
        private CheckBox _chkCloseToTray;
        private Button _btnExport;
        private Button _btnHistory;
        private Button _btnTrimMem;

        private Label _lblStatus;
        private System.Windows.Forms.Timer _memRefreshTimer;

        private ContextMenuStrip _appMenu;
        private ToolStripMenuItem _miUninstall;
        private ToolStripMenuItem _miQuietUninstall;
        private ToolStripMenuItem _miForceUninstall;
        private ToolStripMenuItem _miScanLeftovers;
        private ToolStripMenuItem _miRemoveEntry;
        private ToolStripMenuItem _miDetails;
        private ToolStripMenuItem _miOpenDir;
        private ToolStripMenuItem _miOpenReg;
        private ToolStripMenuItem _miVisitSite;
        private ToolStripMenuItem _miSearchOnline;
        private ToolStripMenuItem _miCopyInfo;

        public MainForm(TrayAppContext appContext, AppConfig config)
        {
            _appContext = appContext;
            _config = config;
            _allApps = new List<InstalledApp>();

            Text = "LiteUninstall 轻卸 · 轻量低占用软件卸载工具";
            Font = new Font("Microsoft YaHei UI", 9F);
            ClientSize = new Size(1020, 650);
            MinimumSize = new Size(920, 560);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(247, 249, 252);
            ShowIcon = true;
            ShowInTaskbar = true;
            KeyPreview = true;
            Icon = IconFactory.GetWindowIcon();

            BuildLayout();
            SyncConfigToControls();
            UpdateMemoryAndAdminBanner();

            _memRefreshTimer = new System.Windows.Forms.Timer();
            _memRefreshTimer.Interval = 3000;
            _memRefreshTimer.Tick += delegate { UpdateMemoryAndAdminBanner(); };
            _memRefreshTimer.Start();
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            RefreshAppsAsync();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.F5)
            {
                RefreshAppsAsync();
                e.Handled = true;
            }
            else if (e.Control && e.KeyCode == Keys.F)
            {
                _txtSearch.Focus();
                _txtSearch.SelectAll();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Delete && _listApps.Focused)
            {
                InstalledApp app = GetSelectedApp();
                if (app != null)
                {
                    PerformUninstall(app, false);
                    e.Handled = true;
                }
            }
            base.OnKeyDown(e);
        }

        private void BuildLayout()
        {
            SuspendLayout();

            // Top summary panel
            _topPanel = new Panel();
            _topPanel.Dock = DockStyle.Top;
            _topPanel.Width = ClientSize.Width;
            _topPanel.Height = 64;
            _topPanel.BackColor = Color.White;
            _topPanel.SizeChanged += delegate { LayoutHeader(); };
            _topPanel.VisibleChanged += delegate { LayoutHeader(); };

            _lblSummary = new Label();
            _lblSummary.Text = "正在扫描已安装软件...";
            _lblSummary.Font = new Font("Microsoft YaHei UI", 12.5F, FontStyle.Bold);
            _lblSummary.ForeColor = Color.FromArgb(14, 108, 178);
            _lblSummary.Location = new Point(14, 10);
            _lblSummary.Size = new Size(490, 26);

            _lblBreakdown = new Label();
            _lblBreakdown.Text = "支持桌面程序 (64/32位)、微软商店应用 (UWP) 与智能残留深度清理";
            _lblBreakdown.ForeColor = Color.DimGray;
            _lblBreakdown.Location = new Point(16, 37);
            _lblBreakdown.Size = new Size(540, 20);

            _lblMemory = new Label();
            _lblMemory.Text = "内存占用: --";
            _lblMemory.ForeColor = Color.FromArgb(16, 138, 118);
            _lblMemory.TextAlign = ContentAlignment.MiddleRight;
            _lblMemory.Size = new Size(210, 20);

            _lblAdminStatus = new Label();
            _lblAdminStatus.Text = "权限: 普通用户";
            _lblAdminStatus.ForeColor = Color.DimGray;
            _lblAdminStatus.TextAlign = ContentAlignment.MiddleRight;
            _lblAdminStatus.Size = new Size(210, 20);

            _btnElevate = new Button();
            _btnElevate.Text = "管理员提权";
            _btnElevate.FlatStyle = FlatStyle.System;
            _btnElevate.Size = new Size(108, 30);
            _btnElevate.Click += OnElevateClick;

            _topPanel.Controls.Add(_lblSummary);
            _topPanel.Controls.Add(_lblBreakdown);
            _topPanel.Controls.Add(_lblMemory);
            _topPanel.Controls.Add(_lblAdminStatus);
            _topPanel.Controls.Add(_btnElevate);

            // Toolbar panel
            _barPanel = new Panel();
            _barPanel.Dock = DockStyle.Top;
            _barPanel.Width = ClientSize.Width;
            _barPanel.Height = 46;
            _barPanel.BackColor = Color.FromArgb(241, 245, 249);
            _barPanel.SizeChanged += delegate { LayoutToolbar(); };
            _barPanel.VisibleChanged += delegate { LayoutToolbar(); };

            Label lblFilter = new Label();
            lblFilter.Text = "分类:";
            lblFilter.Location = new Point(14, 14);
            lblFilter.Size = new Size(38, 20);

            _cmbFilter = new ComboBox();
            _cmbFilter.DropDownStyle = ComboBoxStyle.DropDownList;
            _cmbFilter.Location = new Point(54, 10);
            _cmbFilter.Size = new Size(146, 24);
            _cmbFilter.Items.AddRange(new object[]
            {
                "桌面程序 (Win32)",
                "微软商店应用 (UWP)",
                "全部已安装",
                "异常/失效条目"
            });
            _cmbFilter.SelectedIndex = 0;
            _cmbFilter.SelectedIndexChanged += delegate { PopulateAppList(); };

            Label lblSearch = new Label();
            lblSearch.Text = "搜索:";
            lblSearch.Location = new Point(210, 14);
            lblSearch.Size = new Size(38, 20);

            _txtSearch = new TextBox();
            _txtSearch.Location = new Point(250, 11);
            _txtSearch.Size = new Size(210, 24);
            _txtSearch.TextChanged += delegate { PopulateAppList(); };

            _btnUninstall = new Button();
            _btnUninstall.Text = "卸载";
            _btnUninstall.BackColor = Color.FromArgb(14, 108, 178);
            _btnUninstall.ForeColor = Color.White;
            _btnUninstall.FlatStyle = FlatStyle.Flat;
            _btnUninstall.FlatAppearance.BorderSize = 0;
            _btnUninstall.Size = new Size(74, 28);
            _btnUninstall.Click += delegate
            {
                InstalledApp app = GetSelectedApp();
                if (app != null)
                {
                    PerformUninstall(app, false);
                }
                else
                {
                    MessageBox.Show("请先在列表中选择一个软件条目。", "LiteUninstall 提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            };

            _btnForceUninstall = new Button();
            _btnForceUninstall.Text = "强制卸载";
            _btnForceUninstall.Size = new Size(84, 28);
            _btnForceUninstall.Click += delegate
            {
                InstalledApp app = GetSelectedApp();
                if (app != null)
                {
                    PerformForceUninstall(app);
                }
                else
                {
                    MessageBox.Show("请先在列表中选择一个软件条目。", "LiteUninstall 提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            };

            _btnScanLeftovers = new Button();
            _btnScanLeftovers.Text = "扫描残留";
            _btnScanLeftovers.Size = new Size(84, 28);
            _btnScanLeftovers.Click += delegate
            {
                InstalledApp app = GetSelectedApp();
                if (app != null)
                {
                    PerformScanLeftovers(app, false);
                }
                else
                {
                    MessageBox.Show("请先在列表中选择一个软件条目。", "LiteUninstall 提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            };

            _btnRefresh = new Button();
            _btnRefresh.Text = "刷新";
            _btnRefresh.BackColor = Color.FromArgb(16, 148, 128);
            _btnRefresh.ForeColor = Color.White;
            _btnRefresh.FlatStyle = FlatStyle.Flat;
            _btnRefresh.FlatAppearance.BorderSize = 0;
            _btnRefresh.Size = new Size(74, 28);
            _btnRefresh.Click += delegate { RefreshAppsAsync(); };

            _barPanel.Controls.Add(lblFilter);
            _barPanel.Controls.Add(_cmbFilter);
            _barPanel.Controls.Add(lblSearch);
            _barPanel.Controls.Add(_txtSearch);
            _barPanel.Controls.Add(_btnUninstall);
            _barPanel.Controls.Add(_btnForceUninstall);
            _barPanel.Controls.Add(_btnScanLeftovers);
            _barPanel.Controls.Add(_btnRefresh);

            // Bottom panel
            _bottomPanel = new Panel();
            _bottomPanel.Dock = DockStyle.Bottom;
            _bottomPanel.Width = ClientSize.Width;
            _bottomPanel.Height = 68;
            _bottomPanel.BackColor = Color.White;
            _bottomPanel.SizeChanged += delegate { LayoutFooter(); };
            _bottomPanel.VisibleChanged += delegate { LayoutFooter(); };

            _chkAutoScanLeftovers = new CheckBox();
            _chkAutoScanLeftovers.Text = "卸载后自动扫描残留";
            _chkAutoScanLeftovers.AutoSize = true;
            _chkAutoScanLeftovers.Location = new Point(14, 10);
            _chkAutoScanLeftovers.CheckedChanged += OnSettingCheckChanged;

            _chkMoveToRecycleBin = new CheckBox();
            _chkMoveToRecycleBin.Text = "删除残留进回收站";
            _chkMoveToRecycleBin.AutoSize = true;
            _chkMoveToRecycleBin.Location = new Point(176, 10);
            _chkMoveToRecycleBin.CheckedChanged += OnSettingCheckChanged;

            _chkShowSystem = new CheckBox();
            _chkShowSystem.Text = "显示系统组件与更新";
            _chkShowSystem.AutoSize = true;
            _chkShowSystem.Location = new Point(328, 10);
            _chkShowSystem.CheckedChanged += OnShowSystemChanged;

            _chkCloseToTray = new CheckBox();
            _chkCloseToTray.Text = "关闭窗口驻留托盘";
            _chkCloseToTray.AutoSize = true;
            _chkCloseToTray.Location = new Point(490, 10);
            _chkCloseToTray.CheckedChanged += OnSettingCheckChanged;

            _btnExport = new Button();
            _btnExport.Text = "导出列表";
            _btnExport.Size = new Size(82, 26);
            _btnExport.Click += OnExportClick;

            _btnHistory = new Button();
            _btnHistory.Text = "操作记录";
            _btnHistory.Size = new Size(82, 26);
            _btnHistory.Click += delegate
            {
                using (HistoryDialog dlg = new HistoryDialog(_config))
                {
                    dlg.ShowDialog(this);
                }
            };

            _btnTrimMem = new Button();
            _btnTrimMem.Text = "释放内存";
            _btnTrimMem.Size = new Size(82, 26);
            _btnTrimMem.Click += delegate
            {
                _appContext.TrimMemory();
                UpdateMemoryAndAdminBanner();
                _lblStatus.Text = "已整理托管堆并裁剪当前进程工作集内存。";
            };

            _lblStatus = new Label();
            _lblStatus.Text = "就绪 | 双击或右键软件条目即可卸载、强制卸载或定位位置。";
            _lblStatus.ForeColor = Color.FromArgb(55, 65, 81);
            _lblStatus.Location = new Point(14, 41);
            _lblStatus.Size = new Size(760, 20);

            _bottomPanel.Controls.Add(_chkAutoScanLeftovers);
            _bottomPanel.Controls.Add(_chkMoveToRecycleBin);
            _bottomPanel.Controls.Add(_chkShowSystem);
            _bottomPanel.Controls.Add(_chkCloseToTray);
            _bottomPanel.Controls.Add(_btnExport);
            _bottomPanel.Controls.Add(_btnHistory);
            _bottomPanel.Controls.Add(_btnTrimMem);
            _bottomPanel.Controls.Add(_lblStatus);

            // Main ListView
            _listApps = new BufferedListView();
            _listApps.Dock = DockStyle.Fill;
            _listApps.View = View.Details;
            _listApps.BorderStyle = BorderStyle.None;
            _listApps.FullRowSelect = true;
            _listApps.GridLines = true;
            _listApps.HideSelection = false;
            _listApps.MultiSelect = false;
            _listApps.Columns.Add("程序名称 ▲", 290);
            _listApps.Columns.Add("大小", 96, HorizontalAlignment.Right);
            _listApps.Columns.Add("安装日期", 104);
            _listApps.Columns.Add("发布者", 200);
            _listApps.Columns.Add("版本", 120);
            _listApps.Columns.Add("类型", 96);
            _listApps.ColumnClick += OnListColumnClick;
            _listApps.SelectedIndexChanged += delegate { UpdateActionButtons(); };
            _listApps.DoubleClick += delegate
            {
                InstalledApp app = GetSelectedApp();
                if (app != null)
                {
                    PerformUninstall(app, false);
                }
            };

            BuildContextMenu();
            _listApps.ContextMenuStrip = _appMenu;

            Controls.Add(_listApps);
            Controls.Add(_bottomPanel);
            Controls.Add(_barPanel);
            Controls.Add(_topPanel);

            LayoutHeader();
            LayoutToolbar();
            LayoutFooter();
            ResumeLayout(false);
        }

        private void BuildContextMenu()
        {
            _appMenu = new ContextMenuStrip();

            _miUninstall = new ToolStripMenuItem("卸载...");
            _miUninstall.Font = new Font(_miUninstall.Font, FontStyle.Bold);
            _miUninstall.Click += delegate
            {
                InstalledApp app = GetSelectedApp();
                if (app != null)
                {
                    PerformUninstall(app, false);
                }
            };

            _miQuietUninstall = new ToolStripMenuItem("静默卸载");
            _miQuietUninstall.Click += delegate
            {
                InstalledApp app = GetSelectedApp();
                if (app != null)
                {
                    PerformUninstall(app, true);
                }
            };

            _miForceUninstall = new ToolStripMenuItem("强制卸载（深度清理残留）");
            _miForceUninstall.Click += delegate
            {
                InstalledApp app = GetSelectedApp();
                if (app != null)
                {
                    PerformForceUninstall(app);
                }
            };

            _miScanLeftovers = new ToolStripMenuItem("仅扫描并清理残留...");
            _miScanLeftovers.Click += delegate
            {
                InstalledApp app = GetSelectedApp();
                if (app != null)
                {
                    PerformScanLeftovers(app, false);
                }
            };

            _miRemoveEntry = new ToolStripMenuItem("仅移除列表条目");
            _miRemoveEntry.Click += delegate
            {
                InstalledApp app = GetSelectedApp();
                if (app != null)
                {
                    PerformRemoveEntryOnly(app);
                }
            };

            _miDetails = new ToolStripMenuItem("查看详细信息...");
            _miDetails.Click += delegate
            {
                InstalledApp app = GetSelectedApp();
                if (app != null)
                {
                    using (AppDetailsDialog dlg = new AppDetailsDialog(app))
                    {
                        dlg.ShowDialog(this);
                    }
                }
            };

            _miOpenDir = new ToolStripMenuItem("打开安装文件夹");
            _miOpenDir.Click += delegate
            {
                InstalledApp app = GetSelectedApp();
                if (app != null && !ConfigStore.OpenFolderInExplorer(app.InstallLocation))
                {
                    MessageBox.Show("安装目录不存在或未提供路径。", "LiteUninstall 提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            };

            _miOpenReg = new ToolStripMenuItem("定位注册表项");
            _miOpenReg.Click += delegate
            {
                InstalledApp app = GetSelectedApp();
                if (app != null)
                {
                    ConfigStore.OpenRegeditAt(app.RegistryFullPath);
                }
            };

            _miVisitSite = new ToolStripMenuItem("访问软件官网");
            _miVisitSite.Click += delegate
            {
                InstalledApp app = GetSelectedApp();
                if (app != null)
                {
                    string url = !string.IsNullOrEmpty(app.UrlInfoAbout) ? app.UrlInfoAbout : app.HelpLink;
                    if (!ConfigStore.OpenUrl(url))
                    {
                        MessageBox.Show("该软件未提供有效的官网链接。", "LiteUninstall 提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                }
            };

            _miSearchOnline = new ToolStripMenuItem("在线搜索该软件");
            _miSearchOnline.Click += delegate
            {
                InstalledApp app = GetSelectedApp();
                if (app != null)
                {
                    string q = Uri.EscapeDataString(app.DisplayName + " " + app.Publisher);
                    ConfigStore.OpenUrl("https://www.bing.com/search?q=" + q);
                }
            };

            _miCopyInfo = new ToolStripMenuItem("复制名称与安装路径");
            _miCopyInfo.Click += delegate
            {
                InstalledApp app = GetSelectedApp();
                if (app != null)
                {
                    try
                    {
                        string text = app.DisplayName +
                            (!string.IsNullOrEmpty(app.DisplayVersion) ? " (" + app.DisplayVersion + ")" : string.Empty) +
                            "\r\n安装路径: " + (string.IsNullOrEmpty(app.InstallLocation) ? "--" : app.InstallLocation) +
                            "\r\n注册表: " + app.RegistryFullPath;
                        Clipboard.SetText(text);
                        _lblStatus.Text = "已复制“" + app.DisplayName + "”的名称与路径。";
                    }
                    catch
                    {
                        // Ignore clipboard failures
                    }
                }
            };

            _appMenu.Items.Add(_miUninstall);
            _appMenu.Items.Add(_miQuietUninstall);
            _appMenu.Items.Add(_miForceUninstall);
            _appMenu.Items.Add(_miScanLeftovers);
            _appMenu.Items.Add(_miRemoveEntry);
            _appMenu.Items.Add(new ToolStripSeparator());
            _appMenu.Items.Add(_miDetails);
            _appMenu.Items.Add(_miOpenDir);
            _appMenu.Items.Add(_miOpenReg);
            _appMenu.Items.Add(_miVisitSite);
            _appMenu.Items.Add(_miSearchOnline);
            _appMenu.Items.Add(_miCopyInfo);
            _appMenu.Opening += OnContextMenuOpening;
        }

        private void LayoutHeader()
        {
            int w = _topPanel.ClientSize.Width;
            int rightMargin = 14;
            _btnElevate.Location = new Point(w - rightMargin - _btnElevate.Width, 17);
            int labelRight = _btnElevate.Visible ? _btnElevate.Left - 10 : w - rightMargin;
            _lblMemory.Location = new Point(labelRight - _lblMemory.Width, 11);
            _lblAdminStatus.Location = new Point(labelRight - _lblAdminStatus.Width, 35);
        }

        private void LayoutToolbar()
        {
            int w = _barPanel.ClientSize.Width;
            int rightMargin = 14;
            _btnRefresh.Location = new Point(w - rightMargin - _btnRefresh.Width, 9);
            _btnScanLeftovers.Location = new Point(_btnRefresh.Left - 8 - _btnScanLeftovers.Width, 9);
            _btnForceUninstall.Location = new Point(_btnScanLeftovers.Left - 8 - _btnForceUninstall.Width, 9);
            _btnUninstall.Location = new Point(_btnForceUninstall.Left - 8 - _btnUninstall.Width, 9);

            int searchMaxRight = _btnUninstall.Left - 14;
            int searchW = Math.Max(120, Math.Min(320, searchMaxRight - _txtSearch.Left));
            _txtSearch.Width = searchW;
        }

        private void LayoutFooter()
        {
            int w = _bottomPanel.ClientSize.Width;
            int rightMargin = 14;
            _btnTrimMem.Location = new Point(w - rightMargin - _btnTrimMem.Width, 8);
            _btnHistory.Location = new Point(_btnTrimMem.Left - 8 - _btnHistory.Width, 8);
            _btnExport.Location = new Point(_btnHistory.Left - 8 - _btnExport.Width, 8);
            _lblStatus.Width = Math.Max(200, w - 28);
        }

        public void SyncConfigToControls()
        {
            _suppressUiEvents = true;
            try
            {
                _chkAutoScanLeftovers.Checked = _config.AutoScanLeftoversAfterUninstall;
                _chkMoveToRecycleBin.Checked = _config.MoveLeftoversToRecycleBin;
                _chkShowSystem.Checked = _config.ShowSystemComponents;
                _chkCloseToTray.Checked = _config.CloseToTray;
            }
            finally
            {
                _suppressUiEvents = false;
            }
        }

        private void UpdateMemoryAndAdminBanner()
        {
            try
            {
                using (Process proc = Process.GetCurrentProcess())
                {
                    proc.Refresh();
                    _lblMemory.Text = string.Format("内存占用: {0} (工作集)", FormatHelper.FormatBytes(proc.WorkingSet64));
                }
            }
            catch
            {
                _lblMemory.Text = "内存占用: --";
            }

            bool isAdmin = ConfigStore.IsAdministrator();
            _lblAdminStatus.Text = isAdmin ? "权限: 管理员 (可卸载系统程序)" : "权限: 普通用户";
            _lblAdminStatus.ForeColor = isAdmin ? Color.FromArgb(16, 138, 118) : Color.DimGray;
            _btnElevate.Visible = !isAdmin;
            LayoutHeader();
        }

        public void RefreshAppsAsync()
        {
            int gen = Interlocked.Increment(ref _scanGeneration);
            bool includeSystem = _config.ShowSystemComponents;
            _isScanning = true;
            _btnRefresh.Enabled = false;
            _lblSummary.Text = "正在扫描已安装软件...";
            _lblStatus.Text = "正在读取桌面程序与商店应用列表...";

            ThreadPool.QueueUserWorkItem(delegate
            {
                Stopwatch sw = Stopwatch.StartNew();
                List<InstalledApp> scanned = null;
                string scanErr = null;
                try
                {
                    scanned = AppScanner.ScanAll(includeSystem);
                }
                catch (Exception ex)
                {
                    scanErr = ex.Message;
                }
                sw.Stop();
                long elapsed = sw.ElapsedMilliseconds;

                try
                {
                    if (!IsDisposed && IsHandleCreated)
                    {
                        BeginInvoke((MethodInvoker)delegate
                        {
                            if (IsDisposed || gen != _scanGeneration)
                            {
                                return;
                            }
                            if (scanned != null)
                            {
                                _allApps = scanned;
                                PopulateAppList();
                            }
                            _lastScanElapsedMs = elapsed;
                            _isScanning = false;
                            _btnRefresh.Enabled = true;
                            UpdateHeaderSummary();
                            if (!string.IsNullOrEmpty(scanErr))
                            {
                                _lblStatus.Text = "扫描出错：" + scanErr;
                            }
                            _appContext.TrimMemory();
                            UpdateMemoryAndAdminBanner();
                        });
                    }
                }
                catch
                {
                    // Ignore if form closed during scan
                }
            });
        }

        private void UpdateHeaderSummary()
        {
            int desktopCount = 0;
            int uwpCount = 0;
            int brokenCount = 0;
            long totalBytes = 0;

            for (int i = 0; i < _allApps.Count; i++)
            {
                InstalledApp a = _allApps[i];
                if (a.Category == AppCategory.StoreUwp)
                {
                    uwpCount++;
                }
                else
                {
                    desktopCount++;
                }
                if (a.IsBroken)
                {
                    brokenCount++;
                }
                if (a.EstimatedSizeBytes > 0)
                {
                    totalBytes += a.EstimatedSizeBytes;
                }
            }

            _lblSummary.Text = string.Format(
                "共检测到 {0} 个已安装程序（估算占用 {1}）",
                _allApps.Count,
                FormatHelper.FormatBytes(totalBytes)
            );
            _lblBreakdown.Text = string.Format(
                "桌面程序: {0}  |  商店应用: {1}  |  异常/失效: {2}  |  扫描耗时: {3} ms",
                desktopCount,
                uwpCount,
                brokenCount,
                _lastScanElapsedMs
            );
        }

        private void PopulateAppList()
        {
            List<InstalledApp> filtered = GetFilteredApps();
            filtered.Sort(CompareApps);

            _listApps.BeginUpdate();
            _listApps.Items.Clear();

            int iconSize = IconFactory.GetListIconSize();
            ResetImageList(iconSize);

            Bitmap fallbackDesktop = IconFactory.CreateFallbackDesktopBitmap(iconSize);
            Bitmap fallbackUwp = IconFactory.CreateFallbackUwpBitmap(iconSize);
            Bitmap fallbackBroken = IconFactory.CreateBrokenAppBitmap(iconSize);
            _iconBitmaps.Add(fallbackDesktop);
            _iconBitmaps.Add(fallbackUwp);
            _iconBitmaps.Add(fallbackBroken);

            _itemImageList.Images.Add(fallbackDesktop); // 0
            _itemImageList.Images.Add(fallbackUwp);     // 1
            _itemImageList.Images.Add(fallbackBroken);  // 2

            for (int i = 0; i < filtered.Count; i++)
            {
                InstalledApp app = filtered[i];
                int imageIndex;
                if (app.IsBroken)
                {
                    imageIndex = 2;
                }
                else
                {
                    Bitmap extracted = IconFactory.ExtractAppIconBitmap(app, iconSize);
                    if (extracted != null)
                    {
                        _iconBitmaps.Add(extracted);
                        _itemImageList.Images.Add(extracted);
                        imageIndex = _itemImageList.Images.Count - 1;
                    }
                    else
                    {
                        imageIndex = app.Category == AppCategory.StoreUwp ? 1 : 0;
                    }
                }

                ListViewItem lvi = new ListViewItem(app.DisplayName);
                lvi.ImageIndex = imageIndex;
                lvi.SubItems.Add(app.SizeDisplay);
                lvi.SubItems.Add(string.IsNullOrEmpty(app.InstallDateDisplay) ? "--" : app.InstallDateDisplay);
                lvi.SubItems.Add(string.IsNullOrEmpty(app.Publisher) ? "--" : app.Publisher);
                lvi.SubItems.Add(string.IsNullOrEmpty(app.DisplayVersion) ? "--" : app.DisplayVersion);
                lvi.SubItems.Add(app.IsBroken ? "异常/失效" : app.CategoryLabel);
                lvi.Tag = app;

                if (app.IsBroken)
                {
                    lvi.ForeColor = Color.FromArgb(185, 28, 28);
                }
                else if (app.IsNonRemovable)
                {
                    lvi.ForeColor = Color.DimGray;
                }

                _listApps.Items.Add(lvi);
            }

            UpdateColumnHeaders();
            _listApps.EndUpdate();
            UpdateActionButtons();

            if (!_isScanning)
            {
                _lblStatus.Text = string.Format("当前显示 {0} 项（总计 {1} 项） | 双击卸载，右键可进行强制卸载或残留清理。",
                    filtered.Count, _allApps.Count);
            }
        }

        private List<InstalledApp> GetFilteredApps()
        {
            List<InstalledApp> list = new List<InstalledApp>();
            int filterIdx = _cmbFilter.SelectedIndex;
            string search = (_txtSearch.Text ?? string.Empty).Trim();

            for (int i = 0; i < _allApps.Count; i++)
            {
                InstalledApp a = _allApps[i];
                if (filterIdx == 0 && a.Category == AppCategory.StoreUwp)
                {
                    continue;
                }
                if (filterIdx == 1 && a.Category != AppCategory.StoreUwp)
                {
                    continue;
                }
                if (filterIdx == 3 && !a.IsBroken)
                {
                    continue;
                }

                if (search.Length > 0)
                {
                    bool hit = a.DisplayName.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 ||
                        a.Publisher.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 ||
                        a.InstallLocation.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!hit)
                    {
                        continue;
                    }
                }

                list.Add(a);
            }
            return list;
        }

        private void ResetImageList(int size)
        {
            _listApps.SmallImageList = null;
            if (_itemImageList != null)
            {
                _itemImageList.Dispose();
                _itemImageList = null;
            }
            DisposeIconBitmaps();

            _itemImageList = new ImageList();
            _itemImageList.ColorDepth = ColorDepth.Depth32Bit;
            _itemImageList.ImageSize = new Size(size, size);
            _listApps.SmallImageList = _itemImageList;
        }

        private void DisposeIconBitmaps()
        {
            for (int i = 0; i < _iconBitmaps.Count; i++)
            {
                if (_iconBitmaps[i] != null)
                {
                    _iconBitmaps[i].Dispose();
                }
            }
            _iconBitmaps.Clear();
        }

        private void OnListColumnClick(object sender, ColumnClickEventArgs e)
        {
            if (_sortColumn == e.Column)
            {
                _sortOrder = _sortOrder == SortOrder.Ascending ? SortOrder.Descending : SortOrder.Ascending;
            }
            else
            {
                _sortColumn = e.Column;
                _sortOrder = (e.Column == 1 || e.Column == 2) ? SortOrder.Descending : SortOrder.Ascending;
            }
            PopulateAppList();
        }

        private void UpdateColumnHeaders()
        {
            string[] baseNames = new string[] { "程序名称", "大小", "安装日期", "发布者", "版本", "类型" };
            string arrow = _sortOrder == SortOrder.Ascending ? " ▲" : " ▼";
            for (int i = 0; i < baseNames.Length && i < _listApps.Columns.Count; i++)
            {
                _listApps.Columns[i].Text = (i == _sortColumn) ? (baseNames[i] + arrow) : baseNames[i];
            }
        }

        private int CompareApps(InstalledApp a, InstalledApp b)
        {
            int cmp = 0;
            switch (_sortColumn)
            {
                case 0:
                    cmp = string.Compare(a.DisplayName, b.DisplayName, StringComparison.CurrentCultureIgnoreCase);
                    break;
                case 1:
                    cmp = a.EstimatedSizeBytes.CompareTo(b.EstimatedSizeBytes);
                    break;
                case 2:
                    cmp = string.Compare(a.InstallDateSortKey, b.InstallDateSortKey, StringComparison.OrdinalIgnoreCase);
                    break;
                case 3:
                    cmp = string.Compare(a.Publisher, b.Publisher, StringComparison.CurrentCultureIgnoreCase);
                    break;
                case 4:
                    cmp = string.Compare(a.DisplayVersion, b.DisplayVersion, StringComparison.OrdinalIgnoreCase);
                    break;
                case 5:
                    cmp = string.Compare(a.CategoryLabel, b.CategoryLabel, StringComparison.CurrentCultureIgnoreCase);
                    break;
            }

            if (cmp == 0)
            {
                cmp = string.Compare(a.DisplayName, b.DisplayName, StringComparison.CurrentCultureIgnoreCase);
            }
            return _sortOrder == SortOrder.Ascending ? cmp : -cmp;
        }

        private InstalledApp GetSelectedApp()
        {
            if (_listApps.SelectedItems.Count == 0)
            {
                return null;
            }
            return _listApps.SelectedItems[0].Tag as InstalledApp;
        }

        private void UpdateActionButtons()
        {
            InstalledApp app = GetSelectedApp();
            bool disallowUninstall = app != null && app.IsNonRemovable;
            _btnUninstall.Enabled = !disallowUninstall;
            _btnForceUninstall.Enabled = !disallowUninstall;
            _btnScanLeftovers.Enabled = !disallowUninstall;
        }

        private void OnContextMenuOpening(object sender, System.ComponentModel.CancelEventArgs e)
        {
            InstalledApp app = GetSelectedApp();
            if (app == null)
            {
                e.Cancel = true;
                return;
            }

            _miUninstall.Enabled = !app.IsNonRemovable;
            _miQuietUninstall.Enabled = app.HasQuietUninstall && !app.IsNonRemovable;
            _miForceUninstall.Enabled = !app.IsNonRemovable;
            _miScanLeftovers.Enabled = !app.IsNonRemovable;
            _miRemoveEntry.Enabled = app.Category != AppCategory.StoreUwp;
            _miOpenDir.Enabled = !string.IsNullOrEmpty(app.InstallLocation) && Directory.Exists(app.InstallLocation);
            _miOpenReg.Enabled = !string.IsNullOrEmpty(app.RegistryFullPath);
            _miVisitSite.Enabled = !string.IsNullOrEmpty(app.UrlInfoAbout) || !string.IsNullOrEmpty(app.HelpLink);
        }

        private void PerformUninstall(InstalledApp app, bool quiet)
        {
            if (app == null)
            {
                return;
            }
            if (app.IsNonRemovable)
            {
                MessageBox.Show("该项为 Windows 系统核心内置组件，不允许卸载。", "LiteUninstall 提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            string actionLabel = quiet ? "静默卸载" : "卸载";
            if (quiet || app.Category == AppCategory.StoreUwp)
            {
                DialogResult dr = MessageBox.Show(
                    string.Format("确定要{0}“{1}”吗？", actionLabel, app.DisplayName),
                    "确认卸载",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question
                );
                if (dr != DialogResult.Yes)
                {
                    return;
                }
            }

            _lblStatus.Text = string.Format("正在{0}“{1}”，请等待卸载程序完成...", actionLabel, app.DisplayName);
            UseWaitCursor = true;
            Enabled = false;

            ThreadPool.QueueUserWorkItem(delegate
            {
                bool cancelled = false;
                string err = string.Empty;
                bool ok = false;
                bool stillRegistered = false;
                try
                {
                    ok = AppScanner.RunUninstall(app, quiet, out cancelled, out err);
                    if (ok && app.Category != AppCategory.StoreUwp)
                    {
                        stillRegistered = AppScanner.IsStillRegistered(app);
                    }
                }
                catch (Exception ex)
                {
                    err = ex.Message;
                }

                try
                {
                    if (!IsDisposed && IsHandleCreated)
                    {
                        BeginInvoke((MethodInvoker)delegate
                        {
                            if (IsDisposed)
                            {
                                return;
                            }
                            UseWaitCursor = false;
                            Enabled = true;

                            if (cancelled)
                            {
                                _lblStatus.Text = "已取消卸载“" + app.DisplayName + "”。";
                                return;
                            }

                            if (!ok)
                            {
                                DialogResult fallback = MessageBox.Show(
                                    err + "\n\n是否立即使用“强制卸载”深度扫描并清理其残留？",
                                    "卸载提示",
                                    MessageBoxButtons.YesNo,
                                    MessageBoxIcon.Warning
                                );
                                if (fallback == DialogResult.Yes)
                                {
                                    PerformForceUninstall(app);
                                }
                                return;
                            }

                            ConfigStore.AppendHistory(_config, actionLabel, app.DisplayName, app.CategoryLabel);
                            ConfigStore.Save(_config);

                            if (stillRegistered)
                            {
                                _lblStatus.Text = "卸载向导已返回，但“" + app.DisplayName + "”仍处于已安装状态（可能正在后台执行）。如需强制清理可点击「扫残留」。";
                                RefreshAppsAsync();
                            }
                            else if (_config.AutoScanLeftoversAfterUninstall)
                            {
                                PerformScanLeftovers(app, false);
                            }
                            else
                            {
                                RefreshAppsAsync();
                            }
                        });
                    }
                }
                catch
                {
                    // Ignore if form disposed
                }
            });
        }

        private void PerformForceUninstall(InstalledApp app)
        {
            if (app == null)
            {
                return;
            }
            if (app.IsNonRemovable)
            {
                MessageBox.Show("该项为 Windows 系统核心内置组件，禁止强制卸载。", "LiteUninstall 提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            DialogResult dr = MessageBox.Show(
                string.Format(
                    "确定要对“{0}”执行强制卸载吗？\n\n这将跳过原程序自带的卸载向导，直接深度扫描其安装目录、数据文件与注册表条目（包含卸载项本身）供您勾选清理。",
                    app.DisplayName
                ),
                "确认强制卸载",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning
            );
            if (dr != DialogResult.Yes)
            {
                return;
            }

            PerformScanLeftovers(app, true);
        }

        private void PerformScanLeftovers(InstalledApp app, bool forceIncludeUninstallKey)
        {
            if (app == null || app.IsNonRemovable)
            {
                return;
            }

            _lblStatus.Text = "正在深度扫描“" + app.DisplayName + "”的文件与注册表残留...";
            UseWaitCursor = true;
            Enabled = false;

            ThreadPool.QueueUserWorkItem(delegate
            {
                List<LeftoverItem> leftovers = new List<LeftoverItem>();
                string scanErr = null;
                try
                {
                    leftovers = LeftoverScanner.ScanLeftovers(
                        app,
                        forceIncludeUninstallKey,
                        CancellationToken.None,
                        delegate(string progress)
                        {
                            try
                            {
                                if (!IsDisposed && IsHandleCreated)
                                {
                                    BeginInvoke((MethodInvoker)delegate
                                    {
                                        if (!IsDisposed)
                                        {
                                            _lblStatus.Text = progress;
                                        }
                                    });
                                }
                            }
                            catch
                            {
                                // Ignore UI marshaling errors
                            }
                        }
                    );
                }
                catch (Exception ex)
                {
                    scanErr = ex.Message;
                }

                try
                {
                    if (!IsDisposed && IsHandleCreated)
                    {
                        BeginInvoke((MethodInvoker)delegate
                        {
                            if (IsDisposed)
                            {
                                return;
                            }
                            UseWaitCursor = false;
                            Enabled = true;

                            if (!string.IsNullOrEmpty(scanErr))
                            {
                                MessageBox.Show("扫描残留出错：" + scanErr, "LiteUninstall 提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                                return;
                            }

                            if (leftovers.Count == 0)
                            {
                                MessageBox.Show(
                                    string.Format("未检测到“{0}”的残留文件或注册表项。", app.DisplayName),
                                    "残留扫描完成",
                                    MessageBoxButtons.OK,
                                    MessageBoxIcon.Information
                                );
                                RefreshAppsAsync();
                                return;
                            }

                            using (LeftoverDialog dlg = new LeftoverDialog(app, leftovers, _config.MoveLeftoversToRecycleBin))
                            {
                                if (dlg.ShowDialog(this) == DialogResult.OK && dlg.CleanedSummary != null)
                                {
                                    CleanLeftoverSummary sum = dlg.CleanedSummary;
                                    string action = forceIncludeUninstallKey ? "强制卸载" : "清理残留";
                                    string detail = string.Format(
                                        "删除 {0} 项残留 (释放 {1})",
                                        sum.TotalDeleted,
                                        FormatHelper.FormatBytes(sum.ReclaimedBytes)
                                    );
                                    ConfigStore.AppendHistory(_config, action, app.DisplayName, detail);
                                    ConfigStore.Save(_config);
                                }
                            }

                            RefreshAppsAsync();
                        });
                    }
                }
                catch
                {
                    // Ignore closed window
                }
            });
        }

        private void PerformRemoveEntryOnly(InstalledApp app)
        {
            if (app == null || app.Category == AppCategory.StoreUwp)
            {
                return;
            }

            DialogResult dr = MessageBox.Show(
                string.Format(
                    "确定仅从已安装软件列表中移除“{0}”吗？\n\n这只会删除注册表中的卸载记录，不会删除本地文件（适用于已手动删除文件夹的残留条目）。",
                    app.DisplayName
                ),
                "确认移除列表条目",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question
            );
            if (dr != DialogResult.Yes)
            {
                return;
            }

            string err;
            if (AppScanner.RemoveUninstallRegistryEntry(app, out err))
            {
                ConfigStore.AppendHistory(_config, "移除条目", app.DisplayName, app.RegistryFullPath);
                ConfigStore.Save(_config);
                RefreshAppsAsync();
            }
            else
            {
                MessageBox.Show("移除失败：" + err, "LiteUninstall 提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void OnSettingCheckChanged(object sender, EventArgs e)
        {
            if (_suppressUiEvents)
            {
                return;
            }
            _config.AutoScanLeftoversAfterUninstall = _chkAutoScanLeftovers.Checked;
            _config.MoveLeftoversToRecycleBin = _chkMoveToRecycleBin.Checked;
            _config.CloseToTray = _chkCloseToTray.Checked;
            ConfigStore.Save(_config);
        }

        private void OnShowSystemChanged(object sender, EventArgs e)
        {
            if (_suppressUiEvents)
            {
                return;
            }
            _config.ShowSystemComponents = _chkShowSystem.Checked;
            ConfigStore.Save(_config);
            RefreshAppsAsync();
        }

        private void OnElevateClick(object sender, EventArgs e)
        {
            if (ConfigStore.RestartAsAdministrator(string.Empty))
            {
                _appContext.ExitApplication();
            }
        }

        private void OnExportClick(object sender, EventArgs e)
        {
            List<InstalledApp> apps = GetFilteredApps();
            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Title = "导出已安装软件列表";
                sfd.Filter = "HTML 网页报告 (*.html)|*.html|CSV 表格 (*.csv)|*.csv|纯文本清单 (*.txt)|*.txt";
                sfd.FileName = "LiteUninstall_Apps_" + DateTime.Now.ToString("yyyyMMdd");
                if (sfd.ShowDialog(this) == DialogResult.OK)
                {
                    try
                    {
                        AppScanner.ExportReport(apps, sfd.FileName);
                        _lblStatus.Text = "已导出 " + apps.Count.ToString() + " 条软件记录至：" + sfd.FileName;
                        MessageBox.Show("导出成功：\n" + sfd.FileName, "LiteUninstall 提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("导出失败：" + ex.Message, "LiteUninstall 提示", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_memRefreshTimer != null)
                {
                    _memRefreshTimer.Stop();
                    _memRefreshTimer.Dispose();
                    _memRefreshTimer = null;
                }
                if (_itemImageList != null)
                {
                    _itemImageList.Dispose();
                    _itemImageList = null;
                }
                DisposeIconBitmaps();
                if (_appMenu != null)
                {
                    _appMenu.Dispose();
                    _appMenu = null;
                }
            }
            base.Dispose(disposing);
        }
    }
}
