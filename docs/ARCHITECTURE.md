# 绯夜（Feiye Wardrobe）架构与核心机制指南

本文档面向希望深入理解、二次开发或排障的开发者，详细说明绯夜 `v2.3.2` 的系统架构、关键 Win32 / WebView2 机制、状态存储模型以及历史上解决过的典型工程难题。

---

## 1. 进程与数据流架构

```text
绯夜.exe (Program.Main)
  └─ FeiyeWindow (.NET 10 WinForms)
       ├─ WebView2 本地虚拟主机（无本地 HTTP 监听端口）
       │    ├─ https://feiye.invalid/        → 同目录 Feiye/（源码位于 src/web/）
       │    └─ https://music.feiye.invalid/  → %LOCALAPPDATA%\Feiye\music\
       ├─ 衣橱 / 背景路径：index.html + wardrobe.js + scene.js
       └─ AI CLI 终端路径：site/terminal.html + terminal.js ↔ WebMessage ↔ ConPTY ↔ pwsh ↔ agy/codex/claude
```

### 运行入口一览

| 参数 | 模式 | 核心源码 |
|---|---|---|
| 无参数 / `--preview` | 动态衣橱主界面 | `Program.cs` · `FeiyeWindow.cs` · `src/web/index.html` · `wardrobe.js` |
| `--chat` | ChatGPT / Codex 桌面端伴随背景 | `Backdrop.cs` (`ChatBackdrop`) · `Native.cs` |
| `--wall` | Windows 11 / 10 主屏桌面壁纸 | `Backdrop.cs` (`DeskBackdrop`) · `FeiyeWindow.cs` |
| `--agy` / `--codex` / `--claude` | 内置 AI CLI 动态壁纸终端 | `Terminal.cs` · `FileDrop.cs` · `MusicAndWork.cs` · `terminal.js` |
| `--stop` | 通过命名事件平滑退出 `--chat` 与 `--wall`（不影响 CLI） | `Program.cs` |
| `--guard <PID>` | 内部透明度崩溃恢复守护进程（宿主自动拉起） | `Backdrop.cs` (`ChatBackdrop.Guard`) |

---

## 2. 六大关键工程机制

### 2.1 单人物图层播放器与坏视频自愈（`src/web/scene.js`）
- 内部维护 `current`（当前呈现）、`pending`（最新切换请求）与 `queued`（下一套预加载，于最后一圈结束前 `1.15 * state.rate` 秒预建，就绪后设 `video.loop = false` 由 `ended` 事件触发无抖动衔接）。
- 切换时旧节点与新节点均在轻微失焦与不透明度 `≥ 0.74` 处交接，确保任何帧都**只合成一张人脸、绝不叠化重影**。
- 首帧采用 `warming` 预热：等待 `document.fonts.ready`、缩略图 `.decode()` 与两帧 `requestAnimationFrame`（450 ms 兜底）后再启动视频时钟，消除冷启动掉帧。
- 视频加载失败、8 秒未就绪或时钟停滞超过 8 秒时，自动回退至同造型高清 PNG 定妆图；若开启了自动换装，展示定妆图一轮（`max(1500, 3500 / rate)` ms）后自动跳过损坏造型进入下一套，手动固定/隐藏/暂停立即停止计时。

### 2.2 ChatGPT / Codex 桌面透明贴合与守护恢复（`src/Feiye/Backdrop.cs`、`Native.cs`）
- 挂接 `SetWinEventHook`（`EVENT_SYSTEM_FOREGROUND` 与 `EVENT_OBJECT_LOCATIONCHANGE`）零延迟同步前台窗口移动与切换，配合 100 ms 定时器兜底。
- 目标窗口层级校验 `DirectlyBehind` 会跳过中间不可见或隐藏的 `IME` 窗口，避免误判层序失败；拒绝置顶窗口（`WS_EX_TOPMOST`）或自带非 Alpha 分层的窗口。
- 首次修改目标窗口透明度前，必须先启动 `--guard` 子进程并等待其在 `Local\Feiye.Shade.<PID>` 内存映射偏移 44 写入就绪标志；宿主同时持有守护进程句柄持续监测存活，若主程序或守护进程异常终止，自动恢复目标窗口原始扩展样式。
- 通过 `Local\Feiye.ChatAttached.232` 与 `Local\Feiye.ChatHidden.232` 让衣橱明确区分「等待匹配前台窗口（待命态）」与「已实际贴合（绿点）」。

