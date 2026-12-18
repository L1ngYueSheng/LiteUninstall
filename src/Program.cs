using System;
using System.Collections.Generic;
using System.Drawing;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace LiteUninstall
{
    internal static class Program
    {
        private const string MutexName = @"Local\LiteUninstall_SingleInstance_Mutex";
        private const string ShowEventName = @"Local\LiteUninstall_ShowMain_Event";

        [STAThread]
        internal static void Main(string[] args)
        {
            NativeMethods.EnableDpiAwareness();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (HasCliCommand(args))
            {
                Environment.ExitCode = RunCliMode(args);
                return;
            }

            bool startMinimized = HasArg(args, "--tray");
            bool waitForMutex = HasArg(args, "--elevated-wait");

            Mutex instanceMutex = null;
            bool hasMutex = false;
            try
            {
                try
                {
                    MutexSecurity mSec = new MutexSecurity();
                    SecurityIdentifier userSid = WindowsIdentity.GetCurrent().User;
                    mSec.AddAccessRule(new MutexAccessRule(userSid, MutexRights.FullControl, AccessControlType.Allow));
                    bool createdNew;
                    instanceMutex = new Mutex(false, MutexName, out createdNew, mSec);
                }
                catch (UnauthorizedAccessException)
                {
                    if (!startMinimized)
                    {
                        SignalExistingInstance();
                    }
                    return;
                }

                try
                {
                    hasMutex = instanceMutex.WaitOne(waitForMutex ? 10000 : 0, false);
                }
                catch (AbandonedMutexException)
                {
                    hasMutex = true;
                }

                if (!hasMutex)
                {
                    if (!startMinimized)
                    {
                        SignalExistingInstance();
                    }
                    return;
                }

                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
                {
                    MessageBox.Show(
                        "操作遇到意外异常：\n" + e.Exception.GetType().Name + ": " + e.Exception.Message,
                        "LiteUninstall 提示",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning
                    );
                };

                EventWaitHandleSecurity eSec = new EventWaitHandleSecurity();
                SecurityIdentifier evtUserSid = WindowsIdentity.GetCurrent().User;
                eSec.AddAccessRule(new EventWaitHandleAccessRule(evtUserSid, EventWaitHandleRights.Modify | EventWaitHandleRights.Synchronize, AccessControlType.Allow));
                bool evtCreated;
                using (EventWaitHandle showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName, out evtCreated, eSec))
                using (TrayAppContext ctx = new TrayAppContext(startMinimized, showEvent))
                {
                    Application.Run(ctx);
                }
            }
            finally
            {
                if (hasMutex && instanceMutex != null)
                {
                    try { instanceMutex.ReleaseMutex(); } catch { }
                }
                if (instanceMutex != null)
                {
                    instanceMutex.Dispose();
                }
            }
        }

        private static bool HasCliCommand(string[] args)
        {
            if (args == null || args.Length == 0)
            {
                return false;
            }
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i];
                if (string.Equals(a, "--list", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a, "--list-uwp", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a, "--list-all", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a, "--search", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a, "--export", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a, "--help", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(a, "-h", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool HasArg(string[] args, string flag)
        {
            if (args == null)
            {
                return false;
            }
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static string GetArgValue(string[] args, string flag)
        {
            if (args == null)
            {
                return null;
            }
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                {
                    return args[i + 1];
                }
            }
            return null;
        }

        private static void SignalExistingInstance()
        {
            try
            {
                using (EventWaitHandle evt = EventWaitHandle.OpenExisting(ShowEventName))
                {
                    evt.Set();
                }
            }
            catch
            {
                // Ignore if exiting
            }
        }

        private static int RunCliMode(string[] args)
        {
            NativeMethods.AttachConsole(NativeMethods.ATTACH_PARENT_PROCESS);
            try
            {
                Console.OutputEncoding = Encoding.UTF8;
            }
            catch
            {
                // Ignore if console unavailable
            }

            if (HasArg(args, "--help") || HasArg(args, "-h"))
            {
                Console.WriteLine("LiteUninstall 轻卸 - 命令行用法:");
                Console.WriteLine("  LiteUninstall.exe                 打开图形界面");
                Console.WriteLine("  LiteUninstall.exe --tray          静默启动并驻留系统托盘");
                Console.WriteLine("  LiteUninstall.exe --list          列出桌面程序 (Win32)");
                Console.WriteLine("  LiteUninstall.exe --list-uwp      列出微软商店应用 (UWP)");
                Console.WriteLine("  LiteUninstall.exe --list-all      列出全部已安装程序");
                Console.WriteLine("  LiteUninstall.exe --search <词>   按关键词搜索已安装程序");
                Console.WriteLine("  LiteUninstall.exe --export <路径> 导出软件列表 (.html / .csv / .txt)");
                return 0;
            }

            AppConfig config = ConfigStore.Load();
            string exportPath = GetArgValue(args, "--export");
            string searchKeyword = GetArgValue(args, "--search");
            bool listUwp = HasArg(args, "--list-uwp");
            bool listAll = HasArg(args, "--list-all") || !string.IsNullOrEmpty(exportPath) || !string.IsNullOrEmpty(searchKeyword);

            List<InstalledApp> items;
            if (listAll)
            {
                items = AppScanner.ScanAll(config.ShowSystemComponents);
            }
            else if (listUwp)
            {
                items = AppScanner.ScanUwpApps(config.ShowSystemComponents);
            }
            else
            {
                items = AppScanner.ScanDesktopApps(config.ShowSystemComponents);
            }

            if (!string.IsNullOrEmpty(searchKeyword))
            {
                List<InstalledApp> filtered = new List<InstalledApp>();
                for (int i = 0; i < items.Count; i++)
                {
                    InstalledApp a = items[i];
                    if (a.DisplayName.IndexOf(searchKeyword, StringComparison.OrdinalIgnoreCase) >= 0 ||
                        a.Publisher.IndexOf(searchKeyword, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        filtered.Add(a);
                    }
                }
                items = filtered;
            }

            if (!string.IsNullOrEmpty(exportPath))
            {
                try
                {
                    AppScanner.ExportReport(items, exportPath);
                    Console.WriteLine(string.Format("已成功导出 {0} 条软件记录至: {1}", items.Count, exportPath));
                    return 0;
                }
                catch (Exception ex)
                {
                    Console.WriteLine("导出失败: " + ex.Message);
                    return 1;
                }
            }

            Console.WriteLine("=== LiteUninstall 已安装程序列表 ===");
            for (int i = 0; i < items.Count; i++)
            {
                InstalledApp a = items[i];
                Console.WriteLine(string.Format(
                    "[{0,-6}] {1,-32} | {2,-10} | {3,-14} | {4}",
                    a.CategoryLabel,
                    Truncate(a.DisplayName, 32),
                    Truncate(a.SizeDisplay, 10),
                    Truncate(a.DisplayVersion, 14),
                    Truncate(a.Publisher, 28)
                ));
            }
            Console.WriteLine(string.Format("总计显示: {0} 项", items.Count));
            return 0;
        }

        private static string Truncate(string s, int maxLen)
        {
            if (string.IsNullOrEmpty(s))
            {
                return string.Empty;
            }
            if (s.Length <= maxLen)
            {
                return s;
            }
            return s.Substring(0, maxLen - 2) + "..";
        }
    }

    internal sealed class TrayAppContext : ApplicationContext
    {
        private readonly AppConfig _config;
        private readonly NotifyIcon _notifyIcon;
        private readonly Icon _trayIcon;
        private readonly ContextMenuStrip _trayMenu;
        private readonly ToolStripMenuItem _miElevate;
        private readonly SynchronizationContext _uiSync;
        private RegisteredWaitHandle _wakeWaitHandle;
        private MainForm _mainForm;
        private bool _disposed;
        private bool _isExiting;

        public TrayAppContext(bool startMinimized, EventWaitHandle wakeEvent)
        {
            _uiSync = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            _config = ConfigStore.Load();
            _trayIcon = IconFactory.GetTrayIcon();

            _trayMenu = new ContextMenuStrip();
            ToolStripMenuItem miOpen = new ToolStripMenuItem("打开主界面");
            miOpen.Font = new Font(miOpen.Font, FontStyle.Bold);
            miOpen.Click += delegate { ShowMainWindow(); };

            ToolStripMenuItem miRefresh = new ToolStripMenuItem("重新扫描软件列表");
            miRefresh.Click += delegate
            {
                ShowMainWindow();
                if (_mainForm != null && !_mainForm.IsDisposed)
                {
                    _mainForm.RefreshAppsAsync();
                }
            };

            _miElevate = new ToolStripMenuItem("以管理员权限重启");
            _miElevate.Visible = !ConfigStore.IsAdministrator();
            _miElevate.Click += delegate
            {
                string elevateArgs = (_mainForm != null && !_mainForm.IsDisposed) ? string.Empty : "--tray";
                if (ConfigStore.RestartAsAdministrator(elevateArgs))
                {
                    ExitApplication();
                }
            };

            ToolStripMenuItem miExit = new ToolStripMenuItem("退出程序");
            miExit.Click += delegate { ExitApplication(); };

            _trayMenu.Items.Add(miOpen);
            _trayMenu.Items.Add(miRefresh);
            _trayMenu.Items.Add(new ToolStripSeparator());
            _trayMenu.Items.Add(_miElevate);
            _trayMenu.Items.Add(miExit);

            _notifyIcon = new NotifyIcon();
            _notifyIcon.Icon = _trayIcon;
            _notifyIcon.Text = "LiteUninstall 轻卸 · 轻量软件卸载";
            _notifyIcon.ContextMenuStrip = _trayMenu;
            _notifyIcon.Visible = startMinimized || _config.CloseToTray;
            _notifyIcon.DoubleClick += delegate { ShowMainWindow(); };

            _wakeWaitHandle = ThreadPool.RegisterWaitForSingleObject(
                wakeEvent,
                delegate(object state, bool timedOut)
                {
                    if (!timedOut)
                    {
                        _uiSync.Post(delegate { ShowMainWindow(); }, null);
                    }
                },
                null,
                -1,
                false
            );

            if (!startMinimized)
            {
                ShowMainWindow();
            }
            else
            {
                TrimMemory();
            }
        }

        public void ShowMainWindow()
        {
            if (_disposed || _isExiting)
            {
                return;
            }
            if (_mainForm == null || _mainForm.IsDisposed)
            {
                _mainForm = new MainForm(this, _config);
                _mainForm.FormClosed += OnMainFormClosed;
                _mainForm.Show();
            }
            else
            {
                if (_mainForm.WindowState == FormWindowState.Minimized)
                {
                    _mainForm.WindowState = FormWindowState.Normal;
                }
                _mainForm.Activate();
            }
        }

        private void OnMainFormClosed(object sender, FormClosedEventArgs e)
        {
            if (_mainForm != null)
            {
                _mainForm.FormClosed -= OnMainFormClosed;
                _mainForm.Dispose();
                _mainForm = null;
            }

            if (_config.CloseToTray)
            {
                if (_notifyIcon != null)
                {
                    _notifyIcon.Visible = true;
                }
                TrimMemory();
            }
            else
            {
                ExitApplication();
            }
        }

        public void TrimMemory()
        {
            try
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                if (Environment.OSVersion.Platform == PlatformID.Win32NT)
                {
                    NativeMethods.SetProcessWorkingSetSize(
                        NativeMethods.GetCurrentProcess(),
                        new IntPtr(-1),
                        new IntPtr(-1)
                    );
                }
            }
            catch
            {
                // Ignore working set trim failure
            }
        }

        public void ExitApplication()
        {
            if (_isExiting)
            {
                return;
            }
            _isExiting = true;
            if (_notifyIcon != null)
            {
                _notifyIcon.Visible = false;
            }
            ExitThread();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_disposed)
            {
                _disposed = true;
                if (_wakeWaitHandle != null)
                {
                    using (ManualResetEvent done = new ManualResetEvent(false))
                    {
                        if (_wakeWaitHandle.Unregister(done))
                        {
                            done.WaitOne(1000);
                        }
                    }
                    _wakeWaitHandle = null;
                }
                if (_mainForm != null && !_mainForm.IsDisposed)
                {
                    _mainForm.Dispose();
                    _mainForm = null;
                }
                if (_notifyIcon != null)
                {
                    _notifyIcon.Visible = false;
                    _notifyIcon.Dispose();
                }
                if (_trayMenu != null)
                {
                    _trayMenu.Dispose();
                }
                if (_trayIcon != null)
                {
                    _trayIcon.Dispose();
                }
            }
            base.Dispose(disposing);
        }
    }
}
