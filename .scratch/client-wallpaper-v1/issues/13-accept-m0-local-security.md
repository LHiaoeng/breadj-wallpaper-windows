# 13: M0 本地完整验收

**What to build:** 复用已完成安全功能的有效证据，补齐本地完整应用、管理端和 Windows 的安全链缺项，明确是否满足 M0 交付关口。

Blocked by: 12

前置任务：登录恢复、安全操作与每设备滚动续期。

Status: resolved

按首版执行规格 v2.0 和已确认决策实施。三个项目使用已有 codex/client-wallpaper-v1，不新增 Git 分支；优先复用本地与对应版本上游能力，不扩大功能。

- [x] 先建立认证、权限、账号管理、Windows 登录恢复及滚动期限的 PRD 清单，逐项对应证据、版本、环境、步骤、执行人及通过/失败/未测试，不因候选已有测试或构建成功默认通过。清单见下方“本轮验收记录”。
- [x] 同一验收版本的已有有效证据直接引用，仅补缺失、失败、失效或受后续变更影响的项目；不重复整套验收。证据须可追溯且与当前相关代码、配置、测试数据及环境适配，版本不符或范围不足明确列缺项。
- [x] 本地运行完整 Java 应用和管理前端，以一台 Windows 实机经真实 HTTP 联调，使用可清理测试数据。核对 API、网关、公共客户端注册、随机回调、候选开关、数据库/缓存以及一名专用权限管理员和两个普通测试账号；缺失条件如实记录。
- [x] 必测覆盖授权码/PKCE/state/回调重放、身份重新确认、管理员手动设密及安全操作后重新授权、游客/CUSTOMER/SYSTEM 隔离、开通/重置/冻结/解冻及审计、DPAPI/重启/退出/换号，管理员登录兼容。按 v2.0 最新决策，普通账号不强制首次改密，开通/重置不写业务审计；冻结/解冻审计仍覆盖。
- [x] 按 v2.2 增量复验每次独立强初始密码及弱密码拒绝、Windows 主动改密与旧授权失效。管理端开通和重置均通过密码一次展示、关闭清除实测，管理重置及 Windows 主动改密均通过旧授权失效验证。
- [x] 用真实持久化授权及可控时钟复用或补验每设备六个日历月滚动、不活跃截止、后台与离线不延期、历史摘要重放及安全操作并发。2026-12-11 复跑 JDBC 回归并补齐一台 Windows 实机的客户端断连、恢复后空闲及后台刷新不延期证据。
- [x] M0 安全必测通过，允许按验证配置推进 M1 本地交付及验收。首版发布和正式环境核验继续由 #16 管理。

## Comments

- 2026-10-31：票 12 已作为实现任务完成，M0 验收仍由本票负责。复用其现有成功证据；截止后受保护资源访问、摘要清理后重放、撤销后旧凭据失效继续列为未测试。本会话跳过的扩展手测不新增通过结论；已有等价范围证据按清单逐项核对，不能据此宣布 M0 通过。
- 2026-11-04 当前版本增量：后端 `9c5e48e` 晚于下方 10 月 31 日验收记录，修复 `PUT /client/v1/me/password`；后端 `3037fd6` 分支上 `CustomerProvisioningHttpTest` 6 项及 `PublicClientRenewalJdbcTest` 29 项通过，但尚无该修复后的 Windows 主动改密实机复验。管理前端 `8149571` 仍预填共享 `123456`，不符合 ADR 0004；#19 完成独立强初始密码及服务端强度验证后，本票须补当前版本的开通/重置、旧授权失效和首次直接访问证据。断网及恢复联网不延期仍未实测，M0 继续未通过。

## Answer

2026-12-11，M0 本地安全关口通过，#13 关闭。当前版本补齐了管理端开通与重置的一次性密码展示、关窗清除、Windows 主动改密后旧授权失效，以及断连、恢复联网和后台刷新不延期的证据。首版总验收和正式环境核验仍待 #16 完成。

