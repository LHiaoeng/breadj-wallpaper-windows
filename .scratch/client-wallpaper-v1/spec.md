# 光影壁纸首版：账号、云端收藏与本地使用闭环

Status: ready-for-agent

版本：v2.4 · 2026-12-11

范围：Windows 客户端、现有 Java 后端、必要的管理端操作。

产品基线：[首版 PRD](../../docs/光影壁纸Windows客户端首版PRD.md)。本文是该产品的执行规格，汇总已解决决策票，不另立产品范围。

客户端生产与本地 API 环境的增量实施要求见[第 17 票](issues/17-implement-client-api-environments.md)及[对应 ADR](../../docs/adr/0003-windows-client-api-environments.md)；其完成是正式客户端分发的前提。

GitHub Releases 首发分发与手动更新的增量规格见[第 18 票](issues/18-publish-windows-installer-github-releases.md)，后续更新交互重构、参数化打包与 CI 草稿发布门禁收口见[第 23 票](issues/23-harden-windows-update-ux-and-release-pipeline.md)与[发版手册](../../docs/release-checklist.md)。按个人开发者低维护成本方案，沿用 Inno 完整包；应用只提示新版并打开自有下载页，用户手动覆盖安装，普通更新及切换通道的自动执行入口停用。准备分发能力不改变首版上线门槛。

在线壁纸、我的收藏与账号入口 UI 重构的增量执行规格见[第 19 票](issues/19-redesign-online-favorites-account-ui.md)，以已确认的 v3 设计和测试边界实施。

实施顺序：允许提前开发 M1；M0 本地安全必测通过后才交付 M1，全部首版功能一次性上线，正式环境经用户核验后才宣布首版验收通过。

### 当前分支的实现与验收状态（2026-12-11）

以下仅表示当前各仓库 `codex/client-wallpaper-v1`（及对应工作分支）的代码与已有证据，不把代码候选、旧版本测试或构建当成首版验收。核对基点：Windows `8bc8b973`、Java 后端 `3950775`、管理前端 `c33edbf`、Web `fd3b836`。

| 范围 | 当前代码与证据 | 尚未完成 |
| --- | --- | --- |
| M0 账号与每设备续期（#10–13） | 2026-12-11 [#13 本地验收](issues/13-accept-m0-local-security.md#answer)通过并 `resolved`。已验证独立强初始密码、管理端密码一次展示与关窗清除、旧授权失效和 Windows 断连恢复及后台不延期。 | 正式环境核验由 #16 负责。 |
| 公开目录与预览（#09） | 2026-12-11 [#09 本地验收](issues/09-implement-public-catalog-preview.md#answer)通过并 `resolved`。已验证公开目录和详情，以及真实媒体预览、关闭即停、桌面连续播放、主题与键盘。 | 首版总验收由 #16 负责。 |
| 下载与本地使用（#14） | 下载、导入、单屏设置、取消重试已有代码与实测；2026-12-11 在 `a3cf7969` 实机通过卡片「重新下载」二次确认、A→B 成功替换（原 mpv 持续播放不中断）、HTTP 503 失败保留旧副本及主动设置新副本。前置 #09 与 M0（#13）已解除。 | 真实远端服务、其余文件/异常边界、登录态活动确认及双屏例外仍按 #14 核验。 |
| 账号收藏（#15） | 私有 HTTP/持久化接口与 Windows 列表、状态、一次续接及公开收藏撤销已有代码，早期隔离测试通过。前置 #09 与 M0（#13）已解除。 | #19 新界面（含 `c83218fd` 账号浮层重构）下的 Windows 收藏交互、跨账号晚到响应、不可用项及活动确认端到端证据。 |
| API 环境（#17） | Release/Debug 基址与令牌隔离已实现，隔离自检和受影响项目构建通过；#17 为 `resolved`。 | Release 实包目标、生产真实请求及旧 Gallery 回归仍由 #16/#18 验证。 |
| UI 重构（#19） | 2026-12-11 [#19 验收](issues/19-redesign-online-favorites-account-ui.md#answer)通过并 `resolved`（`8bc8b973`）。在线和收藏筛选栏 880 DIP 断点在 100% 与 200% 实测通过，尺寸和缩放按 4K 上限正交覆盖，保留 `200% × 2560 DIP` 与实体触屏两项硬件豁免；独立强初始密码由 #13 验收，远程预览与桌面连续播放由 #09 验收。 | `c83218fd` 账号浮层 Fluent 2 改版与改密弹窗的实机回归、以及收藏端到端交互由 #15/#16 补验。 |
| 分发与更新（#18、#23） | #18 与 #23 均已 `resolved`。独立安装身份、自有稳定版下载入口、旧更新 RPC 停用、顶栏去更新 Tab、原生 WinUI 更新卡片、可关闭横幅、Inno 打包脚本与 CI Draft Release 门禁已完成本地自检。 | 正式代码签名、干净 Windows 实机安装/覆盖升级、卸载验收与公开发布归 #16。 |
| 统计能力（#21、#22） | #21 普通用户统计与 #22 多端访问统计（后端、管理前端、Web、Windows）本地实现均已完成。 | 生产环境部署后的真实采集与工作台核验。 |

