# LiteUninstall（轻卸）— 轻量低占用软件卸载与残留清理工具

专为 Windows 打造的纯原生超轻量软件卸载工具（对标 Geek Uninstaller）：与 **LiteClean（轻清）**、**LiteStart（轻启）** 同源架构，基于系统内置 `.NET Framework 4.8` 编译为单一绿色可执行文件，**无需安装额外运行库、不写臃肿依赖、极低内存占用、空闲 0% CPU**。

## 下载使用（绿色免安装）

- **单文件直链下载**：[LiteUninstall.exe](https://github.com/L1ngYueSheng/LiteUninstall/releases/latest/download/LiteUninstall.exe)
- **便携压缩包**：[LiteUninstall-v1.0.1-portable.zip](https://github.com/L1ngYueSheng/LiteUninstall/releases/latest/download/LiteUninstall-v1.0.1-portable.zip)
- **全部发行版（Releases）**：https://github.com/L1ngYueSheng/LiteUninstall/releases

---

## 核心特性

1. **极致轻量化与低占用**
   - 单文件 `LiteUninstall.exe` 绿色便携运行，配置保存为 UTF-8 `LiteUninstall.ini`。
   - **原生低分配扫描**：通过 Win32 `FindFirstFileW` / `FindNextFileW`、`XmlReader` 与 `SHLoadIndirectString` 直接解析程序信息与商店应用本地化名称，无需启动外部脚本即可毫秒级加载列表。
   - **工作集主动裁剪**：扫描、清理完成或关闭窗口驻留托盘时彻底销毁 UI 资源并调用 `GC.Collect` + `SetProcessWorkingSetSize(-1, -1)` 裁剪工作集内存。

2. **全覆盖软件类型**
   - **桌面程序 (Win32)**：覆盖 `HKLM` (64位与 32位 `WOW6432Node`) 与 `HKCU` 全部卸载项，自动识别 `MsiExec`、`QuietUninstallString` 及已缺失卸载程序/安装目录的**异常/失效条目**。
   - **微软商店应用 (UWP)**：快速读取用户商店应用清单，自动解析多语言显示名称与应用图标，支持安全卸载。

3. **深度卸载与智能残留清理**
   - **卸载后自动扫残**：标准卸载完成后自动深度扫描安装目录、`AppData` (`Roaming` / `Local` / `LocalLow`)、`ProgramData`、开始菜单/桌面快捷方式及对应注册表残留。
   - **强制卸载**：针对卸载程序已损坏或无法正常卸载的顽固软件，跳过原卸载向导直接扫描并勾选清理全部关联文件与注册表项。
   - **多重安全防线**：内置高危路径与注册表父键拦截（绝不误删系统目录、用户根文件夹或核心注册表键），跳过符号链接/联接点，默认将删除文件先移入回收站。

4. **Geek 式便捷操作**
   - 实时搜索（`Ctrl+F`）、多列排序（名称/大小/安装日期/发布者/版本/类型）、静默卸载、仅移除列表条目、打开安装目录、一键定位注册表（`LastKey`）、查看详细信息、导出 HTML/CSV/TXT 软件清单、操作记录与管理员一键提权。

---

## 命令行参数

| 参数 | 作用 |
| --- | --- |
| `LiteUninstall.exe` | 打开图形界面 |
| `LiteUninstall.exe --tray` | 静默启动并驻留系统托盘 |
| `LiteUninstall.exe --list` | 列出桌面程序 (Win32) |
| `LiteUninstall.exe --list-uwp` | 列出微软商店应用 (UWP) |
| `LiteUninstall.exe --list-all` | 列出全部已安装程序 |
| `LiteUninstall.exe --search <关键词>` | 按名称或发布者搜索软件 |
| `LiteUninstall.exe --export <文件路径>` | 导出软件清单（支持 `.html` / `.csv` / `.txt`） |

---

## 编译方式

在 `AppUninstaller` 目录运行以下命令即可重新编译：

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```
