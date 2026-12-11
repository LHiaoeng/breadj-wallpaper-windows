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