#09、#13、#17、#18、#19、#23 均已 `resolved`（M0 本地验收与 #19 UI 验收通过）；#14、#15、#16 保持 `claimed`。M1 完整收口、生产部署和正式验收仍待完成。

## Problem Statement

使用者需要在 Windows 客户端直接浏览并使用后台管理的公开壁纸，登录后保存自己的收藏，并在不同设备查看。游客不应被账号门槛挡在基础使用之外，收藏操作也不应误删本地壁纸或改变正在播放的桌面。

现有 Lively 图库账号和 ZIP 安装协议与业务后端不同，不能靠替换服务器地址实现接入。早期后端安全续期候选为固定 30 天；当前分支已加入按设备滚动六个日历月的实现，但管理员开通、浏览器身份重验、Windows 恢复及新版初始密码规则仍须按当前版本形成完整验收闭环。

用户还需要明确区分“决策完成”“已有代码候选”“本地验收通过”和“正式环境验收通过”，避免根据调查票已关闭、模拟原型或定向测试就误判功能已交付。

## Solution

游客可以免费浏览、搜索、预览、下载并设置公开壁纸。主导航增加独立在线入口，保留本地库、我的收藏和账号入口，隐藏原图库入口并保留其既有功能实现。

首版普通账号支持管理员开通和 Windows 自主注册。自主注册由客户端发起，在系统浏览器完成后回到客户端登录，由后端开关、验证码和按 IP 限流控制。管理员开通仍使用每账号独立的强初始密码。用户可在 Windows 主动改密；前台实际使用时，由服务端将该设备的授权滚动延长至最近一次实际使用后的六个日历月。离线、常驻、播放壁纸或后台自动刷新不延期，安全撤销仍立即生效。

收藏为一个默认云端列表，联网操作并按刷新同步。不可用收藏保留识别与取消入口；本地有效壁纸不随下架、退出或取消收藏删除。下载复用现有下载和媒体导入能力，提供进度、取消、重试及显式设置桌面；用户主动重新下载时安全替换，失败保留旧副本。

## User Stories