## 增量验收记录（2026-12-11）

- 执行环境为一台 Windows 实机和本地服务。测试使用现有 Debug/x64 WinUI 产物，文件时间为北京时间 00:56:56，本轮未重新构建。Java `3950775` 用完整 Spring HTTP 测试应用和随机 MySQL schema；管理前端工作仓库为 `c33edbf`，从本地 Vite 读取并执行实际的强密码生成和加密模块。管理员身份与普通用户均为测试夹具；设备授权经真实 OAuth/PKCE 换码签发，再用 Windows DPAPI 导入测试客户端。
- Windows 通过独立 loopback 代理访问验收服务。断连阶段仅切断该客户端到测试 API 的连接。数据库通过独立通道读取同一设备授权的截止时间，以下时间均为 UTC。

| 场景 | 证据 | 结果 |
| --- | --- | --- |
| 管理重置与旧授权失效 | 前端模块生成两个不同的有效强密码，用其加密模块将重置密码提交到管理 API。真实 HTTP 返回 200，数据库中该账号的设备授权从 1 条变为 0 条。复用原令牌访问账号返回 401，刷新返回 400。Windows 再进入收藏时，受保护请求返回 401，刷新返回 400，界面回到访客态，测试凭据文件消失。 | 通过 |
| Windows 断连与恢复 | 拦截 WinUI 主动刷新触发的目录请求和活动确认，均无法到达测试 API。断连期间和恢复连接后空闲 6 秒，截止时间均为 `2027-06-10T17:22:50Z`，恢复期间未发出补偿活动确认。 | 通过 |
| Windows 后台刷新与主动操作对照 | 等过收藏状态刷新间隔后重新激活窗口，后台收藏状态请求返回 200，未发出活动确认，截止时间仍为 `2027-06-10T17:22:50Z`。随后点击刷新，活动确认返回 200，截止时间更新为 `2027-06-10T17:25:16Z`。 | 通过 |
| 后端定向回归 | `CustomerProvisioningHttpTest` 7/7，`PublicClientRenewalJdbcTest` 29/29。覆盖主动改密后旧访问和刷新凭据失效，以及弱密码开通、重置和改密请求拒绝。 | 通过 |

- 此轮管理端证据覆盖 Vite 业务模块及真实重置 HTTP。后续界面补测见下节。
- 测试 WinUI、loopback 代理和 Java 夹具已退出。临时 DPAPI 凭据及其验收副本已清理。保留脱敏请求状态、截止时间与访客态截图。

### 同日补测：管理端弹窗与 Windows 主动改密

- 管理端使用当前 Vite 构建挂载实际普通用户页面，接入隔离的完整 Spring HTTP 服务和随机 MySQL schema。点击「开通账号」后，成功弹窗中初始密码明文只出现一次。点击关闭后，检查页面 DOM 已找不到这段密码，账号仍在列表。开通场景通过。
- Windows 使用实际 Debug/x64 WinUI 界面及独立普通测试账号。在账号浮层打开「修改密码」，填写并确认新密码，点击「更新密码」。界面提示「密码已修改，请在浏览器中重新登录」，数据库中的原设备授权由 1 条变为 0 条，本机测试 DPAPI 凭据消失。用改密前的访问令牌请求账号返回 401，用旧刷新令牌换发返回 400。Windows 主动改密场景通过。
- 用户在管理端提交隔离测试账号的密码重置，保留「密码已重置」结果弹窗。核验弹窗账号与测试行一致，新密码与开通时不同，明文在结果窗口中只出现一次。点击关闭后，结果窗口消失，整页 DOM 无该密码，原账号仍在列表。此项通过，管理重置的旧授权失效已由前一轮真实 HTTP 验证通过。
- 本次只使用隔离测试账号，测试 Windows 设置及壁纸布局已恢复并通过哈希校验。验收记录未保存测试密码或令牌。

## 本轮验收记录（2026-10-31）

### 版本与基点

