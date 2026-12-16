# 面包集壁纸 Windows x64 发版与覆盖升级验收清单

本文档定义面包集壁纸（BreadJ Wallpaper）Windows x64 安装包的标准发版流程、自动化校验门禁、覆盖升级验收项与回滚策略。

## 1. 版本与资产硬契约

以下契约由 `GithubUtil.GetVersion` 与 `GithubUpdaterService.GetLatestReleaseVersion` 强校验，任何偏差都会导致客户端无法识别新版本：

- **版本号格式**：必须为 4 段数字 `X.Y.Z.W`（如 `2.2.2.0`），Git Tag 为 `v2.2.2.0`。
- **安装包命名**：精确匹配 `BreadJWallpaper_{X.Y.Z.W}_x64.exe`。
- **程序集一致性**：`Lively.exe`、`Lively.dll`、`Plugins\UI\Lively.UI.WinUI.dll` 与安装包 PE `FileVersion` 必须统一为同一版本号。
- **发布通道与更新清单**：正式版必须是非 Draft、非 Prerelease 的 GitHub Release；CI 默认只创建 **Draft Release**，人工核验后再公开。客户端与官网下载页（`breadj-wallpaper-site` `#download`）共用自有服务器静态**更新清单** `https://wallpaper.breadj.com/releases/windows/latest.json`（Nginx 必须配置 `Cache-Control: no-cache, max-age=0`），默认采用**官网下载页分发**（`primaryDownloadUrl` 留空，首批**分发镜像**为百度网盘 + 阿里云盘 + GitHub Releases，不把安装包放对象存储或 5 Mbps 业务机）；GitHub Releases + `SHA256SUMS.txt` 作为客户端回退源。未来如需热开启**应用内直链更新**，在清单填入带单域名流量封顶的独立国内 CDN 子域名直链即可，详见 [ADR-0007](adr/0007-windows-app-update-distribution.md)。

### 1.1 网盘目录结构与更新清单契约

- **统一网盘目录结构**（百度网盘与阿里云盘保持一致，每版独立分享当前版本目录，禁止与旧版混放；网盘仅提供官方分享页，严禁通过后端 API 吐临时直链）：
  ```text
  BreadJWallpaper/
  └── releases/
      └── windows-x64/
          └── v{X.Y.Z.W}/
              ├── BreadJWallpaper_{X.Y.Z.W}_x64.exe
              └── SHA256SUMS.txt
  ```
- **交付格式**：两家网盘默认直传原始 `.exe`（已确认阿里云盘支持分享 `.exe`）；若未来某网盘风控拦截 `.exe`，仅对该网盘降级打包为 `BreadJWallpaper_{X.Y.Z.W}_x64.zip` 并在 `mirrors[].format` 标为 `"zip"`，或暂从 `mirrors` 省略。
- **`latest.json` 标准契约**（`https://wallpaper.breadj.com/releases/windows/latest.json`）：
  ```json
  {
    "version": "2.2.3.0",
    "architecture": "x64",
    "fileName": "BreadJWallpaper_2.2.3.0_x64.exe",
    "fileSizeBytes": 209715200,
    "sha256": "<64位小写SHA-256>",
    "publishedAt": "2026-12-16T12:00:00+08:00",
    "primaryDownloadUrl": null,
    "fallbackDownloadUrl": null,
    "githubReleaseUrl": "https://github.com/LHiaoeng/breadj-wallpaper-windows/releases/tag/v2.2.3.0",
    "mirrors": [
      { "provider": "baidu", "label": "百度网盘", "url": "https://pan.baidu.com/s/...", "code": "brdj", "format": "exe", "note": "" },
      { "provider": "alipan", "label": "阿里云盘", "url": "https://www.alipan.com/s/...", "code": "", "format": "exe", "note": "" }
    ],
    "changelog": "本次更新说明..."
  }
  ```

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

