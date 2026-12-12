# 光影壁纸首版交付决策地图

Labels: wayfinder:map

## Destination

厘清《光影壁纸 Windows 客户端首版 PRD》从当前状态到首版交付的所有关键决策，形成可交接的实施路线。地图完成意味着关键方案、契约、交互和验收条件明确，可以另行拆分实施任务。

## Notes

- 产品基线：[首版 PRD](../../docs/光影壁纸Windows客户端首版PRD.md)；执行细节：[既有规格](spec.md)。遵守已接受 ADR 与术语表，不另立产品规格。
- 用户于 2026-10-30 确认首版覆盖 Windows、Java 后端和普通账号管理，采用独立「在线壁纸」入口，并通过原型确定收藏、登录及下载状态。前台实际使用分别滚动延长各设备登录，连续六个日历月无实际使用才过期，后台自动刷新和离线操作不延期。账号开通范围以后续自主注册 ADR 为准。
- 每次继续先读 wayfinder；HITL 决策使用 grilling 和 domain-modeling；调查使用 research；交互验证使用 prototype。
- 本地图只规划。M0 必须先验收，之后交付 M1；地图上的依赖仅表示“做决策所需的前提”，不等于允许提前交付功能。
- 用户于 2026-10-30 最终确认所有首版功能一次性上线；可提前开发 M1，但本地 M0 验收通过后才交付 M1，M1 本地验收通过后才上线。上线后的正式环境关键链路由用户亲自核验，核验前不宣布首版验收通过。
- 本地票位于 issues/，标题即名称。Type/Labels 表示类型；未写 Status 表示未领取，开始前写 claimed，完成后写 resolved；依赖使用 Blocked by 的实际文件编号。仅选所有依赖 resolved 且未领取的票。
- [Windows 客户端生产与本地 API 环境](issues/17-implement-client-api-environments.md)作为本 effort 的增量实施票，按 [ADR 0003](../../docs/adr/0003-windows-client-api-environments.md)执行；正式包分发前必须完成。
- [GitHub Releases 首发分发与手动更新](issues/18-publish-windows-installer-github-releases.md)的本地实现已完成。正式发布仍须通过首版验收。
- [在线壁纸、我的收藏与账号入口 UI 重构](issues/19-redesign-online-favorites-account-ui.md)已于 2026-12-11 验收关闭（`resolved`）。`c83218fd` 账号浮层实机回归与收藏端到端交互见 [#15](issues/15-implement-account-favorites.md#answer)。
- 研究允许并行；其他每次只解决一票。主 agent 统一写文件，子 agent 只读，不递归委派。三个项目统一使用已有 codex/client-wallpaper-v1，不额外创建 Git 分支；用户此要求覆盖技能默认的研究和原型分支规则，成果保存在当前分支并由票引用。
- 已有 M0 进展是证据入口，需与源码核对，不因旧测试通过推定整个 M0 完成。
- 用户于 2026-10-30 要求将账号边界和目录/本地使用两份调查报告统一保存到 `codex/client-wallpaper-v1` 并清理原调查分支；报告已纳入该分支的 `research/client-wallpaper-v1/`，以决策票中的仓库内链接为准。
- 用户于 2026-10-31 要求简化普通账号开通：不记录新增、重置或交付业务审计；成功后一次展示账号和密码并由单个按钮一并复制，关闭后清除。用户确认全部本地测试通过，第 10 票已关闭。
- 用户于 2026-10-31 按上游调整账号登录：管理员手动设密，不强制首次改密；Windows 普通用户登录与会话恢复由手工验收确认通过。
- 2026-12-11 分支核对：#09、#13、#14、#15、#17、#18、#19、#23 的本地事项已关闭。#21/#22 已完成四端本地实现。#16 保持 NO-GO，Release 实包与旧 Gallery 回归、正式签名、干净机安装与升级及正式环境核验继续待验。见 [执行规格现状](spec.md#当前分支的实现与验收状态2026-12-11)。
- [#20 在线壁纸切页后滚动闪退](issues/20-diagnose-online-page-crash.md)于 2026-12-12 暂时豁免，不阻塞 #16 推进。保留 XAML 转储和调查记录，根因未定位，再次复现或取得可用原生栈后恢复排查。

## Decisions so far

<!-- 仅索引已解决票；PRD 和本轮确认是既有约束，不伪装成已解决的票。 -->

- [核实账号安全候选与三端账号管理的真实接入边界](issues/01-research-account-boundaries.md)：续期及资源边界已有候选，账号管理、首次改密和三端完整联调仍有缺口。
- [核实公开目录与 Windows 本地使用的可复用契约](issues/02-research-catalog-local-seams.md)：目录可复用，收藏需新增真实业务；媒体下载应衔接本地导入，不能使用图库 ZIP 安装。
- [确定 M0 登录与普通用户账号操作方案](issues/03-decide-account-route.md)：独立普通用户管理与登录入口；实际使用按设备滚动延长至六个日历月。首次强制改密要求后经上游修订为管理员手动设密。
- [用原型确定在线壁纸、收藏与账号异常交互](issues/04-prototype-client-journeys.md)：用户确认独立在线入口、隐藏原图库入口及原型中的登录续接、异常与本地使用流程。
- [确定目录、收藏与本地使用契约](issues/05-decide-data-contracts.md)：复用公开分页并补单条可用性读取；私有单列表收藏、独立本地来源关联与手动安全更新已定。
- [核实实际使用滚动续期与撤销的最小适配边界](issues/07-research-rolling-session-feasibility.md)：候选轮换与撤销可复用；须新增授权级活动确认，并同步处理令牌到期、旧摘要保留和资源截止。[调查报告](../../research/client-wallpaper-v1/rolling-session-feasibility.md)。
- [核实随机回调与浏览器重新认证的接入边界](issues/08-research-browser-callback-session.md)：SAS 0.4.2 已允许 loopback 动态端口；桌面退出后的身份重验及改密后再授权须加桌面专用检查，部署链仍需验证。[调查报告](../../research/client-wallpaper-v1/browser-callback-session.md)。
- [确定首版验收环境、证据与交付顺序](issues/06-decide-release-evidence.md)：本地完整链路先验 M0 再交付 M1，所有首版功能一次性上线；双屏实机未测试明示风险，正式关键链路由用户核验后才可宣布通过。
- [管理员开通普通用户账号](issues/10-implement-customer-provisioning.md)：独立 CUSTOMER 管理页支持手动设密；开通、重置及交付不写业务审计，成功后账号与密码一次展示并由单按钮复制；用户确认本地测试通过，任务已 resolved。
- [Windows 自主注册](../../docs/adr/0005-client-self-registration.md)：与管理员开通并行，复用普通用户 PKCE 授权及自动登录。后端按可信入口记录[注册来源端和创建方式](../../docs/adr/0006-customer-registration-origin.md)，历史缺记录显示「未知」，账号可跨端登录。
- [Windows 普通用户登录](issues/11-implement-desktop-login-password-change.md)：系统浏览器 PKCE 登录、随机 loopback 回调及本地会话安全；真实 HTTP 与 Windows 登录、取消、超时、重启恢复及退出验收通过，任务已 resolved。M0 仍待单独验收。
- [登录恢复、安全操作与每设备滚动续期](issues/12-implement-session-recovery-security-rolling.md)：Windows 会话恢复、安全操作和六个月滚动期限实现完成；未测边界转由第 13 票验收，不代表 M0 通过。
- [M0 本地完整验收](issues/13-accept-m0-local-security.md#answer)：2026-12-11 通过并关闭 #13。开通与重置密码一次展示、关窗清除，旧授权失效及 Windows 断连恢复和后台刷新不延期均已验证；首版总验收和正式环境核验继续由 #16 管理。
- [游客浏览与预览在线壁纸](issues/09-implement-public-catalog-preview.md#answer)：2026-12-11 通过并关闭 #09。真实图片和视频预览、桌面连续播放、浅色、深色、高对比度及键盘交互均已验收。
- [下载、导入、设置桌面与安全重新下载](issues/14-implement-download-import-apply-update.md#answer)：#14 本地验收已关闭，复用真实媒体、单屏设置、mpv 连续播放和失败保留证据。Release 实包、正式远端服务及双屏设备例外归 #16。
- [账号收藏与跨设备刷新](issues/15-implement-account-favorites.md#answer)：#15 本地验收已关闭，复用真实 HTTP/数据库和状态机自检，补验账号浮层、改密重授权、退出、收藏续接、撤销及不可用项。
- [Windows 客户端生产与本地 API 环境](issues/17-implement-client-api-environments.md)：Release 固定生产基址，Debug 仅接受本机覆盖；一次运行共用启动时确定的基址，账号凭据按 API 环境隔离，旧未标记令牌不迁移。
- [GitHub Releases 首发分发与手动更新](issues/18-publish-windows-installer-github-releases.md)：本地实现已 `resolved`。面包集壁纸拥有独立安装身份，更新只指向本仓库稳定 x64 完整包，旧 RPC 下载和执行入口已停用。签名、干净 Windows 安装/覆盖升级、卸载及公开发布继续受 #16 门槛约束。
- [在线壁纸、我的收藏与账号入口 UI 重构](issues/19-redesign-online-favorites-account-ui.md#answer)：2026-12-11 验收关闭并标记 `resolved`（`8bc8b973`）。在线页与收藏页筛选栏按 880 DIP 实际宽度折行已通过 100%/200% 缩放及浅深主题 40 项复验，保留 `200% × 2560 DIP` 与实体触屏两项硬件豁免。强初始密码证据见 #13，远程预览与桌面连续播放见 #09，账号浮层和收藏端到端冒烟见 #15。
- [工作台普通用户统计](issues/21-implement-dashboard-customer-statistics.md)：首屏展示普通用户总数、今日注册用户及近 7 天注册折线图。总数与普通用户管理列表口径一致，注册统计按北京时间合计各来源端的自主注册账号。
- [多端访问统计](issues/22-design-multiplatform-visit-statistics.md)：首批采集 Web 和 Windows 页面浏览，工作台按北京时间展示近 7 天各端活跃实例。现有后端和 MySQL 承担采集与查询，可信 IP 仅用于入口限流。设计与四端（后端、管理前端、Web、Windows）本地实现已完成。
- [收口 Windows 更新交互体验与草稿发布流水线](issues/23-harden-windows-update-ux-and-release-pipeline.md)：在 `#18` 基础上完成顶栏去更新 Tab、原生 WinUI 更新卡片与按版本持久关闭横幅，并补齐参数化 Inno 打包、CI Draft Release 流水线、发布前门禁与[发版手册](../../docs/release-checklist.md)。签名、实机安装/升级验收与公开发布仍受首版门槛约束。

## Not yet specified

- 真实环境可能暴露兼容问题，要求补充资源可用性或本地安装的决策；待实际部署核对后再具体化。
- 若实际部署验证暴露新增前置条件，再据具体证据创建环境准备票，不预设供应商、域名或迁移方案。

## Out of scope

- 实施生产功能、执行数据库迁移、变更真实账号或启用续期候选；实施须在路线清楚后另立任务。
- 更改游客免费使用、CUSTOMER 复用、管理员开通与 Windows 自主注册并存、单收藏列表、首版包含下载设置等已确认边界。
- 自助找回、签到积分、付费、自动轮播、多收藏夹、离线收藏队列及重写播放核心。
