# 10: 管理员开通普通用户账号

**What to build:** 有专用权限的管理员在独立普通用户管理页开通 CUSTOMER，手动设置密码；成功后一次展示账号和密码并由一个按钮一并复制，不记录开通、重置或交付业务审计；普通账号不获得后台权限。

Blocked by: None (can start immediately)

Status: resolved

按首版执行规格 v2.0 和已确认决策实施。三个项目使用已有 codex/client-wallpaper-v1，不新增 Git 分支；优先复用本地与对应版本上游能力，不扩大功能。

- [x] 新增独立普通用户管理页，复用现有列表、分页与弹窗；既有 SYSTEM 管理流程保持可用，不新增独立账号表或迁移其他身份。
- [x] 专用接口固定创建 sys_user 的 CUSTOMER，使用既有 userId 和密码哈希，不增加 sys_user 字段；拒绝角色、特权和归属注入，排除管理员保留身份并核对用户名唯一约束。
- [x] 管理员手填开通及重置密码，管理前端默认填入 `123456` 且可修改；后端不回传明文，前端成功后一次展示用户名和密码、由一个按钮一并复制并在关闭结果后清除。
- [x] 不要求填写接收人、不记录开通/重置/交付业务审计，也不保留交付接口。
- [x] 页面可见性与服务端权限分别控制，仅有专用权限的 SYSTEM 可开通；游客、CUSTOMER 和无权限管理员通过直接 HTTP 均不能越权。
- [x] 保留冻结/解冻操作审计；新增、重置和通用访问日志不得记录密码、令牌或请求/响应凭据。
- [x] 完整应用真实 HTTP 与隔离持久层验证创建结果、权限、敏感字段保护和桌面登录；桌面授权修订号保存在独立表，不在用户表增加字段。
- [x] 用户反馈开通、重置、列表隔离、关闭后清除及无创建/重置业务审计等其余测试通过。
- [x] 用户确认单个复制按钮会同时复制用户名和密码。

## Answer

以下原始交付记录描述用户变更要求前的临时密码方案；当前实现与待验收范围以其后的最新修订为准。

早期实现曾使用随机临时密码、首次改密状态及交付审计；这些行为已由后续手填密码和审计减项修订替代。历史实现固定创建 CUSTOMER、拒绝身份/角色字段注入并由服务端校验 SYSTEM 与 `system:customer:manage` 权限。

### 基点与提交

- Windows 客户端起始提交：`9e5050d23917f115062fd9a73855ee79f711f7d0`。
- Java 后端起始提交：`beca4f732ee700c28f2863f0818b0fd83cc23b50`。
- 管理前端起始提交：`f47e9411c5bc55f275eb46607ed4891b669fa69c`。
- 后端实现提交：`bd9b1d2e1b97ff739a26d8495bcc6ae4f79882cd`。
- 前端实现提交：`94eeff75182839f0ed1608eb01d03ace93ce1e32`。

### 验证

- TDD：新增交付接口畸形 JSON 敏感字段断言后先复现失败；禁录 CUSTOMER 写请求 body 后转绿。
- `mvn.cmd -q -pl admin spring-javaformat:apply '-Dspring-javaformat.includes=**/customer/**,**/CustomerProvisioningHttpTest.java'`：通过。
- `mvn.cmd -q -pl admin '-Dtest=CustomerProvisioningHttpTest' '-Dclient.m0.databaseConfig=src/main/resources/application-dev.yml' '-Dspring-javaformat.includes=**/customer/**,**/CustomerProvisioningHttpTest.java' test`：通过，1 项，0 失败/错误。完整应用在随机端口接收真实 HTTP；测试只复制本地 MySQL 表结构到随机 `client_m0_test_<uuid>` schema，并只写入合成管理员和合成 CUSTOMER，验证权限、账号归属、哈希/首次改密、唯一性及访问/操作审计脱敏。
- `mvn.cmd -q -pl admin -am -DskipTests package`：通过。
- `pnpm exec eslint src/views/system/customer/CustomerUserPage.vue`：通过，无警告。
- `pnpm run build`：通过，包含 `vue-tsc --noEmit` 与 Vite 生产构建；构建提示已有大于 500 kB 的 bundle。
- `mvn.cmd -q -pl admin test`：全量 234 项中 2 项失败、3 项错误、30 项跳过。2 项为未改动的 `LolServiceImplTest` 字典同步断言；3 项为未改动的 `OAuth2RegisteredClientTest` 上下文缺少 `SqlSessionFactory`。本票定向 HTTP 测试和打包均通过。
- Standards、Spec 与账号安全复审通过。复审指出的路径文案、日期格式、权限声明、提交标题和访问日志 body 泄露问题均已修复。

