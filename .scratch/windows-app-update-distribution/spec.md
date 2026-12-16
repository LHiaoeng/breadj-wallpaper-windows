# Windows 客户端更新分发：自有清单、网盘与 GitHub 零流量闭环

Status: ready-for-agent

日期：2026-12-16

范围：Windows 客户端（本仓）、117 Nginx 静态托管、官网下载页（`breadj-wallpaper-site`）及发版管理接口（`breadj-server`）。术语沿用 [GLOSSARY.md](../../GLOSSARY.md)，架构边界遵循 [ADR-0007](../../docs/adr/0007-windows-app-update-distribution.md) 与 [发版手册](../../docs/release-checklist.md)。

## Problem Statement

面包集壁纸 Windows 客户端主推中国内地用户，单个 x64 完整安装包约 160–220 MB。如果直接把安装包放在云存储/OSS 公网直出，突发下载或恶意刷流会产生高额按量账单且无硬金额封顶；若放在自有 5 Mbps 业务服务器，少数用户并发即可打满带宽并拖垮 `api.breadj.com` 与官网；Cloudflare R2 与 GitHub Releases 在中国内地直连速度过慢或易超时；现有又拍云联盟额度将于 2027 年 4 月结束，付费单价偏高且日账单欠费第 3 天会整账号停服、连累壁纸图床。

同时，原有更新清单地址写死在对象存储域名上且强制要求包含下载直链，导致客户端既受第三方云厂商续费/迁移牵制，又无法以零流量成本的**官网下载页分发**作为默认路径，也无法让官网下载页与客户端共享同一份版本信息实现秒级同步与回滚。

## Solution

将应用更新的**控制面（更新清单）**与**数据面（安装包本体）**彻底分离：
- **自有服务器托管轻量更新清单**：由 117 服务器托管约 500 字节的 `latest.json`（禁用缓存），同时作为 Windows 客户端更新检查与官网下载页动态渲染的单一事实源；GitHub Releases + `SHA256SUMS.txt` 保留为客户端清单回退源。
- **默认零流量费的官网下载页分发**：默认不在清单中下发直链，客户端在国内秒级发现新版本后，通过暖橘主按钮引导用户打开官网下载页，由用户在百度网盘、阿里云盘（均支持直传 `.exe`）或 GitHub Releases 自行下载并双击原地覆盖升级，保留原有壁纸、设置与登录态并在重启后展示更新完成提示。
- **合规两步发版与保留热开启能力**：发版时通过官方 OpenAPI 自动上传归档到网盘统一版本目录，由维护者在网盘官方界面生成分享页链接并回填发布接口/脚本，原子更新 `latest.json`；客户端继续保留完整的白名单下载、SHA-256 校验与静默安装能力，未来接入带单域名流量封顶的国内 CDN 时，仅修改 `latest.json` 即可对存量客户端免发版热开启**应用内直链更新**。

## User Stories

1. As a mainland China Windows user, I want the client to detect new releases within seconds without relying on GitHub reachability, so that I always know when an update is available.
2. As a mainland China Windows user, I want clicking the primary update button in default distribution mode to take me directly to the website download page instead of timing out on an unreachable direct link, so that I can download smoothly via domestic cloud drives.
3. As a mainland China Windows user, I want the website download page to display Baidu Netdisk, Aliyun Drive, and GitHub Releases options with one-click copy for share passwords and SHA-256 checksums, so that I can pick my fastest channel and verify file integrity.
4. As a Windows user upgrading via a cloud-drive download, I want to double-click the downloaded installer directly without unzipping or uninstalling the old version, so that my wallpapers, settings, multi-monitor layout, and account session are preserved and I see an update-completed notice after restart.
5. As a Windows user whose network can reach a future domestic CDN direct link, I want the client to automatically switch to one-click in-app download, SHA-256 verification, and silent overwrite installation once the manifest provides an allowed direct URL, so that I do not need to reinstall a new client to gain in-app updates.
6. As a Windows user experiencing an in-app direct download failure, I want a secondary button to open the website download page alongside retry, so that I always have a working fallback path.
7. As a Windows user who cancels an in-app download or closes the window during an update, I want partial files cleaned up and the update-completed notification flag protected, so that neither disk space nor post-upgrade notifications are corrupted.
8. As an overseas or proxy-enabled Windows user, I want the client to fall back to GitHub Releases if the self-hosted manifest is temporarily unreachable, so that update detection remains resilient.
9. As a release maintainer, I want to upload release installers and checksums to a uniform versioned directory in both Baidu Netdisk and Aliyun Drive using official OpenAPI endpoints without violating platform anti-abuse rules, so that archiving is automated and my cloud-drive accounts stay safe from bans.
10. As a release maintainer, I want to generate or publish `latest.json` from verified release artifacts (never hand-typing file size or SHA-256) and update both the client prompt and website download page in a single atomic step, so that both channels never drift out of sync.
11. As a release maintainer, I want to roll back a faulty release in two steps by overwriting `latest.json` back to the previous stable version and marking the GitHub Release as Pre-release without rebuilding the website frontend, so that broken builds stop propagating immediately.
12. As a project operator with a 5 Mbps business server and an expiring Upyun Alliance quota, I want zero installer egress on the business server and zero coupling to Upyun for app updates, so that traffic spikes never take down APIs or wallpaper media and never trigger runaway cloud bills.

