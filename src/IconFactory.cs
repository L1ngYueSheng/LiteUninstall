using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LiteUninstall
{
    internal static class IconFactory
    {
        public static int GetListIconSize()
        {
            return Math.Max(18, Math.Min(32, SystemInformation.SmallIconSize.Width + 2));
        }

        public static Icon GetWindowIcon()
        {
            try
            {
                Icon assoc = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (assoc != null)
                {
                    return assoc;
                }
            }
            catch
            {
                // Fallback to generated icon
            }
            int size = Math.Max(32, Math.Min(64, SystemInformation.IconSize.Width));
            return CreateAppIcon(size);
        }

        public static Icon GetTrayIcon()
        {
            int size = Math.Max(16, Math.Min(32, SystemInformation.SmallIconSize.Width));
            return CreateAppIcon(size);
        }

        public static Icon CreateAppIcon(int size)
        {
            using (Bitmap bmp = new Bitmap(size, size))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);

                float pad = size * 0.08f;
                float d = size - pad * 2.0f;
                RectangleF rect = new RectangleF(pad, pad, d, d);

                using (LinearGradientBrush bgBrush = new LinearGradientBrush(
                    rect,
                    Color.FromArgb(16, 148, 128),
                    Color.FromArgb(14, 108, 178),
                    45f))
                using (GraphicsPath path = CreateRoundedRect(rect, size * 0.24f))
                {
                    g.FillPath(bgBrush, path);
                }

                float stroke = Math.Max(1.4f, size * 0.088f);
                using (Pen boxPen = new Pen(Color.White, stroke))
                {
                    boxPen.StartCap = LineCap.Round;
                    boxPen.EndCap = LineCap.Round;
                    boxPen.LineJoin = LineJoin.Round;
                    float bx = size * 0.22f;
                    float by = size * 0.24f;
                    float bw = size * 0.44f;
                    float bh = size * 0.48f;
                    g.DrawLine(boxPen, bx, by, bx + bw, by);
                    g.DrawLine(boxPen, bx, by, bx, by + bh);
                    g.DrawLine(boxPen, bx + bw, by, bx + bw, by + bh * 0.52f);
                    g.DrawLine(boxPen, bx, by + bh, bx + bw * 0.52f, by + bh);
                    g.DrawLine(boxPen, bx, by + size * 0.12f, bx + bw, by + size * 0.12f);
                }

                float cx = size * 0.69f;
                float cy = size * 0.69f;
                float xh = size * 0.115f;
                using (Pen xPen = new Pen(Color.White, Math.Max(1.5f, size * 0.092f)))
                {
                    xPen.StartCap = LineCap.Round;
                    xPen.EndCap = LineCap.Round;
                    g.DrawLine(xPen, cx - xh, cy - xh, cx + xh, cy + xh);
                    g.DrawLine(xPen, cx + xh, cy - xh, cx - xh, cy + xh);
                }

                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    using (Icon temp = Icon.FromHandle(hIcon))
                    {
                        return (Icon)temp.Clone();
                    }
                }
                finally
                {
                    NativeMethods.DestroyIcon(hIcon);
                }
            }
        }

        public static Bitmap CreateFallbackDesktopBitmap(int size)
        {
            Bitmap bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                float pad = size * 0.08f;
                float d = size - pad * 2.0f;
                RectangleF rect = new RectangleF(pad, pad, d, d);
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(100, 116, 139)))
                using (GraphicsPath path = CreateRoundedRect(rect, size * 0.22f))
                {
                    g.FillPath(bg, path);
                }

                using (SolidBrush fg = new SolidBrush(Color.White))
                {
                    float barH = Math.Max(2f, size * 0.16f);
                    g.FillRectangle(fg, size * 0.25f, size * 0.26f, size * 0.50f, barH);
                    g.FillRectangle(fg, size * 0.25f, size * 0.50f, size * 0.50f, size * 0.24f);
                }
            }
            return bmp;
        }

        public static Bitmap CreateFallbackUwpBitmap(int size)
        {
            Bitmap bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                float pad = size * 0.08f;
                float d = size - pad * 2.0f;
                RectangleF rect = new RectangleF(pad, pad, d, d);
                using (LinearGradientBrush bg = new LinearGradientBrush(
                    rect,
                    Color.FromArgb(16, 148, 128),
                    Color.FromArgb(14, 108, 178),
                    45f))
                using (GraphicsPath path = CreateRoundedRect(rect, size * 0.22f))
                {
                    g.FillPath(bg, path);
                }

                using (SolidBrush tile = new SolidBrush(Color.White))
                {
                    float w = size * 0.20f;
                    float gap = size * 0.08f;
                    float x1 = size * 0.26f;
                    float x2 = x1 + w + gap;
                    float y1 = size * 0.26f;
                    float y2 = y1 + w + gap;
                    g.FillRectangle(tile, x1, y1, w, w);
                    g.FillRectangle(tile, x2, y1, w, w);
                    g.FillRectangle(tile, x1, y2, w, w);
                    g.FillRectangle(tile, x2, y2, w, w);
                }
            }
            return bmp;
        }

        public static Bitmap CreateBrokenAppBitmap(int size)
        {
            Bitmap bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                float pad = size * 0.08f;
                float d = size - pad * 2.0f;
                RectangleF rect = new RectangleF(pad, pad, d, d);
                using (SolidBrush bg = new SolidBrush(Color.FromArgb(220, 38, 38)))
                using (GraphicsPath path = CreateRoundedRect(rect, size * 0.22f))
                {
                    g.FillPath(bg, path);
                }

                float stroke = Math.Max(1.6f, size * 0.12f);
                using (Pen pen = new Pen(Color.White, stroke))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    g.DrawLine(pen, size * 0.50f, size * 0.26f, size * 0.50f, size * 0.55f);
                }
                using (SolidBrush dot = new SolidBrush(Color.White))
                {
                    float r = Math.Max(1.2f, size * 0.075f);
                    g.FillEllipse(dot, size * 0.50f - r, size * 0.72f - r, r * 2f, r * 2f);
                }
            }
            return bmp;
        }

        public static Bitmap ExtractAppIconBitmap(InstalledApp app, int size)
        {
            if (app == null)
            {
                return null;
            }

            if (app.Category == AppCategory.StoreUwp)
            {
                return TryLoadUwpLogoBitmap(app.PackageLogoPath, size);
            }

            // 1. Try DisplayIcon
            if (!string.IsNullOrEmpty(app.DisplayIcon))
            {
                string iconFile;
                int iconIndex;
                CommandLineParser.ParseDisplayIcon(app.DisplayIcon, out iconFile, out iconIndex);
                if (!string.IsNullOrEmpty(iconFile) && File.Exists(iconFile))
                {
                    Bitmap fromDisplay = ExtractFromFile(iconFile, iconIndex, size);
                    if (fromDisplay != null)
                    {
                        return fromDisplay;
                    }
                }
            }

            // 2. Try UninstallString executable (skip generic msiexec)
            if (!string.IsNullOrEmpty(app.UninstallString))
            {
                string exePath;
                string args;
                CommandLineParser.SplitCommandLine(app.UninstallString, out exePath, out args);
                if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
                {
                    string exeName = Path.GetFileName(exePath);
                    if (!exeName.Equals("msiexec.exe", StringComparison.OrdinalIgnoreCase))
                    {
                        Bitmap fromUninst = ExtractFromFile(exePath, 0, size);
                        if (fromUninst != null)
                        {
                            return fromUninst;
                        }
                    }
                }
            }

            // 3. Try primary executable inside InstallLocation
            if (!string.IsNullOrEmpty(app.InstallLocation) && Directory.Exists(app.InstallLocation))
            {
                try
                {
                    string[] exes = Directory.GetFiles(app.InstallLocation, "*.exe", SearchOption.TopDirectoryOnly);
                    string chosen = null;
                    for (int i = 0; i < exes.Length; i++)
                    {
                        string name = Path.GetFileName(exes[i]);
                        if (name.IndexOf("unins", StringComparison.OrdinalIgnoreCase) >= 0 ||
                            name.IndexOf("setup", StringComparison.OrdinalIgnoreCase) >= 0)
                        {
                            if (chosen == null)
                            {
                                chosen = exes[i];
                            }
                            continue;
                        }
                        chosen = exes[i];
                        break;
                    }
                    if (!string.IsNullOrEmpty(chosen))
                    {
                        return ExtractFromFile(chosen, 0, size);
                    }
                }
                catch
                {
                    // Ignore inaccessible folder
                }
            }

            return null;
        }

        private static Bitmap ExtractFromFile(string filePath, int iconIndex, int size)
        {
            string ext = Path.GetExtension(filePath).ToLowerInvariant();
            if (ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".bmp")
            {
                try
                {
                    using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                    using (Image img = Image.FromStream(fs))
                    {
                        return ResizeBitmap(img, size);
                    }
                }
                catch
                {
                    return null;
                }
            }

            if (iconIndex != 0)
            {
                IntPtr[] large = new IntPtr[1];
                IntPtr[] small = new IntPtr[1];
                uint extracted = 0;
                try
                {
                    extracted = NativeMethods.ExtractIconExW(filePath, iconIndex, large, small, 1u);
                }
                catch
                {
                    extracted = 0;
                }

                IntPtr targetHandle = size <= 20 && small[0] != IntPtr.Zero ? small[0] : large[0];
                if (targetHandle == IntPtr.Zero)
                {
                    targetHandle = small[0] != IntPtr.Zero ? small[0] : large[0];
                }

                try
                {
                    if (extracted > 0 && targetHandle != IntPtr.Zero)
                    {
                        return IconHandleToBitmap(targetHandle, size);
                    }
                }
                finally
                {
                    if (large[0] != IntPtr.Zero)
                    {
                        NativeMethods.DestroyIcon(large[0]);
                    }
                    if (small[0] != IntPtr.Zero)
                    {
                        NativeMethods.DestroyIcon(small[0]);
                    }
                }
            }

            return ExtractShellFileIconBitmap(filePath, size);
        }

        private static Bitmap ExtractShellFileIconBitmap(string filePath, int size)
        {
            NativeMethods.SHFILEINFOW shfi = new NativeMethods.SHFILEINFOW();
            uint flags = NativeMethods.SHGFI_ICON | (size <= 20 ? NativeMethods.SHGFI_SMALLICON : NativeMethods.SHGFI_LARGEICON);
            IntPtr res = NativeMethods.SHGetFileInfoW(
                filePath,
                0u,
                ref shfi,
                (uint)Marshal.SizeOf(typeof(NativeMethods.SHFILEINFOW)),
                flags
            );

            if (res == IntPtr.Zero || shfi.hIcon == IntPtr.Zero)
            {
                return null;
            }

            try
            {
                return IconHandleToBitmap(shfi.hIcon, size);
            }
            finally
            {
                NativeMethods.DestroyIcon(shfi.hIcon);
            }
        }

        private static Bitmap IconHandleToBitmap(IntPtr hIcon, int size)
        {
            try
            {
                using (Icon icon = Icon.FromHandle(hIcon))
                {
                    Bitmap dst = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                    using (Graphics g = Graphics.FromImage(dst))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.Clear(Color.Transparent);
                        g.DrawIcon(icon, new Rectangle(0, 0, size, size));
                    }
                    return dst;
                }
            }
            catch
            {
                return null;
            }
        }

        private static Bitmap TryLoadUwpLogoBitmap(string logoCandidatePath, int size)
        {
            if (string.IsNullOrEmpty(logoCandidatePath))
            {
                return null;
            }

            try
            {
                string resolved = ResolveUwpLogoFile(logoCandidatePath);
                if (string.IsNullOrEmpty(resolved) || !File.Exists(resolved))
                {
                    return null;
                }

                using (FileStream fs = new FileStream(resolved, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (Image src = Image.FromStream(fs))
                {
                    return ResizeBitmap(src, size);
                }
            }
            catch
            {
                return null;
            }
        }

        private static string ResolveUwpLogoFile(string candidate)
        {
            if (File.Exists(candidate))
            {
                return candidate;
            }

            string dir = Path.GetDirectoryName(candidate);
            string baseName = Path.GetFileNameWithoutExtension(candidate);
            string ext = Path.GetExtension(candidate);
            if (string.IsNullOrEmpty(ext))
            {
                ext = ".png";
            }

            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir) || string.IsNullOrEmpty(baseName))
            {
                return null;
            }

            string[] matches = Directory.GetFiles(dir, baseName + "*" + ext);
            if (matches.Length == 0)
            {
                matches = Directory.GetFiles(dir, baseName + "*.png");
            }
            if (matches.Length == 0)
            {
                return null;
            }

            // Prefer light-mode or targetsize-24/32/48 or scale-100 without contrast-black
            string best = matches[0];
            int bestScore = int.MinValue;
            for (int i = 0; i < matches.Length; i++)
            {
                string m = Path.GetFileName(matches[i]).ToLowerInvariant();
                int score = 0;
                if (m.IndexOf("contrast", StringComparison.Ordinal) >= 0)
                {
                    score -= 100;
                }
                if (m.IndexOf("targetsize-32", StringComparison.Ordinal) >= 0 ||
                    m.IndexOf("targetsize-24", StringComparison.Ordinal) >= 0 ||
                    m.IndexOf("scale-100", StringComparison.Ordinal) >= 0)
                {
                    score += 30;
                }
                if (m.IndexOf("altform-unplated", StringComparison.Ordinal) >= 0)
                {
                    score += 10;
                }
                if (score > bestScore)
                {
                    bestScore = score;
                    best = matches[i];
                }
            }
            return best;
        }

        private static Bitmap ResizeBitmap(Image src, int size)
        {
            Bitmap dst = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(dst))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);
                g.DrawImage(src, new Rectangle(0, 0, size, size));
            }
            return dst;
        }

        private static GraphicsPath CreateRoundedRect(RectangleF rect, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float d = radius * 2f;
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