### 2.3 Windows 11 抬升 `Progman` 桌面挂载（`src/Feiye/Backdrop.cs`）
- Win11 Build 26200+ 采用抬升式 `Progman`（带 `WS_EX_NOREDIRECTIONBITMAP` `0x200000`），`SHELLDLL_DefView` 与 `WorkerW` 同为其子窗口。
- 发送 `0x052c (0xd, 1)` 后识别 `modern` 布局，直接将宿主设为 `Progman` 子窗紧贴 `SHELLDLL_DefView` 之后，并将同级 `WorkerW` 置底（`HWND_BOTTOM`），同时避免宿主窗带 `WS_EX_LAYERED` 引发合成错误 `87`。
- `Covered()` 遍历全部可见、非最小化、非 `DWMWA_CLOAKED` 顶层窗口判断主屏工作区是否完全被遮挡（避免多屏焦点在副屏时误判耗电），遮挡时暂停解码；`explorer.exe` 重启销毁 `Progman` 时捕获 `ExplorerLost` 并在 30 秒内自动等待重建并重新挂载。

### 2.4 ConPTY 终端、标准流隔离与安全拖放（`Terminal.cs`、`FileDrop.cs`、`terminal.js`）
- `Program.Main` 在 CLI 与测试模式下调用 `SetStdHandle(-10/-11/-12, 0)` 清空继承的标准流句柄，解决在无系统 Shell / 带重定向流环境下直启子进程干扰 ConPTY 收发的问题。
- `Terminal.ResolveShell()` 跳过 `WindowsApps` 中的 0 字节应用执行别名，优先选用本机原生 PowerShell 7（`pwsh.exe`），启动时自动补齐 `%LOCALAPPDATA%\agy\bin`、`%USERPROFILE%\.local\bin`、`%APPDATA%\npm` 至 `$env:PATH`。
- 外部文件拖放（`postMessageWithAdditionalObjects`）、顶栏「选文件/选目录」、资源管理器文件粘贴与**截图后按 `Ctrl+V`**（保存 PNG 至 `%LOCALAPPDATA%\Feiye\clipboard\` 并定期清理）均走 `QuoteLocalPath` 安全转义；经 `Terminal.Write` 携带 `ticket` 刷入 ConPTY 后由宿主回传 `pipeAck`，前端收到确认才提示「已写入终端通道 N 个路径，尚未提交」，绝不自动回车。
- WebView2 渲染或浏览器进程异常退出（`ProcessFailed`）时，宿主自动重载或重建 `WebView2` 控件，并经 `restore` 消息在 `disableStdin = true` 保护下只读重放最近 128 KB 终端历史，不向底层 CLI 回送控制序列。

### 2.5 跨窗口氛围音乐进度接力与锁屏睡眠隔离（`MusicAndWork.cs`、`SessionState.cs`）
- `MusicStore.Import` 在后台线程对导入音频按 SHA-256 去重，同名不同内容自动递增编号保留，绝不静默覆盖；删除仅操作已导入副本并明确回传异常。
- 多窗口通过全局互斥锁 `Local\Feiye.AudioMaster` 竞选唯一发声主控；主窗口每 120 ms 及关闭前将 `(trackHash, currentTime)` 写入共享内存 `Local\Feiye.Clock.232`（`MusicClock`），关闭主窗后下一窗口接管锁并按原秒数自动定位续播（实测三进程十次接力误差 `< 0.3s`）。
- `SessionState` 独立维护 `Locked`（锁屏）与 `Suspended`（睡眠）标志，避免「锁定 → 睡眠 → 唤醒（仍锁屏）」场景误触发恢复播放。

### 2.6 事务级安装、原位升级回滚与零误删卸载（`src/FeiyeSetup/`）
- `Deployment.cs` 内嵌编译期写入的 `release.txt`（44 条 SHA-256 摘要）与 `legacy230.txt`（兼容无清单旧版迁移）。
- 安装前核验目标目录非盘根、无重解析点、无陌生非空文件，同卷暂存并逐项验完 SHA-256 后写入 `.feiye-install.json` 收据与 `HKCU` 注册表项；若登记失败或遇文件占用，通过 `Undo` 事务栈逐项恢复原状。
- 卸载时校验完整可执行路径，存在活跃窗口/CLI 会话时拒绝强关；逐项核对收据哈希，仅移除未修改的归属程序文件，完整保留用户新增/改过的文件以及 `%LOCALAPPDATA%\Feiye` 中的个人偏好和音乐。

---

## 3. 本地持久化状态目录（`%LOCALAPPDATA%\Feiye\`）

| 路径 | 用途 |
|---|---|
| `wardrobe.json`、`wall.json`、`chat.json`、`agy.json`、`codex.json`、`claude.json` | 各模式构图与动画设置（衣橱与托盘实时双向同步） |
| `workspace.json` | 默认工作目录与最近 6 个项目目录（`Shift` 临时启动不写入默认目录） |
| `music.json` & `music/` | 氛围音乐歌单状态与用户导入的本地音频副本 |
| `opacity.txt` | ChatGPT / Codex 桌面背景浓度（12%–55%） |
| `clipboard/` | 终端 `Ctrl+V` 截图自动缓存（保留最近 40 张 / 48 小时） |
| `diagnostics.log` | 异常与进程恢复脱敏日志（超过 256 KB 自动轮转） |
| `WebPlayer/` | WebView2 浏览器数据目录 |
