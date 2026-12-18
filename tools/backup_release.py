# -*- coding: utf-8 -*-
"""LiteUninstall（轻卸）双盘备份与归档脚本。

按版本号归档至：
  1. 主目录：E:\\QQYGJX\\轻卸\\v<version>\\
       - LiteUninstall.exe
       - 使用说明.txt
       - 轻卸_Windows版_v<version>.zip
       - 源码包.zip
       - 发布说明.txt
  2. 镜像目录：D:\\WENJIAN\\ZX\\RJGJX\\
       - 轻卸_Windows版_v<version>.zip
       - 轻卸_源码包_v<version>.zip
     （目标若已存在则跳过，绝不覆盖旧版本。）

用法：
    python tools\\backup_release.py [版本号，默认 1.0.0]
"""

import hashlib
import os
import shutil
import subprocess
import sys
import tempfile
import time
import zipfile

PROJ = r"D:\WENJIAN\AI\FZL\AppUninstaller"
DOC = os.path.join(PROJ, "使用说明.txt")
README = os.path.join(PROJ, "README.md")
LICENSE_FILE = os.path.join(PROJ, "LICENSE")
DIST_EXE = os.path.join(PROJ, "dist", "LiteUninstall.exe")
CSC_EXE = r"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"

BASE = r"E:\QQYGJX\轻卸"
MIRROR = r"D:\WENJIAN\ZX\RJGJX"
PKG_NAME = "轻卸"
REPO = "L1ngYueSheng/LiteUninstall"
DEFAULT_VERSION = "1.0.0"

EXCLUDE_DIRS = {".git", "dist", "bin", "obj", "__pycache__"}
EXCLUDE_FILES = {"liteuninstall.ini", "liteuninstall.exe"}
EXCLUDE_EXTS = {".zip", ".pdb", ".log", ".user", ".suo"}


def sha256(path: str) -> str:
    """Compute hex SHA-256 digest for a file."""
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for block in iter(lambda: f.read(1 << 20), b""):
            h.update(block)
    return h.hexdigest()


def _latest_source_mtime() -> float:
    latest = 0.0
    src_dir = os.path.join(PROJ, "src")
    if os.path.isdir(src_dir):
        for name in os.listdir(src_dir):
            if name.lower().endswith(".cs"):
                latest = max(latest, os.path.getmtime(os.path.join(src_dir, name)))
    ico_path = os.path.join(PROJ, "assets", "app.ico")
    if os.path.isfile(ico_path):
        latest = max(latest, os.path.getmtime(ico_path))
    return latest


def ensure_exe(temp_dir: str) -> str:
    """Return up-to-date dist/LiteUninstall.exe or compile cleanly into temp_dir."""
    latest_src = _latest_source_mtime()
    if os.path.isfile(DIST_EXE) and os.path.getsize(DIST_EXE) > 20 * 1024:
        if os.path.getmtime(DIST_EXE) >= latest_src:
            return DIST_EXE

    if not os.path.isfile(CSC_EXE):
        raise SystemExit(f"!! 找不到最新的 {DIST_EXE} 且无法定位编译器 {CSC_EXE}")

    ico_path = os.path.join(PROJ, "assets", "app.ico")
    gen_script = os.path.join(PROJ, "tools", "generate_icon.ps1")
    if not os.path.isfile(ico_path) and os.path.isfile(gen_script):
        subprocess.run(
            ["powershell", "-ExecutionPolicy", "Bypass", "-File", gen_script],
            cwd=PROJ,
            check=True,
        )

    src_dir = os.path.join(PROJ, "src")
    cs_files = sorted(
        os.path.join(src_dir, name)
        for name in os.listdir(src_dir)
        if name.lower().endswith(".cs")
    )
    if not cs_files:
        raise SystemExit("!! src/ 下没有 C# 源码文件")

    out_exe = os.path.join(temp_dir, "LiteUninstall.exe")
    cmd = [
        CSC_EXE,
        "/nologo",
        "/target:winexe",
        "/optimize+",
        "/platform:anycpu",
        "/codepage:65001",
        "/utf8output",
        "/warn:4",
        "/r:System.dll",
        "/r:System.Core.dll",
        "/r:System.Drawing.dll",
        "/r:System.Windows.Forms.dll",
        "/r:System.Xml.dll",
        f"/out:{out_exe}",
    ]
    if os.path.isfile(ico_path):
        cmd.append(f"/win32icon:{ico_path}")
    cmd.extend(cs_files)
    res = subprocess.run(cmd)
    if res.returncode != 0 or not os.path.isfile(out_exe):
        raise SystemExit("!! 编译 LiteUninstall.exe 失败")
    return out_exe


def create_source_zip(src_zip: str) -> int:
    """Pack AppUninstaller source tree excluding .git, dist, LiteUninstall.ini, and binaries."""
    count = 0
    with zipfile.ZipFile(src_zip, "w", zipfile.ZIP_DEFLATED) as z:
        for root, dirs, files in os.walk(PROJ):
            dirs[:] = sorted(d for d in dirs if d not in EXCLUDE_DIRS)
            for fname in sorted(files):
                lower = fname.lower()
                _, ext = os.path.splitext(lower)
                if lower in EXCLUDE_FILES or ext in EXCLUDE_EXTS:
                    continue
                full_path = os.path.join(root, fname)
                rel_path = os.path.relpath(full_path, PROJ).replace("\\", "/")
                z.write(full_path, rel_path)
                count += 1
    return count


