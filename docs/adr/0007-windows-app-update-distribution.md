---
Status: accepted
---

# Windows 客户端采用自有服务器托管更新清单、网盘与 GitHub 零流量分发

面包集壁纸 Windows 客户端主推中国内地用户，单次 x64 完整安装包约 160–220 MB。现有自有业务服务器为 2 核 4 GB、公网带宽上限 5 Mbps（极限约 640 KB/s）、月流量包 500 GB（超额 ¥0.80/GB），无法承载大安装包并发下载，少数用户同时更新即可打满整机带宽并拖垮 `api.breadj.com` 与官网；Cloudflare R2 在国内下载速度过慢；现有又拍云联盟额度将于 2027 年 4 月结束，付费按量 ¥0.29/GB 且流量包仅 3 个月有效、日账单欠费第 3 天整账号停服，不宜将大安装包与壁纸图床共用。

因此决定将应用更新的**控制面（更新清单）**与**数据面（安装包本体）**彻底分离：
- **控制面自有化与双端单一事实源**：客户端硬编码的**更新清单**地址固定在自有服务器静态路径 `https://wallpaper.breadj.com/releases/windows/latest.json`（约 500 字节，由 Nginx 配置 `Cache-Control: no-cache, max-age=0`），完全脱离又拍云与第三方对象存储；该文件同时驱动**客户端更新检查**与**官网下载页（`breadj-wallpaper-site` `#download`）**动态渲染，GitHub Releases + `SHA256SUMS.txt` 保留为客户端清单回退源。
- **默认采用零流量费的官网下载页分发（百度网盘 + 阿里云盘 + GitHub Releases）**：
  - 首批**分发镜像**接入**百度网盘**与**阿里云盘**（均已确认支持直接分享 `.exe`），配合 **GitHub Releases** 作为免登录直链通道；
  - 严禁通过 `breadj-server`（含现有阿里云盘 `/adrive/`）向客户端代理或下发网盘临时直链；网盘仅以官方分享页链接提供给用户自行下载（后续若复用 `/adrive/` 做发版自动化，也仅限于自动上传文件并生成官方分享页链接）；
  - 两家网盘统一采用按 4 段版本号隔离的目录树 `BreadJWallpaper/releases/windows-x64/v{X.Y.Z.W}/`（内含 `BreadJWallpaper_{X.Y.Z.W}_x64.exe` 与 `SHA256SUMS.txt`），每次发版单独分享当前版本目录，禁止与旧版混放；默认直传 `.exe`，若未来某网盘风控拦截 `.exe`，仅对该网盘降级打包为 `.zip`（在 `mirrors[].format` 标明）或从 `mirrors` 暂省略；
  - `latest.json` 使用去云厂商化的 `primaryDownloadUrl` / `fallbackDownloadUrl` 字段（向后兼容 `ossDownloadUrl` / `githubDownloadUrl`）并携带面向官网的 `mirrors` 数组（`provider` / `label` / `url` / `code` / `format` / `note`）；客户端不直接解析 `mirrors`，当直链留空时仅展示「打开下载页」（`https://wallpaper.breadj.com/#download`）并采用暖橘主按钮样式（`AccentButtonStyle`），用户下载后双击同 `AppId` 安装包原地覆盖升级。
- **保留应用内直链更新的热开启能力**：客户端保留完整的受信任域名校验、落盘 SHA-256 校验、启动前复核与静默覆盖安装能力。未来若接入带单域名流量封顶的国内 CDN（如多吉云或阿里云 CDN 年包配独立子域名 `dl.breadj.com`），只需在自有服务器的 `latest.json` 填入 `primaryDownloadUrl` 即可对存量客户端免发版热开启「下载并更新」，同时「打开下载页」自动退居次按钮。

## Consequences

- **零安装流量账单风险**：大安装包不占用又拍云额度、不消耗 5 Mbps 业务机带宽，也不会因突发下载或恶意刷流触发高额账单或连累壁纸图床停服；又拍云仅继续服务壁纸媒体直至 2027 年 4 月前平滑迁移。
- **2 步秒级回滚**：因客户端与官网下载页共用同一份 `latest.json`，线上发现坏版本时只需：① 将自有服务器上的 `latest.json` 覆盖回上一稳定版（客户端提醒与官网网盘链接瞬间同步回退，免重发前端；如启用了国内 CDN 直链同步停用）；② 将 GitHub Release 标记为 Pre-release。
- **清单生成契约**：严禁手写 `latest.json` 中的版本、大小与哈希字段，发布时须由脚本从同一批校验通过的发布制品（安装包与 `SHA256SUMS.txt`）生成，确保一致性。
- **官方网盘 OpenAPI 边界与两步发布流程**：
  - 阿里云盘普通应用配额（上传/其他 API 15 QPS）足够发版归档，但官方《应用分级》明文将「软件床 / 分享文件下载链接 / 使用非官方开放 API」列为风险应用乃至封禁红线；
  - 百度网盘《文件分享服务（新）》为企业开发者专属付费能力，个人开放平台免费支持三步分片上传（目录位于 `/apps/<应用名>/`）；
  - 因此 `breadj-server` 后端采用合规两步发布：① 通过官方 OpenAPI 将 `.exe` 与 `SHA256SUMS.txt` 自动上传到两家网盘对应版本目录；② 人工在两家网盘官方界面点分享取得分享页 URL 与提取码，调用后端发布/回滚接口校验 SHA-256 并原子写入 `C:/nginx-1.27.0/html/wallpaper/releases/windows/latest.json`（Nginx 静态直出，不依赖 Tomcat 在线）。
