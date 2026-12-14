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

        public static string GetConfigFilePath()
        {
            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            string portablePath = Path.Combine(exeDir, "LiteUninstall.ini");
            if (File.Exists(portablePath))
            {
                if (CanWriteToFile(portablePath))
                {
                    return portablePath;
                }
            }
            else if (CanWriteToDirectory(exeDir))
            {
                return portablePath;
            }

            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string appDir = Path.Combine(localAppData, "LiteUninstall");
            if (!Directory.Exists(appDir))
            {
                Directory.CreateDirectory(appDir);
            }
            return Path.Combine(appDir, "LiteUninstall.ini");
        }

        private static bool CanWriteToDirectory(string dir)
        {
            try
            {
                string probe = Path.Combine(dir, ".liteuninstall_write_probe_" + Process.GetCurrentProcess().Id.ToString());
                using (FileStream fs = new FileStream(probe, FileMode.Create, FileAccess.Write, FileShare.None))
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

        private static bool CanWriteToFile(string filePath)
        {
            try
            {
                using (FileStream fs = new FileStream(filePath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read))
                {
                    return fs.CanWrite;
                }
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

            return config;
        }

        public static void Save(AppConfig config)
        {
            if (config == null)
            {
                return;
            }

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
                File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            }
            catch
            {
                // Ignore config persistence failures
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
            config.History.Add(item);
            if (config.History.Count > MaxHistoryCount)
            {
                config.History.RemoveRange(0, config.History.Count - MaxHistoryCount);
            }
        }

        public static bool IsAdministrator()
        {
            try
            {
                WindowsIdentity id = WindowsIdentity.GetCurrent();
                WindowsPrincipal principal = new WindowsPrincipal(id);
                return principal.IsInRole(WindowsBuiltInRole.Administrator);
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
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = Process.GetCurrentProcess().MainModule.FileName;
                psi.Arguments = extraArgs ?? string.Empty;
                psi.Verb = "runas";
                psi.UseShellExecute = true;
                Process.Start(psi);
                return true;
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
