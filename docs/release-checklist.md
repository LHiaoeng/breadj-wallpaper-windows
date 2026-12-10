# 面包集壁纸 Windows x64 发版与覆盖升级验收清单

本文档定义面包集壁纸（BreadJ Wallpaper）Windows x64 安装包的标准发版流程、自动化校验门禁、覆盖升级验收项与回滚策略。

## 1. 版本与资产硬契约

以下契约由 `GithubUtil.GetVersion` 与 `GithubUpdaterService.GetLatestReleaseVersion` 强校验，任何偏差都会导致客户端无法识别新版本：

- **版本号格式**：必须为 4 段数字 `X.Y.Z.W`（如 `2.2.2.0`），Git Tag 为 `v2.2.2.0`。
- **安装包命名**：精确匹配 `BreadJWallpaper_{X.Y.Z.W}_x64.exe`。
- **程序集一致性**：`Lively.exe`、`Lively.dll`、`Plugins\UI\Lively.UI.WinUI.dll` 与安装包 PE `FileVersion` 必须统一为同一版本号。
- **发布通道**：正式版必须是非 Draft、非 Prerelease 的 GitHub Release；CI 默认只创建 **Draft Release**，人工核验后再公开。

## 2. 发版方式

### 方式 A：GitHub Actions 自动打包（推荐）
1. 在 GitHub 仓库进入 **Actions -> Release Windows x64 Installer -> Run workflow**，输入 4 段版本号（或推送 `vX.Y.Z.W` tag）。
2. 工作流自动完成：`.NET 9` Release 构建 -> 刷新 `Plugins\UI` 与 `Plugins\Mpv` -> Inno Setup 打包 -> 运行 `scripts/verify-release-installer.ps1` 门禁 -> 创建/更新 **Draft Release** 并上传安装包与 `SHA256SUMS.txt`。
   同版本重跑须选中已有 tag 或草稿指向的提交。从其他提交打包时使用新版本号。
3. （可选代码签名）在仓库 Secrets 中配置：
   - `WINDOWS_SIGN_PFX_BASE64`：`.pfx` 证书文件的 Base64 内容
   - `WINDOWS_SIGN_PFX_PASSWORD`：证书密码
   配置后 CI 会自动签名并在校验门禁中启用 `-RequireSigned`，且在 `always()` 步骤清理临时证书。

### 方式 B：本地打包与校验
1. 确保本机已安装 `.NET 9 SDK` 与 Inno Setup 6（`winget install JRSoftware.InnoSetup`）。
2. 执行打包：
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\scripts\build-release-installer.ps1 -Version 2.2.2.0
   ```
3. 执行发布前校验门禁：
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\scripts\verify-release-installer.ps1 -Version 2.2.2.0
   ```
   （如本机未安装 Inno Setup，可加 `-SkipInstaller` 打包并用 `-StageOnly` 验证 staging 产物。）

## 3. 公开 Release 前的人工验收清单

在 GitHub Release 页面点击 **Publish release** 前，至少在干净的 Windows 10/11 x64 环境完成以下 6 项验收：

- [ ] **全新安装**：运行 `BreadJWallpaper_{version}_x64.exe`，安装完成后正常启动、播放本地与在线壁纸。
- [ ] **原地覆盖升级**：在已有旧版本环境下直接运行新版本安装包（无需先卸载），确认安装目录复用且「关于」页版本号更新。
- [ ] **运行中互斥体保护**：保持软件运行状态下启动安装包，确认弹出关闭提示并在退出后顺利覆盖，无文件占用报错。
- [ ] **用户数据与登录态保留**：覆盖升级后检查本地壁纸库、应用设置、多屏布局与账号登录状态均完整保留。
- [ ] **中断安全 & 断网可用**：中途取消安装不破坏已安装旧版；断网启动已安装版本不卡死、不崩溃。
- [ ] **应用内更新提示**：旧版启动后能正确检测到新版本，首页可关闭的提示条点击关闭后重启不再重复打扰当前版本，且「关于 -> 版本与更新」仍可随时点击前往下载页。

## 4. 异常回滚策略

- 若已公开版本出现阻断性缺陷：
  1. 先在 GitHub Releases 将问题版本标记为 **Pre-release** 或下架推荐（保留历史附件以便追溯，不静默替换已公开的同名 `.exe`）。
  2. 修复后递增 4 段版本号（如 `2.2.2.1`）走标准流程发布新版本，引导用户覆盖升级。
