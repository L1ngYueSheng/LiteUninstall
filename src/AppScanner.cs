using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using Microsoft.Win32;

namespace LiteUninstall
{
    internal static class AppScanner
    {
        private const string UninstallSubKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
        private const string UwpRepoPackagesSubKey = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";
        private const string UwpEndOfLifeSubKey = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\SystemAppData";

        private static readonly string[] CoreInboxUwpPrefixes = new string[]
        {
            "windows.immersivecontrolpanel",
            "windows.printdialog",
            "microsoft.windows.shellexperiencehost",
            "microsoft.windows.startmenuexperiencehost",
            "microsoft.windows.search",
            "microsoft.windows.cortana",
            "microsoft.windows.cloudexperiencehost",
            "microsoft.windows.contentdeliverymanager",
            "microsoft.windows.oobenetworkcaptiveportal",
            "microsoft.windows.oobenetworkconnectionflow",
            "microsoft.windows.parentalcontrols",
            "microsoft.windows.peopleexperiencehost",
            "microsoft.windows.pinningconfirmationdialog",
            "microsoft.windows.sechealthui",
            "microsoft.windows.xgpuejectdialog",
            "microsoft.lockapp",
            "microsoft.aad.brokerplugin",
            "microsoft.accountscontrol",
            "microsoft.asynctextservice",
            "microsoft.biocredential",
            "microsoft.creddialoghost",
            "microsoft.ecapp",
            "microsoft.microsoftedge",
            "microsoft.windows.apprep.chxapp",
            "microsoft.windows.assignedaccesslockapp",
            "microsoft.windows.callingShellApp",
            "microsoft.windows.capturepicker",
            "microsoft.win32webviewhost",
            "microsoft.xboxgamecallableui",
            "microsoftwindows.client.",
            "microsoftwindows.undockeddevkit",
            "1527c705-839a-4832-9118-54d4bd6a0c89",
            "c5e2524a-ea46-4f67-841f-6a9465d9d515",
            "e2a4f912-2574-4a75-9bb0-0d023378592b",
            "f46d4000-fd22-4db4-ac8e-4e1ddde828fe"
        };

        public static List<InstalledApp> ScanAll(bool includeSystemComponents)
        {
            List<InstalledApp> result = new List<InstalledApp>();
            List<InstalledApp> desktop = ScanDesktopApps(includeSystemComponents);
            List<InstalledApp> uwp = ScanUwpApps(includeSystemComponents);
            result.AddRange(desktop);
            result.AddRange(uwp);
            result.Sort(CompareByName);
            return result;
        }

        public static List<InstalledApp> ScanDesktopApps(bool includeSystemComponents)
        {
            List<InstalledApp> list = new List<InstalledApp>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            ScanUninstallHive(RegistryHive.LocalMachine, RegistryView.Registry64, AppCategory.Desktop64, includeSystemComponents, seen, list);
            ScanUninstallHive(RegistryHive.LocalMachine, RegistryView.Registry32, AppCategory.Desktop32, includeSystemComponents, seen, list);
            ScanUninstallHive(RegistryHive.CurrentUser, RegistryView.Registry64, AppCategory.DesktopUser, includeSystemComponents, seen, list);
            ScanUninstallHive(RegistryHive.CurrentUser, RegistryView.Registry32, AppCategory.DesktopUser, includeSystemComponents, seen, list);

            list.Sort(CompareByName);
            return list;
        }

        private static void ScanUninstallHive(
            RegistryHive hive,
            RegistryView view,
            AppCategory category,
            bool includeSystemComponents,
            HashSet<string> seen,
            List<InstalledApp> output)
        {
            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
                using (RegistryKey uninstallRoot = baseKey.OpenSubKey(UninstallSubKey, false))
                {
                    if (uninstallRoot == null)
                    {
                        return;
                    }

                    string[] subNames = uninstallRoot.GetSubKeyNames();
                    for (int i = 0; i < subNames.Length; i++)
                    {
                        string keyName = subNames[i];
                        if (string.IsNullOrEmpty(keyName))
                        {
                            continue;
                        }

                        // Skip HKCU 32-bit duplicate if already collected from HKCU 64-bit
                        if (hive == RegistryHive.CurrentUser && view == RegistryView.Registry32)
                        {
                            string hkcu64Id = "HKCU64|" + keyName;
                            if (seen.Contains(hkcu64Id))
                            {
                                continue;
                            }
                        }

                        try
                        {
                            using (RegistryKey appKey = uninstallRoot.OpenSubKey(keyName, false))
                            {
                                if (appKey == null)
                                {
                                    continue;
                                }

                                InstalledApp app = ReadDesktopApp(appKey, hive, view, category, keyName);
                                if (app == null)
                                {
                                    continue;
                                }

                                if (!includeSystemComponents && (app.IsSystemComponent || app.IsUpdate))
                                {
                                    continue;
                                }

                                string uniqueKey = (hive == RegistryHive.LocalMachine ? "HKLM" : "HKCU") +
                                    (view == RegistryView.Registry64 ? "64|" : "32|") + keyName;
                                if (seen.Add(uniqueKey))
                                {
                                    output.Add(app);
                                }
                            }
                        }
                        catch
                        {
                            // Skip unreadable subkey
                        }
                    }
                }
            }
            catch
            {
                // Skip unavailable hive/view
            }
        }

