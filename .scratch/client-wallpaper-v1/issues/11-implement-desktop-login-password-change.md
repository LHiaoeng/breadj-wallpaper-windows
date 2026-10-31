# 11: Windows 普通用户登录

**What to build:** 管理员开通的普通用户在 Windows 发起系统浏览器登录，通过动态 loopback 回调完成 PKCE 授权并取得正常账号状态。

Blocked by: 10

前置任务：管理员开通普通用户账号。

Status: resolved

按首版执行规格 v2.0 和已确认决策实施。三个项目使用已有 codex/client-wallpaper-v1，不新增 Git 分支；优先复用本地与对应版本上游能力，不扩大功能。

- [x] 使用既有 Ballcat/SAS 扩展、独立普通用户浏览器入口、公共客户端授权码与 PKCE S256；桌面不内置共享 client secret，管理员登录链保持兼容。
- [x] Windows 先监听 127.0.0.1 的系统分配可用端口再打开浏览器；授权请求与换码使用同一动态回调 URI，验证 state、PKCE 和一次性授权码，取消/超时/失败清理临时状态。
- [x] 每次新的桌面授权主动重新确认 CUSTOMER 身份，绑定该次授权事务；浏览器残留 Cookie 或管理员令牌不能代替确认。发码前重读当前账号状态与安全版本。
- [x] 按上游修订由管理员手动设置账号密码，不强制首次改密；客户账号只能通过桌面专用授权流程登录，不获得管理员身份。
- [x] 取消、超时、退出或授权失败会清理客户端临时状态；重复授权重新确认身份，旧授权不能复活。
- [x] 账号状态正确显示，登录失败不妨碍游客浏览或当前桌面；访问 Token 不进入媒体/CDN 请求、URL 或日志。
- [x] 用真实 HTTP、持久层和 Windows 完成普通用户登录闭环；覆盖动态端口、URI/主机/路径不匹配、错误/缺失 PKCE、错 state、授权码重放、管理员登录兼容、取消及超时清理。该票完成不代表 M0 通过。

## 执行记录（2026-10-30）

- 前置票 10 已完成；三个项目均沿用 `codex/client-wallpaper-v1`。
- Code-review 基点：Windows `ed521d1d126a4a407d9a02fa6dcbee5cd832ef86`；后端 `bd9b1d2e1b97ff739a26d8495bcc6ae4f79882cd`；管理前端 `94eeff75182839f0ed1608eb01d03ace93ce1e32`。
- Windows 提交：`8f8d01606563304406d078f86590833c01df41bf`；后端提交：`2ac94f6356bcf169cccac0740df1812b8fa1ff12`；管理前端提交：`b91cc66439f91081d45b225b80c9ce32e901c56d`。
- 本轮补充提交：管理前端 `186dd40bd699a5a96e8f7cc3ad3332cb71c2adc8`；Windows 回调提示 `17f07d693f238428f60ee7f8284f088f1ca2b5e1`。
- 后端隔离数据库 HTTP/兼容回归通过：`mvn.cmd -q -pl admin '-Dtest=CustomerProvisioningHttpTest,PublicClientRenewalJdbcTest,ClientAccountBoundaryTest,ClientAuthenticationCompatibilityTest' '-Dclient.m0.databaseConfig=src/main/resources/application-dev.yml' test`（42 个测试，0 失败）；`mvn.cmd -q -pl admin '-DskipTests' package` 通过。覆盖客户真实 HTTP 登录、PKCE、动态回调端口、临时权限、改密撤销和重授权，并发一次性消费、管理员认证兼容及敏感日志检查。
- 管理前端 `pnpm.cmd run build` 通过（包含类型检查；有现存大 chunk 警告）。登录页表单缺少 `model` 的检查先红后绿，修复已补入登录页。Windows `Lively.UI.WinUI` 项目使用独立临时输出目录构建通过；运行中的 Visual Studio/Lively 进程锁定全解决方案输出，后续全量重建未能复制文件。更早的 Debug/x64 全解决方案构建曾通过。
- 安全与标准复审完成；发现的问题已修复。后端 session 消费锁为 JVM 内锁；若后端扩展为多实例，需换成共享的原子消费。
- 用户在 issue 12 聊天中确认：隔离测试账号已通过 Windows 发起的系统浏览器登录并完成首次改密；随后 Lively 账号页显示账号已登录，确认新密码重新授权完成。没有记录账号密码。
- 尚未单独演练系统浏览器取消/超时后的 Windows 客户端清理行为；该项保留为待验收项，故票仍为 `claimed`。本轮不部署正式环境，也不据此宣布 M0 通过。

## Comments

- 2026-10-31：上游票 10 改为管理员手填密码并取消首次强制改密，旧版验收描述中的首次改密步骤仅保留为历史记录。本地数据库注册桌面公共客户端后，前端修复浏览器授权导航被 HTML 插件改写的问题（管理前端 `96d2668`）。用户在 Windows 实机确认正常登录、换账号登录及冻结账号后的登录限制均通过。浏览器取消与超时后的客户端清理仍待单独实测；本票保持 `claimed`，不据此宣布 M0 通过。

- 2026-10-31：用户确认 Windows 手工验收通过：浏览器未提交密码时取消后账号仍为游客且可重新登录；等待约三分钟超时后仍为游客且新一轮登录成功；同一 Windows 用户重启后登录状态保留，退出后重启仍为游客。结合此前真实本地账号 HTTP 授权、后端 PKCE/回调/管理员兼容检查，本票验收完成并设为 `resolved`。不据此宣布 M0 通过。

## Answer

普通用户在 Windows 通过系统浏览器、PKCE 和动态 loopback 完成登录；登录、换号、冻结限制、取消、超时、重启恢复和退出持久性均已由用户在本地实机验收通过。后端真实 HTTP 验证及历史隔离持久层检查记录见执行记录与关联票 12。本票已完成；M0 仍需按关口单独验收。
