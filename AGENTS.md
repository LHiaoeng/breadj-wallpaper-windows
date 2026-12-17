# Repository Guidelines（仓库贡献指南）

## 项目结构与模块划分

本项目是 Windows 壁纸应用，解决方案入口为 `src/Lively/Lively.sln`：

- `Lively/`：WPF 核心、桌面集成与插件管理。
- `Lively.UI.WinUI/`：WinUI 界面、XAML 视图、资源与本地化字符串；`Lively.UI.Shared/` 存放共享视图模型和辅助代码。
- `Lively.Common/`、`Lively.Common.Services/`、`Lively.Models/`：公共工具、服务与数据契约。
- `Lively.Grpc.*`、`Lively.Player.*`、`Lively.Utility.*`：进程间通信、播放后端与辅助程序。

安装脚本位于 `src/installer/`，宣传素材位于 `resources/`，壁纸属性 Schema 位于 `schemas/`。仓库目前未包含自动化测试项目。

## 构建与本地开发

在 Windows 上安装 Visual Studio 的 .NET 桌面与 WinUI 开发工具、.NET 8/9 SDK、项目所需的 Windows SDK，以及旧项目依赖的 .NET Framework 4.7.2 目标包。通过 Visual Studio Developer PowerShell，在仓库根目录执行：

```powershell
dotnet --list-sdks
msbuild src/Lively/Lively.sln /restore /p:RestorePackagesConfig=true /p:Configuration=Debug /p:Platform=x64
```

第一条命令检查已安装的 SDK；第二条还原依赖并构建解决方案。构建发布版本时，将 `Debug` 改为 `Release`。

本地调试时，打开解决方案，选择 **Debug / x64**，将 **Lively** 设为启动项目，按 **F5**。该配置会先构建 WinUI 项目，核心构建随后自动把完整 UI 运行输出暂存到核心 `bin` 目录的 `Plugins/UI/`；无需手动复制 UI 文件。确保 `src/Lively/Lively/Plugins/Mpv/` 已有 mpv 运行文件，核心现有内容规则会将其复制到输出目录。重新构建前关闭正在运行且占用输出 DLL 的 Lively 实例。启动与插件缺失排查见 `项目启动与问题排查.md`。

## 临时文件与发布归档

