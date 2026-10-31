# 11: Windows 登录与首次改密

**What to build:** 管理员开通的普通用户在 Windows 发起独立浏览器登录，通过安全回调进入首次改密，并以新密码重新授权取得正常账号状态。

Blocked by: 10

前置任务：管理员开通普通用户账号。

Status: claimed

按首版执行规格 v2.0 和已确认决策实施。三个项目使用已有 codex/client-wallpaper-v1，不新增 Git 分支；优先复用本地与对应版本上游能力，不扩大功能。

- [x] 使用既有 Ballcat/SAS 扩展、独立普通用户浏览器入口、公共客户端授权码与 PKCE S256；桌面不内置共享 client secret，管理员登录链保持兼容。
- [x] Windows 先监听 127.0.0.1 的系统分配可用端口再打开浏览器；授权请求与换码使用同一动态回调 URI，验证 state、PKCE 和一次性授权码，取消/超时/失败清理临时状态。
- [x] 每次新的桌面授权主动重新确认 CUSTOMER 身份，绑定该次授权事务；浏览器残留 Cookie 或管理员令牌不能代替确认。发码前重读当前账号状态、安全版本及强制改密状态。
- [x] 首次改密在 Windows 完成；改密前服务端仅允许必要账号状态、改密与退出，通过直接 HTTP 也不能操作私有业务。
- [x] 改密成功撤销临时授权、清除临时凭据并以新密码发起新授权；旧密码、临时凭据、旧浏览器主体及旧授权码不能取得正常授权，取消或失败不复活旧授权。
- [x] 账号状态正确显示，登录失败不妨碍游客浏览或当前桌面；访问 Token 不进入媒体/CDN 请求、URL 或日志。
- [ ] 用完整应用真实 HTTP、隔离持久层及 Windows 演示开通到改密再授权的闭环；覆盖两个随机端口、URI/主机/路径不匹配、错误/缺失 PKCE、错 state、重放、取消及管理员登录兼容。本票不以旧固定期限候选宣称 M0 通过。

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