### 未验证项

- 未把菜单权限 SQL 应用到共享开发库；因此没有在管理前端浏览器中执行开通操作或展示临时密码。避免对真实账号/共享账号数据写入。前端已完成类型检查、lint 和生产构建；后端完整 HTTP 流程已用隔离持久层验证。
- 集成测试使用测试专用 `OpaqueTokenIntrospector` 验证实际服务端权限表达式和 SYSTEM/CUSTOMER 边界；未验证正式 OAuth Token 的权限装载映射。测试 Redis 配置指向本机 DB 15，未单独证明 Redis 数据隔离。
- 未部署正式环境；Windows 登录及首次改密客户端链路不属于本票范围。

### 手填密码修订实现与验证（2026-10-31；审计要求由下方后续修订替代）

- 以本轮开始提交为 code-review 基点：Windows `d2a5aa8d`、Java 后端 `71dbd25`、管理前端 `9593828`。提交：后端 `c8a4da4704b139c6a872b5029e223277ea5860bf`、管理前端 `aaf00e72462757b851d79c3e001f48da1ee79854`；Windows 本票仅更新此记录。
- 后端新增和重置都接收经现有 AES 约定传输的管理员输入密码，校验后哈希存储；响应不返回密码。开通及重置操作审计保留目标账号，Jackson 只写字段与访问日志策略屏蔽明文和密文。CUSTOMER 权限和独立列表保持服务端约束。
- 移除首次改密列及流程。桌面授权通过独立 `client_account_revision` 表和 `sys_user_client_revision` 触发器绑定账号安全修订号，覆盖密码、状态、类型、逻辑删除及大小写敏感的用户名更新。本机 `breadj` 开发库只创建 2 张独立表、1 个触发器；核验 `sys_user` 新增列为 0，未操作真实账号行。
- 完整应用隔离 HTTP：`mvn -pl admin test '-Dtest=CustomerProvisioningHttpTest,PublicClientRenewalJdbcTest' '-Dclient.m0.databaseConfig=src/main/resources/application-dev.yml' -q`，HTTP 6 项、JDBC 26 项通过。后续仅重复受影响检查：用户名大小写及冻结往返 2 项通过；新增/重置密文审计 1 项通过。测试只使用随机隔离 schema 和合成账号。
- `mvn -pl admin spring-javaformat:apply -q`、`mvn -pl admin -am -DskipTests package -q`、`pnpm exec eslint src/views/system/customer/CustomerUserPage.vue src/api/system/customer/index.ts src/api/system/customer/types.ts`、`pnpm run build` 均通过。Standards、Spec 和账号安全只读审查无剩余可操作缺陷。
- 用户于 2026-10-31 确认在本地管理前端通过手工验收：管理员开通 CUSTOMER、核对并记录交付、关闭结果后不再查看密码、确认 CUSTOMER 与 SYSTEM 列表分离、重置密码及冻结/解冻。该验收使用用户自己的本地环境。
- 未部署正式环境；Windows 源码未改，未重复构建其解决方案。此次用户验收后未重跑测试套件。此前全量 Maven 测试的无关失败见原始验证记录。

### 开通与重置审计减项（2026-10-31）

- 新增和重置账号不写业务操作审计，删除无业务作用的交付登记接口及接收人步骤；冻结/解冻审计继续保留。通用访问日志仅保留请求元数据，写操作请求体和敏感响应不记录。
- 管理端创建成功后在结果弹窗展示用户名和密码，可一键复制；关闭即清空，后端不回传明文。重置成功也沿用一次展示与复制弹窗。
- 当时等待用户手工验收；最新验收结论见下节。

### 最终手工验收（2026-10-31）

- 用户确认单按钮复制版本测试通过；此前反馈的开通、重置、列表隔离、关闭后清除及无创建/重置业务审计测试也通过。本票验收完成并关闭。

### 本地手工验收（2026-10-31，简化需求前）

- 用户确认上述管理前端手工验收全部通过。普通账号由管理员手动填写密码，前端默认值为 `123456` 且可修改；验收覆盖开通、交付审计、关闭结果弹窗后的密码清除、SYSTEM/CUSTOMER 列表分离、重置和冻结/解冻。
- 用户自行使用本地数据库完成验收；本轮未代用户新增测试账号或启动服务。根据用户验收结果关闭本票。