- 分支：三个仓库均为 `codex/client-wallpaper-v1`，未新建分支。
- 本票开始时 code-review 基点：Windows `fedf3e96b01a9c32eec651eccfb53abe2bf07522`；Java 后端 `98af891dfd700f23dcac736a9e7398b4b0b8e5b1`；管理前端 `84fbb3e0147e68a6055d74e769fd425b2eae8670`。
- 本轮验收版本：Windows `c8291807969f629eb9855feb5acbc8a277009634`；Java 后端 `d49265b9214b9610d53245246d1d001dfb2e85a8`；管理前端 `81495716d3a1833694abe9a4636027df5a381aac`。
- 本票提交：Java 后端续期边界断言 `6d21098a97e552ad577e6d810d1a413aac6ed004`；Windows 验收记录 `5e27133c6957bc82581c73f088b0a04b3c308c13`。管理前端没有本票代码改动或提交。
- 基点后的当前版本改动按本票范围复核；Windows 认证实现没有变化，后端账号设密、审计约束和菜单修复按关联票复用并重跑受影响 HTTP/持久层测试。工作树里后端 `application-dev.yml` 与 `admin/logs/` 是既有本地内容，未纳入本票提交。

### PRD 安全验收清单

| 范围 | 证据、版本与步骤 | 执行人/环境 | 结果 |
| --- | --- | --- | --- |
| 授权码、PKCE、state、动态 loopback、回调绑定/重放；身份重新确认、取消/超时、管理员登录兼容 | 当前完整应用 `CustomerProvisioningHttpTest` 6 项包含身份重新确认、错误/缺失回调与 PKCE、state 绑定、确认重放及并发一次性消费；issue 11 记录 Windows 用户手工验证登录、换号、冻结限制、取消、约三分钟超时、重启恢复和退出持久性 | 用户在一台 Windows 实机手工验证；本轮后端测试使用本机 Java/Maven、随机隔离 MySQL schema | 通过；另由 `ClientAuthenticationCompatibilityTest` 覆盖管理员认证兼容 |
| 游客、CUSTOMER、SYSTEM、专用管理权限及管理员认证兼容 | `ClientAccountBoundaryTest` 4 项、`ClientAuthenticationCompatibilityTest` 11 项通过；`CustomerProvisioningHttpTest` 当前代码 6 项通过，验证合成专用管理员及两个 CUSTOMER 的 HTTP 权限、固定类型、账号操作和审计 | 本轮主 agent；完整 Spring 应用随机端口 `server.port=0`，复制本机 MySQL 结构至随机 `client_m0_test_<UUID>` schema，仅用合成账号 | 通过；无真实账号行改写 |
| 开通、重置、冻结、解冻、密码/令牌日志和审计 | 当前 `CustomerProvisioningHttpTest` 6/6；验证不能越权、手填密码哈希与响应脱敏、开通/重置无业务审计、冻结/解冻审计及凭据撤销；issue 10 用户对当前管理 UI 的创建/重置/列表隔离/关闭清除/单按钮复制手工确认 | 本轮主 agent + issue 10 用户手工验收；随机隔离 schema 与本地 `localhost:5173/system/user` 管理前端 | 通过；按 v2.0 取消首次强制改密和开通/重置业务审计 |
| 每设备六个日历月滚动、月底/闰日、截止前/等于/后与服务重建 | issue 12 原有 JDBC 证据 27 项；本轮 `PublicClientRenewalJdbcTest` 增补截止后受保护资源 401 断言后共 28 项全部通过 | 本轮主 agent；真实 JDBC 持久层克隆 schema + 可控时钟 | 通过；每设备期限与持久化授权关联 |
| 摘要清理后重放、并发活动/撤销、撤销后旧访问/刷新凭据与活动 | 本轮 JDBC 补测：摘要清理后旧 refresh 重放为 400，另一新授权保持可用；并发撤销后旧 account/activity 为 401、旧 refresh 为 400 | 本轮主 agent；持久化 JDBC + 真实 Servlet HTTP/MVC 边界 + 并发请求 | 通过；每条测试均使用随机 schema，夹具完成清理 |
| 后台/离线不延期 | issue 12 用户在 Windows 验证前台/后台行为；本轮逐个检查 `ConfirmActiveUseAsync` 调用点，仅来自用户主动的目录/账号操作，未发现后台定时续期或离线持久化队列；后端不活跃截止测试通过 | 本轮主 agent 源码检查；Windows 用户实测未关闭网络做断网演练 | 未测试：断网期间及恢复联网后的 Windows 实机行为未单独演练，因此不将静态调用链检查写成实机通过 |
| DPAPI、重启、退出、换号及私有状态清理 | issue 11/12 用户对同一 Windows 用户的重启恢复、退出后重启仍为游客、换号、取消和超时清理手工确认 | 用户在一台 Windows 实机、Visual Studio Debug/x64 运行 | 通过；不把两条授权当成两台设备 |

