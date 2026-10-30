# 10: 管理员开通普通用户账号

**What to build:** 有专用权限的管理员在独立普通用户管理页开通 CUSTOMER，并一次取得可受控交付的独立临时密码；普通账号不获得后台权限。

Blocked by: None (can start immediately)

Status: resolved

按首版执行规格 v2.0 和已确认决策实施。三个项目使用已有 codex/client-wallpaper-v1，不新增 Git 分支；优先复用本地与对应版本上游能力，不扩大功能。

- [x] 新增独立普通用户管理页，复用现有列表、分页与弹窗；既有 SYSTEM 管理流程保持可用，不新增独立账号表或迁移其他身份。
- [x] 专用接口固定创建 sys_user 的 CUSTOMER，使用既有 userId、密码哈希和可持久化的首次改密状态；拒绝角色、特权和归属注入，排除管理员保留身份并核对用户名唯一约束。
- [x] 每个账号独立随机临时密码仅向执行管理员显示一次，不保存可再次查询的明文；关闭结果后不提供明文找回。
- [x] 界面支持管理员核实接收人后当面或经已核验的一对一渠道交付；无可信渠道时暂缓，不新增自动邮件或短信。
- [x] 页面可见性与服务端权限分别控制，仅有专用权限的 SYSTEM 可开通；游客、CUSTOMER 和无权限管理员通过直接 HTTP 均不能越权。
- [x] 审计开通结果及交付操作，记录管理员、目标账号、时间、结果和交付对象，不记录密码或令牌。
- [x] 完整应用真实 HTTP 与隔离持久层验证创建结果、权限和敏感字段保护；独立管理页已实现开通与一次展示流程。记录版本及验证结果，本票不要求 Windows 登录已实现。

## Answer

已完成三端普通用户开通链路。管理端新增独立 CUSTOMER 页面及中英文文案，开通后只在结果弹窗展示新生成的临时密码；管理员记录已核实的接收对象后才能提交交付审计，关闭弹窗会清除密码。后端固定创建 CUSTOMER、拒绝身份/角色字段注入、保留管理员身份并持久化首次改密状态；SYSTEM 与 `system:customer:manage` 权限由服务端共同校验。开通响应和 CUSTOMER 写请求体不写入访问日志，操作审计仅记录已验证参数且不记录返回值。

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

## Comments

- 2026-10-31：用户在已执行菜单脚本的本地管理端发现“普通用户管理”误挂在“系统用户”下，打开后仍显示系统用户页。根因是原脚本按 `system:user:read` 的 `parent_id` 取父节点，而该权限是“系统用户”菜单下的按钮。后端提交 `71dbd25578ee9b8c298079fb04c09b5eabb78204` 改为按 `system/user/SysUserPage` 菜单取同级父节点，并支持重新执行脚本修复既有记录。本地 `breadj` 库只更新 `sys_menu.id=990501` 的 `parent_id`（`100100 → 100000`）；只读复查确认与系统用户菜单同级、路径为 `/system/customer`、`ROLE_ADMIN` 授权仍为 1 条。尚未在用户浏览器中确认刷新后的页面。
- 2026-10-31：核对两个列表的数据范围：普通用户接口已固定 `CUSTOMER`，原系统用户页面请求未传类型。前端提交 `9593828a9afedd735aa01d35b688fdcb0f1ef213` 将系统用户列表查询固定为 `type=1`（SYSTEM），与普通用户页 `type=2` 分开显示。`pnpm run build` 通过；定向 ESLint 为 0 错误，现存 CRLF 风格产生 297 条格式警告，未为一行改动重排整个文件。未进行浏览器登录态验证。
