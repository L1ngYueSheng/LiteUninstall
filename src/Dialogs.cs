using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace LiteUninstall
{
    internal sealed class AppDetailsDialog : Form
    {
        private readonly InstalledApp _app;
        private TextBox _txtInfo;

        public AppDetailsDialog(InstalledApp app)
        {
            _app = app;
            Text = "程序详细信息 - " + (app != null ? app.DisplayName : string.Empty);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(640, 456);
            Font = new Font("Microsoft YaHei UI", 9F);
            BackColor = Color.FromArgb(247, 249, 252);
            Icon = IconFactory.GetWindowIcon();
            ShowInTaskbar = false;

            BuildUi();
        }

        private void BuildUi()
        {
            Panel top = new Panel();
            top.Dock = DockStyle.Top;
            top.Width = ClientSize.Width;
            top.Height = 48;
            top.BackColor = Color.White;

            Label lblTitle = new Label();
            lblTitle.Text = _app.DisplayName;
            lblTitle.Font = new Font("Microsoft YaHei UI", 11F, FontStyle.Bold);
            lblTitle.ForeColor = Color.FromArgb(14, 108, 178);
            lblTitle.Location = new Point(16, 12);
            lblTitle.Size = new Size(608, 24);
            top.Controls.Add(lblTitle);

            Panel bottom = new Panel();
            bottom.Dock = DockStyle.Bottom;
            bottom.Width = ClientSize.Width;
            bottom.Height = 50;
            bottom.BackColor = Color.FromArgb(241, 245, 249);

            _txtInfo = new TextBox();
            _txtInfo.Multiline = true;
            _txtInfo.ReadOnly = true;
            _txtInfo.ScrollBars = ScrollBars.Vertical;
            _txtInfo.BackColor = Color.White;
            _txtInfo.Font = new Font("Consolas", 9.5F);
            _txtInfo.Location = new Point(16, 62);
            _txtInfo.Size = new Size(608, 330);
            _txtInfo.Text = BuildDetailsText();
            _txtInfo.SelectionStart = 0;
            _txtInfo.SelectionLength = 0;

            Button btnOpenDir = new Button();
            btnOpenDir.Text = "打开安装目录";
            btnOpenDir.Size = new Size(110, 30);
            btnOpenDir.Location = new Point(16, 10);
            btnOpenDir.Enabled = !string.IsNullOrEmpty(_app.InstallLocation) && Directory.Exists(_app.InstallLocation);
            btnOpenDir.Click += delegate { ConfigStore.OpenFolderInExplorer(_app.InstallLocation); };

            Button btnOpenReg = new Button();
            btnOpenReg.Text = "定位注册表";
            btnOpenReg.Size = new Size(100, 30);
            btnOpenReg.Location = new Point(134, 10);
            btnOpenReg.Enabled = !string.IsNullOrEmpty(_app.RegistryFullPath);
            btnOpenReg.Click += delegate { ConfigStore.OpenRegeditAt(_app.RegistryFullPath); };

            Button btnCopy = new Button();
            btnCopy.Text = "复制信息";
            btnCopy.Size = new Size(92, 30);
            btnCopy.Location = new Point(242, 10);
            btnCopy.Click += delegate
            {
                try
                {
                    Clipboard.SetText(_txtInfo.Text);
                    MessageBox.Show("已复制到剪贴板。", "LiteUninstall 提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch
                {
                    // Ignore clipboard error
                }
            };

            Button btnClose = new Button();
            btnClose.Text = "关闭";
            btnClose.Size = new Size(88, 30);
            btnClose.DialogResult = DialogResult.OK;

            MethodInvoker layoutDetailsBottom = delegate
            {
                btnClose.Location = new Point(bottom.ClientSize.Width - 16 - btnClose.Width, 10);
            };
            bottom.SizeChanged += delegate { layoutDetailsBottom(); };
            bottom.VisibleChanged += delegate { layoutDetailsBottom(); };

            bottom.Controls.Add(btnOpenDir);
            bottom.Controls.Add(btnOpenReg);
            bottom.Controls.Add(btnCopy);
            bottom.Controls.Add(btnClose);

            Controls.Add(_txtInfo);
            Controls.Add(bottom);
            Controls.Add(top);
            layoutDetailsBottom();
            AcceptButton = btnClose;
            CancelButton = btnClose;
        }

        private string BuildDetailsText()
        {
            StringBuilder sb = new StringBuilder();
            AppendLine(sb, "程序名称", _app.DisplayName);
            AppendLine(sb, "程序类型", _app.CategoryLabel);
            AppendLine(sb, "发布者", _app.Publisher);
            AppendLine(sb, "版本号", _app.DisplayVersion);
            AppendLine(sb, "安装日期", _app.InstallDateDisplay);
            AppendLine(sb, "占用大小", _app.SizeDisplay + (_app.SizeFromFolderScan ? " (目录扫描估算)" : string.Empty));
            AppendLine(sb, "安装路径", _app.InstallLocation);
            if (_app.Category == AppCategory.StoreUwp)
            {
                AppendLine(sb, "包全名", _app.PackageFullName);
                AppendLine(sb, "包家族名", _app.PackageFamilyName);
                AppendLine(sb, "系统核心组件", _app.IsNonRemovable ? "是 (不可直接移除)" : "否");
            }
            else
            {
                AppendLine(sb, "卸载命令", _app.UninstallString);
                AppendLine(sb, "静默卸载命令", _app.QuietUninstallString);
                AppendLine(sb, "图标路径", _app.DisplayIcon);
                AppendLine(sb, "Windows Installer", _app.IsWindowsInstaller ? "是 (MSI)" : "否");
                AppendLine(sb, "条目状态", _app.IsBroken ? "异常/可能已残缺" : "正常");
            }
            AppendLine(sb, "注册表位置", _app.RegistryFullPath);
            AppendLine(sb, "官网链接", _app.UrlInfoAbout);
            AppendLine(sb, "帮助链接", _app.HelpLink);
            return sb.ToString();
        }

        private static void AppendLine(StringBuilder sb, string label, string val)
        {
            sb.Append(label).Append(": ");
            sb.AppendLine(string.IsNullOrEmpty(val) ? "--" : val);
        }
    }

    internal sealed class LeftoverDialog : Form
    {
        private readonly InstalledApp _app;
        private readonly List<LeftoverItem> _items;
        private readonly bool _defaultRecycleBin;
        private bool _isCleaning;

        private Label _lblSummary;
        private ListView _list;
        private CheckBox _chkRecycleBin;
        private Button _btnSelectAll;
        private Button _btnSelectNone;
        private Button _btnLocate;
        private Button _btnClean;
        private Button _btnClose;

        public CleanLeftoverSummary CleanedSummary { get; private set; }

        public LeftoverDialog(InstalledApp app, List<LeftoverItem> items, bool moveToRecycleBin)
        {
            _app = app;
            _items = items ?? new List<LeftoverItem>();
            _defaultRecycleBin = moveToRecycleBin;

            Text = "残留扫描与清理 - " + (app != null ? app.DisplayName : string.Empty);
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(760, 480);
            MinimumSize = new Size(700, 400);
            Font = new Font("Microsoft YaHei UI", 9F);
            BackColor = Color.FromArgb(247, 249, 252);
            Icon = IconFactory.GetWindowIcon();
            ShowInTaskbar = false;

            BuildUi();
            PopulateItems();
        }

        private void BuildUi()
        {
            Panel top = new Panel();
            top.Dock = DockStyle.Top;
            top.Width = ClientSize.Width;
            top.Height = 52;
            top.BackColor = Color.White;

            _lblSummary = new Label();
            _lblSummary.Location = new Point(14, 14);
            _lblSummary.Size = new Size(720, 24);
            _lblSummary.Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
            _lblSummary.ForeColor = Color.FromArgb(14, 108, 178);
            top.Controls.Add(_lblSummary);
            top.SizeChanged += delegate
            {
                _lblSummary.Width = Math.Max(200, top.ClientSize.Width - 28);
            };

            Panel bottom = new Panel();
            bottom.Dock = DockStyle.Bottom;
            bottom.Width = ClientSize.Width;
            bottom.Height = 52;
            bottom.BackColor = Color.FromArgb(241, 245, 249);

            _btnSelectAll = new Button();
            _btnSelectAll.Text = "全选";
            _btnSelectAll.Size = new Size(66, 28);
            _btnSelectAll.Location = new Point(14, 12);
            _btnSelectAll.Click += delegate { SetAllChecked(true); };

            _btnSelectNone = new Button();
            _btnSelectNone.Text = "全不选";
            _btnSelectNone.Size = new Size(66, 28);
            _btnSelectNone.Location = new Point(86, 12);
            _btnSelectNone.Click += delegate { SetAllChecked(false); };

            _btnLocate = new Button();
            _btnLocate.Text = "定位选中项";
            _btnLocate.Size = new Size(92, 28);
            _btnLocate.Location = new Point(158, 12);
            _btnLocate.Click += OnLocateSelected;

            _chkRecycleBin = new CheckBox();
            _chkRecycleBin.Text = "删除文件先移入回收站";
            _chkRecycleBin.AutoSize = true;
            _chkRecycleBin.Checked = _defaultRecycleBin;
            _chkRecycleBin.Location = new Point(262, 16);

            _btnClean = new Button();
            _btnClean.Text = "删除选中残留";
            _btnClean.BackColor = Color.FromArgb(14, 108, 178);
            _btnClean.ForeColor = Color.White;
            _btnClean.FlatStyle = FlatStyle.Flat;
            _btnClean.FlatAppearance.BorderSize = 0;
            _btnClean.Size = new Size(116, 30);
            _btnClean.Click += OnCleanClick;

            _btnClose = new Button();
            _btnClose.Text = "关闭";
            _btnClose.Size = new Size(84, 30);
            _btnClose.Click += delegate { Close(); };

            MethodInvoker layoutBottom = delegate
            {
                _btnClose.Location = new Point(bottom.ClientSize.Width - 14 - _btnClose.Width, 11);
                _btnClean.Location = new Point(_btnClose.Left - 8 - _btnClean.Width, 11);
            };
            bottom.SizeChanged += delegate { layoutBottom(); };
            bottom.VisibleChanged += delegate { layoutBottom(); };

            bottom.Controls.Add(_btnSelectAll);
            bottom.Controls.Add(_btnSelectNone);
            bottom.Controls.Add(_btnLocate);
            bottom.Controls.Add(_chkRecycleBin);
            bottom.Controls.Add(_btnClean);
            bottom.Controls.Add(_btnClose);

            _list = new ListView();
            _list.Dock = DockStyle.Fill;
            _list.View = View.Details;
            _list.BackColor = Color.White;
            _list.FullRowSelect = true;
            _list.GridLines = true;
            _list.CheckBoxes = true;
            _list.ShowGroups = true;
            _list.HideSelection = false;
            _list.Columns.Add("残留路径 / 注册表键", 410);
            _list.Columns.Add("类型", 96);
            _list.Columns.Add("大小", 90, HorizontalAlignment.Right);
            _list.Columns.Add("识别依据", 140);
            _list.ItemChecked += OnListItemChecked;

            Controls.Add(_list);
            Controls.Add(bottom);
            Controls.Add(top);
            layoutBottom();
        }

        private void PopulateItems()
        {
            _list.BeginUpdate();
            _list.Items.Clear();
            _list.Groups.Clear();

            ListViewGroup grpFiles = new ListViewGroup("文件与目录残留");
            ListViewGroup grpReg = new ListViewGroup("注册表残留");
            _list.Groups.Add(grpFiles);
            _list.Groups.Add(grpReg);

            for (int i = 0; i < _items.Count; i++)
            {
                LeftoverItem it = _items[i];
                ListViewItem lvi = new ListViewItem(it.Path);
                lvi.SubItems.Add(it.KindLabel);
                lvi.SubItems.Add(it.IsRegistry ? "--" : FormatHelper.FormatBytes(it.SizeBytes));
                lvi.SubItems.Add(it.Reason);
                lvi.Checked = it.Selected;
                lvi.Tag = it;
                lvi.Group = it.IsRegistry ? grpReg : grpFiles;
                _list.Items.Add(lvi);
            }
            _list.EndUpdate();
            UpdateSummaryBanner();
        }

        private void OnListItemChecked(object sender, ItemCheckedEventArgs e)
        {
            LeftoverItem item = e.Item.Tag as LeftoverItem;
            if (item != null)
            {
                item.Selected = e.Item.Checked;
            }
            UpdateSummaryBanner();
        }

        private void UpdateSummaryBanner()
        {
            int selectedCount = 0;
            long selectedBytes = 0;
            for (int i = 0; i < _items.Count; i++)
            {
                if (_items[i].Selected)
                {
                    selectedCount++;
                    selectedBytes += _items[i].SizeBytes;
                }
            }

            if (_items.Count == 0)
            {
                _lblSummary.Text = "未发现明显的文件或注册表残留，系统非常干净。";
                _btnClean.Enabled = false;
            }
            else
            {
                _lblSummary.Text = string.Format(
                    "共发现 {0} 项残留 | 已勾选 {1} 项，预计可释放 {2}",
                    _items.Count,
                    selectedCount,
                    FormatHelper.FormatBytes(selectedBytes)
                );
                _btnClean.Enabled = selectedCount > 0 && !_isCleaning;
            }
        }

        private void SetAllChecked(bool state)
        {
            _list.BeginUpdate();
            for (int i = 0; i < _list.Items.Count; i++)
            {
                _list.Items[i].Checked = state;
            }
            _list.EndUpdate();
            UpdateSummaryBanner();
        }

        private void OnLocateSelected(object sender, EventArgs e)
        {
            if (_list.SelectedItems.Count == 0)
            {
                return;
            }
            LeftoverItem item = _list.SelectedItems[0].Tag as LeftoverItem;
            if (item == null)
            {
                return;
            }
            if (item.IsRegistry)
            {
                string regPath = (item.RegistryHive == RegistryHive.LocalMachine ? "HKEY_LOCAL_MACHINE\\" : "HKEY_CURRENT_USER\\") +
                    (item.RegistryHive == RegistryHive.LocalMachine && item.RegistryView == Microsoft.Win32.RegistryView.Registry32 &&
                     item.RegistrySubKey.StartsWith("SOFTWARE\\", StringComparison.OrdinalIgnoreCase)
                        ? "SOFTWARE\\WOW6432Node\\" + item.RegistrySubKey.Substring("SOFTWARE\\".Length)
                        : item.RegistrySubKey);
                ConfigStore.OpenRegeditAt(regPath);
            }
            else
            {
                ConfigStore.OpenFolderInExplorer(item.Path);
            }
        }

        private void OnCleanClick(object sender, EventArgs e)
        {
            if (_isCleaning)
            {
                return;
            }

            List<LeftoverItem> toClean = new List<LeftoverItem>();
            for (int i = 0; i < _items.Count; i++)
            {
                if (_items[i].Selected)
                {
                    toClean.Add(_items[i]);
                }
            }

            if (toClean.Count == 0)
            {
                MessageBox.Show("请至少勾选一项要清理的残留。", "LiteUninstall 提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            bool useRecycle = _chkRecycleBin.Checked;
            string modeText = useRecycle ? "（文件将移入回收站）" : "（文件将被永久删除）";
            DialogResult confirm = MessageBox.Show(
                string.Format("确定要清理已选中的 {0} 项残留吗？{1}", toClean.Count, modeText),
                "确认清理残留",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning
            );
            if (confirm != DialogResult.Yes)
            {
                return;
            }

            _isCleaning = true;
            _btnClean.Enabled = false;
            _btnSelectAll.Enabled = false;
            _btnSelectNone.Enabled = false;
            _btnLocate.Enabled = false;
            _chkRecycleBin.Enabled = false;
            _list.Enabled = false;
            _btnClose.Enabled = false;
            _lblSummary.Text = "正在安全清理残留，请稍候...";

            ThreadPool.QueueUserWorkItem(delegate
            {
                CleanLeftoverSummary summary = null;
                string cleanErr = null;
                try
                {
                    summary = LeftoverScanner.CleanLeftovers(
                        toClean,
                        useRecycle,
                        delegate(string msg)
                        {
                            try
                            {
                                if (!IsDisposed && IsHandleCreated)
                                {
                                    BeginInvoke((MethodInvoker)delegate
                                    {
                                        if (!IsDisposed)
                                        {
                                            _lblSummary.Text = msg;
                                        }
                                    });
                                }
                            }
                            catch
                            {
                                // Ignore UI marshaling errors on close
                            }
                        }
                    );
                }
                catch (Exception ex)
                {
                    cleanErr = ex.Message;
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
                            _isCleaning = false;
                            _btnClose.Enabled = true;
                            _btnLocate.Enabled = true;
                            _chkRecycleBin.Enabled = true;
                            _list.Enabled = true;
                            _btnSelectAll.Enabled = true;
                            _btnSelectNone.Enabled = true;

                            if (summary == null)
                            {
                                MessageBox.Show(
                                    "清理过程出现异常：" + (cleanErr ?? "未知错误"),
                                    "LiteUninstall 提示",
                                    MessageBoxButtons.OK,
                                    MessageBoxIcon.Warning
                                );
                                UpdateSummaryBanner();
                                return;
                            }

                            CleanedSummary = summary;

                            StringBuilder msg = new StringBuilder();
                            msg.AppendFormat("清理完成！\n\n");
                            msg.AppendFormat("已删除文件：{0} 个\n", summary.DeletedFiles);
                            msg.AppendFormat("已删除目录：{0} 个\n", summary.DeletedDirs);
                            msg.AppendFormat("已删除注册表项：{0} 个\n", summary.DeletedRegKeys);
                            msg.AppendFormat("已删除注册表值：{0} 个\n", summary.DeletedRegValues);
                            msg.AppendFormat("预计释放空间：{0}\n", FormatHelper.FormatBytes(summary.ReclaimedBytes));
                            if (summary.FailedCount > 0)
                            {
                                msg.AppendFormat("\n未能清理：{0} 项（部分可能正被占用或需管理员权限）", summary.FailedCount);
                                if (summary.Errors.Count > 0)
                                {
                                    msg.Append("\n示例原因：").Append(summary.Errors[0]);
                                }
                            }

                            MessageBox.Show(
                                msg.ToString(),
                                "LiteUninstall 清理报告",
                                MessageBoxButtons.OK,
                                summary.FailedCount == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning
                            );
                            DialogResult = DialogResult.OK;
                            Close();
                        });
                    }
                }
                catch
                {
                    // Ignore closed dialog
                }
            });
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_isCleaning)
            {
                e.Cancel = true;
                return;
            }
            base.OnFormClosing(e);
        }
    }

    internal sealed class HistoryDialog : Form
    {
        private readonly AppConfig _config;
        private ListView _list;

        public HistoryDialog(AppConfig config)
        {
            _config = config;
            Text = "操作记录";
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(720, 400);
            MinimumSize = new Size(580, 320);
            Font = new Font("Microsoft YaHei UI", 9F);
            BackColor = Color.FromArgb(247, 249, 252);
            Icon = IconFactory.GetWindowIcon();
            ShowInTaskbar = false;

            BuildUi();
            Populate();
        }

        private void BuildUi()
        {
            Panel bottom = new Panel();
            bottom.Dock = DockStyle.Bottom;
            bottom.Width = ClientSize.Width;
            bottom.Height = 46;
            bottom.BackColor = Color.FromArgb(241, 245, 249);

            Button btnClear = new Button();
            btnClear.Text = "清空记录";
            btnClear.Size = new Size(88, 28);
            btnClear.Location = new Point(14, 9);
            btnClear.Click += delegate
            {
                if (_config != null)
                {
                    _config.History.Clear();
                    ConfigStore.Save(_config);
                    Populate();
                }
            };

            Button btnClose = new Button();
            btnClose.Text = "关闭";
            btnClose.Size = new Size(84, 28);
            btnClose.DialogResult = DialogResult.OK;

            MethodInvoker layoutHistoryBottom = delegate
            {
                btnClose.Location = new Point(bottom.ClientSize.Width - 14 - btnClose.Width, 9);
            };
            bottom.SizeChanged += delegate { layoutHistoryBottom(); };
            bottom.VisibleChanged += delegate { layoutHistoryBottom(); };

            bottom.Controls.Add(btnClear);
            bottom.Controls.Add(btnClose);

            _list = new ListView();
            _list.Dock = DockStyle.Fill;
            _list.View = View.Details;
            _list.BackColor = Color.White;
            _list.FullRowSelect = true;
            _list.GridLines = true;
            _list.Columns.Add("时间", 142);
            _list.Columns.Add("操作", 96);
            _list.Columns.Add("软件名称", 180);
            _list.Columns.Add("详情", 275);

            Controls.Add(_list);
            Controls.Add(bottom);
            layoutHistoryBottom();
            AcceptButton = btnClose;
            CancelButton = btnClose;
        }

        private void Populate()
        {
            _list.BeginUpdate();
            _list.Items.Clear();
            if (_config != null && _config.History != null)
            {
                for (int i = _config.History.Count - 1; i >= 0; i--)
                {
                    OperationHistoryItem h = _config.History[i];
                    ListViewItem lvi = new ListViewItem(h.TimeText);
                    lvi.SubItems.Add(h.Action);
                    lvi.SubItems.Add(h.AppName);
                    lvi.SubItems.Add(h.Detail);
                    _list.Items.Add(lvi);
                }
            }
            _list.EndUpdate();
        }
    }
}