### 本地环境与执行证据

- 完整 Java 开发应用由用户已有 IntelliJ 进程运行于 `127.0.0.1:9527`（PID 38856，2026-10-31 12:14 启动；本票工具没有停止或替换此进程）。使用端口检查、真实 HTTP 请求确认服务响应；OAuth authorize 请求重定向至普通用户登录入口，`breadj_windows` 已注册，开发候选开关为启用。另一次重复启动因 9527 已占用退出，按用户进程存续及真实接口可用处理。
- 管理前端 `http://localhost:5173` 正在运行，`/api/*` 经 Vite 代理到 `127.0.0.1:9527`。管理页面 GET 返回 200；未认证普通用户管理 API 返回 401；游客公开壁纸 API 经代理返回 200（20 条，`total=11675`）。验证码端点返回 200。MySQL `127.0.0.1:3307` 与 Redis `127.0.0.1:6379` 正在监听。
- 真实本地 `breadj` 业务账号及壁纸数据只读联调；测试写操作均写随机 schema。HTTP 管理测试创建并删除 1 个随机 schema；续期 JDBC 回归创建并删除 28 个随机 schema；未改写本机真实账号或其授权。
- 实际命令：`mvn.cmd -q -pl admin '-Dtest=CustomerProvisioningHttpTest' '-Dclient.m0.databaseConfig=src/main/resources/application-dev.yml' test`（6 项通过）；`mvn.cmd -q -pl admin '-Dtest=PublicClientRenewalJdbcTest' '-Dclient.m0.databaseConfig=src/main/resources/application-dev.yml' test`（28 项通过）；`mvn.cmd -q -pl admin -DskipTests package`（通过）；`pnpm.cmd run build`（通过，含类型检查）；`dotnet build src/Lively/Lively.UI.WinUI/Lively.UI.WinUI.csproj -c Debug -p:Platform=x64 --no-restore`（复用 issue 12 当前 Windows 代码构建，0 错误）；`mvn.cmd -q -pl admin test`（全套 246 项：2 失败、3 错误、42 跳过）。
- 全套 Maven 测试的 2 个失败是未改动 League `LolServiceImplTest` 断言；3 个错误是 `OAuth2RegisteredClientTest` 测试上下文缺少 `sqlSessionFactory`，没有进入安全断言。M0 的账号边界、管理员兼容、当前 6 项管理 HTTP 和 28 项续期 JDBC 定向测试均通过。报告该失败，不扩展修复无关模块。
- 前端构建有既存大 chunk 警告。Windows 构建复用同代码现有结果；本票未改 Windows 认证代码。`git diff --check` 与后端 `spring-javaformat:apply` 通过。
- 按上述三仓库起始基点完成本票范围 code review：安全/并发审查未发现可操作缺陷；Spec/Standards 审查认为记录与规格相符，仅要求补列本票提交号，已在本记录补全。
- M0 唯一未完成的安全实测为 Windows 实机断网及恢复联网后不延期。没有因定向候选测试/构建成功关闭此项；本轮不部署正式环境、不宣布 M0 通过或完整首版通过。