- 不在 D 盘根目录新建临时文件或任务目录。验收数据放在仓库的 `.scratch/tmp/<任务>/`，构建和打包中间产物放在 `artifacts/<任务>/`。
- 任务结束后恢复用户配置，核对路径和占用，只清理本次生成的临时文件。将必要结论写入验收记录，默认不留临时截图、日志、补丁或账号备份。
- 正式版在 `D:\breadj\releases\<版本>\` 仅保留安装包、`SHA256SUMS.txt` 和发布记录。可复用工具统一放在 `D:\breadj\tools\`。

## 编码风格与命名规范

遵循相邻 C# 与 XAML 文件的风格：使用四个空格缩进，C# 大括号单独成行。类型、方法与属性使用 PascalCase，参数与局部变量使用 camelCase，接口以 `I` 开头。沿用现有字段命名与模块边界。仓库未统一配置格式化工具、静态检查工具或 `.editorconfig`；提交时避免无关的格式调整。

## 测试要求

目前未配置测试框架或覆盖率门槛。修改后应构建受影响项目，并按变更范围手动验证壁纸播放、暂停与恢复、屏幕保护或多显示器布局。在 PR 中记录复现步骤与验证结果。新增自动化测试时，应说明所用框架、测试命名规范与具体执行命令。

## 提交与 PR 规范

Git 提交标题使用简体中文，按 [Git Emoji 指南](https://www.ballcat.cn/guide/other/git-emoji.html#emoji-%E6%8C%87%E5%8D%97) 选择与变更类型对应的 emoji 代码，格式为 `:emoji: 简体中文祈使句摘要`，不超过 50 字，句末不加句号。例如 `:memo: 规定简体中文 Git 提交格式`。每次提交聚焦一个主题；需要补充背景时写提交正文，并在适用时引用相关 Issue 或 PR 编号。PR 应说明解决的问题与行为变化，关联相关 Issue，列出验证结果和运行依赖；界面变更应附截图。安全漏洞请按 `SECURITY.md` 中的方式报告。

## Agent skills

### Subagents

- 主 agent 的模型和推理强度由用户自由选择，项目只固定子 agent 默认值。
- 文案、简单 XAML 和局部小改动由主 agent 完成并自查；调用链不明确时按需委派 `explorer`。
- 一般业务逻辑和范围明确的修复按需委派 `reviewer`；涉及账号安全、文件删除、进程通信、并发或播放生命周期时，直接委派 `risk_reviewer`，避免两种审查重复执行。用户或技能明确要求的委派按其要求执行。
- 主 agent 统一修改文件、构建和验收；子 agent 只读，默认不递归委派。仅并行处理相互独立的任务，避免重复探索和构建。
- 委派时提供目标、相关路径、必要约束和交付格式；支持独立上下文时仅传递必要信息。收齐所需结果后由主 agent 整合，子 agent 只返回证据摘要。

### Issue tracker

规格和任务使用本地 Markdown；创建、读取或更新任务前，阅读 `docs/agents/issue-tracker.md`。

### Triage labels

使用五个默认分诊标签；分诊任务前，阅读 `docs/agents/triage-labels.md`。

### Domain docs

采用 single-context 布局；探索代码前，阅读 `docs/agents/domain.md`。

### 发版与打包

正式发版默认由 GitHub Actions CI 出包，确保百度网盘、阿里云盘与 GitHub 共享同一份 SHA-256；准备发版、打正式安装包或发布 `latest.json` 前，先读 `docs/release-checklist.md` 并先向用户列出 CI 优先发版步骤，再执行构建或发布操作。

### WinUI 界面

- **修改或审查 UI**（`Lively.UI.WinUI/`、共享视图模型或 `.resw`）：先读 `docs/design/windows-ui-guidelines.md`；修改共享模式（筛选栏、卡片、操作反馈、首屏加载、品牌登录/回调页）时同步核查同类页面与联动入口，并同步更新过时的 `docs/design/` 文档。
- **新增页面、弹窗或浮层**：先读 `docs/design/new-page-guide.md` 选定原型与 Fluent 2 原生控件，按 6 态清单交付。
- **静态门禁**：提交或验收前运行 `powershell -ExecutionPolicy Bypass -File scripts/check-ui-guidelines.ps1`，全仓保持 0 违规。

每次验证 WinUI 界面改动（含共享视图模型和本地化资源），按以下顺序执行；用户明确要求只审查代码或不准备运行版本时可跳过：

1. **启动配置**：使用 Visual Studio **Debug / x64 → Lively → F5**。VS 的“运行时，项目过期”设为“始终生成”，“运行时，出现生成或部署错误”设为“不启动”。重新构建前停止调试并正常退出占用输出的应用。
2. **自动校验**：Debug/x64 的核心和 UI 均通过 MSBuild 判断增量构建；核心的 `LocalDebugPlugins.targets` 将完整 UI 产物暂存到自身 `TargetDir/Plugins/UI`，逐文件校验 SHA-256，不一致即构建失败。验收时确认日志含 `[PluginStage] SHA-256 verified` 及源、目标绝对路径；日常开发由此门槛保障，无需手动复制或逐次手算哈希。
3. **异常定位**：界面仍像旧版本、日志缺少校验或启动目录存疑时，先读取核心和 UI 进程的实际 EXE 路径，与日志目标核对。`bin/Debug`、`bin/x64/Debug` 等可能同时存在；遍历找到文件不能证明它正在运行。路径或产物不一致时，先修复构建暂存链路，再验收界面。
4. **交付证据**：报告构建结果、插件目标路径、自动校验结果、F5 验收结果及未检查的视觉场景。暂存机制及异常排查见 `项目启动与问题排查.md` 第 7 节。
