# 23: 收口 Windows 更新交互体验与草稿发布流水线

Type: task
Status: resolved
Blocked by: 18

## 范围与验收口径

在 `#18` 确定的 GitHub Releases 手动分发边界下，完成 P0/P1/P2 三段增量收口（不另立产品规格，不放宽首版上线门槛）：

- **P0（应用内更新 UX 重构）**：移除顶栏低频「更新」一级标签，改为顶部可关闭 `UpdateAvailableBanner`；在 `AboutView` 内嵌原生「版本与更新」`SettingsCard`，`AppUpdateView` 移除 WebView2 GitHub 嵌入改为原生卡片；保留 `SHOWAPPUPDATEPAGE` 内部跳转兼容与 `AppUpdateServer` 空桩安全边界。
- **P1（参数化打包与 CI 草稿发布）**：参数化 `src/installer/Script_x64.iss`；新增统一本地/CI 打包脚本 `scripts/build-release-installer.ps1`；新增 `.github/workflows/release-windows-x64.yml`（仅允许创建/更新 Draft Release）。
- **P2（横幅防打扰、门禁校验与发版手册）**：基于 `SettingsModel.IgnoreUpdateTag` 按版本号持久化关闭横幅；新增 `scripts/verify-release-installer.ps1` 并接入 CI 门禁；沉淀 [`docs/release-checklist.md`](../../../docs/release-checklist.md)。

## 关键工程契约

### 1. 客户端三态与防打扰
- **`AppUpdateViewModel` 运行模式**：
  - **Store (MSIX)**（`PackageUtil.IsRunningAsPackaged == true`）：提示由 Microsoft Store 管理，按钮跳转 `ms-windows-store://downloadsandupdates`。
  - **Debug 开发构建**（`!IsPackaged && BuildInfoUtil.IsDebugBuild()`）：跳过自动检测，按钮打开自有 GitHub Releases 页面。
  - **Release Inno 正式版**（`!IsPackaged && !IsDebugBuild`）：按 `AppUpdateStatus` 映射原生状态文案；仅在发现兼容新版时主按钮切换为「前往下载页」，所有动作仅打开浏览器，不下载或拉起本地文件。
- **横幅防打扰持久化**：
  - `MainWindow.xaml.cs` 仅在 `InfoBarCloseReason.CloseButton` 时调用 `MainViewModel.DismissUpdateBanner()`，将当前发现的 4 段版本号写入 `SettingsModel.IgnoreUpdateTag`（gRPC 保存包裹 `try/catch` 防止异常崩溃）。
  - 同版本后续不再弹出顶部横幅，更高版本发布时自动重新提示；「关于 -> 版本与更新」始终显示真实更新状态。

### 2. 打包、产物与门禁契约
- **版本与文件名**：统一 4 段数字版本号 `X.Y.Z.W`、Git tag `v{X.Y.Z.W}`、安装包 `BreadJWallpaper_{X.Y.Z.W}_x64.exe`；`Lively.exe` / `Lively.dll` / `Lively.UI.WinUI.dll` 的 `FileVersion` 与托管 `AssemblyVersion`，以及安装包 PE `VS_FIXEDFILEINFO` 必须全部一致。
- **Staging 与裁剪**：`build-release-installer.ps1` 复制 `Lively` 输出时排除旧 `Plugins\UI`，强制拷贝新鲜编译的 `Lively.UI.WinUI` 并做源-目标 SHA-256 校验；支持复用本地 `Plugins\Mpv`、`-MpvDir` 覆盖或 `-DownloadMpv`（拉取 `shinchiro/mpv-winbuild-cmake` 最新 `x86_64` 并删除 `.7z` 缓存）；默认剔除 `.pdb` 与非 `win` / `win-x64` / `win10-x64` 运行时（staging 体积从 `1050.75 MB` 降至 `376.88 MB`）。
- **产物清单**：输出目录 `artifacts/release/{Version}/output/` 包含安装包、UTF-8 `SHA256SUMS.txt`、`release-notes-{Version}.md` 与 `stage-manifest.json`。
- **CI 安全与草稿保护**：所有工作流输入/上下文均经 `env:` 传给 `pwsh` 防止注入；`workflow_dispatch` 显式 `--target $env:GITHUB_SHA`；目标 tag 已存在时先校验 `isDraft`，仅允许更新草稿，严禁覆盖已公开 Release；可选签名 Secrets（`WINDOWS_SIGN_PFX_BASE64` / `WINDOWS_SIGN_PFX_PASSWORD`）通过临时 `.cmd` 包装脚本与环境变量传递给 `signtool.exe`，并在 `finally` 与 CI `if: always()` 中清理；门禁脚本 `verify-release-installer.ps1` 在签名 Secrets 存在时启用 `-RequireSigned`，失败即阻断上传。

## Answer

- 已在 `codex/client-wallpaper-v1` 完成并合入三段提交：`aff847f3`（P0 更新 UX 重构）、`f30ecf32`（P1 打包脚本与 CI Draft Release 流水线）、`61735414`（P2 横幅忽略持久化、发布前门禁与 `docs/release-checklist.md`）。
- 本地验证通过：`Lively.UI.WinUI` Release/x64 构建 0 错误；`scripts/build-release-installer.ps1 -SkipInstaller` staging 裁剪后体积 `376.88 MB` 且 `Plugins\UI` SHA-256 一致；`scripts/verify-release-installer.ps1 -Version 2.2.1.5 -StageOnly` 7/7 PASS；`AppUpdateBoundary.SelfCheck`（Release/x64）15/15 PASS。
- 遗留与后续独立排期：正式代码签名证书配置与干净 Windows 实机 Inno 安装/覆盖升级验收仍受 `#16` / `#18` 首版门槛约束；`.NET 9`（内嵌 Desktop Runtime `9.0.11`）官方支持期至 `2026-11-10`，迁移 `.NET 10 LTS` 另行立项。
- 审查后修复了 CI 命名参数绑定、签名后生成暂存哈希、同版本草稿与 tag 的提交检查，以及暂存目录和必需二进制的校验。本地用 PowerShell 验证了签名与未签名模式的参数、模拟草稿和 tag 的允许与拒绝路径、缺失暂存产物和哈希变更的处理。真实签名、完整安装包和 GitHub Actions 仍待验证。
