using System;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace LiteUninstall
{
    internal static class ConfigStore
    {
        private const int MaxHistoryCount = 50;
        private static readonly object _syncLock = new object();
        private static string _cachedConfigPath;
        private static bool? _cachedIsAdmin;

        public static string GetConfigFilePath()
        {
            lock (_syncLock)
            {
                if (!string.IsNullOrEmpty(_cachedConfigPath))
                {
                    return _cachedConfigPath;
                }

                string exeDir = AppDomain.CurrentDomain.BaseDirectory;
                string portablePath = Path.Combine(exeDir, "LiteUninstall.ini");
                string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string appDir = Path.Combine(localAppData, "LiteUninstall");
                string localPath = Path.Combine(appDir, "LiteUninstall.ini");

                if (File.Exists(portablePath))
                {
                    bool accessDenied;
                    if (CanWriteToFile(portablePath, out accessDenied) || !accessDenied)
                    {
                        _cachedConfigPath = portablePath;
                        return _cachedConfigPath;
                    }
                }
                else if (!File.Exists(localPath) && CanWriteToDirectory(exeDir))
                {
                    _cachedConfigPath = portablePath;
                    return _cachedConfigPath;
                }

                if (!Directory.Exists(appDir))
                {
                    Directory.CreateDirectory(appDir);
                }
                _cachedConfigPath = localPath;
                return _cachedConfigPath;
            }
        }

        private static bool CanWriteToDirectory(string dir)
        {
            try
            {
                string probe = Path.Combine(dir, ".liteuninstall_write_probe_" + Guid.NewGuid().ToString("N"));
                using (FileStream fs = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    fs.WriteByte(0x20);
                }
                File.Delete(probe);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static bool CanWriteToFile(string filePath, out bool accessDenied)
        {
            accessDenied = false;
            try
            {
                using (FileStream fs = new FileStream(filePath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.ReadWrite))
                {
                    return fs.CanWrite;
                }
            }
            catch (UnauthorizedAccessException)
            {
                accessDenied = true;
                return false;
            }
            catch
            {
                return false;
            }
        }

        public static AppConfig Load()
        {
            AppConfig config = new AppConfig();
            string path = GetConfigFilePath();

            lock (_syncLock)
            {
                if (File.Exists(path))
                {
                    try
                    {
                        string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                        ParseIniLines(lines, config);
                    }
                    catch
                    {
                        // Fallback to defaults on parse error
                    }
                }
            }

            return config;
        }

        public static void Save(AppConfig config)
        {
            if (config == null)
            {
                return;
            }

            lock (_syncLock)
            {
                try
                {
                    StringBuilder sb = new StringBuilder(2048);
                    sb.AppendLine("; LiteUninstall UTF-8 Configuration");
                    sb.AppendLine("[Settings]");
                    sb.AppendLine("AutoScanLeftoversAfterUninstall=" + BoolToStr(config.AutoScanLeftoversAfterUninstall));
                    sb.AppendLine("MoveLeftoversToRecycleBin=" + BoolToStr(config.MoveLeftoversToRecycleBin));
                    sb.AppendLine("ShowSystemComponents=" + BoolToStr(config.ShowSystemComponents));
                    sb.AppendLine("CloseToTray=" + BoolToStr(config.CloseToTray));
                    sb.AppendLine("ShowTrayNotifications=" + BoolToStr(config.ShowTrayNotifications));
                    sb.AppendLine();

                    sb.AppendLine("[History]");
                    int start = 0;
                    if (config.History.Count > MaxHistoryCount)
                    {
                        start = config.History.Count - MaxHistoryCount;
                    }
                    int idx = 0;
                    for (int i = start; i < config.History.Count; i++)
                    {
                        OperationHistoryItem item = config.History[i];
                        string packed = string.Format(
                            "{0}\t{1}\t{2}\t{3}",
                            EscapeValue(item.TimeText),
                            EscapeValue(item.Action),
                            EscapeValue(item.AppName),
                            EscapeValue(item.Detail)
                        );
                        sb.AppendLine("Item" + idx.ToString() + "=" + packed);
                        idx++;
                    }

                    string path = GetConfigFilePath();
                    string dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    {
                        Directory.CreateDirectory(dir);
                    }

                    string tempPath = path + ".tmp." + Guid.NewGuid().ToString("N");
                    try
                    {
                        File.WriteAllText(tempPath, sb.ToString(), new UTF8Encoding(false));
                        if (File.Exists(path))
                        {
                            File.Replace(tempPath, path, null, true);
                        }
                        else
                        {
                            File.Move(tempPath, path);
                        }
                    }
                    finally
                    {
                        if (File.Exists(tempPath))
                        {
                            try { File.Delete(tempPath); } catch { }
                        }
                    }
                }
                catch
                {
                    // Ignore config persistence failures
                }
            }
        }

        private static void ParseIniLines(string[] lines, AppConfig config)
        {
            string currentSection = string.Empty;

            for (int i = 0; i < lines.Length; i++)
            {
                string raw = lines[i];
                if (raw == null)
                {
                    continue;
                }
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith(";") || line.StartsWith("#"))
                {
                    continue;
                }

                if (line.StartsWith("[") && line.EndsWith("]"))
                {
                    currentSection = line.Substring(1, line.Length - 2).Trim();
                    continue;
                }

                int eq = line.IndexOf('=');
                if (eq <= 0)
                {
                    continue;
                }

                string key = line.Substring(0, eq).Trim();
                string val = line.Substring(eq + 1);

                if (string.Equals(currentSection, "Settings", StringComparison.OrdinalIgnoreCase))
                {
                    ApplySetting(config, key, val.Trim());
                }
                else if (string.Equals(currentSection, "History", StringComparison.OrdinalIgnoreCase))
                {
                    string[] parts = val.Split('\t');
                    if (parts.Length >= 3)
                    {
                        OperationHistoryItem h = new OperationHistoryItem();
                        h.TimeText = parts[0];
                        h.Action = parts[1];
                        h.AppName = parts[2];
                        h.Detail = parts.Length >= 4 ? parts[3] : string.Empty;
                        config.History.Add(h);
                    }
                }
            }
        }

        private static void ApplySetting(AppConfig config, string key, string val)
        {
            if (string.Equals(key, "AutoScanLeftoversAfterUninstall", StringComparison.OrdinalIgnoreCase))
            {
                config.AutoScanLeftoversAfterUninstall = ParseBool(val, true);
            }
            else if (string.Equals(key, "MoveLeftoversToRecycleBin", StringComparison.OrdinalIgnoreCase))
            {
                config.MoveLeftoversToRecycleBin = ParseBool(val, true);
            }
            else if (string.Equals(key, "ShowSystemComponents", StringComparison.OrdinalIgnoreCase))
            {
                config.ShowSystemComponents = ParseBool(val, false);
            }
            else if (string.Equals(key, "CloseToTray", StringComparison.OrdinalIgnoreCase))
            {
                config.CloseToTray = ParseBool(val, false);
            }
            else if (string.Equals(key, "ShowTrayNotifications", StringComparison.OrdinalIgnoreCase))
            {
                config.ShowTrayNotifications = ParseBool(val, true);
            }
        }

        public static void AppendHistory(AppConfig config, string action, string appName, string detail)
        {
            if (config == null)
            {
                return;
            }
            OperationHistoryItem item = new OperationHistoryItem();
            item.TimeText = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            item.Action = action ?? string.Empty;
            item.AppName = appName ?? string.Empty;
            item.Detail = detail ?? string.Empty;
            lock (_syncLock)
            {
                config.History.Add(item);
                if (config.History.Count > MaxHistoryCount)
                {
                    config.History.RemoveRange(0, config.History.Count - MaxHistoryCount);
                }
            }
        }

        public static bool IsAdministrator()
        {
            if (_cachedIsAdmin.HasValue)
            {
                return _cachedIsAdmin.Value;
            }
            try
            {
                using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                {
                    WindowsPrincipal principal = new WindowsPrincipal(id);
                    bool res = principal.IsInRole(WindowsBuiltInRole.Administrator);
                    _cachedIsAdmin = res;
                    return res;
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool RestartAsAdministrator(string extraArgs)
        {
            try
            {
                string combinedArgs = string.IsNullOrEmpty(extraArgs) ? "--elevated-wait" : (extraArgs.Trim() + " --elevated-wait");
                ProcessStartInfo psi = new ProcessStartInfo();
                using (Process cur = Process.GetCurrentProcess())
                {
                    psi.FileName = cur.MainModule.FileName;
                }
                psi.Arguments = combinedArgs;
                psi.Verb = "runas";
                psi.UseShellExecute = true;
                using (Process started = Process.Start(psi))
                {
                    return started != null;
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool OpenRegeditAt(string fullRegistryPath)
        {
            if (string.IsNullOrEmpty(fullRegistryPath))
            {
                return false;
            }

            try
            {
                string normalized = NormalizeRegistryFullPathForRegedit(fullRegistryPath);
                using (RegistryKey regeditKey = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Applets\Regedit"))
                {
                    if (regeditKey != null)
                    {
                        regeditKey.SetValue("LastKey", normalized, RegistryValueKind.String);
                    }
                }

                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = "regedit.exe";
                psi.UseShellExecute = true;
                Process.Start(psi);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static string NormalizeRegistryFullPathForRegedit(string fullPath)
        {
            string p = fullPath.Trim();
            if (p.StartsWith("计算机\\", StringComparison.OrdinalIgnoreCase) ||
                p.StartsWith("Computer\\", StringComparison.OrdinalIgnoreCase))
            {
                return p;
            }
            if (p.StartsWith("HKLM\\", StringComparison.OrdinalIgnoreCase))
            {
                p = "HKEY_LOCAL_MACHINE\\" + p.Substring(5);
            }
            else if (p.StartsWith("HKCU\\", StringComparison.OrdinalIgnoreCase))
            {
                p = "HKEY_CURRENT_USER\\" + p.Substring(5);
            }
            return "计算机\\" + p;
        }

        public static bool OpenFolderInExplorer(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }

            try
            {
                string expanded = Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
                if (File.Exists(expanded))
                {
                    ProcessStartInfo psiSelect = new ProcessStartInfo();
                    psiSelect.FileName = "explorer.exe";
                    psiSelect.Arguments = "/select,\"" + expanded + "\"";
                    psiSelect.UseShellExecute = true;
                    Process.Start(psiSelect);
                    return true;
                }

                if (Directory.Exists(expanded))
                {
                    ProcessStartInfo psiDir = new ProcessStartInfo();
                    psiDir.FileName = "explorer.exe";
                    psiDir.Arguments = "\"" + expanded + "\"";
                    psiDir.UseShellExecute = true;
                    Process.Start(psiDir);
                    return true;
                }
            }
            catch
            {
                // Ignore explorer launch errors
            }
            return false;
        }

        public static bool OpenUrl(string url)
        {
            if (string.IsNullOrEmpty(url))
            {
                return false;
            }
            string trimmed = url.Trim();
            if (!trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
                !trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = trimmed;
                psi.UseShellExecute = true;
                Process.Start(psi);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static string BoolToStr(bool v)
        {
            return v ? "1" : "0";
        }

        private static bool ParseBool(string val, bool defaultValue)
        {
            if (string.IsNullOrEmpty(val))
            {
                return defaultValue;
            }
            if (string.Equals(val, "1", StringComparison.Ordinal) ||
                string.Equals(val, "true", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(val, "yes", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            if (string.Equals(val, "0", StringComparison.Ordinal) ||
                string.Equals(val, "false", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(val, "no", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            return defaultValue;
        }

        private static string EscapeValue(string s)
        {
            if (string.IsNullOrEmpty(s))
            {
                return string.Empty;
            }
            return s.Replace("\r", " ").Replace("\n", " ").Replace("\t", " ");
        }
    }
}