1. As a guest, I want to browse public wallpapers without an account, so that I can try the application immediately.
2. As a guest, I want to search wallpaper titles, so that I can find content I like.
3. As a guest, I want to filter images and videos, so that I can choose suitable wallpapers.
4. As a guest, I want to load additional results, so that I can explore the catalog without loading everything at once.
5. As a guest, I want clear loading, empty and failure states, so that I know whether to change my search or retry.
6. As a guest, I want to preview an image before downloading it, so that I can decide whether to use it.
7. As a guest, I want to start a video preview explicitly, so that browsing does not unexpectedly play media.
8. As a guest, I want previews to stop when I leave their details, so that playback does not continue unnoticed.
9. As a guest, I want to see available descriptions, sources and copyright information, so that I understand the content's origin.
10. As a guest, I want a broken cover to affect only that item, so that I can continue browsing.
11. As a guest, I want to download public wallpapers without logging in, so that account creation is not a barrier to basic use.
12. As a guest, I want to set a downloaded wallpaper on my desktop, so that browsing leads to a usable result.
13. As a user, I want my existing wallpaper to keep running while I browse or log in, so that exploration does not interrupt my desktop.
14. As a user, I want an administrator to open an ordinary account for me, so that I can use personal cloud features without self-registration.
15. As a user, I want a unique temporary password, so that my initial credentials are not shared with other users.
16. As a user, I want to replace my temporary password before accessing private features, so that I control my account's ongoing credentials.
17. As an account holder, I want secure desktop login without a bundled shared client secret, so that the application does not depend on an extractable global credential.
18. As an account holder, I want actual use to extend my login and six months without actual use to end it, so that background refresh cannot keep an unused login alive.
19. As an account holder, I want valid login credentials to survive an application restart securely, so that restarting does not require another login.
20. As an account holder, I want to cancel or retry a failed login safely, so that a failed callback cannot leave me partially logged in.
21. As an account holder, I want failed or expired authentication to be clearly explained, so that I can recover without losing public wallpaper access.
22. As an account holder, I want to log out of my current device, so that its saved credentials and private views are cleared.
23. As an account holder, I want password reset and account freezing to invalidate old sessions, so that an old login cannot continue to access private data.
24. As an account holder, I want to switch accounts without seeing the previous account's data, so that my collection remains private.
25. As an account holder, I want to favorite a wallpaper from its card or details, so that I can save it for later.
26. As a guest attempting to favorite an item, I want login to return me to that intended action, so that I do not have to find the item again.
27. As an account holder, I want to cancel login without creating a favorite, so that an unfinished action is not presented as complete.
28. As an account holder, I want repeated favorite requests to create only one relationship, so that repeated clicks or retries do not duplicate items.
29. As an account holder, I want to remove a favorite repeatedly without an error, so that retries leave the intended state intact.
30. As an account holder, I want one collection ordered by recent favorites, so that I can find saved items with minimal complexity.
31. As an account holder, I want to refresh my favorites on another device, so that I can use the same account collection across devices.
32. As an account holder, I want the application to tell me when a favorite operation requires a network connection, so that I do not mistake an offline action for a saved change.
33. As an account holder, I want unavailable favorites to remain as identifiable placeholders, so that content changes do not silently erase my collection.
34. As an account holder, I want to remove an unavailable favorite, so that deleted source content does not trap entries in my collection.
35. As an account holder, I want removing a favorite to preserve downloaded files, so that cloud organization does not delete local content.
36. As an account holder, I want deleting a local download to preserve my cloud favorite, so that local storage management does not change my collection.
37. As a user, I want download progress, cancellation and retry, so that large media transfers remain understandable and controllable.
38. As a user, I want failed or interrupted downloads to remain incomplete, so that unusable files are not shown as installed wallpapers.
39. As a user, I want repeated downloads to reuse an existing valid local item, so that the application does not create duplicate installations.
40. As a user, I want downloading to change my desktop only when I explicitly request it, so that saving a wallpaper does not unexpectedly apply it.
41. As a user, I want to use valid downloaded files offline, so that network or catalog availability does not remove my local wallpaper.
42. As a user with multiple monitors, I want wallpaper application to follow the existing monitor selection behavior, so that I can choose the intended screen.
43. As an administrator, I want a protected way to open CUSTOMER accounts without assigning management roles, so that ordinary users do not gain backend privileges.
44. As an administrator, I want to reset a forgotten password without viewing the old password, so that I can restore access safely.
45. As an administrator, I want account resets and freezes to be auditable, so that security-related changes can be traced.
46. As an administrator, I want existing management login and permissions to continue working, so that client integration does not disrupt operations.
47. As an ordinary account holder, I want to access only my own private data, so that another user's identifier cannot expose their collection.
48. As a user, I want readable controls in existing themes and window sizes, so that the new features remain accessible through the application's normal UI.

49. As a user, I want the original gallery entry hidden from navigation, so that the online wallpaper entry is unambiguous.
50. As an administrator, I want a dedicated ordinary-user management page, so that CUSTOMER operations remain separate from SYSTEM account management.
51. As an administrator, I want each generated temporary password shown only once, so that it cannot be retrieved later as stored plaintext.
52. As an administrator, I want to deliver a temporary password only to a verified recipient through a trusted one-to-one channel, so that credentials reach the intended user.
53. As an administrator, I want to unfreeze an account without restoring revoked sessions, so that the user must establish a new valid login.
54. As an account holder, I want each device's actual use to extend only that device's login, so that an unused device eventually expires.
55. As an account holder, I want background refresh and offline actions excluded from login activity, so that an unused authorization cannot survive indefinitely.
56. As an account holder, I want six calendar months of inactivity to require a new login, so that the expiry rule is predictable.
57. As an account holder, I want a fresh identity confirmation when starting authorization after logout even if browser cookies remain, so that logout cannot silently restore my previous account.
58. As an account holder, I want password replacement to revoke temporary authorization and require authorization with my new credentials, so that old credentials cannot regain private access.
59. As a user, I want an available local callback port selected automatically, so that another application using a fixed port does not prevent login.
60. As a user, I want download and resumed favorite actions to recheck current wallpaper availability, so that stale list data does not trigger unavailable media operations.
61. As a user, I want manual redownload to preserve my old valid copy if replacement fails, so that an update cannot destroy a working wallpaper.
62. As a user, I want remote content changes to leave my local copy untouched until I request redownload, so that downloaded content is not unexpectedly overwritten.
63. As a project owner, I want all first-version features released together after local safety and functional checks, so that users receive a complete usable flow.
64. As a project owner, I want production acceptance recorded only after my own key-flow verification, so that deployment is not mistaken for acceptance.
65. As a project owner, I want untested hardware behavior explicitly recorded, so that the release record does not imply coverage that did not occur.

## Implementation Decisions

### 复用与模块边界

