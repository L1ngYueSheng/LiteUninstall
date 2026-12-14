using System;
using System.Collections.Generic;
using Microsoft.Win32;

namespace LiteUninstall
{
    internal enum AppCategory
    {
        Desktop64 = 0,
        Desktop32 = 1,
        DesktopUser = 2,
        StoreUwp = 3
    }

    internal sealed class InstalledApp
    {
        public string Id { get; set; }
        public string DisplayName { get; set; }
        public string Publisher { get; set; }
        public string DisplayVersion { get; set; }
        public string InstallDateRaw { get; set; }
        public string InstallDateDisplay { get; set; }
        public string InstallDateSortKey { get; set; }
        public long EstimatedSizeBytes { get; set; }
        public bool SizeFromFolderScan { get; set; }
        public string InstallLocation { get; set; }
        public string UninstallString { get; set; }
        public string QuietUninstallString { get; set; }
        public string DisplayIcon { get; set; }
        public string UrlInfoAbout { get; set; }
        public string HelpLink { get; set; }

        public RegistryHive RegistryHive { get; set; }
        public RegistryView RegistryView { get; set; }
        public string RegistrySubKeyPath { get; set; }
        public string RegistryFullPath { get; set; }
        public string RegistryKeyName { get; set; }

        public bool IsWindowsInstaller { get; set; }
        public bool IsSystemComponent { get; set; }
        public bool IsUpdate { get; set; }
        public bool IsBroken { get; set; }
        public AppCategory Category { get; set; }

        // UWP / Microsoft Store fields
        public string PackageFullName { get; set; }
        public string PackageFamilyName { get; set; }
        public string PackageLogoPath { get; set; }
        public bool IsNonRemovable { get; set; }

        public InstalledApp()
        {
            Id = string.Empty;
            DisplayName = string.Empty;
            Publisher = string.Empty;
            DisplayVersion = string.Empty;
            InstallDateRaw = string.Empty;
            InstallDateDisplay = string.Empty;
            InstallDateSortKey = string.Empty;
            InstallLocation = string.Empty;
            UninstallString = string.Empty;
            QuietUninstallString = string.Empty;
            DisplayIcon = string.Empty;
            UrlInfoAbout = string.Empty;
            HelpLink = string.Empty;
            RegistrySubKeyPath = string.Empty;
            RegistryFullPath = string.Empty;
            RegistryKeyName = string.Empty;
            PackageFullName = string.Empty;
            PackageFamilyName = string.Empty;
            PackageLogoPath = string.Empty;
        }

        public string CategoryLabel
        {
            get
            {
                switch (Category)
                {
                    case AppCategory.Desktop64:
                        return "64位桌面";
                    case AppCategory.Desktop32:
                        return "32位桌面";
                    case AppCategory.DesktopUser:
                        return "用户桌面";
                    case AppCategory.StoreUwp:
                        return "商店应用";
                    default:
                        return "桌面程序";
                }
            }
        }

        public string SizeDisplay
        {
            get
            {
                if (EstimatedSizeBytes <= 0)
                {
                    return "--";
                }
                return FormatHelper.FormatBytes(EstimatedSizeBytes);
            }
        }

        public bool HasQuietUninstall
        {
            get
            {
                if (Category == AppCategory.StoreUwp)
                {
                    return !IsNonRemovable;
                }
                return !string.IsNullOrEmpty(QuietUninstallString) || IsWindowsInstaller;
            }
        }
    }

    internal enum LeftoverKind
    {
        File = 0,
        Directory = 1,
        RegistryKey = 2,
        RegistryValue = 3
    }

    internal sealed class LeftoverItem
    {
        public LeftoverKind Kind { get; set; }
        public string Path { get; set; }
        public string ValueName { get; set; }
        public RegistryHive RegistryHive { get; set; }
        public RegistryView RegistryView { get; set; }
        public string RegistrySubKey { get; set; }
        public long SizeBytes { get; set; }
        public string Reason { get; set; }
        public bool Selected { get; set; }

        public LeftoverItem()
        {
            Path = string.Empty;
            ValueName = string.Empty;
            RegistrySubKey = string.Empty;
            Reason = string.Empty;
            Selected = true;
        }

        public bool IsRegistry
        {
            get
            {
                return Kind == LeftoverKind.RegistryKey || Kind == LeftoverKind.RegistryValue;
            }
        }

        public string KindLabel
        {
            get
            {
                switch (Kind)
                {
                    case LeftoverKind.File:
                        return "残留文件";
                    case LeftoverKind.Directory:
                        return "残留目录";
                    case LeftoverKind.RegistryKey:
                        return "注册表项";
                    case LeftoverKind.RegistryValue:
                        return "注册表值";
                    default:
                        return "残留项";
                }
            }
        }
    }

    internal sealed class CleanLeftoverSummary
    {
        public int DeletedFiles { get; set; }
        public int DeletedDirs { get; set; }
        public int DeletedRegKeys { get; set; }
        public int DeletedRegValues { get; set; }
        public int FailedCount { get; set; }
        public long ReclaimedBytes { get; set; }
        public List<string> Errors { get; set; }

        public CleanLeftoverSummary()
        {
            Errors = new List<string>();
        }

        public int TotalDeleted
        {
            get
            {
                return DeletedFiles + DeletedDirs + DeletedRegKeys + DeletedRegValues;
            }
        }
    }

    internal sealed class OperationHistoryItem
    {
        public string TimeText { get; set; }
        public string Action { get; set; }
        public string AppName { get; set; }
        public string Detail { get; set; }

        public OperationHistoryItem()
        {
            TimeText = string.Empty;
            Action = string.Empty;
            AppName = string.Empty;
            Detail = string.Empty;
        }
    }

    internal sealed class AppConfig
    {
        public bool AutoScanLeftoversAfterUninstall { get; set; }
        public bool MoveLeftoversToRecycleBin { get; set; }
        public bool ShowSystemComponents { get; set; }
        public bool CloseToTray { get; set; }
        public bool ShowTrayNotifications { get; set; }
        public List<OperationHistoryItem> History { get; set; }

        public AppConfig()
        {
            AutoScanLeftoversAfterUninstall = true;
            MoveLeftoversToRecycleBin = true;
            ShowSystemComponents = false;
            CloseToTray = false;
            ShowTrayNotifications = true;
            History = new List<OperationHistoryItem>();
        }
    }

    internal static class FormatHelper
    {
        public static string FormatBytes(long bytes)
        {
            if (bytes <= 0)
            {
                return "0 B";
            }
            if (bytes < 1024L)
            {
                return bytes.ToString() + " B";
            }
            if (bytes < 1024L * 1024L)
            {
                return string.Format("{0:0.0} KB", bytes / 1024.0);
            }
            if (bytes < 1024L * 1024L * 1024L)
            {
                return string.Format("{0:0.0} MB", bytes / (1024.0 * 1024.0));
            }
            return string.Format("{0:0.00} GB", bytes / (1024.0 * 1024.0 * 1024.0));
        }
    }
}