        private static InstalledApp ReadDesktopApp(
            RegistryKey appKey,
            RegistryHive hive,
            RegistryView view,
            AppCategory category,
            string keyName)
        {
            string displayName = GetRegString(appKey, "DisplayName");
            if (string.IsNullOrEmpty(displayName))
            {
                return null;
            }

            string uninstallStr = GetRegString(appKey, "UninstallString");
            string quietUninstallStr = GetRegString(appKey, "QuietUninstallString");
            int sysCompVal = GetRegInt(appKey, "SystemComponent", 0);
            int winInstVal = GetRegInt(appKey, "WindowsInstaller", 0);
            string parentKeyName = GetRegString(appKey, "ParentKeyName");
            string releaseType = GetRegString(appKey, "ReleaseType");

            bool isUpdate = !string.IsNullOrEmpty(parentKeyName) ||
                (!string.IsNullOrEmpty(releaseType) &&
                 (releaseType.IndexOf("Update", StringComparison.OrdinalIgnoreCase) >= 0 ||
                  releaseType.IndexOf("Hotfix", StringComparison.OrdinalIgnoreCase) >= 0 ||
                  releaseType.IndexOf("ServicePack", StringComparison.OrdinalIgnoreCase) >= 0)) ||
                keyName.StartsWith("KB", StringComparison.OrdinalIgnoreCase);

            bool isSystem = sysCompVal == 1;

            if (string.IsNullOrEmpty(uninstallStr) && string.IsNullOrEmpty(quietUninstallStr) && !isSystem)
            {
                // Allow entries that at least have an InstallLocation or DisplayIcon to surface as potentially broken
                string locCheck = GetRegString(appKey, "InstallLocation");
                if (string.IsNullOrEmpty(locCheck))
                {
                    return null;
                }
            }

            InstalledApp app = new InstalledApp();
            app.RegistryHive = hive;
            app.RegistryView = view;
            app.RegistryKeyName = keyName;
            app.RegistrySubKeyPath = UninstallSubKey + "\\" + keyName;
            app.RegistryFullPath = BuildFullRegistryPath(hive, view, app.RegistrySubKeyPath);
            app.Id = app.RegistryFullPath;
            app.Category = category;

            app.DisplayName = displayName.Trim();
            app.Publisher = GetRegString(appKey, "Publisher").Trim();
            app.DisplayVersion = GetRegString(appKey, "DisplayVersion").Trim();

            string rawDate = GetRegString(appKey, "InstallDate").Trim();
            app.InstallDateRaw = rawDate;
            string dispDate;
            string sortDate;
            NormalizeInstallDate(rawDate, out dispDate, out sortDate);
            app.InstallDateDisplay = dispDate;
            app.InstallDateSortKey = sortDate;

            long sizeKb = GetRegLong(appKey, "EstimatedSize", 0L);
            if (sizeKb > 0L)
            {
                app.EstimatedSizeBytes = sizeKb * 1024L;
            }

            string rawLoc = GetRegString(appKey, "InstallLocation").Trim().Trim('"');
            if (rawLoc.Length > 0)
            {
                rawLoc = Environment.ExpandEnvironmentVariables(rawLoc).TrimEnd('\\');
                if (rawLoc.Length == 2 && rawLoc[1] == ':')
                {
                    rawLoc += "\\";
                }
            }
            app.InstallLocation = rawLoc;
            app.UninstallString = uninstallStr.Trim();
            app.QuietUninstallString = quietUninstallStr.Trim();
            app.DisplayIcon = GetRegString(appKey, "DisplayIcon").Trim();
            app.UrlInfoAbout = GetRegString(appKey, "URLInfoAbout").Trim();
            if (string.IsNullOrEmpty(app.UrlInfoAbout))
            {
                app.UrlInfoAbout = GetRegString(appKey, "URLUpdateInfo").Trim();
            }
            app.HelpLink = GetRegString(appKey, "HelpLink").Trim();

            app.IsWindowsInstaller = winInstVal == 1 ||
                app.UninstallString.IndexOf("msiexec", StringComparison.OrdinalIgnoreCase) >= 0;
            app.IsSystemComponent = isSystem;
            app.IsUpdate = isUpdate;

            // Detect broken entries (uninstaller missing AND install directory missing)
            bool installDirExists = !string.IsNullOrEmpty(app.InstallLocation) && Directory.Exists(app.InstallLocation);
            bool uninstallerExists = false;
            if (!string.IsNullOrEmpty(app.UninstallString))
            {
                string exePath;
                string args;
                CommandLineParser.SplitCommandLine(app.UninstallString, out exePath, out args);
                if (!string.IsNullOrEmpty(exePath))
                {
                    if (app.IsWindowsInstaller && Path.GetFileName(exePath).Equals("msiexec.exe", StringComparison.OrdinalIgnoreCase))
                    {
                        uninstallerExists = true;
                    }
                    else
                    {
                        uninstallerExists = File.Exists(exePath);
                    }
                }
            }

            if (!uninstallerExists && !installDirExists && !app.IsWindowsInstaller)
            {
                app.IsBroken = true;
            }

            return app;
        }

