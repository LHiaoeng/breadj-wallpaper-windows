# 16: 首版本地总验收与正式环境核验

**What to build:** 汇总同版本有效证据、补齐首版端到端缺项，在本地门槛通过后一次性上线全部功能，最终由用户核验正式关键链路并确认首版是否通过。

Blocked by: 13, 14, 15, 17

前置任务：M0 本地完整验收；下载、导入、设置桌面与安全重新下载；账号收藏与跨设备刷新。

Status: claimed

当前发布门槛：NO-GO。[#14 下载与本地使用](14-implement-download-import-apply-update.md#answer)及 [#15 收藏和账号浮层](15-implement-account-favorites.md#answer)的本地验收均已关闭。Release staging 已核对生产基址隔离及顶栏旧 Gallery 入口。安装包、正式签名、干净 Windows 安装和覆盖升级、生产远端及用户核验仍待完成。双屏仍为 #16 唯一设备例外。

按首版执行规格 v2.0 和已确认决策实施。三个项目使用已有 codex/client-wallpaper-v1，不新增 Git 分支；优先复用本地与对应版本上游能力，不扩大功能。

- [x] 建立或补全同一份 PRD 清单，复用 M0 与各功能票在同一验收版本下仍有效的证据，仅补缺失、失败、失效或后续变更影响项；不无条件重跑 M0 或整套功能测试。明确记录各项目版本、配置/环境、步骤、结果、执行人和证据引用。清单见 [本地验收记录](../acceptance-local-2026-10-31.md)。
- [ ] 本地 M0 安全关口通过；M1 目录、预览、收藏、下载/取消/失败重试、导入、手动安全更新、重启/离线、单屏设置、账号与本地独立性及主题/键盘回归均有有效通过证据。
- [ ] 集成核验登录后主动浏览、收藏、下载及设置沿用同一活动确认，后台自动请求不延期；仅补各票独立验证未覆盖的交叉链路，不以缺乏跨层证据的模拟成功代替真实 HTTP/持久层和 Windows。
- [ ] 双屏实机缺失作为唯一明确例外，须单屏实际设置和布局自动化检查通过，清单标注未测试及风险，取得设备后补验；其他本地必测失败或未测试不允许通过上线门槛。
- [ ] 所有首版功能一次性上线，不分游客版和账号版；越权、数据串号、撤销失效在上线前修复。遵循已有部署方式与操作授权，不新增预发布环境或部署平台；实际上线之前本地必测证据必须有效。
- [x] [第 17 票](17-implement-client-api-environments.md)的 API 基址、令牌隔离代码、隔离自检及受影响项目构建已完成。
- [ ] 用当前 Release 实包验证生产 HTTPS 目标、Debug 本机目标与旧 Gallery 回归；#17 的隔离自检不替代此项。
- [ ] [第 19 票](19-redesign-online-favorites-account-ui.md)的界面和独立强初始密码完成当前版本跨端验收，且不改变既有账号、下载和收藏安全边界。
- [ ] 上线后由用户本人用测试账号和壁纸核验管理员登录、普通用户登录和改密/重置、退出后旧凭据失效、收藏/取消及目录、图片/视频预览、下载、导入和单屏设置，结果记入同一清单。
- [ ] 用户确认正式关键链路且本地清单除双屏例外外均通过后，才记录完整首版验收通过；用户未执行时保持正式核验待完成，不替用户确认。正式链路失败修复并只补受影响验证。
- [ ] 保留自动化运行结果和 Windows 关键界面/桌面截图，无需录屏，不记录密码、Token 或完整签名媒体地址；没有实际执行的项目不写通过。

## Comments

### 2026-12-12 生产入口复核与迁移准备（NO-GO）

- 用户确认将 47 全部站点和服务迁至 117，最终退役 47。已在[四端部署手册](../../../docs/deployment/client-wallpaper-v1-production.md)记录八个域名、两份 Nginx 副本哈希、迁移和独立回退步骤。完整服务清单、两机生效配置、117 容量与恢复演练待核。
- 七个子域名 TLS 1.3 校验通过，证书至 2027-02-09。裸域证书名称不匹配。管理首页 HTTP 301 至 HTTPS。两份副本显示跨机 HTTP 且 API 上游 Host 可能选中管理站点；公开目录 200 JSON、授权页与管理首页相同的 HTML 均不能证明授权链路通过。以本次核对更新下方早期记录。
- [数据库只读预检](../../../docs/deployment/client-wallpaper-v1-preflight.sql)覆盖六份脚本，MySQL 方言静态解析为 9 条 SELECT。未连接数据库，未验证实际表结构或迁移状态。未改服务器、DNS 或生产配置，未执行迁移、部署、退役或发布。

### 2026-12-12 四仓生产准备静态核对（NO-GO）

核对 [部署手册](../../../docs/deployment/client-wallpaper-v1-production.md) 与各仓 `master`，Windows `1b5cd25f`、后端 `c96e9da`、管理端 `f24eccb`、Web `fd3b836`。仅审阅仓库文件，未连接生产、执行 SQL、切换开关或演练恢复。#20 暂时豁免不改变发布门槛。

**数据库**。后端 `docs/sql/` 中手册 §4.2 的六份文件齐全。按以下顺序逐项比对目标库和迁移记录，遇部分应用或定义不符时停下核实。排除开发 OAuth 和 test-only 夹具。

1. `client-wallpaper-v1-account-m0.sql` 与第 4 项不可重跑。核对刷新历史、账号修订表、`sys_user_client_revision` 的 AFTER UPDATE 定义和执行权限。按 `DesktopAuthenticationConfiguration` 核对这两张表及 `sys_user`、`oauth2_authorization` 均为 InnoDB。
2. `client-wallpaper-v1-prod-oauth-client.sql` 只插入缺失记录。已有 `breadj_windows` 须唯一，核对公共客户端、PKCE、回环回调路径、30 分钟引用令牌及 30 天不复用刷新令牌。
3. `client-wallpaper-v1-customer-registration-origin.sql` 建 `customer_account_profile`。
4. `client-wallpaper-v1-favorites.sql` 核对用户与壁纸联合唯一键、分页索引及标题快照。
5. `client-wallpaper-v1-analytics.sql` 建 `client_analytics_event`。第 3、5 项的 IF NOT EXISTS 不修复旧结构，须比对列和索引。`DashboardServiceImpl` 同时依赖两表，即使桌面账号关闭，也须在新版 WAR 上线前完成。
6. `普通用户管理菜单权限.sql` 依赖有效系统用户菜单，使用 MAX(id)+1，避免并发菜单写入。先留存原菜单和授权，核对同级菜单、权限唯一性及 ROLE_ADMIN 绑定，避免缺少父菜单或软删除记录导致漏配。

**生产配置**。后端 `application-prod.yml` 桌面账号总开关为 false，自主注册子开关为 true，登录页为 `https://api.breadj.com/client/login`。需确认实际 prod profile 和覆盖值。管理端及 Web 均使用 `/api`，分别核验授权同源路由及 Web 采集前缀剥离。手册记录的管理 HTTP、47→117 公网 HTTP 和证书副本到期日 2026-12-16 均待现场核实。§2 与 §4.1 对 WAR 内凭据要求不一致，须确认配置来源和制品访问边界，不记录凭据值。

**回滚缺口**。手册 §7 仍按三端编排，须补 Web 独立静态包、路径、哈希和上一版本。发布前留存两站、WAR、配置、代理及数据库可恢复备份，明确负责人、恢复点和停发条件。若回退，先暂停分发和新增授权，隔离桌面入口，验证旧令牌不能访问管理接口，再恢复兼容的前后端和代理。账号边界过滤器受总开关控制，不能只关开关就认定授权已撤销。保留新增表及数据，单独核对触发器、OAuth 和菜单授权对旧版本的影响。数据库恢复须经 DBA 批准并处理恢复点后的新增数据。尚无本轮恢复演练或生产核验结论。

- 2026-10-31：按用户指示继续本地验收，并将主业务链结果与不影响首次下载/设置主路径的次级缺口分开记录。目录搜索、图片/视频预览、图片下载导入、单屏设置及桌面原状恢复通过。在线视频预览后切换图库的崩溃与播放器释放顺序相符；调整后同路径复验一次通过。完整步骤与版本见 [本地验收记录](../acceptance-local-2026-10-31.md)。
- 总门槛仍未通过：#13 的断网不延期实测、#14 的重下载成功替换及失败/取消边界、#15 的 Windows 收藏交互仍缺证据；双屏是唯一设备例外。未部署正式环境，正式用户关键链路留待用户本人核验。本票保持 `claimed`。
- 2026-10-31：补充[生产部署手册](../../../docs/deployment/client-wallpaper-v1-production.md)，覆盖现有 WAR、Vite 静态包、Windows x64 安装包、数据库迁移、备份、回滚和正式用户核验。当前明确为 NO-GO；生产目标信息未在仓库完整配置，未触碰生产环境。
- 2026-11-04 当前分支复核：#17 已 `resolved`，但 Release 实包与旧 Gallery 检查仍待本票；#19 已 `claimed` 且管理前端强初始密码未实现。#13 后端主动改密修复晚于旧验收，Windows 断网/恢复联网与新版改密仍须复验；#09/#14/#15 的当前 UI/媒体/收藏缺项也未消除。#18 只准备分发能力，不能绕过本票 NO-GO。最终实施按 [总规格工作流](../spec.md#实施工作流) 记录三端当前版本。
- 2026-12-11 状态同步（基线 Windows `8bc8b973`、后端 `3950775`、管理前端 `c33edbf`、Web `fd3b836`）：
  - 已核销此前阻塞项：#13（M0 本地安全验收，含跨仓库独立强初始密码）、#09（公开目录与真实媒体预览）、#19（UI 重构与 880 DIP 筛选栏断点复验，保留 `200% × 2560 DIP` 与实体触屏两项硬件豁免）、以及 #18/#23 本地分发能力与门禁均已 `resolved`；#21/#22 已完成四端本地实现。
  - 后续已补齐 #14 与 #15 的本地证据。待验发布项见下方 Release staging 记录及本票清单。

### Release staging 本地子集（2026-12-11）

- 在 `d93b919d` 运行 `build-release-installer.ps1 -Version 2.2.2.0 -SkipInstaller` 和 `verify-release-installer.ps1 -Version 2.2.2.0 -StageOnly`，均通过。Release/x64 暂存清单记录 666 个文件，四个关键二进制的 SHA-256 与清单一致，Core 和 WinUI 程序集版本均为 `2.2.2.0`。
- 从本次 `artifacts/release/2.2.2.0/stage` 启动核心及 WinUI。仅在测试进程注入本机 `LIGHT_SHADOW_WALLPAPER_API_BASE_URL` 覆盖值。暂存程序集仍返回 `https://api.breadj.com/`，在线页刷新实际发出 `CONNECT api.breadj.com:443`，未命中本机覆盖地址。观察代理未转发请求。
- 同一版本的顶栏仅显示本地「图库」、「在线壁纸」和「我的收藏」，旧 Gallery 入口保持隐藏。本地「图库」正常显示本地壁纸空状态。
- 按范围跳过 Inno Setup 安装包、正式代码签名、干净 Windows 虚拟机安装与覆盖升级。应用设置、壁纸布局、原账号缓存均已按哈希恢复。本票保留 `claimed` 和 NO-GO，综合验收项保持未勾选。
- 2026-12-11 Release/x64 staging 门禁与本地子集检查（基线 Windows `d93b919d`，版本 `2.2.2.0`，不部署、不推送）：
  - Staging 打包与校验门禁通过：`build-release-installer.ps1 -Version 2.2.2.0 -SkipInstaller` 生成 `artifacts/release/2.2.2.0/`（666 文件）；`verify-release-installer.ps1 -Version 2.2.2.0 -StageOnly` 全部 `[PASS]`（`Lively.exe`、`Plugins/UI/Lively.UI.WinUI.exe`、`Plugins/UI/Lively.UI.WinUI.dll`、`Plugins/Mpv/mpv.exe` SHA-256 及 `Lively.dll` / `Lively.UI.WinUI.dll` 托管版本 `2.2.2.0` 一致）；核心与 UI 暂存的 `Lively.Common.Services.dll` SHA-256 一致。
  - 签名检查：`Lively.exe`、`Plugins/UI/Lively.UI.WinUI.exe`、`Plugins/UI/Lively.UI.WinUI.dll` 均为 `NotSigned`。
  - 环境隔离与旧 Gallery 核查：注入本机 loopback 地址至 `LIGHT_SHADOW_WALLPAPER_API_BASE_URL` 启动 `stage/Lively.exe`（日志确认 `Lively v2.2.2.0 x64 desktop-native zh-CN`），本机监听命中 `0`；测试后 `Settings.json` 已恢复并验证 SHA-256，`WallpaperLayout.json` 保持未变。源码核对确认 `ClientApiEnvironment.Create()` 非 Debug 分支固定返回 `https://api.breadj.com/`，`MainViewModel.GetPages()` 不含 `ContentPageType.gallery`。但本次自动化拉起在 20 秒内未检测到 `Lively.UI.WinUI` 主窗口出现，故 Release 实窗旧 Gallery 目视回归与生产 HTTPS 实际请求仍保留为未完成项。
  - 本次明确跳过：Inno Setup 安装包编译、正式代码签名、干净 Windows 首次安装与覆盖升级验收。本票继续保持 `claimed` / NO-GO，未勾选任何未实测清单项。

### 2026-12-13 联合上线范围更新

[联合上线单](../../../docs/deployment/壁纸v1与联盟日历联合上线单.md)纳入联盟日历和小程序。保留五个域名，lj、baby、i 已决定废弃。裸域和四个保留子域的入口已核对，退役 47 仍需核实 DNS、旧流量及其他依赖。后端 d9cc87f 收录 160900–160903 初始化脚本、桌面账号 prod 开关及 Nginx 候选。尚未执行生产上线，维持 NO-GO。