- 保持现有 Java 部署形态及分层，复用 Ballcat/SAS、账号模型、授权存储、壁纸查询、下载、媒体导入和桌面核心；不建立新身份平台、微服务或通用同步框架。
- 普通账号沿用 `sys_user` 的 CUSTOMER 类型和 `userId`。后端创建账号时在同一事务写入 `customer_account_profile`，记录可信入口决定的注册来源端和创建方式。历史缺记录按「未知」展示，来源不限制跨端登录。用户资料、私有请求与缓存按账号隔离；已下载公开媒体属于本机 Windows 用户，不随云账号切换隔离或删除。
- Windows 业务 API、账号授权、在线目录、收藏和本地来源关联分别承担既有层次中的必要职责。业务账号凭据独立于原 Lively 凭据存储；不改变原图库 ID 的含义。

### 管理员开通与账号生命周期

- 管理端新增独立“普通用户管理”页面，复用现有列表、分页及弹窗组件；现有系统用户页面继续管理 SYSTEM 账号。
- SYSTEM 管理员须有专用管理权限才能开通、重置、冻结和解冻 CUSTOMER；前端展示和服务端权限独立校验。服务端固定 CUSTOMER 类型，拒绝角色、特权状态和用户归属注入，排除管理员保留身份，不能直接使用强制创建 SYSTEM 的通用新增逻辑。
- 管理前端为每次开通及重置生成独立强初始密码并预填，管理员可修改，服务端拒绝弱密码；密码哈希保存，后端不回传明文。开通成功后管理端一次展示用户名和密码，支持复制；关闭结果后清除，不提供事后查询。重置密码结果也只在本次操作中展示。
- 新增、重置及交付不写业务操作审计，不收集交付对象；冻结和解冻继续审计。通用访问日志不记录写请求体、敏感响应、密码或令牌。
- 普通账号不强制首次改密。管理员开通的账号使用交付密码登录，自主注册的账号使用本人设置的密码登录。管理员重置会撤销旧授权；取消或失败不改变已有授权。
- 改密、重置、冻结和安全撤销使旧授权失效；解冻不恢复旧授权。账号变更、缓存及并发刷新必须共同保证撤销后不能重建有效旧会话。

### 桌面登录、恢复与滚动期限

- 使用系统浏览器、授权码、PKCE S256 和独立普通用户登录入口，不混用管理端登录页，不在桌面内置共享 client secret。短期访问令牌不直接延长至半年。
- Windows 自主注册在同一授权流程中通过 `intent=register` 进入浏览器注册页面，注册成功后走相同的 loopback 回调和自动登录流程。见 [自主注册 ADR](../../docs/adr/0005-client-self-registration.md) 和 [注册来源 ADR](../../docs/adr/0006-customer-registration-origin.md)。
- Windows 先在 127.0.0.1 监听系统分配的可用端口，再打开浏览器。授权请求与换码使用完全相同的动态回调 URI；绑定本次 state、PKCE 和一次性授权码。取消、超时、重复回调及失败均清理监听和临时状态。利用实际 SAS 版本的 loopback 端口校验，不放宽为任意主机或路径。
- 退出本机撤销本设备授权、清除本地凭据和私有视图。浏览器仍有 Cookie 时，重新授权也须主动重新确认身份；单纯撤销令牌、展示同意页或添加 prompt=login 不能作为完成证明。发码前校验 CUSTOMER 当前状态及安全版本，保持管理员登录独立且兼容。
- 已登录用户在 Windows 前台主动浏览、搜索、收藏、下载、设置壁纸或操作账号后，由服务端确认实际使用，将当前设备授权延至该次使用后的六个日历月，不以 180 天代替。仅播放桌面壁纸、常驻、自动刷新、后台请求和离线操作不延期；联网后仍有效授权在下一次实际使用时延期，已过期则重新登录。同账号不同设备互不延期。
- 沿用既有候选的授权和用户绑定、轮换、账号版本及撤销能力，补齐授权级活动确认、初始期限、当前刷新凭据到期和访问令牌认证截止的一致语义。刷新本身不延期，不能只修改注册 TTL 或某个截止属性。
- 已消费刷新凭据摘要须在所属授权仍可能有效期间支持重放定位；重放使该授权的当前访问与刷新凭据均失效。摘要保留、查询与清理策略须通过持久层成本验证后确定；不得提前删除摘要降低抗重放能力。活动、刷新、退出、改密、重置及冻结共享一致锁序并重读状态，撤销后晚返回凭据也必须不可用。实验若发现成本无法接受，回决策地图确认最小替代。
- Windows 复用 DPAPI CurrentUser，重启恢复仍有效凭据。Token 仅发往可信业务 API，不携带到媒体/CDN、URL 或日志；401 恢复采用单次在途协调且重试有界，403 不循环登录。退出或换号丢弃旧账号缓存、在途结果和待续接动作；远端撤销未确认时如实提示。

### 在线目录、详情与媒体