## Implementation Decisions

- **控制面单一事实源与缓存策略**：
  - 更新清单固定位于自有服务器静态路径 `https://wallpaper.breadj.com/releases/windows/latest.json`，由 117 Nginx 静态直出并强制返回 `Cache-Control: no-cache, max-age=0` 与 `X-Content-Type-Options: nosniff`，不依赖后端进程在线。
  - 清单采用去云厂商化的 `primaryDownloadUrl` / `fallbackDownloadUrl` 字段，同时向后兼容 `ossDownloadUrl` / `githubDownloadUrl`；当直链为 `null`、空串或省略时视为合法的**官网下载页分发**清单，不再抛错回退 GitHub；当直链非空时仍强制校验 HTTPS 与受信任域名白名单。
  - 清单标准契约（同时服务客户端与官网下载页）：
    ```json
    {
      "version": "2.2.3.0",
      "architecture": "x64",
      "fileName": "BreadJWallpaper_2.2.3.0_x64.exe",
      "fileSizeBytes": 209715200,
      "sha256": "<64-char-hex>",
      "publishedAt": "2026-12-16T12:00:00+08:00",
      "primaryDownloadUrl": null,
      "fallbackDownloadUrl": null,
      "githubReleaseUrl": "https://github.com/LHiaoeng/breadj-wallpaper-windows/releases/tag/v2.2.3.0",
      "mirrors": [
        { "provider": "baidu", "label": "百度网盘", "url": "https://pan.baidu.com/s/...", "code": "brdj", "format": "exe", "note": "" },
        { "provider": "alipan", "label": "阿里云盘", "url": "https://www.alipan.com/s/...", "code": "", "format": "exe", "note": "" }
      ],
      "changelog": "..."
    }
    ```
- **统一网盘目录与交付格式契约**：
  - 百度网盘（个人应用沙箱根目录下）与阿里云盘统一使用按 4 段版本号隔离的目录树，每次发版仅分享当前版本目录，禁止与旧版混放：
    ```text
    BreadJWallpaper/releases/windows-x64/v{X.Y.Z.W}/
      ├── BreadJWallpaper_{X.Y.Z.W}_x64.exe
      └── SHA256SUMS.txt
    ```
  - 两家网盘默认直传原始 `.exe`（已确认阿里云盘支持直接分享 `.exe`）；若未来某网盘风控拦截 `.exe`，仅对该网盘降级打包 `.zip` 并在 `mirrors[].format` 标记为 `"zip"`，或从 `mirrors` 暂省略。
- **官方网盘 OpenAPI 合规边界与两步发布流程**：
  - 严禁通过业务后端向客户端代理或下发网盘临时直链，严禁调用非官方网盘接口。
  - 阿里云盘普通应用仅用官方 OpenAPI 做发版文件归档上传（避免触碰「软件床 / 分享下载链接」封禁红线）；百度网盘因官方《文件分享服务（新）》为企业开发者专属付费能力，个人开放平台仅使用官方三步分片上传接口，OAuth 授权回调地址统一使用 `https://api.breadj.com/baidudisk/oauth/callback`（后端以一次性 `state` 绑定发起管理员并防 CSRF）。
  - 两步发布：① 通过官方 API（或人工）上传安装包与校验文件到网盘版本目录；② 在网盘官方界面点击分享拿到分享页 URL 与提取码，经清单生成脚本或后台发布接口校验 SHA-256 后原子写入 117 静态 `latest.json`。