        public static List<InstalledApp> ScanUwpApps(bool includeSystemApps)
        {
            List<InstalledApp> list = new List<InstalledApp>();
            HashSet<string> seenFamily = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                using (RegistryKey repo = Registry.CurrentUser.OpenSubKey(UwpRepoPackagesSubKey, false))
                {
                    if (repo == null)
                    {
                        return list;
                    }

                    string[] pkgFullNames = repo.GetSubKeyNames();
                    for (int i = 0; i < pkgFullNames.Length; i++)
                    {
                        string fullName = pkgFullNames[i];
                        if (string.IsNullOrEmpty(fullName))
                        {
                            continue;
                        }

                        try
                        {
                            using (RegistryKey pkgKey = repo.OpenSubKey(fullName, false))
                            {
                                if (pkgKey == null)
                                {
                                    continue;
                                }

                                string pkgRoot = GetRegString(pkgKey, "PackageRootFolder");
                                if (string.IsNullOrEmpty(pkgRoot) || !Directory.Exists(pkgRoot))
                                {
                                    continue;
                                }

                                InstalledApp uwpApp = ParseUwpPackage(fullName, pkgRoot, includeSystemApps);
                                if (uwpApp == null)
                                {
                                    continue;
                                }

                                string dedupeKey = !string.IsNullOrEmpty(uwpApp.PackageFamilyName)
                                    ? uwpApp.PackageFamilyName
                                    : uwpApp.PackageFullName;
                                if (seenFamily.Add(dedupeKey))
                                {
                                    list.Add(uwpApp);
                                }
                            }
                        }
                        catch
                        {
                            // Skip malformed UWP registry entry
                        }
                    }
                }
            }
            catch
            {
                // Ignore inaccessible AppModel repository
            }