- 继续使用 GET /rest/wallpaper/page，保留旧消费者契约和可见性。新增最小公开单条详情/可用性读取，复用公开分页的启用且主 url 非空判定；仅备用地址存在的记录暂不进入公开目录。单条路径及实际包装在实现时按真实接口样例核对。
- 默认每页 20 条，标题提交搜索及全部/图片/视频筛选沿用现有查询与排序。请求成功后推进分页，失败不跳页；切换条件重置并忽略旧响应，按远端 ID 去重。合法空结果、业务失败、网络失败及格式异常分别反馈，下一页或刷新失败保留已有内容。
- 同时校验 HTTP 和业务结果，在 API 层统一解包。远端 Long ID 无损保存，不经浮点转换；图片/视频显式映射 1/2，来源不当媒体类型，未确认时区的历史日期不擅自转换。
- 列表显示封面、标题和类型，详情按实际数据展示描述、来源、版权和合法外部链接。描述作为纯文本，缺失可选项不显示。图片可预览，视频列表不播放、详情主动播放且离开停止；封面失败局部降级，浏览和登录不打断当前桌面播放。
- 媒体候选为 urlBackup 后 url，海报候选为 posterBackup 后 poster，各自去重、有界尝试；urlBase 不当直链，也不拼造高清地址。只接受有效 HTTP(S) 图片/视频，不执行远端网页或程序。扩展名只用于识别，不作为媒体有效性和首版格式承诺。
- 登录后续接收藏及下载前重新核验单条可用性；不可用时不返回可下载媒体地址。生产地址、网关、匿名访问、成功码、分页起点、来源枚举、CDN/防盗链及实际媒体格式须以真实样例核对。

### 收藏契约与数据

- 一个默认列表，联网写入，进入页面、恢复前台和手动刷新同步；不设多收藏夹、离线写队列或实时推送。游客收藏引导登录，成功后核验可用性并仅续接一次；取消、换号及授权失效清掉待续接动作，不跨重启重放。
- 私有 /client/v1/me/favorites 命名空间提供 GET 分页、批量状态、PUT 幂等收藏和 DELETE 幂等取消；归属取服务端认证主体，不接受替换的用户 ID。公开响应不混入个人状态，私有响应不共享缓存。
- 按收藏时间倒序，稳定 ID 打破同一时间的排序；默认每页 20 条。用户与壁纸组合唯一，重复收藏不改原时间，重复取消成功，取消后再收藏生成新时间。列表与详情共享状态，成功后更新，失败保留原状态并允许重试。
- 收藏关系保存用户 ID、壁纸 ID、最小标题快照和收藏时间；索引支持用户范围的稳定分页。下架/删除不级联删除收藏，保留可识别的不可用占位及取消入口，不返回失效媒体直链。收藏与公开详情共享可见性判定。
- 收藏与本地文件独立，取消收藏不删文件，删除文件不取消收藏。首版只创建当前业务必需的关系与安全状态，不预建成长功能表。

### 本地使用与交互

- 已确认原型作为流程依据：主导航提供在线壁纸、本地库、我的收藏和账号入口；原图库入口隐藏，其既有功能实现不改动。原型仅是模拟，不证明生产认证、媒体或多屏成功。
- 复用 HTTP 下载、媒体导入及既有屏幕选择/布局能力；图片/视频直链不按原图库 ZIP 解压。提供下载到本地、下载并设置、已下载项设置以及用户主动重新下载。
- 下载进入临时文件，验证媒体并成功导入后才写入或切换来源关联。未知长度显示不确定进度；进度、取消、导入和可重试失败可辨识。下载完成仅在本次动作明确要求时设置桌面，设置成功取桌面核心结果。
- 来源标识和远端 ID 使用独立来源关联，不复用或改变原图库 ID 语义。重复操作复用同来源 ID 的在途任务或有效本地副本；已下载必须对应存在、非空且通过媒体校验的导入文件，重启重新核验，单靠关联或后缀不算完成。
- 主动重新下载成功后安全替换，失败保留旧副本及关联；不自动探测或覆盖同 ID 的远端内容变化。下架、退出及换号不删有效本地公开媒体，离线可继续使用。
- 支持现有主题、窗口缩放和键盘操作，失败不假完成，不重写播放核心。

### 多端访问统计