- **Windows 客户端交互层级**：
  - 在默认无直链模式下，「关于」与「更新」页的「打开下载页」按钮采用暖橘主按钮样式（`AccentButtonStyle`）；当热开启**应用内直链更新**后，主按钮为「下载并更新」，仅在下载/校验失败时以次按钮展示「打开下载页」。
- **紧急回滚契约**：
  - 固定 2 步回滚：① 将 117 上 `latest.json` 覆盖回上一稳定版（客户端与官网下载页同步生效，免重发前端；若开启了国内 CDN 直链同步停用）；② 将 GitHub Release 标记为 Pre-release。

## Testing Decisions

好测试只验证外部可观测行为（清单解析结果、按钮显隐状态、脚本输出 JSON 与错误阻断、静态规范合规），不耦合内部私有方法实现。本特性的最高层测试接缝（Seams）如下：

1. **客户端更新清单解析与下载安全自检接缝**（复用现有 `Lively.Common.Services.Checks` 控制台自检）：
   - 通过注入 `fetchTextAsync` 与 `fetchLatestRelease` 委托，端到端验证：默认清单 URL 指向 `wallpaper.breadj.com` 且通过白名单、新旧下载字段兼容、省略/空串/空白/字面量 `null` 的 `primaryDownloadUrl` 返回 `available` 且 `LastCheckUri == null` 且不触发 GitHub 回退、非法主链域名被拦截、缺失 `architecture` 被拦截、恶意 302 重定向前置阻断、并发检查快照一致、取消下载不触发回退及旧包安全清理。
2. **发版清单生成脚本冒烟接缝**（PowerShell CLI 黑盒调用）：
   - 在独立临时目录与切换后的相对工作目录下运行清单生成脚本，验证：① 正常制品生成合法 UTF-8 JSON（`primaryDownloadUrl: null`、双网盘 `mirrors`、哈希与文件字节数一致）；② 0 字节或缺失条目的 `SHA256SUMS.txt` 给出明确报错；③ 非白名单 `-PrimaryDownloadUrl` 在生成阶段即被拦截。
3. **WinUI 界面与双目标编译接缝**：
   - 执行全仓 UI 静态规范门禁（0 违规）、`Lively.Common.Services` 双目标（`net9.0` + `net472`）编译与 `Debug / x64` 解决方案构建及 `[PluginStage] SHA-256 verified` 校验；实机 F5 视觉与真实覆盖安装归入发版前人工验收清单。
4. **跨仓端到端接缝（后续实施 `breadj-server` / `breadj-wallpaper-site` 时）**：
   - 验证 117 上 `https://wallpaper.breadj.com/releases/windows/latest.json` 返回 `200` 与 `Cache-Control: no-cache, max-age=0`，以及官网 `#download` 正确渲染双网盘按钮、提取码复制与回滚切换。

## Out of Scope

- Authenticode 代码签名证书采购与强制 `WinVerifyTrust` 校验（沿用发版手册可选签名策略）。
- `breadj-server` 百度/阿里云盘上传与发布接口代码实现，以及 `breadj-wallpaper-site` `#download` 动态渲染前端代码实现（分别在对应仓库推进）。
- 任何非官方网盘接口（如 Cookie/BDUSS 模拟分享）或通过后端代理网盘临时直链。
- 差分/增量更新包或自动后台静默下载安装。
- 2027 年 4 月前壁纸图床从又拍云迁移至新 CDN 的实施工作。

## Further Notes

- 百度网盘开放平台凭证（`AppKey` / `SecretKey` / `SignKey`）属于敏感密钥，仅存放于服务端私有配置或环境变量，严禁写入任何代码仓库、文档或日志。
- 未来若业务增长需要开启国内应用内一键更新，优先为独立子域名（如 `dl.breadj.com`，与壁纸图床隔离）接入带单域名日/月流量封顶自动停用的国内 CDN（如多吉云年包或阿里云 CDN 年包配 R2 源站），再在 117 的 `latest.json` 填入 `primaryDownloadUrl` 即可平滑热开启。
