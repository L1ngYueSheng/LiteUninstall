using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace LiteUninstall
{
    internal static class SafetyGuard
    {
        private static readonly HashSet<string> ProtectedTopFolderNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "windows", "program files", "program files (x86)", "programdata", "users",
            "perflogs", "recovery", "$recycle.bin", "system volume information",
            "msocache", "intel", "amd", "nvidia", "drivers"
        };

        private static readonly HashSet<string> ProtectedLeafFolderNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "microsoft", "windows", "common files", "windowsapps", "systemapps",
            "internet explorer", "windows defender", "windows nt", "windows photo viewer",
            "windows powershell", "dotnet", "packages", "temp", "tmp", "cache",
            "locallow", "local", "roaming", "desktop", "documents", "downloads",
            "start menu", "programs", "startup", "favorites", "pictures", "music", "videos"
        };

        private static readonly HashSet<string> ProtectedRegPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            @"software",
            @"software\wow6432node",
            @"software\classes",
            @"software\microsoft",
            @"software\microsoft\windows",
            @"software\microsoft\windows\currentversion",
            @"software\microsoft\windows\currentversion\uninstall",
            @"software\microsoft\windows\currentversion\run",
            @"software\microsoft\windows\currentversion\runonce",
            @"software\microsoft\windows\currentversion\app paths",
            @"software\wow6432node\microsoft",
            @"software\wow6432node\microsoft\windows",
            @"software\wow6432node\microsoft\windows\currentversion",
            @"software\wow6432node\microsoft\windows\currentversion\uninstall",
            @"software\wow6432node\microsoft\windows\currentversion\run",
            @"software\wow6432node\microsoft\windows\currentversion\runonce",
            @"software\wow6432node\microsoft\windows\currentversion\app paths",
            @"system",
            @"security",
            @"sam"
        };

        public static bool IsProtectedFilePath(string rawPath)
        {
            if (string.IsNullOrEmpty(rawPath))
            {
                return true;
            }

            string expanded = Environment.ExpandEnvironmentVariables(rawPath.Trim());
            if (expanded.Length == 0 ||
                expanded.StartsWith(@"\\?\", StringComparison.Ordinal) ||
                expanded.StartsWith(@"\\.\", StringComparison.Ordinal))
            {
                return true;
            }

            bool isUnc = expanded.StartsWith(@"\\", StringComparison.Ordinal);
            bool isDriveAbs = expanded.Length >= 3 &&
                char.IsLetter(expanded[0]) &&
                expanded[1] == ':' &&
                (expanded[2] == '\\' || expanded[2] == '/');
            if (!isUnc && !isDriveAbs)
            {
                return true;
            }

            string full;
            try
            {
                full = Path.GetFullPath(expanded).TrimEnd('\\', '/');
                if (full.Length == 2 && full[1] == ':')
                {
                    full += "\\";
                }
            }
            catch
            {
                return true;
            }

            if (full.Length <= 3)
            {
                return true;
            }

            if (full.StartsWith(@"\\", StringComparison.Ordinal))
            {
                string[] uncParts = full.TrimStart('\\').Split(new char[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
                if (uncParts.Length <= 2 || uncParts[1].EndsWith("$", StringComparison.Ordinal))
                {
                    return true;
                }
            }

            string winDir = NormalizeDir(Environment.GetFolderPath(Environment.SpecialFolder.Windows));
            if (!string.IsNullOrEmpty(winDir) &&
                (full.Equals(winDir, StringComparison.OrdinalIgnoreCase) ||
                 full.StartsWith(winDir + "\\", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            string pf = NormalizeDir(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
            string pf86 = NormalizeDir(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86));
            string[] protectedSubtrees = new string[]
            {
                !string.IsNullOrEmpty(pf) ? Path.Combine(pf, "WindowsApps") : string.Empty,
                !string.IsNullOrEmpty(pf) ? Path.Combine(pf, "ModifiableWindowsApps") : string.Empty,
                !string.IsNullOrEmpty(pf86) ? Path.Combine(pf86, "WindowsApps") : string.Empty,
                !string.IsNullOrEmpty(pf) ? Path.Combine(pf, @"Common Files\Microsoft Shared") : string.Empty,
                !string.IsNullOrEmpty(pf86) ? Path.Combine(pf86, @"Common Files\Microsoft Shared") : string.Empty,
                !string.IsNullOrEmpty(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData))
                    ? Path.Combine(NormalizeDir(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)), "Package Cache")
                    : string.Empty
            };
            for (int i = 0; i < protectedSubtrees.Length; i++)
            {
                string sub = NormalizeDir(protectedSubtrees[i]);
                if (!string.IsNullOrEmpty(sub) &&
                    (full.Equals(sub, StringComparison.OrdinalIgnoreCase) ||
                     full.StartsWith(sub + "\\", StringComparison.OrdinalIgnoreCase)))
                {
                    return true;
                }
            }

            string localAppData = NormalizeDir(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
            string appDataParent = (!string.IsNullOrEmpty(localAppData) && Directory.GetParent(localAppData) != null)
                ? NormalizeDir(Directory.GetParent(localAppData).FullName)
                : string.Empty;
            string userProfile = NormalizeDir(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            string usersRoot = (!string.IsNullOrEmpty(userProfile) && Directory.GetParent(userProfile) != null)
                ? NormalizeDir(Directory.GetParent(userProfile).FullName)
                : string.Empty;

            Environment.SpecialFolder[] specialFolders = new Environment.SpecialFolder[]
            {
                Environment.SpecialFolder.UserProfile,
                Environment.SpecialFolder.ApplicationData,
                Environment.SpecialFolder.LocalApplicationData,
                Environment.SpecialFolder.CommonApplicationData,
                Environment.SpecialFolder.ProgramFiles,
                Environment.SpecialFolder.ProgramFilesX86,
                Environment.SpecialFolder.CommonProgramFiles,
                Environment.SpecialFolder.CommonProgramFilesX86,
                Environment.SpecialFolder.DesktopDirectory,
                Environment.SpecialFolder.CommonDesktopDirectory,
                Environment.SpecialFolder.MyDocuments,
                Environment.SpecialFolder.StartMenu,
                Environment.SpecialFolder.CommonStartMenu,
                Environment.SpecialFolder.Programs,
                Environment.SpecialFolder.CommonPrograms,
                Environment.SpecialFolder.Startup,
                Environment.SpecialFolder.CommonStartup,
                Environment.SpecialFolder.System,
                Environment.SpecialFolder.SystemX86
            };

            for (int i = 0; i < specialFolders.Length; i++)
            {
                string sp = NormalizeDir(Environment.GetFolderPath(specialFolders[i]));
                if (!string.IsNullOrEmpty(sp) &&
                    (full.Equals(sp, StringComparison.OrdinalIgnoreCase) ||
                     sp.StartsWith(full + "\\", StringComparison.OrdinalIgnoreCase)))
                {
                    return true;
                }
            }

            if (!string.IsNullOrEmpty(appDataParent) &&
                (full.Equals(appDataParent, StringComparison.OrdinalIgnoreCase) ||
                 appDataParent.StartsWith(full + "\\", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
            if (!string.IsNullOrEmpty(usersRoot) &&
                (full.Equals(usersRoot, StringComparison.OrdinalIgnoreCase) ||
                 full.Equals(Path.Combine(usersRoot, "Public"), StringComparison.OrdinalIgnoreCase) ||
                 full.Equals(Path.Combine(usersRoot, "Default"), StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            if (!string.IsNullOrEmpty(localAppData))
            {
                string localLow = NormalizeDir(Path.Combine(!string.IsNullOrEmpty(appDataParent) ? appDataParent : localAppData, "LocalLow"));
                if (full.Equals(localLow, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
                string packagesRoot = NormalizeDir(Path.Combine(localAppData, "Packages"));
                if (full.Equals(packagesRoot, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            string root = Path.GetPathRoot(full);
            if (!string.IsNullOrEmpty(root))
            {
                if (full.Equals(root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
                string rel = full.Substring(root.Length).Trim('\\');
                string[] segs = rel.Split('\\');
                if (segs.Length == 1 && ProtectedTopFolderNames.Contains(segs[0]))
                {
                    return true;
                }
                if (segs.Length == 2 && segs[0].Equals("users", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            string leaf = Path.GetFileName(full);
            if (!string.IsNullOrEmpty(leaf) && ProtectedLeafFolderNames.Contains(leaf))
            {
                if (Directory.Exists(full))
                {
                    return true;
                }
            }

            return false;
        }

        public static bool IsProtectedRegistryPath(RegistryHive hive, string subKey, bool isExplicitUninstallEntry)
        {
            if (hive != RegistryHive.CurrentUser && hive != RegistryHive.LocalMachine)
            {
                return true;
            }
            if (string.IsNullOrEmpty(subKey))
            {
                return true;
            }

            string norm = subKey.Trim().Trim('\\');
            if (norm.Length == 0)
            {
                return true;
            }

            if (ProtectedRegPaths.Contains(norm))
            {
                return true;
            }

            if (norm.StartsWith(@"software\classes\", StringComparison.OrdinalIgnoreCase) ||
                norm.StartsWith(@"software\policies\", StringComparison.OrdinalIgnoreCase) ||
                norm.StartsWith(@"software\clients\", StringComparison.OrdinalIgnoreCase) ||
                norm.StartsWith(@"software\wow6432node\classes\", StringComparison.OrdinalIgnoreCase) ||
                norm.StartsWith(@"software\wow6432node\policies\", StringComparison.OrdinalIgnoreCase) ||
                norm.StartsWith(@"software\wow6432node\clients\", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (!isExplicitUninstallEntry)
            {
                if (norm.StartsWith(@"software\microsoft\", StringComparison.OrdinalIgnoreCase) ||
                    norm.StartsWith(@"software\wow6432node\microsoft\", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            string[] parts = norm.Split('\\');
            if (parts.Length < 2)
            {
                return true;
            }

            // Must at least be Software\<Key> (2 segments) or deeper
            if (!parts[0].Equals("software", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (parts[1].Equals("wow6432node", StringComparison.OrdinalIgnoreCase) && parts.Length < 3)
            {
                return true;
            }

            return false;
        }

        public static bool IsAllowedRegistryValueDeletion(RegistryHive hive, string subKey)
        {
            if ((hive != RegistryHive.CurrentUser && hive != RegistryHive.LocalMachine) || string.IsNullOrEmpty(subKey))
            {
                return false;
            }
            string norm = subKey.Trim().Trim('\\');
            return norm.Equals(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", StringComparison.OrdinalIgnoreCase) ||
                   norm.Equals(@"SOFTWARE\Microsoft\Windows\CurrentVersion\RunOnce", StringComparison.OrdinalIgnoreCase) ||
                   norm.Equals(@"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", StringComparison.OrdinalIgnoreCase) ||
                   norm.Equals(@"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\RunOnce", StringComparison.OrdinalIgnoreCase);
        }

        private static string NormalizeDir(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return string.Empty;
            }
            try
            {
                return Path.GetFullPath(path).TrimEnd('\\');
            }
            catch
            {
                return path.TrimEnd('\\');
            }
        }
    }

    internal static class LeftoverScanner
    {
        private static readonly Regex VersionSuffixRegex = new Regex(
            @"(\s+v?\d+(\.\d+){1,3}(\s*\([^)]*\))?|\s*\((x64|x86|64-bit|32-bit|64位|32位)\))+$",
            RegexOptions.IgnoreCase | RegexOptions.Compiled
        );

        private static readonly HashSet<string> SharedVendorNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "google", "adobe", "tencent", "mozilla", "jetbrains", "apple", "oracle",
            "valve", "steam", "intel", "nvidia", "amd", "python", "java", "meta",
            "bytedance", "alibaba", "baidu", "netease", "huawei", "autodesk", "unity",
            "epic games", "epicgames", "git", "nodejs", "docker", "vmware", "virtualbox",
            "samsung", "logitech", "razer", "corsair", "asus", "msi", "realtek",
            "qualcomm", "broadcom"
        };

        private static readonly HashSet<string> StopWords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "microsoft", "windows", "update", "hotfix", "setup", "installer", "uninstall",
            "software", "application", "app", "program", "programs", "client", "server",
            "service", "services", "helper", "driver", "drivers", "runtime", "redistributable",
            "tool", "tools", "free", "pro", "plus", "lite", "standard", "enterprise",
            "inc", "llc", "ltd", "corp", "corporation", "co", "company", "technologies",
            "technology", "systems", "studio", "labs", "group", "version", "ver",
            "x64", "x86", "win32", "win64", "amd64", "bin", "data", "common", "shared",
            "system", "desktop", "online", "official", "chinese", "english", "edition",
            "git", "dev", "win", "net", "sdk", "log", "box", "one", "hub", "max", "api", "cli", "sql", "vpn", "pdf"
        };

        public static List<LeftoverItem> ScanLeftovers(
            InstalledApp app,
            bool forceIncludeUninstallKey,
            CancellationToken ct,
            Action<string> onProgress)
        {
            List<LeftoverItem> results = new List<LeftoverItem>();
            if (app == null || app.IsNonRemovable)
            {
                return results;
            }

            HashSet<string> seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> seenReg = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            List<string> appTokens = BuildAppTokens(app);
            List<string> pubTokens = BuildPublisherTokens(app.Publisher);

            bool isStillInstalled = app.Category != AppCategory.StoreUwp && AppScanner.IsStillRegistered(app);
            bool defaultSelected = forceIncludeUninstallKey || !isStillInstalled;

            string safeInstallLoc = string.Empty;
            if (app.Category != AppCategory.StoreUwp && !string.IsNullOrEmpty(app.InstallLocation))
            {
                string candidateLoc = app.InstallLocation.TrimEnd('\\');
                if (!SafetyGuard.IsProtectedFilePath(candidateLoc))
                {
                    safeInstallLoc = candidateLoc;
                }
            }

            Report(onProgress, "正在检查安装目录...");

            // 1. InstallLocation (non-UWP and protected-checked only)
            if (!ct.IsCancellationRequested && !string.IsNullOrEmpty(safeInstallLoc))
            {
                if (Directory.Exists(safeInstallLoc) && !NativeMethods.IsReparsePoint(safeInstallLoc))
                {
                    if (seenPaths.Add(safeInstallLoc))
                    {
                        int fc;
                        long bytes = NativeMethods.CalculateDirectorySizeFast(safeInstallLoc, 10, 40000, out fc);
                        LeftoverItem item = new LeftoverItem();
                        item.Kind = LeftoverKind.Directory;
                        item.Path = safeInstallLoc;
                        item.SizeBytes = bytes;
                        item.Reason = "程序安装目录";
                        item.Selected = defaultSelected;
                        results.Add(item);
                    }
                }
            }

            // 2. UWP AppData package folder
            if (!ct.IsCancellationRequested && app.Category == AppCategory.StoreUwp && !string.IsNullOrEmpty(app.PackageFamilyName))
            {
                string familyName = app.PackageFamilyName;
                if (familyName.IndexOf('\\') < 0 && familyName.IndexOf('/') < 0 && !familyName.Contains(".."))
                {
                    string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                    string packagesRoot = Path.GetFullPath(Path.Combine(localAppData, "Packages")).TrimEnd('\\');
                    string uwpData = Path.GetFullPath(Path.Combine(packagesRoot, familyName));
                    if (uwpData.StartsWith(packagesRoot + "\\", StringComparison.OrdinalIgnoreCase) &&
                        Directory.Exists(uwpData) && !SafetyGuard.IsProtectedFilePath(uwpData) && !NativeMethods.IsReparsePoint(uwpData))
                    {
                        if (seenPaths.Add(uwpData))
                        {
                            int fc;
                            long bytes = NativeMethods.CalculateDirectorySizeFast(uwpData, 8, 20000, out fc);
                            LeftoverItem item = new LeftoverItem();
                            item.Kind = LeftoverKind.Directory;
                            item.Path = uwpData;
                            item.SizeBytes = bytes;
                            item.Reason = "商店应用本地数据目录";
                            item.Selected = defaultSelected;
                            results.Add(item);
                        }
                    }
                }
            }

            // 3. AppData / LocalAppData / LocalLow / ProgramData
            if (!ct.IsCancellationRequested && appTokens.Count > 0)
            {
                Report(onProgress, "正在扫描用户数据与配置残留...");
                string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string localLow = !string.IsNullOrEmpty(localAppData) && Directory.GetParent(localAppData) != null
                    ? Path.Combine(Directory.GetParent(localAppData).FullName, "LocalLow")
                    : string.Empty;
                string programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);

                ScanMatchingSubDirs(appData, "AppData\\Roaming 数据残留", appTokens, pubTokens, defaultSelected, seenPaths, results, ct);
                ScanMatchingSubDirs(localAppData, "AppData\\Local 数据残留", appTokens, pubTokens, defaultSelected, seenPaths, results, ct);
                ScanMatchingSubDirs(localLow, "AppData\\LocalLow 数据残留", appTokens, pubTokens, defaultSelected, seenPaths, results, ct);
                ScanMatchingSubDirs(programData, "ProgramData 公共数据残留", appTokens, pubTokens, defaultSelected, seenPaths, results, ct);
            }

            // 4. Start Menu & Desktop shortcuts
            if (!ct.IsCancellationRequested && appTokens.Count > 0)
            {
                Report(onProgress, "正在扫描桌面与开始菜单快捷方式...");
                string[] menuRoots = new string[]
                {
                    Environment.GetFolderPath(Environment.SpecialFolder.Programs),
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms)
                };
                for (int i = 0; i < menuRoots.Length; i++)
                {
                    ScanStartMenuRoot(menuRoots[i], appTokens, safeInstallLoc, defaultSelected, seenPaths, results, ct);
                }

                string[] desktopRoots = new string[]
                {
                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory)
                };
                for (int i = 0; i < desktopRoots.Length; i++)
                {
                    ScanShortcutFiles(desktopRoots[i], "桌面快捷方式残留", appTokens, safeInstallLoc, defaultSelected, seenPaths, results);
                }
            }

            // 5. Registry leftovers
            if (!ct.IsCancellationRequested)
            {
                Report(onProgress, "正在扫描注册表残留...");

                // 5a. Own Uninstall key (only when force uninstalling)
                if (app.Category != AppCategory.StoreUwp && forceIncludeUninstallKey)
                {
                    if (!SafetyGuard.IsProtectedRegistryPath(app.RegistryHive, app.RegistrySubKeyPath, true))
                    {
                        string regId = BuildRegUniqueId(app.RegistryHive, app.RegistryView, app.RegistrySubKeyPath, string.Empty);
                        if (seenReg.Add(regId))
                        {
                            LeftoverItem item = new LeftoverItem();
                            item.Kind = LeftoverKind.RegistryKey;
                            item.Path = app.RegistryFullPath;
                            item.RegistryHive = app.RegistryHive;
                            item.RegistryView = app.RegistryView;
                            item.RegistrySubKey = app.RegistrySubKeyPath;
                            item.Reason = "卸载注册表条目";
                            item.Selected = true;
                            results.Add(item);
                        }
                    }
                }

                // 5b. Software\<App> or Software\<Publisher>\<App>
                if (appTokens.Count > 0)
                {
                    ScanSoftwareRegistry(RegistryHive.CurrentUser, RegistryView.Registry64, "SOFTWARE", appTokens, pubTokens, defaultSelected, seenReg, results, ct);
                    ScanSoftwareRegistry(RegistryHive.CurrentUser, RegistryView.Registry32, "SOFTWARE", appTokens, pubTokens, defaultSelected, seenReg, results, ct);
                    ScanSoftwareRegistry(RegistryHive.LocalMachine, RegistryView.Registry64, "SOFTWARE", appTokens, pubTokens, defaultSelected, seenReg, results, ct);
                    ScanSoftwareRegistry(RegistryHive.LocalMachine, RegistryView.Registry32, "SOFTWARE", appTokens, pubTokens, defaultSelected, seenReg, results, ct);
                }

                // 5c. App Paths & Run/RunOnce entries pointing inside verified safe InstallLocation
                if (!string.IsNullOrEmpty(safeInstallLoc))
                {
                    ScanAppPathsAndRunKeys(safeInstallLoc, defaultSelected, seenReg, results);
                }
            }

            return results;
        }

        private static void ScanMatchingSubDirs(
            string rootDir,
            string reason,
            List<string> appTokens,
            List<string> pubTokens,
            bool defaultSelected,
            HashSet<string> seenPaths,
            List<LeftoverItem> results,
            CancellationToken ct)
        {
            if (string.IsNullOrEmpty(rootDir) || !Directory.Exists(rootDir) || ct.IsCancellationRequested)
            {
                return;
            }

            try
            {
                string[] subDirs = Directory.GetDirectories(rootDir);
                for (int i = 0; i < subDirs.Length; i++)
                {
                    if (ct.IsCancellationRequested)
                    {
                        break;
                    }
                    string dir = subDirs[i];
                    string name = Path.GetFileName(dir);
                    if (string.IsNullOrEmpty(name))
                    {
                        continue;
                    }

                    if (MatchesAnyToken(name, appTokens))
                    {
                        AddDirectoryLeftover(dir, reason, defaultSelected, seenPaths, results);
                    }
                    else if (pubTokens.Count > 0 && MatchesAnyToken(name, pubTokens))
                    {
                        if (NativeMethods.IsReparsePoint(dir))
                        {
                            continue;
                        }
                        // Check nested <Publisher>\<App>
                        try
                        {
                            string[] innerDirs = Directory.GetDirectories(dir);
                            for (int j = 0; j < innerDirs.Length; j++)
                            {
                                string innerName = Path.GetFileName(innerDirs[j]);
                                if (MatchesAnyToken(innerName, appTokens))
                                {
                                    AddDirectoryLeftover(innerDirs[j], reason, defaultSelected, seenPaths, results);
                                }
                            }
                        }
                        catch
                        {
                            // Ignore inaccessible subfolder
                        }
                    }
                }
            }
            catch
            {
                // Ignore inaccessible root
            }
        }

        private static void AddDirectoryLeftover(string dir, string reason, bool defaultSelected, HashSet<string> seenPaths, List<LeftoverItem> results)
        {
            if (SafetyGuard.IsProtectedFilePath(dir) || NativeMethods.IsReparsePoint(dir))
            {
                return;
            }
            if (!seenPaths.Add(dir))
            {
                return;
            }

            int fc;
            long bytes = NativeMethods.CalculateDirectorySizeFast(dir, 8, 15000, out fc);
            LeftoverItem item = new LeftoverItem();
            item.Kind = LeftoverKind.Directory;
            item.Path = dir;
            item.SizeBytes = bytes;
            item.Reason = reason;
            item.Selected = defaultSelected;
            results.Add(item);
        }

        private static void ScanStartMenuRoot(
            string programsRoot,
            List<string> appTokens,
            string installLocation,
            bool defaultSelected,
            HashSet<string> seenPaths,
            List<LeftoverItem> results,
            CancellationToken ct)
        {
            if (string.IsNullOrEmpty(programsRoot) || !Directory.Exists(programsRoot) || ct.IsCancellationRequested)
            {
                return;
            }

            ScanShortcutFiles(programsRoot, "开始菜单快捷方式残留", appTokens, installLocation, defaultSelected, seenPaths, results);

            try
            {
                string[] dirs = Directory.GetDirectories(programsRoot);
                for (int i = 0; i < dirs.Length; i++)
                {
                    if (ct.IsCancellationRequested)
                    {
                        break;
                    }
                    if (NativeMethods.IsReparsePoint(dirs[i]))
                    {
                        continue;
                    }
                    string dirName = Path.GetFileName(dirs[i]);
                    if (MatchesAnyToken(dirName, appTokens))
                    {
                        AddDirectoryLeftover(dirs[i], "开始菜单目录残留", defaultSelected, seenPaths, results);
                    }
                    else
                    {
                        ScanShortcutFiles(dirs[i], "开始菜单快捷方式残留", appTokens, installLocation, defaultSelected, seenPaths, results);
                    }
                }
            }
            catch
            {
                // Ignore inaccessible Start Menu folder
            }
        }

        private static void ScanShortcutFiles(
            string folder,
            string reason,
            List<string> appTokens,
            string installLocation,
            bool defaultSelected,
            HashSet<string> seenPaths,
            List<LeftoverItem> results)
        {
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder) || NativeMethods.IsReparsePoint(folder))
            {
                return;
            }

            string safeInstallLoc = (!string.IsNullOrEmpty(installLocation) && !SafetyGuard.IsProtectedFilePath(installLocation))
                ? installLocation.TrimEnd('\\')
                : string.Empty;

            try
            {
                string[] lnks = Directory.GetFiles(folder, "*.lnk");
                for (int i = 0; i < lnks.Length; i++)
                {
                    string lnkPath = lnks[i];
                    string baseName = Path.GetFileNameWithoutExtension(lnkPath);
                    bool matched = MatchesAnyToken(baseName, appTokens);
                    if (!matched && !string.IsNullOrEmpty(safeInstallLoc))
                    {
                        string target = TryReadShortcutTarget(lnkPath);
                        if (!string.IsNullOrEmpty(target) &&
                            target.StartsWith(safeInstallLoc + "\\", StringComparison.OrdinalIgnoreCase))
                        {
                            matched = true;
                        }
                    }

                    if (matched && !SafetyGuard.IsProtectedFilePath(lnkPath) && seenPaths.Add(lnkPath))
                    {
                        FileInfo fi = new FileInfo(lnkPath);
                        LeftoverItem item = new LeftoverItem();
                        item.Kind = LeftoverKind.File;
                        item.Path = lnkPath;
                        item.SizeBytes = fi.Exists ? fi.Length : 0;
                        item.Reason = reason;
                        item.Selected = defaultSelected;
                        results.Add(item);
                    }
                }
            }
            catch
            {
                // Ignore shortcut read failures
            }
        }

        private static string TryReadShortcutTarget(string lnkPath)
        {
            try
            {
                Type shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null)
                {
                    return string.Empty;
                }
                object shell = Activator.CreateInstance(shellType);
                try
                {
                    object shortcut = shellType.InvokeMember(
                        "CreateShortcut",
                        System.Reflection.BindingFlags.InvokeMethod,
                        null,
                        shell,
                        new object[] { lnkPath }
                    );
                    if (shortcut == null)
                    {
                        return string.Empty;
                    }
                    try
                    {
                        object target = shortcut.GetType().InvokeMember(
                            "TargetPath",
                            System.Reflection.BindingFlags.GetProperty,
                            null,
                            shortcut,
                            null
                        );
                        return target != null ? target.ToString() : string.Empty;
                    }
                    finally
                    {
                        if (System.Runtime.InteropServices.Marshal.IsComObject(shortcut))
                        {
                            System.Runtime.InteropServices.Marshal.ReleaseComObject(shortcut);
                        }
                    }
                }
                finally
                {
                    if (System.Runtime.InteropServices.Marshal.IsComObject(shell))
                    {
                        System.Runtime.InteropServices.Marshal.ReleaseComObject(shell);
                    }
                }
            }
            catch
            {
                return string.Empty;
            }
        }

        private static void ScanSoftwareRegistry(
            RegistryHive hive,
            RegistryView view,
            string softwareSubKey,
            List<string> appTokens,
            List<string> pubTokens,
            bool defaultSelected,
            HashSet<string> seenReg,
            List<LeftoverItem> results,
            CancellationToken ct)
        {
            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
                using (RegistryKey swKey = baseKey.OpenSubKey(softwareSubKey, false))
                {
                    if (swKey == null)
                    {
                        return;
                    }
                    string[] subNames = swKey.GetSubKeyNames();
                    for (int i = 0; i < subNames.Length; i++)
                    {
                        if (ct.IsCancellationRequested)
                        {
                            break;
                        }
                        string name = subNames[i];
                        if (string.IsNullOrEmpty(name) ||
                            name.Equals("Microsoft", StringComparison.OrdinalIgnoreCase) ||
                            name.Equals("Classes", StringComparison.OrdinalIgnoreCase) ||
                            name.Equals("WOW6432Node", StringComparison.OrdinalIgnoreCase) ||
                            name.Equals("Policies", StringComparison.OrdinalIgnoreCase) ||
                            name.Equals("Clients", StringComparison.OrdinalIgnoreCase) ||
                            name.Equals("RegisteredApplications", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        string childPath = softwareSubKey + "\\" + name;
                        if (MatchesAnyToken(name, appTokens))
                        {
                            AddRegistryKeyLeftover(hive, view, childPath, "软件配置注册表项", defaultSelected, seenReg, results);
                        }
                        else if (pubTokens.Count > 0 && MatchesAnyToken(name, pubTokens))
                        {
                            using (RegistryKey pubKey = swKey.OpenSubKey(name, false))
                            {
                                if (pubKey == null)
                                {
                                    continue;
                                }
                                string[] inner = pubKey.GetSubKeyNames();
                                for (int j = 0; j < inner.Length; j++)
                                {
                                    if (MatchesAnyToken(inner[j], appTokens))
                                    {
                                        AddRegistryKeyLeftover(hive, view, childPath + "\\" + inner[j], "发布者下软件配置注册表项", defaultSelected, seenReg, results);
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch
            {
                // Ignore inaccessible registry branch
            }
        }

        private static void ScanAppPathsAndRunKeys(
            string installLocation,
            bool defaultSelected,
            HashSet<string> seenReg,
            List<LeftoverItem> results)
        {
            if (string.IsNullOrEmpty(installLocation) || SafetyGuard.IsProtectedFilePath(installLocation))
            {
                return;
            }
            string normLoc = installLocation.TrimEnd('\\') + "\\";

            RegistryHive[] hives = new RegistryHive[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine };
            RegistryView[] views = new RegistryView[] { RegistryView.Registry64, RegistryView.Registry32 };

            for (int h = 0; h < hives.Length; h++)
            {
                for (int v = 0; v < views.Length; v++)
                {
                    if (hives[h] == RegistryHive.CurrentUser && views[v] == RegistryView.Registry32)
                    {
                        continue;
                    }

                    // App Paths
                    string appPathsSub = @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths";
                    try
                    {
                        using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hives[h], views[v]))
                        using (RegistryKey apRoot = baseKey.OpenSubKey(appPathsSub, false))
                        {
                            if (apRoot != null)
                            {
                                string[] exes = apRoot.GetSubKeyNames();
                                for (int i = 0; i < exes.Length; i++)
                                {
                                    using (RegistryKey exeKey = apRoot.OpenSubKey(exes[i], false))
                                    {
                                        if (exeKey == null)
                                        {
                                            continue;
                                        }
                                        object defVal = exeKey.GetValue(null);
                                        string valStr = defVal != null ? defVal.ToString().Trim().Trim('"') : string.Empty;
                                        if (!string.IsNullOrEmpty(valStr) &&
                                            valStr.StartsWith(normLoc, StringComparison.OrdinalIgnoreCase))
                                        {
                                            string sub = appPathsSub + "\\" + exes[i];
                                            if (!SafetyGuard.IsProtectedRegistryPath(hives[h], sub, true))
                                            {
                                                AddRegistryKeyLeftoverForce(hives[h], views[v], sub, "App Paths 应用路径注册表", defaultSelected, seenReg, results);
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }
                    catch
                    {
                        // Ignore App Paths read error
                    }

                    // Run / RunOnce values
                    string[] runSubs = new string[]
                    {
                        @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run",
                        @"SOFTWARE\Microsoft\Windows\CurrentVersion\RunOnce"
                    };
                    for (int r = 0; r < runSubs.Length; r++)
                    {
                        try
                        {
                            using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hives[h], views[v]))
                            using (RegistryKey runKey = baseKey.OpenSubKey(runSubs[r], false))
                            {
                                if (runKey == null)
                                {
                                    continue;
                                }
                                string[] valNames = runKey.GetValueNames();
                                for (int i = 0; i < valNames.Length; i++)
                                {
                                    object valObj = runKey.GetValue(valNames[i]);
                                    string cmd = valObj != null ? valObj.ToString() : string.Empty;
                                    if (!string.IsNullOrEmpty(cmd) &&
                                        cmd.IndexOf(normLoc, StringComparison.OrdinalIgnoreCase) >= 0)
                                    {
                                        string regId = BuildRegUniqueId(hives[h], views[v], runSubs[r], valNames[i]);
                                        if (seenReg.Add(regId))
                                        {
                                            LeftoverItem item = new LeftoverItem();
                                            item.Kind = LeftoverKind.RegistryValue;
                                            item.RegistryHive = hives[h];
                                            item.RegistryView = views[v];
                                            item.RegistrySubKey = runSubs[r];
                                            item.ValueName = valNames[i];
                                            item.Path = FormatRegDisplayPath(hives[h], views[v], runSubs[r]) + " [" + valNames[i] + "]";
                                            item.Reason = "残留开机启动项";
                                            item.Selected = defaultSelected;
                                            results.Add(item);
                                        }
                                    }
                                }
                            }
                        }
                        catch
                        {
                            // Ignore Run key read error
                        }
                    }
                }
            }
        }

        private static void AddRegistryKeyLeftover(
            RegistryHive hive,
            RegistryView view,
            string subKey,
            string reason,
            bool defaultSelected,
            HashSet<string> seenReg,
            List<LeftoverItem> results)
        {
            if (SafetyGuard.IsProtectedRegistryPath(hive, subKey, false))
            {
                return;
            }
            AddRegistryKeyLeftoverForce(hive, view, subKey, reason, defaultSelected, seenReg, results);
        }

        private static void AddRegistryKeyLeftoverForce(
            RegistryHive hive,
            RegistryView view,
            string subKey,
            string reason,
            bool defaultSelected,
            HashSet<string> seenReg,
            List<LeftoverItem> results)
        {
            string regId = BuildRegUniqueId(hive, view, subKey, string.Empty);
            if (!seenReg.Add(regId))
            {
                return;
            }
            LeftoverItem item = new LeftoverItem();
            item.Kind = LeftoverKind.RegistryKey;
            item.RegistryHive = hive;
            item.RegistryView = view;
            item.RegistrySubKey = subKey;
            item.Path = FormatRegDisplayPath(hive, view, subKey);
            item.Reason = reason;
            item.Selected = defaultSelected;
            results.Add(item);
        }

        private static string BuildRegUniqueId(RegistryHive hive, RegistryView view, string subKey, string valueName)
        {
            return hive.ToString() + "|" + view.ToString() + "|" + subKey + "|" + (valueName ?? string.Empty);
        }

        private static string FormatRegDisplayPath(RegistryHive hive, RegistryView view, string subKey)
        {
            string root = hive == RegistryHive.LocalMachine ? "HKEY_LOCAL_MACHINE" : "HKEY_CURRENT_USER";
            if (hive == RegistryHive.LocalMachine && view == RegistryView.Registry32 &&
                subKey.StartsWith("SOFTWARE\\", StringComparison.OrdinalIgnoreCase))
            {
                return root + "\\SOFTWARE\\WOW6432Node\\" + subKey.Substring("SOFTWARE\\".Length);
            }
            return root + "\\" + subKey;
        }

        public static CleanLeftoverSummary CleanLeftovers(
            IList<LeftoverItem> items,
            bool moveToRecycleBin,
            Action<string> onProgress)
        {
            CleanLeftoverSummary summary = new CleanLeftoverSummary();
            if (items == null || items.Count == 0)
            {
                return summary;
            }

            for (int i = 0; i < items.Count; i++)
            {
                LeftoverItem item = items[i];
                if (!item.Selected)
                {
                    continue;
                }

                Report(onProgress, "正在清理: " + item.Path);

                if (item.Kind == LeftoverKind.File)
                {
                    if (SafetyGuard.IsProtectedFilePath(item.Path))
                    {
                        summary.FailedCount++;
                        summary.Errors.Add("安全拦截受保护文件: " + item.Path);
                        continue;
                    }
                    if (!File.Exists(item.Path))
                    {
                        continue;
                    }
                    bool ok = DeleteFileSafely(item.Path, moveToRecycleBin);
                    if (ok)
                    {
                        summary.DeletedFiles++;
                        summary.ReclaimedBytes += item.SizeBytes;
                    }
                    else
                    {
                        summary.FailedCount++;
                        summary.Errors.Add("无法删除文件(可能正在被占用): " + item.Path);
                    }
                }
                else if (item.Kind == LeftoverKind.Directory)
                {
                    if (SafetyGuard.IsProtectedFilePath(item.Path) || NativeMethods.IsReparsePoint(item.Path))
                    {
                        summary.FailedCount++;
                        summary.Errors.Add("安全拦截受保护目录: " + item.Path);
                        continue;
                    }
                    if (!Directory.Exists(item.Path))
                    {
                        continue;
                    }
                    bool ok = DeleteDirectorySafely(item.Path, moveToRecycleBin);
                    if (ok)
                    {
                        summary.DeletedDirs++;
                        summary.ReclaimedBytes += item.SizeBytes;
                    }
                    else
                    {
                        summary.FailedCount++;
                        summary.Errors.Add("部分或全部文件正在被占用: " + item.Path);
                    }
                }
                else if (item.Kind == LeftoverKind.RegistryKey)
                {
                    bool isExplicit = item.Reason == "卸载注册表条目" || item.Reason == "App Paths 应用路径注册表";
                    if (SafetyGuard.IsProtectedRegistryPath(item.RegistryHive, item.RegistrySubKey, isExplicit))
                    {
                        summary.FailedCount++;
                        summary.Errors.Add("安全拦截受保护注册表项: " + item.Path);
                        continue;
                    }

                    string err;
                    if (DeleteRegistryKeySafely(item.RegistryHive, item.RegistryView, item.RegistrySubKey, out err))
                    {
                        summary.DeletedRegKeys++;
                    }
                    else
                    {
                        summary.FailedCount++;
                        summary.Errors.Add("删除注册表项失败: " + item.Path + " (" + err + ")");
                    }
                }
                else if (item.Kind == LeftoverKind.RegistryValue)
                {
                    if (!SafetyGuard.IsAllowedRegistryValueDeletion(item.RegistryHive, item.RegistrySubKey))
                    {
                        summary.FailedCount++;
                        summary.Errors.Add("安全拦截受保护注册表值: " + item.Path);
                        continue;
                    }
                    string err;
                    if (DeleteRegistryValueSafely(item.RegistryHive, item.RegistryView, item.RegistrySubKey, item.ValueName, out err))
                    {
                        summary.DeletedRegValues++;
                    }
                    else
                    {
                        summary.FailedCount++;
                        summary.Errors.Add("删除注册表值失败: " + item.Path + " (" + err + ")");
                    }
                }
            }

            return summary;
        }

        private static bool DeleteFileSafely(string filePath, bool moveToRecycleBin)
        {
            try
            {
                if (NativeMethods.IsReparsePoint(filePath))
                {
                    return false;
                }
                if (moveToRecycleBin)
                {
                    return NativeMethods.MoveToRecycleBin(filePath) && !File.Exists(filePath);
                }

                FileAttributes attrs = File.GetAttributes(filePath);
                if ((attrs & FileAttributes.ReadOnly) != 0)
                {
                    File.SetAttributes(filePath, attrs & ~FileAttributes.ReadOnly);
                }
                File.Delete(filePath);
                return !File.Exists(filePath);
            }
            catch
            {
                return false;
            }
        }

        private static bool DeleteDirectorySafely(string dirPath, bool moveToRecycleBin)
        {
            try
            {
                if (NativeMethods.IsReparsePoint(dirPath))
                {
                    return false;
                }
                if (moveToRecycleBin)
                {
                    return NativeMethods.MoveToRecycleBin(dirPath) && !Directory.Exists(dirPath);
                }

                DeleteDirectoryRecursiveSafe(dirPath);
                return !Directory.Exists(dirPath);
            }
            catch
            {
                return false;
            }
        }

        private static void DeleteDirectoryRecursiveSafe(string dirPath)
        {
            if (NativeMethods.IsReparsePoint(dirPath))
            {
                return;
            }

            string[] files = Directory.GetFiles(dirPath);
            for (int i = 0; i < files.Length; i++)
            {
                try
                {
                    if (NativeMethods.IsReparsePoint(files[i]))
                    {
                        continue;
                    }
                    FileAttributes attrs = File.GetAttributes(files[i]);
                    if ((attrs & FileAttributes.ReadOnly) != 0)
                    {
                        File.SetAttributes(files[i], attrs & ~FileAttributes.ReadOnly);
                    }
                    File.Delete(files[i]);
                }
                catch
                {
                    // Continue best effort
                }
            }

            string[] dirs = Directory.GetDirectories(dirPath);
            for (int i = 0; i < dirs.Length; i++)
            {
                try
                {
                    DeleteDirectoryRecursiveSafe(dirs[i]);
                }
                catch
                {
                    // Continue best effort
                }
            }

            try
            {
                FileAttributes dAttrs = File.GetAttributes(dirPath);
                if ((dAttrs & FileAttributes.ReadOnly) != 0)
                {
                    File.SetAttributes(dirPath, dAttrs & ~FileAttributes.ReadOnly);
                }
                Directory.Delete(dirPath, false);
            }
            catch
            {
                // Ignore if locked files remain
            }
        }

        private static bool DeleteRegistryKeySafely(RegistryHive hive, RegistryView view, string subKey, out string error)
        {
            error = string.Empty;
            try
            {
                int lastSlash = subKey.LastIndexOf('\\');
                if (lastSlash <= 0 || lastSlash >= subKey.Length - 1)
                {
                    error = "路径格式不允许删除";
                    return false;
                }
                string parentPath = subKey.Substring(0, lastSlash);
                string leafName = subKey.Substring(lastSlash + 1);

                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
                using (RegistryKey parentKey = baseKey.OpenSubKey(parentPath, true))
                {
                    if (parentKey == null)
                    {
                        return true;
                    }
                    parentKey.DeleteSubKeyTree(leafName, false);
                }
                return true;
            }
            catch (UnauthorizedAccessException)
            {
                error = "需要管理员权限";
                return false;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static bool DeleteRegistryValueSafely(RegistryHive hive, RegistryView view, string subKey, string valueName, out string error)
        {
            error = string.Empty;
            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view))
                using (RegistryKey key = baseKey.OpenSubKey(subKey, true))
                {
                    if (key == null)
                    {
                        return true;
                    }
                    key.DeleteValue(valueName, false);
                }
                return true;
            }
            catch (UnauthorizedAccessException)
            {
                error = "需要管理员权限";
                return false;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        private static List<string> BuildAppTokens(InstalledApp app)
        {
            List<string> tokens = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            AddCandidateToken(app.DisplayName, tokens, seen, true);
            if (!string.IsNullOrEmpty(app.DisplayName))
            {
                string stripped = VersionSuffixRegex.Replace(app.DisplayName, string.Empty).Trim();
                AddCandidateToken(stripped, tokens, seen, true);
            }

            if (!string.IsNullOrEmpty(app.RegistryKeyName) &&
                !app.RegistryKeyName.StartsWith("{", StringComparison.Ordinal) &&
                app.Category != AppCategory.StoreUwp)
            {
                AddCandidateToken(app.RegistryKeyName, tokens, seen, true);
            }

            if (!string.IsNullOrEmpty(app.InstallLocation) &&
                !SafetyGuard.IsProtectedFilePath(app.InstallLocation))
            {
                string leaf = Path.GetFileName(app.InstallLocation.TrimEnd('\\'));
                AddCandidateToken(leaf, tokens, seen, true);
            }

            return tokens;
        }

        private static List<string> BuildPublisherTokens(string publisher)
        {
            List<string> tokens = new List<string>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(publisher))
            {
                return tokens;
            }

            AddCandidateToken(publisher, tokens, seen, false);
            string[] parts = publisher.Split(new char[] { ',', '.', ' ', '-' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length > 0)
            {
                AddCandidateToken(parts[0], tokens, seen, false);
            }
            return tokens;
        }

        private static void AddCandidateToken(string raw, List<string> tokens, HashSet<string> seen, bool filterSharedVendors)
        {
            if (string.IsNullOrEmpty(raw))
            {
                return;
            }
            string cleaned = raw.Trim();
            if (cleaned.Length < 3 || StopWords.Contains(cleaned))
            {
                return;
            }
            if (filterSharedVendors && SharedVendorNames.Contains(cleaned))
            {
                return;
            }
            if (seen.Add(cleaned))
            {
                tokens.Add(cleaned);
            }
        }

        private static bool MatchesAnyToken(string folderOrKeyName, List<string> tokens)
        {
            if (string.IsNullOrEmpty(folderOrKeyName) || tokens == null || tokens.Count == 0)
            {
                return false;
            }

            string normCandidate = NormalizeAlphaNum(folderOrKeyName);
            if (normCandidate.Length < 3 || StopWords.Contains(folderOrKeyName.Trim()))
            {
                return false;
            }

            for (int i = 0; i < tokens.Count; i++)
            {
                string token = tokens[i];
                if (folderOrKeyName.Equals(token, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                string normToken = NormalizeAlphaNum(token);
                if (normToken.Length >= 4 && normCandidate.Equals(normToken, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static string NormalizeAlphaNum(string s)
        {
            StringBuilder sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                if (char.IsLetterOrDigit(ch))
                {
                    sb.Append(char.ToLowerInvariant(ch));
                }
            }
            return sb.ToString();
        }

        private static void Report(Action<string> onProgress, string message)
        {
            if (onProgress != null)
            {
                onProgress(message);
            }
        }
    }
}