- Web 主要公开页面和 Windows「在线壁纸」首批接入。工作台按北京时间显示近 7 天各端活跃实例和浏览次数，与 [#21 的注册统计](issues/21-implement-dashboard-customer-statistics.md) 分别计算。
- 后端在访问采集落地时引入通用 `ProductClient`，定义 `breadj_web`、`breadj_windows`、`breadj_weapp`。管理员开通的 `admin_console` 由注册模块维护，来源缺失按现有「未知」规则展示和筛选。
- 采集模块用 `AnalyticsPage` 声明所属产品端和稳定页面编码。服务端按这两项的组合校验采集事件。数据库和 API 均使用显式字符串编码。
- 注册沿用现有 OAuth 客户端校验。通过校验的配置值继续作为注册来源写入，历史来源继续按原字符串读取。回归覆盖自定义 OAuth 客户端 ID 及历史记录的查询。
- 使用现有后端接口和 MySQL 存储访问事件，可信 IP 仅用于采集入口限流。端与页面映射、采集流程和验收场景见 [#22 多端访问统计](issues/22-design-multiplatform-visit-statistics.md)。

### 分发与手动更新

- 分发和更新的用户故事、产品身份与安全边界统一见[第 18 票](issues/18-publish-windows-installer-github-releases.md)，不另建更新后台。普通升级通过固定 `AppId` 原地覆盖并保留用户数据，沿用账号环境隔离和旧未标记令牌不迁移的既有决策；`AppUpdateServer` 保持 `StartUpdate` / `SwitchReleaseChannel` 空桩，停用应用内自动下载与执行。
- 更新体验、打包与发布门禁收口见[第 23 票](issues/23-harden-windows-update-ux-and-release-pipeline.md)：顶栏移除独立「更新」标签，改为可按版本号持久化关闭的顶部 `InfoBar`（`SettingsModel.IgnoreUpdateTag`），「关于」页与更新页统一采用原生 WinUI 状态卡片（支持 Store / Debug / Release Inno 三态，移除 WebView2 嵌入）。
- 参数化 `Script_x64.iss`、统一打包脚本 `scripts/build-release-installer.ps1`、发布前门禁 `scripts/verify-release-installer.ps1` 与 CI Draft Release 流水线（禁止覆盖已公开 Release）已合入当前分支；发版与人工验收步骤见[发版手册](../../docs/release-checklist.md)。
- 用户于 2026-11-04 确认主测试边界为“旧版发现更新 → 打开自有下载页 → 手动覆盖安装 → 用户数据与壁纸恢复”，补充检查版本源过滤和旧自动执行入口停用。`#18` 与 `#23` 已完成代码与本地自检/staging 门禁，但正式代码签名、干净 Windows 实机 Inno 安装/覆盖升级验收与公开发布仍受 `#16` 首版门槛约束。

### 开发、交付与验收顺序

- 三个项目统一使用已有 codex/client-wallpaper-v1 开发，不额外创建本地或远端 Git 分支；该约束覆盖技能默认的研究和原型分支规则。研究与原型成果保存在当前分支，保留其他会话工作。
- 允许提前开发 M1，但 M0 本地安全必测全部通过后才交付 M1 并启用续期候选。M1 本地必测通过后所有首版功能一次性上线，不先发布游客版再启用账号。
- 账号越权、数据串号或撤销失效在上线前必须修复。正式环境关键链路由用户亲自核验，未确认不能宣布首版验收通过；正式检查失败修复并重验。
- 不设置独立预发布环境。本地完整 Java 应用、管理前端和现有一台 Windows 实机，通过真实 HTTP 联调；准备可清理测试数据库/缓存、一名专用权限测试管理员、两个普通测试账号以及图片/视频样例。
- 双屏实机暂缺是唯一明确验收例外：单屏设置及布局自动化检查通过后可上线，清单标注双屏实机未测试及风险，具备设备后补验。其他本地必测不得用失败或未测试代替通过。

## Testing Decisions

- **已确认边界**：沿用用户在最终验收决策中确认的实际认证/业务 HTTP 接口及完整安全链，以隔离持久层验证结果；这是服务端的主测试边界。Windows 系统浏览器、DPAPI、媒体及桌面效果保留必要实机联调，不新增模拟播放框架。
- **好测试的标准**：断言状态码、业务响应、授权与数据归属、持久化和用户可见结果，不断言私有方法、类数量或内部调用顺序。通过控制时间和并发屏障复现边界，不靠等待六个月、演示 JSON 或模拟成功证明产品已完成。
- **既有先例**：复用后端 JUnit/Mockito、真实 SAS Provider 与 Servlet 过滤器的兼容性测试，以及已有 JDBC 授权安全链/权限边界测试。早期 36 项定向结果及 WAR 构建只证明固定期限候选的已测范围；当前滚动实现的定向测试也不能替代完整应用真实 HTTP、跨端和 Windows 验收。
- **认证与授权**：覆盖正确/缺失/错误 PKCE、state、授权码重放、两个不同随机 loopback 端口成功、换码 URI 精确绑定及主机/路径不匹配拒绝；浏览器保留 Cookie 时退出后重验、主动改密撤销后以新密码再授权、取消/超时和管理员会话兼容。
- **账号与安全撤销**：游客/CUSTOMER/SYSTEM 对公开、本人、他人及管理路径的 401/403 矩阵，覆盖无单独权限注解的管理接口；管理员开通/重置/冻结/解冻、初始密码独立性与强度及一次展示、改密后旧凭据不能操作私有业务、审计不含密码。验证旧密码/授权失效、解冻不复活旧会话和旧主体不能绕过版本检查。
- **滚动期限与并发**：可控服务端时钟覆盖月底、闰年、六个日历月截止前/等于/后、服务重建、两条真实持久化授权互不延期；后台刷新、离线、常驻和播放不延期。旧清理时刻之后重放最早凭据仍使当前整条授权失效，活动与刷新/退出/改密/重置/冻结竞争不重建旧授权，私有资源在不活跃截止时拒绝。量测长期活跃授权的摘要保留、写放大、锁等待和清理成本，异常结果回地图决策。
- **收藏与目录**：真实数据库唯一约束证明并发收藏仅一条、重复操作和时间规则正确，稳定分页、刷新同步、不可用占位可取消且无直链；账号切换晚到响应不能污染新账号。中文搜索、条件切换、分页重试、业务失败不假空、单条可用性重验、候选 URL 去重与有界失败均覆盖。
- **Windows 实机**：一台现有电脑覆盖浏览器/loopback、DPAPI 保存、重启恢复、退出和换号；图片/视频预览、下载、取消、失败重试、导入、单屏设置、重启核验、离线使用及主题/键盘回归。双设备授权与收藏同步使用两条真实授权和 HTTP/持久层验证，不能称作两台 Windows 实测。
- **文件安全**：断网、损坏媒体、磁盘不足、取消、导入失败、重复下载及手动重下载失败均无假完成；保留旧有效副本和关联，收藏与文件删除互不影响。对媒体类型、非空及实际播放的验证不能由文件后缀替代。
- **正式环境**：本地通过后上线，由用户以测试账号和壁纸检查管理员与普通用户登录、改密或重置、退出后旧凭据失效、收藏/取消，以及目录、图片/视频预览、下载、导入和单屏设置；用户确认后才宣布完整首版通过。
- **证据与执行**：维护一份 PRD 验收清单，每项为通过/失败/未测试，注明版本、环境、步骤、结果和执行人，保存自动化运行结果及 Windows 关键截图，无需录屏。双屏实机未测试明确记录；账号密码、Token 和完整签名媒体地址不入材料。测试只使用隔离数据；会写真实 OAuth 配置的初始化测试不得作为夹具。
- **实施工作流**：按 `implement` 技能逐票实施；在已约定的可测边界，新增非平凡逻辑先写失败的行为测试或断言式自检。开发期间定期执行受影响项目的编译/类型检查和单个相关测试；完成后对安全可运行的完整测试集合执行一次全套检查，明确记录被排除的写真实配置测试、失败及未测项，不以删掉失败测试冒充通过。Windows 无统一测试项目时运行现有自检、受影响项目/解决方案构建和必要实机验收；管理前端执行 `pnpm run type-check`、lint 与构建；后端执行格式校验、定向测试和隔离的完整测试集合。随后按本规格与仓库规范进行两轴代码复审，修正问题，再提交到现有分支。文档单独更新时验证链接与差异即可，不为无代码改动重跑三端全套测试。

## Out of Scope

- 自助找回、邮件/短信供应商、第三方登录、账号自动迁移或合并。
- 独立身份平台、微服务、事件总线、消息队列、全局同步框架、营销规则引擎。
- 签到、积分、奖励、等级、会员、订单、支付，以及提前创建相应数据表或界面。
- 多收藏夹、离线收藏写队列、实时推送、增量同步、自动轮播、断点续传承诺、远程 HTML/程序壁纸及上传。
- 同 ID 远端内容的自动更新、重写 Lively 播放核心、普通用户获取管理权限、将旧 Gallery 协议整体替换。
- 本规格更新本身不授权真实迁移、启用生产候选、部署或替用户完成正式环境核验；这些操作仍按各实施票与验收门槛执行。

## Further Notes

### 上游项目参考

参考入口于 2026-10-30 核对。遇到现有组件行为不明、扩展点或兼容性问题时，先核对本地实现、实际依赖版本和对应上游源码/文档，再做最小适配；不以最新版示例推断当前版本能力，也不因参考上游自动升级依赖或同步全部改动。

| 适用范围 | 上游项目与文档 | 参考重点与版本边界 |
| --- | --- | --- |
| Windows 壁纸客户端 | [Lively Wallpaper](https://github.com/lively-community/lively)、[官方 Wiki](https://github.com/lively-community/lively/wiki)；本仓库原 README 使用的 rocksdanister/lively 地址现重定向至该仓库 | 媒体导入、壁纸包与元数据、播放器生命周期、桌面设置、多屏和 WinUI 交互。以本地派生版本为准，需要借用修复时先比较接口与提交差异，不替换为上游最新整套实现。 |
| Java 后端基础组件 | [Ballcat](https://github.com/ballcat-projects/ballcat)、[1.x 源码分支](https://github.com/ballcat-projects/ballcat/tree/1.x)、[1.x 文档](https://v1.ballcat.cn/)、[SAS 扩展文档](https://v1.ballcat.cn/guide/security/sas-server.html)；用户提供的[文档入口](https://www.ballcat.cn/guide/)仍可作为导航 | 本项目父依赖为 Ballcat 1.4.2。优先查账号类型、权限、审计、JDBC 授权存储和 ConfigurerCustomizer 等扩展点；上游当前 master 的 2.x 设计不能直接套用至本项目 1.x。 |
| 管理前端 | [Ballcat Admin UI Vue3](https://github.com/ballcat-projects/ballcat-admin-ui-vue3) | 本地包名仍为 ballcat-ui-vue3；上游仓库入口使用 ballcat-admin-ui-vue3，不能根据包名拼接仓库 URL。参考列表、分页、权限展示、路由和账号表单模式；沿用本地 Vue 3、Ant Design Vue 3 与现有 API 封装，具体组件以本地实际版本为准。 |
| OAuth2 授权服务底层 | [Spring Authorization Server 源码](https://github.com/spring-attic/spring-authorization-server)、[0.4.2 回调校验源码](https://github.com/spring-attic/spring-authorization-server/blob/0.4.2/oauth2-authorization-server/src/main/java/org/springframework/security/oauth2/server/authorization/authentication/OAuth2AuthorizationCodeRequestAuthenticationValidator.java) | 实际依赖为 SAS 0.4.2；核对公共客户端换码/刷新、回调绑定、Provider 和 FilterChain 行为。优先查对应 tag 及本地解析依赖，当前文档只作补充，不能替代真实版本与完整安全链测试。 |

引用上游得出的技术结论须记明对应版本、源码位置和验证范围；已有能力优先通过原扩展点复用。上游示例、Issue 或修复建议不是本项目已实现或已验收的证明。

### 发布与追溯

- 本规格发布在本地 Markdown 事项跟踪系统的既有首版目录中，标记 ready-for-agent，表示可以依上述约束组织实施；当前代码与缺项以本文件的“当前分支的实现与验收状态”和各票记录为准，不代表 M0 或正式环境已验收。最初规格发布轮次未执行 Git 提交；后续按实施票提交到现有分支。
- 决策来源：[交付地图](map.md)、[账号方案](issues/03-decide-account-route.md)、[交互原型决策](issues/04-prototype-client-journeys.md)、[目录与本地契约](issues/05-decide-data-contracts.md)、[验收与交付顺序](issues/06-decide-release-evidence.md)。这些票 resolved 表示问题已回答，不表示功能交付。
- 研究依据：[账号边界](../../research/client-wallpaper-v1/account-boundaries.md)、[目录与本地使用](../../research/client-wallpaper-v1/catalog-local-seams.md)、[滚动期限调查](../../research/client-wallpaper-v1/rolling-session-feasibility.md)、[回调与浏览器调查](../../research/client-wallpaper-v1/browser-callback-session.md)。后两者是源码调查和适配建议，具体方案仍须按本规格验证，不能当已部署能力。
- 已确认交互参考：[可操作原型](prototype-client-journeys.html)。它只做内存模拟，生产认证、媒体和多屏结果以实际验收为准。
- 历史实现证据：[原组件验证报告](../../docs/M0账号认证验证报告.md)、[安全续期候选进展](../../docs/M0安全续期实现进展.md)。这些报告描述固定 30 天候选，不代表当前滚动实现；当前版本的验收缺项见 #13、#16 与上方状态表。生产账号功能仍默认关闭。
- 2026-10-30，[游客浏览与预览在线壁纸](issues/09-implement-public-catalog-preview.md)已有实现候选：Windows 客户端提交 `4e79ddf0`（含后续修正 `7f0fcc0c`、`11a28164`），Java 后端公开详情提交 `a535851`。（2026-12-11 已完成 Windows 实机媒体解码、关闭即停、主题/键盘与桌面连续播放验收并 `resolved`，见 [#09 Answer](issues/09-implement-public-catalog-preview.md#answer)；不代表 M1 或首版总验收通过。）
- 领域约束：[术语表](../../GLOSSARY.md)、[公开壁纸与账号边界 ADR](../../docs/adr/0001-public-wallpapers-and-account-boundaries.md)、[CUSTOMER 管理员开通 ADR](../../docs/adr/0002-customer-accounts-with-admin-provisioning.md)。技术或部署出现无法满足已确认规则的新事实时，记录证据并返回决策地图，不静默降低需求。