            list.Sort(CompareByName);
            return list;
        }

        private static InstalledApp ParseUwpPackage(string fullName, string pkgRoot, bool includeSystemApps)
        {
            string manifestPath = Path.Combine(pkgRoot, "AppxManifest.xml");
            if (!File.Exists(manifestPath))
            {
                return null;
            }

            string identityName = string.Empty;
            string version = string.Empty;
            string propDisplayName = string.Empty;
            string propPublisher = string.Empty;
            string propLogo = string.Empty;
            string visualDisplayName = string.Empty;
            string visualLogo = string.Empty;
            bool isFramework = false;
            bool isResourcePackage = false;

            try
            {
                XmlReaderSettings settings = new XmlReaderSettings();
                settings.IgnoreComments = true;
                settings.IgnoreWhitespace = true;
                settings.DtdProcessing = DtdProcessing.Ignore;

                using (FileStream fs = new FileStream(manifestPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (XmlReader xr = XmlReader.Create(fs, settings))
                {
                    bool inProperties = false;
                    bool hasNode = xr.Read();
                    while (hasNode)
                    {
                        bool advance = true;
                        if (xr.NodeType == XmlNodeType.Element)
                        {
                            string local = xr.LocalName;
                            if (local == "Identity")
                            {
                                if (string.IsNullOrEmpty(identityName))
                                {
                                    identityName = xr.GetAttribute("Name") ?? string.Empty;
                                    version = xr.GetAttribute("Version") ?? string.Empty;
                                }
                            }
                            else if (local == "Properties")
                            {
                                inProperties = !xr.IsEmptyElement;
                            }
                            else if (inProperties && local == "Framework")
                            {
                                string val = xr.ReadElementContentAsString();
                                advance = false;
                                if (string.Equals(val.Trim(), "true", StringComparison.OrdinalIgnoreCase))
                                {
                                    isFramework = true;
                                }
                            }
                            else if (inProperties && local == "ResourcePackage")
                            {
                                string val = xr.ReadElementContentAsString();
                                advance = false;
                                if (string.Equals(val.Trim(), "true", StringComparison.OrdinalIgnoreCase))
                                {
                                    isResourcePackage = true;
                                }
                            }
                            else if (inProperties && local == "DisplayName")
                            {
                                propDisplayName = xr.ReadElementContentAsString().Trim();
                                advance = false;
                            }
                            else if (inProperties && local == "PublisherDisplayName")
                            {
                                propPublisher = xr.ReadElementContentAsString().Trim();
                                advance = false;
                            }
                            else if (inProperties && local == "Logo")
                            {
                                propLogo = xr.ReadElementContentAsString().Trim();
                                advance = false;
                            }
                            else if (local == "VisualElements")
                            {
                                if (string.IsNullOrEmpty(visualDisplayName))
                                {
                                    visualDisplayName = xr.GetAttribute("DisplayName") ?? string.Empty;
                                }
                                if (string.IsNullOrEmpty(visualLogo))
                                {
                                    visualLogo = xr.GetAttribute("Square44x44Logo") ??
                                        xr.GetAttribute("Square150x150Logo") ??
                                        string.Empty;
                                }
                            }
                        }
                        else if (xr.NodeType == XmlNodeType.EndElement && xr.LocalName == "Properties")
                        {
                            inProperties = false;
                        }

                        if (advance)
                        {
                            hasNode = xr.Read();
                        }
                        else
                        {
                            hasNode = !xr.EOF;
                        }
                    }
                }
            }
            catch
            {
                return null;
            }

            if (isFramework || isResourcePackage)
            {
                return null;
            }

            string pkgFamily = BuildPackageFamilyName(fullName);
            string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string systemAppsDir = Path.Combine(winDir, "SystemApps");
            bool isInboxPath = pkgRoot.StartsWith(systemAppsDir, StringComparison.OrdinalIgnoreCase);
            bool isCorePrefix = false;
            string lowerId = (identityName.Length > 0 ? identityName : fullName).ToLowerInvariant();
            for (int i = 0; i < CoreInboxUwpPrefixes.Length; i++)
            {
                if (lowerId.StartsWith(CoreInboxUwpPrefixes[i], StringComparison.OrdinalIgnoreCase))
                {
                    isCorePrefix = true;
                    break;
                }
            }

            bool isNonRemovable = isInboxPath || isCorePrefix;
            if (!includeSystemApps && isNonRemovable)
            {
                return null;
            }

            string rawName = !string.IsNullOrEmpty(visualDisplayName) ? visualDisplayName : propDisplayName;
            string resolvedName = ResolveUwpString(fullName, identityName, rawName);
            if (string.IsNullOrEmpty(resolvedName))
            {
                resolvedName = FormatFallbackUwpName(identityName, fullName);
            }

            string resolvedPublisher = ResolveUwpString(fullName, identityName, propPublisher);
            if (string.IsNullOrEmpty(resolvedPublisher))
            {
                resolvedPublisher = GuessPublisherFromPackageName(identityName);
            }

            string relLogo = !string.IsNullOrEmpty(visualLogo) ? visualLogo : propLogo;
            string logoPath = string.Empty;
            if (!string.IsNullOrEmpty(relLogo))
            {
                logoPath = Path.Combine(pkgRoot, relLogo.Replace('/', '\\'));
            }

            string installDateDisp = string.Empty;
            string installDateSort = string.Empty;
            try
            {
                DateTime dt = Directory.GetCreationTime(pkgRoot);
                if (dt.Year >= 2000)
                {
                    installDateDisp = dt.ToString("yyyy-MM-dd");
                    installDateSort = dt.ToString("yyyyMMdd");
                }
            }
            catch
            {
                // Ignore folder timestamp error
            }

            InstalledApp app = new InstalledApp();
            app.Id = "UWP|" + fullName;
            app.Category = AppCategory.StoreUwp;
            app.DisplayName = resolvedName;
            app.Publisher = resolvedPublisher;
            app.DisplayVersion = version;
            app.InstallDateDisplay = installDateDisp;
            app.InstallDateSortKey = installDateSort;
            app.InstallLocation = pkgRoot;
            app.PackageFullName = fullName;
            app.PackageFamilyName = pkgFamily;
            app.PackageLogoPath = logoPath;
            app.IsNonRemovable = isNonRemovable;
            app.IsSystemComponent = isNonRemovable;
            app.RegistryHive = RegistryHive.CurrentUser;
            app.RegistryView = RegistryView.Default;
            app.RegistrySubKeyPath = UwpRepoPackagesSubKey + "\\" + fullName;
            app.RegistryFullPath = "HKEY_CURRENT_USER\\" + app.RegistrySubKeyPath;
            app.RegistryKeyName = fullName;

            // Fast directory size estimation (capped to avoid long stalls on huge games)
            int fileCount;
            long pkgBytes = NativeMethods.CalculateDirectorySizeFast(pkgRoot, 5, 2500, out fileCount);
            if (pkgBytes > 0)
            {
                app.EstimatedSizeBytes = pkgBytes;
                app.SizeFromFolderScan = true;
            }

            return app;
        }

        private static string ResolveUwpString(string packageFullName, string identityName, string raw)
        {
            if (string.IsNullOrEmpty(raw))
            {
                return string.Empty;
            }

            string trimmed = raw.Trim();
            if (!trimmed.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase))
            {
                return trimmed;
            }

            string[] candidates = BuildMsResourceCandidates(packageFullName, identityName, trimmed);
            for (int i = 0; i < candidates.Length; i++)
            {
                string resolved = NativeMethods.TryResolveIndirectString(candidates[i]);
                if (!string.IsNullOrEmpty(resolved) &&
                    !resolved.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase) &&
                    !resolved.StartsWith("@{", StringComparison.OrdinalIgnoreCase))
                {
                    return resolved;
                }
            }

            return string.Empty;
        }

        private static string[] BuildMsResourceCandidates(string packageFullName, string identityName, string msResource)
        {
            string rest = msResource.Substring("ms-resource:".Length);
            if (rest.StartsWith("//", StringComparison.Ordinal))
            {
                return new string[]
                {
                    "@{" + packageFullName + "?" + msResource + "}"
                };
            }

            string trimmedRest = rest.TrimStart('/');
            List<string> list = new List<string>();
            if (!string.IsNullOrEmpty(identityName))
            {
                list.Add("@{" + packageFullName + "?ms-resource://" + identityName + "/resources/" + trimmedRest + "}");
                list.Add("@{" + packageFullName + "?ms-resource://" + identityName + "/" + trimmedRest + "}");
            }
            list.Add("@{" + packageFullName + "?ms-resource:///resources/" + trimmedRest + "}");
            list.Add("@{" + packageFullName + "?" + msResource + "}");
            return list.ToArray();
        }

        private static string BuildPackageFamilyName(string fullName)
        {
            if (string.IsNullOrEmpty(fullName))
            {
                return string.Empty;
            }
            int firstUnderscore = fullName.IndexOf('_');
            int lastUnderscore = fullName.LastIndexOf('_');
            if (firstUnderscore > 0 && lastUnderscore > firstUnderscore)
            {
                string namePart = fullName.Substring(0, firstUnderscore);
                string pubIdPart = fullName.Substring(lastUnderscore + 1);
                return namePart + "_" + pubIdPart;
            }
            return string.Empty;
        }

        private static string FormatFallbackUwpName(string identityName, string fullName)
        {
            string baseName = !string.IsNullOrEmpty(identityName) ? identityName : fullName;
            int firstUnderscore = baseName.IndexOf('_');
            if (firstUnderscore > 0)
            {
                baseName = baseName.Substring(0, firstUnderscore);
            }
            int lastDot = baseName.LastIndexOf('.');
            if (lastDot > 0 && lastDot < baseName.Length - 1)
            {
                string tail = baseName.Substring(lastDot + 1);
                if (tail.Length >= 3)
                {
                    return tail;
                }
            }
            return baseName;
        }

        private static string GuessPublisherFromPackageName(string identityName)
        {
            if (string.IsNullOrEmpty(identityName))
            {
                return string.Empty;
            }
            if (identityName.StartsWith("Microsoft.", StringComparison.OrdinalIgnoreCase))
            {
                return "Microsoft Corporation";
            }
            int dot = identityName.IndexOf('.');
            if (dot > 1)
            {
                return identityName.Substring(0, dot);
            }
            return string.Empty;
        }

        public static bool RunUninstall(InstalledApp app, bool quiet, out bool cancelledByUser, out string errorMessage)
        {
            cancelledByUser = false;
            errorMessage = string.Empty;

            if (app == null)
            {
                errorMessage = "未选择任何应用程序。";
                return false;
            }

            if (app.Category == AppCategory.StoreUwp)
            {
                return RunUwpUninstall(app, out errorMessage);
            }

            try
            {
                string fileName;
                string arguments;
                if (!CommandLineParser.BuildUninstallCommand(app, quiet, out fileName, out arguments))
                {
                    errorMessage = "该程序未提供有效的卸载命令，可尝试使用“强制卸载”清理残留。";
                    return false;
                }

                if (!File.Exists(fileName))
                {
                    // Re-try resolving in case it is bare name
                    string resolved = CommandLineParser.ResolveExecutablePath(fileName);
                    if (!File.Exists(resolved))
                    {
                        errorMessage = "找不到卸载程序文件：" + fileName + "\n可使用“强制卸载”直接扫描并清理残留文件与注册表。";
                        return false;
                    }
                    fileName = resolved;
                }

                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = fileName;
                psi.Arguments = arguments;
                psi.UseShellExecute = true;

                using (Process proc = Process.Start(psi))
                {
                    if (proc != null)
                    {
                        proc.WaitForExit();
                        if (proc.ExitCode == 1602)
                        {
                            cancelledByUser = true;
                            return false;
                        }
                        if (proc.ExitCode != 0 && proc.ExitCode != 3010 && proc.ExitCode != 1641)
                        {
                            errorMessage = "卸载程序返回非零退出码：" + proc.ExitCode.ToString();
                            return false;
                        }
                    }
                }
                return true;
            }
            catch (Win32Exception ex)
            {
                // 1223 = ERROR_CANCELLED (user declined UAC)
                if (ex.NativeErrorCode == 1223)
                {
                    cancelledByUser = true;
                    errorMessage = "用户已取消 UAC 权限确认或卸载操作。";
                    return false;
                }
                errorMessage = ex.Message;
                return false;
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
                return false;
            }
        }

        private static readonly Regex SafePackageFullNameRegex = new Regex(
            @"^[A-Za-z0-9._\-]{1,255}$",
            RegexOptions.Compiled
        );

        private static bool RunUwpUninstall(InstalledApp app, out string errorMessage)
        {
            errorMessage = string.Empty;
            if (app.IsNonRemovable)
            {
                errorMessage = "该项属于系统核心内置组件，Windows 不允许直接卸载。";
                return false;
            }

            string pkgName = app.PackageFullName ?? string.Empty;
            if (!SafePackageFullNameRegex.IsMatch(pkgName))
            {
                errorMessage = "无效的商店应用包名称格式，已拒绝执行卸载。";
                return false;
            }

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                    @"System32\WindowsPowerShell\v1.0\powershell.exe"
                );
                if (!File.Exists(psi.FileName))
                {
                    psi.FileName = "powershell.exe";
                }
                psi.Arguments = "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"Remove-AppxPackage -Package $env:LU_PKG -ErrorAction Stop\"";
                psi.EnvironmentVariables["LU_PKG"] = pkgName;
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardError = true;
                psi.RedirectStandardOutput = false;
                psi.StandardErrorEncoding = Encoding.UTF8;

                using (Process proc = Process.Start(psi))
                {
                    if (proc == null)
                    {
                        errorMessage = "无法启动 PowerShell 执行商店应用卸载。";
                        return false;
                    }
                    string stderr = proc.StandardError.ReadToEnd();
                    if (!proc.WaitForExit(120000))
                    {
                        try { proc.Kill(); } catch { }
                        errorMessage = "卸载商店应用超时，请稍后重试。";
                        return false;
                    }
                    if (proc.ExitCode != 0)
                    {
                        errorMessage = string.IsNullOrEmpty(stderr)
                            ? "卸载商店应用失败，退出码：" + proc.ExitCode.ToString()
                            : stderr.Trim();
                        return false;
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
                return false;
            }
        }

        public static bool RemoveUninstallRegistryEntry(InstalledApp app, out string errorMessage)
        {
            errorMessage = string.Empty;
            if (app == null || app.Category == AppCategory.StoreUwp)
            {
                errorMessage = "商店应用不支持直接移除注册表卸载条目。";
                return false;
            }

            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(app.RegistryHive, app.RegistryView))
                using (RegistryKey root = baseKey.OpenSubKey(UninstallSubKey, true))
                {
                    if (root == null)
                    {
                        errorMessage = "无法打开卸载注册表根目录。";
                        return false;
                    }
                    root.DeleteSubKeyTree(app.RegistryKeyName, false);
                }
                return true;
            }
            catch (UnauthorizedAccessException)
            {
                errorMessage = "权限不足，请点击右上角“管理员提权”后再执行此操作。";
                return false;
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
                return false;
            }
        }

        public static bool IsStillRegistered(InstalledApp app)
        {
            if (app == null)
            {
                return false;
            }

            try
            {
                if (app.Category == AppCategory.StoreUwp)
                {
                    using (RegistryKey key = Registry.CurrentUser.OpenSubKey(app.RegistrySubKeyPath, false))
                    {
                        return key != null;
                    }
                }

                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(app.RegistryHive, app.RegistryView))
                using (RegistryKey key = baseKey.OpenSubKey(app.RegistrySubKeyPath, false))
                {
                    return key != null;
                }
            }
            catch
            {
                return false;
            }
        }

        public static void ExportReport(IList<InstalledApp> apps, string filePath)
        {
            if (apps == null || string.IsNullOrEmpty(filePath))
            {
                return;
            }

            string ext = Path.GetExtension(filePath).ToLowerInvariant();
            if (ext == ".html" || ext == ".htm")
            {
                ExportHtml(apps, filePath);
            }
            else if (ext == ".csv")
            {
                ExportCsv(apps, filePath);
            }
            else
            {
                ExportText(apps, filePath);
            }
        }

        private static void ExportHtml(IList<InstalledApp> apps, string filePath)
        {
            StringBuilder sb = new StringBuilder(8192);
            sb.AppendLine("<!DOCTYPE html>");
            sb.AppendLine("<html lang=\"zh-CN\"><head><meta charset=\"utf-8\">");
            sb.AppendLine("<title>LiteUninstall 已安装软件清单</title>");
            sb.AppendLine("<style>body{font-family:'Microsoft YaHei UI',Segoe UI,sans-serif;background:#f7f9fc;color:#1e293b;margin:24px;}h1{font-size:20px;color:#0e6cb2;margin-bottom:6px;}p.meta{color:#64748b;font-size:13px;margin-top:0;}table{width:100%;border-collapse:collapse;background:#fff;box-shadow:0 1px 3px rgba(0,0,0,.08);}th,td{padding:8px 12px;border-bottom:1px solid #e2e8f0;text-align:left;font-size:13px;}th{background:#f1f5f9;color:#334155;}tr:hover{background:#f8fafc;}</style>");
            sb.AppendLine("</head><body>");
            sb.AppendLine("<h1>LiteUninstall 轻卸 — 已安装软件列表</h1>");
            sb.AppendLine(string.Format("<p class=\"meta\">导出时间：{0} &nbsp;|&nbsp; 软件数量：{1}</p>",
                HtmlEncode(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")), apps.Count));
            sb.AppendLine("<table><thead><tr><th>程序名称</th><th>大小</th><th>安装日期</th><th>发布者</th><th>版本</th><th>类型</th><th>安装路径</th></tr></thead><tbody>");

            for (int i = 0; i < apps.Count; i++)
            {
                InstalledApp a = apps[i];
                sb.Append("<tr>");
                sb.Append("<td>").Append(HtmlEncode(a.DisplayName)).Append("</td>");
                sb.Append("<td>").Append(HtmlEncode(a.SizeDisplay)).Append("</td>");
                sb.Append("<td>").Append(HtmlEncode(a.InstallDateDisplay)).Append("</td>");
                sb.Append("<td>").Append(HtmlEncode(a.Publisher)).Append("</td>");
                sb.Append("<td>").Append(HtmlEncode(a.DisplayVersion)).Append("</td>");
                sb.Append("<td>").Append(HtmlEncode(a.CategoryLabel)).Append("</td>");
                sb.Append("<td>").Append(HtmlEncode(a.InstallLocation)).Append("</td>");
                sb.AppendLine("</tr>");
            }

            sb.AppendLine("</tbody></table></body></html>");
            File.WriteAllText(filePath, sb.ToString(), new UTF8Encoding(true));
        }

        private static void ExportCsv(IList<InstalledApp> apps, string filePath)
        {
            StringBuilder sb = new StringBuilder(4096);
            sb.AppendLine("程序名称,大小,大小(字节),安装日期,发布者,版本,类型,安装路径,注册表或包路径");
            for (int i = 0; i < apps.Count; i++)
            {
                InstalledApp a = apps[i];
                sb.Append(CsvEscape(a.DisplayName)).Append(',');
                sb.Append(CsvEscape(a.SizeDisplay)).Append(',');
                sb.Append(a.EstimatedSizeBytes.ToString()).Append(',');
                sb.Append(CsvEscape(a.InstallDateDisplay)).Append(',');
                sb.Append(CsvEscape(a.Publisher)).Append(',');
                sb.Append(CsvEscape(a.DisplayVersion)).Append(',');
                sb.Append(CsvEscape(a.CategoryLabel)).Append(',');
                sb.Append(CsvEscape(a.InstallLocation)).Append(',');
                sb.AppendLine(CsvEscape(a.RegistryFullPath));
            }
            File.WriteAllText(filePath, sb.ToString(), new UTF8Encoding(true));
        }

        private static void ExportText(IList<InstalledApp> apps, string filePath)
        {
            StringBuilder sb = new StringBuilder(4096);
            sb.AppendLine("LiteUninstall 已安装软件清单 - " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine("总计: " + apps.Count.ToString() + " 项");
            sb.AppendLine(new string('-', 72));
            for (int i = 0; i < apps.Count; i++)
            {
                InstalledApp a = apps[i];
                sb.AppendLine(string.Format("{0}. {1} ({2})", i + 1, a.DisplayName, a.CategoryLabel));
                sb.AppendLine("   版本: " + (string.IsNullOrEmpty(a.DisplayVersion) ? "--" : a.DisplayVersion) +
                    " | 大小: " + a.SizeDisplay +
                    " | 发布者: " + (string.IsNullOrEmpty(a.Publisher) ? "--" : a.Publisher));
                if (!string.IsNullOrEmpty(a.InstallLocation))
                {
                    sb.AppendLine("   位置: " + a.InstallLocation);
                }
            }
            File.WriteAllText(filePath, sb.ToString(), new UTF8Encoding(true));
        }

        private static string HtmlEncode(string s)
        {
            if (string.IsNullOrEmpty(s))
            {
                return string.Empty;
            }
            return s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
        }

        private static string CsvEscape(string s)
        {
            if (string.IsNullOrEmpty(s))
            {
                return "\"\"";
            }
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }

        private static int CompareByName(InstalledApp a, InstalledApp b)
        {
            return string.Compare(a.DisplayName, b.DisplayName, StringComparison.CurrentCultureIgnoreCase);
        }

        private static void NormalizeInstallDate(string raw, out string display, out string sortKey)
        {
            display = string.Empty;
            sortKey = string.Empty;
            if (string.IsNullOrEmpty(raw))
            {
                return;
            }

            DateTime dt;
            if (raw.Length == 8 && DateTime.TryParseExact(raw, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
            {
                display = dt.ToString("yyyy-MM-dd");
                sortKey = raw;
                return;
            }

            string[] fmts = new string[] { "yyyy-MM-dd", "yyyy/MM/dd", "MM/dd/yyyy", "dd/MM/yyyy" };
            if (DateTime.TryParseExact(raw, fmts, CultureInfo.InvariantCulture, DateTimeStyles.None, out dt) ||
                DateTime.TryParse(raw, out dt))
            {
                display = dt.ToString("yyyy-MM-dd");
                sortKey = dt.ToString("yyyyMMdd");
                return;
            }

            display = raw;
            sortKey = raw;
        }

        private static string BuildFullRegistryPath(RegistryHive hive, RegistryView view, string subKey)
        {
            string root = hive == RegistryHive.LocalMachine ? "HKEY_LOCAL_MACHINE" : "HKEY_CURRENT_USER";
            if (hive == RegistryHive.LocalMachine && view == RegistryView.Registry32 &&
                subKey.StartsWith("SOFTWARE\\", StringComparison.OrdinalIgnoreCase))
            {
                return root + "\\SOFTWARE\\WOW6432Node\\" + subKey.Substring("SOFTWARE\\".Length);
            }
            return root + "\\" + subKey;
        }

        private static string GetRegString(RegistryKey key, string valueName)
        {
            try
            {
                object val = key.GetValue(valueName);
                return val != null ? val.ToString() : string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        private static int GetRegInt(RegistryKey key, string valueName, int defaultValue)
        {
            try
            {
                object val = key.GetValue(valueName);
                if (val == null)
                {
                    return defaultValue;
                }
                return Convert.ToInt32(val);
            }
            catch
            {
                return defaultValue;
            }
        }

        private static long GetRegLong(RegistryKey key, string valueName, long defaultValue)
        {
            try
            {
                object val = key.GetValue(valueName);
                if (val == null)
                {
                    return defaultValue;
                }
                return Convert.ToInt64(val);
            }
            catch
            {
                return defaultValue;
            }
        }
    }
}
