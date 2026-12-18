using System;
using System.IO;
using System.Text.RegularExpressions;

namespace LiteUninstall
{
    internal static class CommandLineParser
    {
        private static readonly Regex MsiGuidRegex = new Regex(
            @"\{[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}\}",
            RegexOptions.Compiled
        );

        private static readonly string[] KnownExtensions = new string[]
        {
            ".exe", ".msi", ".bat", ".cmd", ".com", ".vbs", ".ps1"
        };

        public static void SplitCommandLine(string commandLine, out string fileName, out string arguments)
        {
            fileName = string.Empty;
            arguments = string.Empty;

            if (string.IsNullOrEmpty(commandLine))
            {
                return;
            }

            string trimmed = Environment.ExpandEnvironmentVariables(commandLine.Trim());
            if (trimmed.Length == 0)
            {
                return;
            }

            // 1. Quoted executable path
            if (trimmed[0] == '"')
            {
                int endQuote = trimmed.IndexOf('"', 1);
                if (endQuote > 1)
                {
                    fileName = ResolveExecutablePath(trimmed.Substring(1, endQuote - 1).Trim());
                    if (endQuote + 1 < trimmed.Length)
                    {
                        arguments = trimmed.Substring(endQuote + 1).Trim();
                    }
                    return;
                }
            }

            // 2. Direct full path without arguments
            string direct = ResolveExecutablePath(trimmed);
            if (!string.IsNullOrEmpty(direct) && File.Exists(direct))
            {
                fileName = direct;
                return;
            }

            // 3. Unquoted path with spaces: iteratively test File.Exists at whitespace splits
            for (int i = 0; i < trimmed.Length; i++)
            {
                if (char.IsWhiteSpace(trimmed[i]))
                {
                    string candidate = trimmed.Substring(0, i).Trim();
                    if (candidate.Length > 0)
                    {
                        string resolved = ResolveExecutablePath(candidate);
                        if (!string.IsNullOrEmpty(resolved) && File.Exists(resolved))
                        {
                            fileName = resolved;
                            arguments = trimmed.Substring(i + 1).Trim();
                            return;
                        }
                    }
                }
            }

            // 4. Fallback: match known executable extensions even if file is missing (for broken entry detection)
            string lower = trimmed.ToLowerInvariant();
            for (int i = 0; i < KnownExtensions.Length; i++)
            {
                string ext = KnownExtensions[i];
                int idx = 0;
                while (idx < lower.Length)
                {
                    int hit = lower.IndexOf(ext, idx, StringComparison.Ordinal);
                    if (hit < 0)
                    {
                        break;
                    }
                    int splitPos = hit + ext.Length;
                    if (splitPos == trimmed.Length || char.IsWhiteSpace(trimmed[splitPos]))
                    {
                        fileName = ResolveExecutablePath(trimmed.Substring(0, splitPos).Trim());
                        if (splitPos < trimmed.Length)
                        {
                            arguments = trimmed.Substring(splitPos).Trim();
                        }
                        return;
                    }
                    idx = hit + 1;
                }
            }

            // 5. Fallback: split on first whitespace
            int firstSpace = trimmed.IndexOf(' ');
            if (firstSpace > 0)
            {
                fileName = ResolveExecutablePath(trimmed.Substring(0, firstSpace).Trim());
                arguments = trimmed.Substring(firstSpace + 1).Trim();
            }
            else
            {
                fileName = ResolveExecutablePath(trimmed);
            }
        }

        public static string ResolveExecutablePath(string rawPath)
        {
            if (string.IsNullOrEmpty(rawPath))
            {
                return string.Empty;
            }

            string cleaned = Environment.ExpandEnvironmentVariables(rawPath.Trim().Trim('"'));
            if (cleaned.Length == 0)
            {
                return string.Empty;
            }

            try
            {
                if (Path.IsPathRooted(cleaned))
                {
                    return cleaned;
                }
            }
            catch
            {
                return string.Empty;
            }

            string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string[] searchRoots = new string[]
            {
                Environment.SystemDirectory,
                winDir,
                Path.Combine(winDir, @"SysWOW64"),
                Path.Combine(winDir, @"System32\WindowsPowerShell\v1.0")
            };

            for (int i = 0; i < searchRoots.Length; i++)
            {
                string root = searchRoots[i];
                if (string.IsNullOrEmpty(root))
                {
                    continue;
                }
                try
                {
                    string probe = Path.Combine(root, cleaned);
                    if (File.Exists(probe))
                    {
                        return probe;
                    }
                    if (Path.GetExtension(cleaned).Length == 0 && File.Exists(probe + ".exe"))
                    {
                        return probe + ".exe";
                    }
                }
                catch
                {
                    // Ignore invalid path chars
                }
            }

            string pathEnv = Environment.GetEnvironmentVariable("PATH");
            if (!string.IsNullOrEmpty(pathEnv))
            {
                string[] dirs = pathEnv.Split(';');
                for (int i = 0; i < dirs.Length; i++)
                {
                    string dir = dirs[i].Trim();
                    if (dir.Length == 0)
                    {
                        continue;
                    }
                    try
                    {
                        string probe = Path.Combine(dir, cleaned);
                        if (File.Exists(probe))
                        {
                            return probe;
                        }
                        if (Path.GetExtension(cleaned).Length == 0 && File.Exists(probe + ".exe"))
                        {
                            return probe + ".exe";
                        }
                    }
                    catch
                    {
                        // Ignore invalid PATH entry
                    }
                }
            }

            return cleaned;
        }