## Comments

- 2026-10-31：用户改为自行在本地环境验收，验收完成前本票保持 `claimed`。本轮已启动本地后端 `127.0.0.1:9527` 和管理前端 `localhost:5173`；未登录访问普通用户接口返回 401，页面可进入登录页。直接本机 HTTP 冒烟所建合成 SYSTEM 管理员登录返回 401，响应指出缺少滑块验证码 ID，因而未执行本地开通请求；合成管理员及角色已在清理步骤删除，未创建合成 CUSTOMER，也未操作真实账号。浏览器登录页可完成滑块验证码，待用户手动验证开通、交付、重置和冻结流程后再决定是否关闭。本地 `breadj_windows` OAuth 客户端尚未注册且当前开发进程未启用桌面认证，Windows 登录需另行配置后验收。

- 2026-10-31：用户将本票账号密码约束改为管理员手动填写，管理前端开通与重置默认 `123456` 且可修改；所有账号功能不在 `sys_user` 增加字段，桌面登录与授权一并适配。原 Answer 中随机临时密码、首次改密状态和相关验证仅代表此前版本，待本轮隔离 HTTP、安全复审和构建通过后更新验收结论。新方案使用独立授权修订表记录安全变更，不修改既有用户行结构。

- 2026-10-31：用户反馈本地管理前端手工验收通过，覆盖管理员开通 CUSTOMER、交付审计、关闭结果后清除密码、SYSTEM/CUSTOMER 列表隔离、重置和冻结/解冻。用户自行使用本地数据库验收；本轮未新增用户测试数据。任务状态更新为 `resolved`。

- 2026-10-31：用户要求减去开通交付审计，并确认重置密码操作审计也移除。移除接收人确认流程；成功后一次展示账号和密码，支持复制，关闭后清除。冻结/解冻操作审计继续保留。此次修改的 code-review 基点：Windows `ac218590428954f705451c9b271449780b447499`、Java 后端 `b1881ab5c50da1ca7688e398eba18eb9258fcd23`、管理前端 `96d266873443c1a2f9ace6b746438cf45efd98bb`。用户手测前保持 `claimed`。

- 2026-10-31：用户反馈除复制交互外的其他测试均通过，要求用一个按钮同时复制用户名和密码。本次前端调整以 `bbc4f11d1b803c419586efac53e11f0eeb4a11da` 为审查基点；此项手工确认前票据保持 `claimed`。

- 2026-10-31：用户确认单按钮复制账号和密码的最新版本测试通过，连同此前其他测试完成验收；任务状态更新为 `resolved`。

- 2026-10-31：用户在已执行菜单脚本的本地管理端发现“普通用户管理”误挂在“系统用户”下，打开后仍显示系统用户页。根因是原脚本按 `system:user:read` 的 `parent_id` 取父节点，而该权限是“系统用户”菜单下的按钮。后端提交 `71dbd25578ee9b8c298079fb04c09b5eabb78204` 改为按 `system/user/SysUserPage` 菜单取同级父节点，并支持重新执行脚本修复既有记录。本地 `breadj` 库只更新 `sys_menu.id=990501` 的 `parent_id`（`100100 → 100000`）；只读复查确认与系统用户菜单同级、路径为 `/system/customer`、`ROLE_ADMIN` 授权仍为 1 条。尚未在用户浏览器中确认刷新后的页面。
- 2026-10-31：核对两个列表的数据范围：普通用户接口已固定 `CUSTOMER`，原系统用户页面请求未传类型。前端提交 `9593828a9afedd735aa01d35b688fdcb0f1ef213` 将系统用户列表查询固定为 `type=1`（SYSTEM），与普通用户页 `type=2` 分开显示。`pnpm run build` 通过；定向 ESLint 为 0 错误，现存 CRLF 风格产生 297 条格式警告，未为一行改动重排整个文件。未进行浏览器登录态验证。
- 2026-11-04：`resolved` 仅表示当时的管理员手填密码、一次展示与审计减项已验收。后续 [ADR 0004](../../../docs/adr/0004-unique-initial-password-without-forced-change.md) 要求每次开通/重置生成独立强初始密码；管理前端当前仍预填 `123456`。此增量由 [#19](19-redesign-online-favorites-account-ui.md) 实施并由 #13/#16 复验，旧验收不能证明新规则已通过。