### 生成与发布更新清单（两步合规网盘发布）
1. **上传制品到网盘版本目录**：将同一批校验通过的 `BreadJWallpaper_{ver}_x64.exe` 与 `SHA256SUMS.txt` 上传至百度网盘与阿里云盘的 `BreadJWallpaper/releases/windows-x64/v{ver}/`（可通过 `breadj-server` 官方 OpenAPI 上传归档或人工上传），随后在两家网盘官方界面点分享拿到分享页 URL 与提取码（严禁调用非官方接口或由后端吐网盘临时直链）。
2. **生成并发布 `latest.json`**：运行本地清单生成脚本校验哈希并输出标准 UTF-8 清单（或通过 `breadj-server` 发布接口校验入库并原子写盘）：
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\scripts\new-update-manifest.ps1 `
     -Version 2.2.3.0 `
     -BaiduUrl "https://pan.baidu.com/s/..." -BaiduCode "brdj" `
     -AlipanUrl "https://www.alipan.com/s/..."
   ```
3. 将生成的 `latest.json` 原子部署到 117 服务器持久化路径 `C:/nginx-1.27.0/html/_shared/releases/windows/latest.json`（独立于 TeamCity 原子切换的 `html/wallpaper` NTFS Junction，避免前端发版覆盖清单），确认 `https://wallpaper.breadj.com/releases/windows/latest.json` 返回 `200` 且带 `Cache-Control: no-cache, max-age=0`。

## 3. 公开 Release 前的人工验收清单

在 GitHub Release 页面点击 **Publish release** 前，至少在干净的 Windows 10/11 x64 环境完成以下 6 项验收：

- [ ] **全新安装**：运行 `BreadJWallpaper_{version}_x64.exe`，安装完成后正常启动、播放本地与在线壁纸。
- [ ] **原地覆盖升级**：在已有旧版本环境下直接运行新版本安装包（无需先卸载），确认安装目录复用且「关于」页版本号更新。
- [ ] **运行中互斥体保护**：保持软件运行状态下启动安装包，确认弹出关闭提示并在退出后顺利覆盖，无文件占用报错。
- [ ] **用户数据与登录态保留**：覆盖升级后检查本地壁纸库、应用设置、多屏布局与账号登录状态均完整保留。
- [ ] **中断安全 & 断网可用**：中途取消安装不破坏已安装旧版；断网启动已安装版本不卡死、不崩溃。
- [ ] **应用内更新提示与分发链接**：核对自有服务器 `https://wallpaper.breadj.com/releases/windows/latest.json`（`version`、`architecture: "x64"`、`fileName`、`fileSizeBytes`、`sha256`、`mirrors` 中百度网盘与阿里云盘分享页及提取码均与当前版本制品一致，且响应头带 `Cache-Control: no-cache, max-age=0`）；核对官网下载页 `https://wallpaper.breadj.com/#download` 动态渲染出的网盘入口、提取码、GitHub 链接与 SHA-256；确认旧版启动后能检测到新版本，首页可关闭的提示条点击关闭后重启不再重复打扰当前版本，且「关于 -> 版本与更新」在默认模式下主按钮可正常打开下载页（或在配置直链时正常完成应用内直链更新）。

## 4. 异常回滚策略

- 若已公开版本出现阻断性缺陷，按固定两步立即停推回滚：
  1. 先将自有服务器上的 `https://wallpaper.breadj.com/releases/windows/latest.json` 覆盖回上一稳定版，同步回退客户端更新提醒与官网下载页的网盘链接（免重发前端；如启用了国内 CDN 直链同步停用）。
  2. 在 GitHub Releases 将问题版本标记为 **Pre-release** 或下架推荐（保留历史附件以便追溯，不静默替换已公开的同名 `.exe`）。
  3. 修复后递增 4 段版本号（如 `2.2.3.1`）走标准流程发布新版本，引导用户覆盖升级。
