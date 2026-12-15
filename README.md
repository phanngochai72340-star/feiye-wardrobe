<div align="center">

# 绯夜 · Feiye Wardrobe

**Windows 11 动态衣橱壁纸 · ChatGPT / Codex 桌面伴随层 · AI CLI 动态终端（Antigravity / Codex / Claude Code）· 跨窗口氛围音乐**

[![Version](https://img.shields.io/badge/release-v2.3.2-edbbd5?style=flat-square)](https://github.com/phanngochai72340-star/feiye-wardrobe/releases/tag/v2.3.2)
[![Platform](https://img.shields.io/badge/platform-Windows%2011%20x64-17152c?style=flat-square)](#系统要求)
[![.NET](https://img.shields.io/badge/.NET-10.0-512bd4?style=flat-square)](https://dotnet.microsoft.com/)
[![License: MIT](https://img.shields.io/badge/license-MIT-4caf50?style=flat-square)](LICENSE)

[简体中文](README.md) · [English](README.en.md) · [下载 v2.3.2 安装程序](https://github.com/phanngochai72340-star/feiye-wardrobe/releases/tag/v2.3.2) · [架构与技术原理](docs/ARCHITECTURE.md) · [视频管线与美学说明](docs/ART_AND_PIPELINE.md)

<br>

<img src="docs/assets/wardrobe-ui.jpg" alt="绯夜动态衣橱主界面" width="92%">

</div>

---

## 项目简介

**绯夜（Feiye Wardrobe）** 是一款纯本地运行、零遥测、免管理员提权的 Windows x64 桌面动态陪伴应用。它内置五套原创角色 60 fps 首尾闭环高清动态造型（`B 黑天鹅`、`H2 玄金夜宴`、`A 午夜来信`、`D 翡翠夜曲`、`E 绯红`），可将灵动人物无违和地呈现于：

- **ChatGPT / Codex 桌面客户端后方**（`--chat`）：`SetWinEventHook` 零延迟贴合跟随，失焦/最小化/崩溃由独立 `--guard` 守护进程自动还原原始窗口样式；
- **Windows 11 系统主屏桌面图标后方**（`--wall`）：兼容 Win11 抬升式 `Progman` 与传统 `WorkerW`，全屏遮挡自动暂停节能，`explorer.exe` 重启自动重挂；
- **三大内置 AI CLI 动态壁纸终端**（`--agy` / `--codex` / `--claude`）：原生 PowerShell 7 + Win32 ConPTY + `xterm.js 6.0`，支持一键秒开、文件/文件夹拖放与 `Ctrl+V` 截图自动落盘安全转义插入；
- **跨窗口防重音本地氛围音乐**：导入本地多格式无损/常见音频离线播放，多窗口同时开启时全局仅单一主音源发声，关闭发声窗后按播放秒数无缝接力续播。

<div align="center">
  <img src="docs/assets/outfits-showcase.jpg" alt="五套原创造型展示：B 黑天鹅 / H2 玄金夜宴 / A 午夜来信 / D 翡翠夜曲 / E 绯红" width="92%">
  <p><sub>从左至右：B 黑天鹅（Velvet） · H2 玄金夜宴（Gilt） · A 午夜来信（Midnight） · D 翡翠夜曲（Jade） · E 绯红（Garnet）</sub></p>
</div>

---

## 核心特性

| 模块 | 能力亮点 |
|---|---|
| **视觉与播放器** | 60 fps BT.709 首尾闭环动画；单人物图层微失焦无缝换装（0 重影、0 空帧）；冷启动防掉帧预热；单套损坏时回退定妆图一轮后自动跳过继续轮换；极窄窗口（`418×287`）自适应零裁切。 |
| **三大 AI CLI 终端** | 一体化支持 **Antigravity CLI (`--agy`)**、**Codex CLI (`--codex`)**、**Claude Code (`--claude`)**；衣橱底部记住最近 6 个工作目录零弹窗秒开（按住 `Shift` 点击临时切换且绝不污染默认目录）；支持资源管理器文件夹右键菜单「在绯夜终端中打开」。 |
| **安全拖放与粘贴** | 拖入文件/文件夹、顶栏「选文件/选目录」、剪贴板文件与**截图直接 `Ctrl+V`**（自动落盘 PNG），经 `QuoteLocalPath` 防注入转义后经 `pipeAck` 管道确认一次性插入，绝不自动回车提交；WebView2 崩溃自动重建视图并只读重放最近 128 KB 输出。 |
| **ChatGPT 桌面伴随** | `SetWinEventHook` 实时跟随目标窗口位置与层级，默认仅贴合 ChatGPT 客户端（可选兼顾 Codex 桌面端）；独立 `--guard` 守护进程全程监控，异常退出秒级恢复透明度；不改写客户端文件、不读取聊天内容。 |
| **跨窗口氛围音乐** | 支持 `.mp3` / `.flac` / `.wav` / `.m4a` / `.ogg` / `.aac` / `.opus` 导入（SHA-256 同内容去重、同名不同内容自动保留）；`Local\Feiye.AudioMaster` 互斥防重音 + `MusicClock` 共享内存时间轴接力（换窗续播误差 `< 0.3s`）；锁屏与睡眠双状态独立计数自动静音。 |
| **事务级安全安装器** | 普通用户权限一键安装至 `%LOCALAPPDATA%\Programs\Feiye`；内置 44 条 SHA-256 清单逐文件校验、同卷暂存与 `Undo` 失败回滚；检测到本实例活跃 CLI 会话时拒绝强关；卸载仅移除未修改的归属文件，绝不误删个人资料、配置与已导入音乐。 |

---

## 快速上手

### 方式一：直接下载安装（推荐）

前往 [Releases (v2.3.2)](https://github.com/phanngochai72340-star/feiye-wardrobe/releases/tag/v2.3.2) 下载任一交付物：

- **`Feiye-Setup-2.3.2-win-x64.exe`**（单文件图形化向导）：双击安装，可选桌面快捷方式、开始菜单组、资源管理器文件夹右键菜单「在绯夜终端中打开」以及开机自启系统桌面壁纸。
- **`Feiye-Portable-2.3.2-win-x64.zip`**（绿色免安装便携包）：解压到任意目录，双击 `绯夜.exe` 即可使用（保持 `绯夜.exe` 与同级 `Feiye/` 文件夹在一起）。

### 方式二：从源码一键编译运行

本仓库已包含全部源码与 5 套核心应用内素材（位于 `src/web/media/`），克隆后即可直接编译运行：

#### 系统要求

- **操作系统**：Windows 11 x64（或 Windows 10 1903+ x64）
- **运行时**：Microsoft Edge WebView2 Runtime（Win11 系统默认内置）
- **开发工具**：[.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)（编译与运行主机测试）、Node.js 20+（可选，用于前端语法校验）、Python 3.11+ & Playwright（可选，用于运行前端 20 档视口回归套件）

#### 构建并运行

```powershell
git clone https://github.com/phanngochai72340-star/feiye-wardrobe.git
cd feiye-wardrobe

# 一键编译单文件主程序并输出可直接运行的 dist/ 目录（含 Feiye/ 前端与素材）
.\scripts\build.ps1

# 启动绯夜动态衣橱
.\dist\绯夜.exe
```

如需同时编译安装器底座（`FeiyeSetup.exe`）：

```powershell
.\scripts\build.ps1 -WithSetup
```

---

## 常用入口与快捷键

### 命令行参数

| 命令 | 说明 |
|---|---|
| `绯夜.exe` 或 `--preview` | 打开动态衣橱主界面 |
| `绯夜.exe --chat` | 启动 ChatGPT / Codex 桌面端伴随背景（托盘花朵右键可调浓度与造型） |
| `绯夜.exe --wall` | 启动 Windows 11 主屏桌面动态壁纸 |
| `绯夜.exe --agy [目录]` | 打开带动态壁纸的 Antigravity CLI 终端（缺省沿用记忆的工作目录） |
| `绯夜.exe --codex [目录]` | 打开带动态壁纸的 Codex CLI 终端 |
| `绯夜.exe --claude [目录]` | 打开带动态壁纸的 Claude Code 终端 |
| `绯夜.exe --stop` | 平滑退出后台聊天与桌面两个壁纸进程（不影响正在工作的 CLI 会话） |

### 衣橱与终端快捷键

- **衣橱界面**：`1`–`5` 固定五套造型 · `←` / `→` 切换造型 · `Space` 暂停/播放 · `F` 隐藏控件居中展示 · `Esc` 返回 · **拖入文件夹**切换默认终端目录 · **拖入音频文件**导入并播放 · **按住 `Shift` 点击 CLI 按钮**仅本次临时选目录。
- **终端界面**：`Ctrl+V` 粘贴文字/资源管理器文件/**剪贴板截图** · 拖入文件/文件夹自动安全引用路径 · `Ctrl+C`（有选区）或 `Ctrl+Shift+C` 复制 · `Ctrl+` / `Ctrl-` / `Ctrl+0` 调节字号 · 视图意外中断时按 `F5` 手动重建视图。

---

## 架构概览

```mermaid
flowchart TB
    User["用户操作（衣橱 / 托盘 / 右键菜单 / 快捷脚本）"] --> Main["Feiye.exe (.NET 10 WinForms 宿主)"]
    Main --> WV["WebView2 虚拟主机（零监听端口）"]
    WV -->|https://feiye.invalid| UI["index.html + wardrobe.js / terminal.html + terminal.js"]
    WV -->|https://music.feiye.invalid| MusicDir["%LOCALAPPDATA%\\Feiye\\music"]
    UI --> Scene["scene.js（单层微失焦换装 + 坏片跳过 + 统一音频播控）"]
    Main --> Chat["ChatBackdrop + --guard 守护进程 (SetWinEventHook)"]
    Main --> Desk["DeskBackdrop (Win11 Progman / WorkerW + 遮挡节能)"]
    Main --> Pty["Terminal.cs + FileDrop.cs (ConPTY ↔ pwsh ↔ agy/codex/claude)"]
    Main --> Sync["MusicAndWork.cs + SessionState.cs (AudioMaster 互斥 + MusicClock 共享内存)"]
```

更深入的 Win11 `Progman` 抬升挂载、ConPTY 标准流隔离、跨进程音乐时间轴同步与排障复盘，请参阅 [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md)。

---

## 目录结构

```text
feiye-wardrobe/
├── Feiye.sln                 # .NET 10 解决方案（含主程序、安装器与两套 C# 回归测试）
├── src/
│   ├── Feiye/                # 主程序源码（WinForms 宿主、Backdrop、ConPTY、FileDrop、MusicClock 等）
│   ├── FeiyeSetup/           # 事务级安全安装 / 原位升级 / 卸载向导源码（含内嵌清单校验与回滚）
│   └── web/                  # WebView2 本地前端（HTML/CSS/JS、xterm.js 6.0 与 5 套应用内素材）
├── scripts/
│   ├── build.ps1             # 一键构建脚本
│   ├── shortcuts/            # 快捷启动 .cmd 模板与用户说明
│   ├── package/              # 离线全片解码校验、便携打包与单文件安装器组装脚本
│   └── pipeline/             # Wan 2.2 14B FLF2V + Real-ESRGAN + RIFE + DISOpticalFlow 离线制作管线
├── tests/
│   ├── SetupTests/           # 20 项安装、回滚、旧版迁移与零误删卸载自动化测试
│   ├── HostTests/            # 11 项跨三进程音乐进度接力、锁屏状态机与目录隔离测试
│   └── frontend.py           # Playwright 20 档极窄视口与坏媒体容错测试
├── frontend-deps/            # xterm.js 精确依赖声明与锁文件
└── docs/                     # 架构手册、美术与视频管线复现指南、画质客观复验报告与展示素材
```

---

## 运行自动化测试

```powershell
# 1. 前端语法校验
node --check src/web/scene.js
node --check src/web/site/wardrobe.js
node --check src/web/site/terminal.js

# 2. 编译整个解决方案（含主程序、安装器与全部测试工程）
dotnet build Feiye.sln -c Release

# 3. 运行主机状态机与跨三进程十次音乐进度接力测试
dotnet run --project tests/HostTests/HostTests.csproj -c Release

# 4. 运行 Playwright 20 档窄屏与坏媒体容错回归（需安装 playwright 并含系统 Edge）
python tests/frontend.py

# 5. 运行主程序内置离屏自检（例如诊断与布局/音乐测试）
.\dist\绯夜.exe --diagnose .\tests\artifacts\diagnose.log
```

---

## 安全与隐私

- 纯离线播放壁纸与本地音频，不开放本地 HTTP 服务，不上传任何隐私数据或对话内容。
- 未包含第三方大模型权重、视频推理二进制或参考视频；完整安全边界与漏洞反馈流程请见 [SECURITY.md](SECURITY.md)。
- 第三方开源组件许可声明见 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)。

---

## 开源许可

本项目代码采用 [MIT License](LICENSE) 开源。欢迎通过 Issue 与 Pull Request 参与贡献，详见 [CONTRIBUTING.md](CONTRIBUTING.md) 与 [CHANGELOG.md](CHANGELOG.md)。
