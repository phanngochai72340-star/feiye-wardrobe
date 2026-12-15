# 贡献指南 (Contributing Guide)

感谢你关注并愿意参与 **绯夜（Feiye Wardrobe）** 的开源共建！提交代码或建议前，请花两分钟了解项目约定与验证方式。

## 开发环境要求

- **操作系统**：Windows 10 1903+ / Windows 11 x64（含 Microsoft Edge WebView2 Runtime）
- **必选工具**：[.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- **推荐工具**：
  - Node.js 20+（执行 `node --check` 校验前端 JS 语法）
  - Python 3.11+ 与 `playwright`（运行 `tests/frontend.py` 20 档视口与坏媒体回归）

## 核心架构与边界约定

1. **离线优先、零遥测**：禁止引入任何统计埋点、外部联网依赖或监听本机端口的 HTTP 服务。
2. **保护用户数据与运行会话**：
   - 任何安装、升级或卸载改动均须严格通过收据清单核对文件归属，绝不递归删除非归属目录，绝不按进程名强杀无关终端或副本。
   - 终端文件拖放与粘贴必须经过 `FileDrop.QuoteLocalPath` 安全转义，且绝不自动附加回车提交。
3. **非侵入式桌面伴随**：对 ChatGPT / Codex 桌面窗口的透明度修改必须在 `--guard` 守护进程就绪后执行，禁止修改第三方客户端文件或读取对话内容。
4. **五套默认造型与视觉体验**：保持 `B → H2 → A → D → E` 默认顺序与单人物图层无重影交接；改动参数范围时需同步检查 `Program.cs`、`scene.js`、`index.html`、`terminal.html` 与托盘菜单。

## 本地开发与验证流程

```powershell
# 1. 前端语法检查
node --check src/web/scene.js
node --check src/web/site/wardrobe.js
node --check src/web/site/terminal.js

# 2. 构建整个解决方案
dotnet build Feiye.sln -c Release

# 3. 产出可运行目录到 dist/
.\scripts\build.ps1

# 4. 运行核心回归测试
dotnet run --project tests/HostTests/HostTests.csproj -c Release
python tests/frontend.py
```

若改动涉及 `src/FeiyeSetup`，请在修改后同步验证 `tests/SetupTests`（20 项故障回滚、旧版迁移与零误删卸载测试）。

## 提交 Pull Request 规范

- 每个 PR 尽量聚焦单一问题或特性，避免夹带无关格式化改动或构建产物（`bin/`、`obj/`、`*.log`、`*.exe`）。
- Commit 信息简洁明确，例如：`fix(setup): preserve legacy 2.3.0 context menu icon format during upgrade`。
- 请确认提交内容不含任何个人绝对路径、隐私用户名或 API 密钥，并在 PR 描述中列出本地已跑通的验证命令。