def main(argv=None) -> int:
    argv = list(sys.argv[1:] if argv is None else argv)
    ver = argv[0].lstrip("vV") if argv else DEFAULT_VERSION

    for req in (DOC, README, LICENSE_FILE):
        if not os.path.isfile(req):
            raise SystemExit(f"!! 缺少必需文件：{req}")

    out_dir = os.path.join(BASE, f"v{ver}")
    os.makedirs(out_dir, exist_ok=True)

    temp_dir = tempfile.mkdtemp(prefix="liteuninstall_bak_")
    try:
        exe_src = ensure_exe(temp_dir)

        exe_dst = os.path.join(out_dir, "LiteUninstall.exe")
        shutil.copy2(exe_src, exe_dst)
        exe_size = os.path.getsize(exe_dst)
        exe_sha = sha256(exe_dst)
        print(f"程序  {'LiteUninstall.exe':<30} {exe_size / 1024:8.2f} KB  sha256 {exe_sha[:16]}…")

        doc_dst = os.path.join(out_dir, "使用说明.txt")
        shutil.copy2(DOC, doc_dst)
        print(f"说明  {'使用说明.txt':<30}（取自 {DOC}）")

        pkg_zip_name = f"{PKG_NAME}_Windows版_v{ver}.zip"
        pkg_zip = os.path.join(out_dir, pkg_zip_name)
        with zipfile.ZipFile(pkg_zip, "w", zipfile.ZIP_DEFLATED) as z:
            z.write(exe_dst, "LiteUninstall.exe")
            z.write(doc_dst, "使用说明.txt")
            z.write(README, "README.md")
            z.write(LICENSE_FILE, "LICENSE")
        pkg_size = os.path.getsize(pkg_zip)
        pkg_sha = sha256(pkg_zip)
        print(f"整包  {pkg_zip_name:<30} {pkg_size / 1024:8.2f} KB  （内含 EXE、使用说明、README、LICENSE）")

        src_zip_name = "源码包.zip"
        src_zip = os.path.join(out_dir, src_zip_name)
        src_count = create_source_zip(src_zip)
        src_size = os.path.getsize(src_zip)
        src_sha = sha256(src_zip)
        print(f"源码  {src_zip_name:<30} {src_count} 个文件  {src_size / 1024:.2f} KB")

        note_path = os.path.join(out_dir, "发布说明.txt")
        now_str = time.strftime("%Y-%m-%d %H:%M:%S")
        lines = [
            f"LiteUninstall（轻卸）· Windows 绿色版 v{ver}",
            f"备份时间：{now_str}",
            f"GitHub 仓库：https://github.com/{REPO}",
            f"Releases 发布页：https://github.com/{REPO}/releases/tag/v{ver}",
            "",
            "目录文件清单：",
            "  LiteUninstall.exe",
            f"    大小：{exe_size} 字节（{exe_size / 1024:.2f} KB）",
            f"    SHA-256：{exe_sha}",
            f"  {pkg_zip_name}",
            "    内含 LiteUninstall.exe + 使用说明.txt + README.md + LICENSE（整包分发用）",
            f"    大小：{pkg_size} 字节（{pkg_size / 1024:.2f} KB）",
            f"    SHA-256：{pkg_sha}",
            f"  {src_zip_name}",
            f"    共 {src_count} 个工程文件（已排除 .git / dist / LiteUninstall.ini / 二进制产物）",
            f"    大小：{src_size} 字节（{src_size / 1024:.2f} KB）",
            f"    SHA-256：{src_sha}",
            "  使用说明.txt",
            "    与工程根目录 使用说明.txt 一致",
            "",
            "使用与二次编译说明：",
            "  1. 直接双击 LiteUninstall.exe 即可使用（Windows 10/11 原生 .NET Framework 4.8，零额外运行库）。",
            "  2. 卸载系统级软件或清理 HKLM / Program Files 残留时，可在界面右上角点击「管理员提权」。",
            "  3. 解压 源码包.zip 后运行 powershell -ExecutionPolicy Bypass -File .\\build.ps1 即可重编。",
            "",
        ]
        with open(note_path, "w", encoding="utf-8", newline="\n") as f:
            f.write("\n".join(lines))
        print(f"清单  {'发布说明.txt':<30} 已写入")

        if os.path.isdir(MIRROR):
            mirror_src_name = f"{PKG_NAME}_源码包_v{ver}.zip"
            print(f"\n镜像备份到 {MIRROR}：")
            for src_file, dst_name in ((pkg_zip, pkg_zip_name), (src_zip, mirror_src_name)):
                dst_file = os.path.join(MIRROR, dst_name)
                if os.path.exists(dst_file):
                    print(f"  [跳过·已存在] {dst_name}")
                    continue
                shutil.copy2(src_file, dst_file)
                if sha256(src_file) != sha256(dst_file):
                    raise SystemExit(f"!! 镜像复制校验失败：{dst_file}")
                print(f"  {dst_name:<36} {os.path.getsize(dst_file) / 1024:7.2f} KB  哈希校验：True")
        else:
            print(f"\n（跳过镜像备份：目录不存在 {MIRROR}）")

        print(f"\n备份完成！主目录：{out_dir}")
        return 0
    finally:
        shutil.rmtree(temp_dir, ignore_errors=True)


if __name__ == "__main__":
    raise SystemExit(main())