        public static bool BuildUninstallCommand(InstalledApp app, bool quiet, out string fileName, out string arguments)
        {
            fileName = string.Empty;
            arguments = string.Empty;

            if (app == null)
            {
                return false;
            }

            string raw = string.Empty;
            if (quiet && !string.IsNullOrEmpty(app.QuietUninstallString))
            {
                raw = app.QuietUninstallString;
            }
            else if (!string.IsNullOrEmpty(app.UninstallString))
            {
                raw = app.UninstallString;
            }
            else if (!string.IsNullOrEmpty(app.QuietUninstallString))
            {
                raw = app.QuietUninstallString;
            }

            if (string.IsNullOrEmpty(raw))
            {
                return false;
            }

            SplitCommandLine(raw, out fileName, out arguments);
            if (string.IsNullOrEmpty(fileName))
            {
                return false;
            }

            string fileLeaf;
            try
            {
                fileLeaf = Path.GetFileName(fileName);
            }
            catch
            {
                return false;
            }

            // Only normalize MSI installer flags when invoking msiexec itself
            bool isMsiExec = fileLeaf.Equals("msiexec.exe", StringComparison.OrdinalIgnoreCase) ||
                fileLeaf.Equals("msiexec", StringComparison.OrdinalIgnoreCase);

            if (isMsiExec)
            {
                string productGuid = ExtractMsiProductCode(arguments);
                if (string.IsNullOrEmpty(productGuid))
                {
                    productGuid = ExtractMsiProductCode(app.RegistryKeyName);
                }

                if (!string.IsNullOrEmpty(productGuid))
                {
                    if (Regex.IsMatch(arguments, @"(?:^|\s)[/-][Ii](?=\s|\{|"")", RegexOptions.IgnoreCase))
                    {
                        arguments = Regex.Replace(arguments, @"(?:^|\s)[/-][Ii]\s*", " /X", RegexOptions.IgnoreCase).Trim();
                    }
                    else if (!Regex.IsMatch(arguments, @"(?:^|\s)[/-][Xx](?=\s|\{|"")", RegexOptions.IgnoreCase))
                    {
                        arguments = "/X" + productGuid + (arguments.Length > 0 ? " " + arguments : string.Empty);
                    }

                    if (quiet &&
                        arguments.IndexOf("/qn", StringComparison.OrdinalIgnoreCase) < 0 &&
                        arguments.IndexOf("-qn", StringComparison.OrdinalIgnoreCase) < 0 &&
                        arguments.IndexOf("/quiet", StringComparison.OrdinalIgnoreCase) < 0 &&
                        arguments.IndexOf("-quiet", StringComparison.OrdinalIgnoreCase) < 0)
                    {
                        arguments = arguments + " /qn /norestart";
                    }
                }
            }

            return true;
        }

        public static string ExtractMsiProductCode(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return string.Empty;
            }
            Match m = MsiGuidRegex.Match(text);
            return m.Success ? m.Value : string.Empty;
        }

        public static void ParseDisplayIcon(string displayIcon, out string filePath, out int iconIndex)
        {
            filePath = string.Empty;
            iconIndex = 0;

            if (string.IsNullOrEmpty(displayIcon))
            {
                return;
            }

            string trimmed = Environment.ExpandEnvironmentVariables(displayIcon.Trim());
            if (trimmed.Length == 0)
            {
                return;
            }

            if (trimmed[0] == '"')
            {
                int endQuote = trimmed.IndexOf('"', 1);
                if (endQuote > 1)
                {
                    filePath = trimmed.Substring(1, endQuote - 1).Trim();
                    string rest = trimmed.Substring(endQuote + 1).Trim();
                    if (rest.StartsWith(","))
                    {
                        int parsed;
                        if (int.TryParse(rest.Substring(1).Trim(), out parsed))
                        {
                            iconIndex = parsed;
                        }
                    }
                    return;
                }
            }

            int lastComma = trimmed.LastIndexOf(',');
            if (lastComma > 0)
            {
                string right = trimmed.Substring(lastComma + 1).Trim();
                int parsed;
                if (int.TryParse(right, out parsed))
                {
                    filePath = trimmed.Substring(0, lastComma).Trim().Trim('"');
                    iconIndex = parsed;
                    return;
                }
            }

            filePath = trimmed.Trim('"');
        }
    }
}
