using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace LiteUninstall
{
    internal static class NativeMethods
    {
        internal const int FILE_ATTRIBUTE_DIRECTORY = 0x10;
        internal const int FILE_ATTRIBUTE_REPARSE_POINT = 0x400;
        internal const int INVALID_FILE_ATTRIBUTES = -1;
        internal static readonly IntPtr INVALID_HANDLE_VALUE = new IntPtr(-1);

        internal const uint FO_DELETE = 0x0003u;
        internal const ushort FOF_SILENT = 0x0004;
        internal const ushort FOF_NOCONFIRMATION = 0x0010;
        internal const ushort FOF_ALLOWUNDO = 0x0040;
        internal const ushort FOF_NOERRORUI = 0x0400;
        internal const ushort FOF_WANTNUKEWARNING = 0x4000;

        internal const int ATTACH_PARENT_PROCESS = -1;

        internal const uint SHGFI_ICON = 0x000000100u;
        internal const uint SHGFI_LARGEICON = 0x000000000u;
        internal const uint SHGFI_SMALLICON = 0x000000001u;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        internal struct FILETIME
        {
            public uint dwLowDateTime;
            public uint dwHighDateTime;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        internal struct WIN32_FIND_DATAW
        {
            public int dwFileAttributes;
            public FILETIME ftCreationTime;
            public FILETIME ftLastAccessTime;
            public FILETIME ftLastWriteTime;
            public uint nFileSizeHigh;
            public uint nFileSizeLow;
            public uint dwReserved0;
            public uint dwReserved1;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string cFileName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)]
            public string cAlternateFileName;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        internal struct SHFILEINFOW
        {
            public IntPtr hIcon;
            public int iIcon;
            public uint dwAttributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szDisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
            public string szTypeName;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        internal struct SHFILEOPSTRUCTW64
        {
            public IntPtr hwnd;
            public uint wFunc;
            public string pFrom;
            public string pTo;
            public ushort fFlags;
            [MarshalAs(UnmanagedType.Bool)]
            public bool fAnyOperationsAborted;
            public IntPtr hNameMappings;
            public string lpszProgressTitle;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1, CharSet = CharSet.Unicode)]
        internal struct SHFILEOPSTRUCTW32
        {
            public IntPtr hwnd;
            public uint wFunc;
            public string pFrom;
            public string pTo;
            public ushort fFlags;
            [MarshalAs(UnmanagedType.Bool)]
            public bool fAnyOperationsAborted;
            public IntPtr hNameMappings;
            public string lpszProgressTitle;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern IntPtr FindFirstFileW(string lpFileName, out WIN32_FIND_DATAW lpFindFileData);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool FindNextFileW(IntPtr hFindFile, out WIN32_FIND_DATAW lpFindFileData);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool FindClose(IntPtr hFindFile);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern int GetFileAttributesW(string lpFileName);

        [DllImport("kernel32.dll")]
        internal static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetProcessWorkingSetSize(IntPtr hProcess, IntPtr dwMinimumWorkingSetSize, IntPtr dwMaximumWorkingSetSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool AttachConsole(int dwProcessId);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetProcessDPIAware();

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetProcessDpiAwarenessContext(IntPtr dpiFlag);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool DestroyIcon(IntPtr hIcon);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        internal static extern IntPtr SHGetFileInfoW(
            string pszPath,
            uint dwFileAttributes,
            ref SHFILEINFOW psfi,
            uint cbFileInfo,
            uint uFlags
        );

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        internal static extern uint ExtractIconExW(
            string lpszFile,
            int nIconIndex,
            IntPtr[] phiconLarge,
            IntPtr[] phiconSmall,
            uint nIcons
        );

        [DllImport("shell32.dll", EntryPoint = "SHFileOperationW", CharSet = CharSet.Unicode)]
        internal static extern int SHFileOperationW64(ref SHFILEOPSTRUCTW64 FileOp);

        [DllImport("shell32.dll", EntryPoint = "SHFileOperationW", CharSet = CharSet.Unicode)]
        internal static extern int SHFileOperationW32(ref SHFILEOPSTRUCTW32 FileOp);

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        internal static extern int SHLoadIndirectString(
            string pszSource,
            StringBuilder pszOutBuf,
            uint cchOutBuf,
            IntPtr ppvReserved
        );

        internal static void EnableDpiAwareness()
        {
            try
            {
                // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = -4
                if (!SetProcessDpiAwarenessContext(new IntPtr(-4)))
                {
                    SetProcessDPIAware();
                }
            }
            catch
            {
                try
                {
                    SetProcessDPIAware();
                }
                catch
                {
                    // Ignore on older environments
                }
            }
        }

        internal static string TryResolveIndirectString(string resourceRef)
        {
            if (string.IsNullOrEmpty(resourceRef))
            {
                return null;
            }
            try
            {
                StringBuilder sb = new StringBuilder(512);
                int hr = SHLoadIndirectString(resourceRef, sb, (uint)sb.Capacity, IntPtr.Zero);
                if (hr == 0)
                {
                    string resolved = sb.ToString().Trim();
                    if (resolved.Length > 0)
                    {
                        return resolved;
                    }
                }
            }
            catch
            {
                // Ignore resolution errors
            }
            return null;
        }

        internal static bool IsReparsePoint(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }
            int attr = GetFileAttributesW(path);
            if (attr == INVALID_FILE_ATTRIBUTES)
            {
                return false;
            }
            return (attr & FILE_ATTRIBUTE_REPARSE_POINT) != 0;
        }

        internal static bool MoveToRecycleBin(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }
            string expanded = Environment.ExpandEnvironmentVariables(path.Trim());
            if (expanded.IndexOf('*') >= 0 || expanded.IndexOf('?') >= 0 ||
                expanded.StartsWith(@"\\?\", StringComparison.Ordinal) ||
                expanded.StartsWith(@"\\.\", StringComparison.Ordinal))
            {
                return false;
            }
            string fullPath;
            try
            {
                fullPath = Path.GetFullPath(expanded).TrimEnd('\\');
                if (fullPath.Length == 2 && fullPath[1] == ':')
                {
                    fullPath += "\\";
                }
            }
            catch
            {
                return false;
            }
            if (fullPath.Length <= 3 || fullPath.Length >= 260)
            {
                return false;
            }
            // SHFileOperationW requires double null termination on pFrom
            string doubleNullPath = fullPath + "\0\0";
            ushort flags = FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_NOERRORUI | FOF_SILENT | FOF_WANTNUKEWARNING;

            try
            {
                if (IntPtr.Size == 4)
                {
                    SHFILEOPSTRUCTW32 op32 = new SHFILEOPSTRUCTW32();
                    op32.hwnd = IntPtr.Zero;
                    op32.wFunc = FO_DELETE;
                    op32.pFrom = doubleNullPath;
                    op32.pTo = null;
                    op32.fFlags = flags;
                    int res32 = SHFileOperationW32(ref op32);
                    return res32 == 0 && !op32.fAnyOperationsAborted;
                }
                else
                {
                    SHFILEOPSTRUCTW64 op64 = new SHFILEOPSTRUCTW64();
                    op64.hwnd = IntPtr.Zero;
                    op64.wFunc = FO_DELETE;
                    op64.pFrom = doubleNullPath;
                    op64.pTo = null;
                    op64.fFlags = flags;
                    int res64 = SHFileOperationW64(ref op64);
                    return res64 == 0 && !op64.fAnyOperationsAborted;
                }
            }
            catch
            {
                return false;
            }
        }

        private struct DirStackEntry
        {
            public string Path;
            public int Depth;
        }

        internal static long CalculateDirectorySizeFast(string rootDir, int maxDepth, int maxEntries, out int fileCount)
        {
            fileCount = 0;
            if (string.IsNullOrEmpty(rootDir) || !Directory.Exists(rootDir) || IsReparsePoint(rootDir))
            {
                return 0;
            }

            long totalBytes = 0;
            int visitedEntries = 0;
            Stack<DirStackEntry> stack = new Stack<DirStackEntry>();

            DirStackEntry rootEntry = new DirStackEntry();
            rootEntry.Path = rootDir.TrimEnd('\\');
            rootEntry.Depth = 0;
            stack.Push(rootEntry);

            while (stack.Count > 0 && visitedEntries < maxEntries)
            {
                DirStackEntry current = stack.Pop();
                string searchPattern = current.Path + @"\*";
                WIN32_FIND_DATAW findData;
                IntPtr hFind = FindFirstFileW(searchPattern, out findData);
                if (hFind == INVALID_HANDLE_VALUE)
                {
                    continue;
                }

                try
                {
                    do
                    {
                        string name = findData.cFileName;
                        if (name == "." || name == "..")
                        {
                            continue;
                        }

                        visitedEntries++;
                        if (visitedEntries >= maxEntries)
                        {
                            break;
                        }

                        bool isReparse = (findData.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT) != 0;
                        if (isReparse)
                        {
                            continue;
                        }

                        bool isDir = (findData.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) != 0;
                        if (isDir)
                        {
                            if (current.Depth < maxDepth)
                            {
                                DirStackEntry child = new DirStackEntry();
                                child.Path = current.Path + @"\" + name;
                                child.Depth = current.Depth + 1;
                                stack.Push(child);
                            }
                        }
                        else
                        {
                            long fileSize = (((long)findData.nFileSizeHigh) << 32) | (uint)findData.nFileSizeLow;
                            if (fileSize > 0)
                            {
                                totalBytes += fileSize;
                            }
                            fileCount++;
                        }
                    }
                    while (FindNextFileW(hFind, out findData));
                }
                finally
                {
                    FindClose(hFind);
                }
            }

            return totalBytes;
        }
    }
}
