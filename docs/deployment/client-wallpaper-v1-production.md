# Client Wallpaper v1 首版生产上线部署手册

**文档状态：受门槛约束的上线手册，当前 NO-GO。** 本手册记录当前已知生产拓扑、构建物和部署顺序，不表示获得生产发布批准，也不表示本手册已在生产环境执行。

截至 2026-12-11，#09、#13（含跨仓库独立强初始密码）、#14、#15、#17、#18、#19、#23 的本地实现或验收已关闭，#21/#22 已完成四端本地实现，且 `2.2.2.0` Release/x64 staging 门禁已通过；但 #16 发布门槛仍为 **NO-GO**：Release 实窗的旧 Gallery 目视回归与生产 HTTPS 实际请求、Inno 安装包编译与正式代码签名、干净 Windows 首次安装/覆盖升级、上线后生产关键链路人工核验，以及当前管理登录 HTTP 和 47 到 117 API 上游明文 HTTP 链路均未关闭（双屏实机未测试仍为唯一设备例外）。以上问题关闭前不得正式发布。

目前已知生产拓扑为：`admin.breadj.com` 指向 117 并由 HTTP Nginx 服务；`api.breadj.com` 指向 47，由 HTTPS Nginx 转发至 117 的 API 虚拟主机，再到本机 Tomcat；现有 `www`、`i`、`lj`、`baby`、`job` 和 OSS 域名保持原有用途。以下路由是生产目标配置，尚未在服务器更新。完整执行前仍需确认服务控制命令、配置注入、备份路径、回滚责任人和线上实际配置。

## 1. 覆盖范围与已确认的部署方式

首版同时包含 Java 后端、Vue 管理前端和 Windows 客户端。按同一批准版本记录三个仓库的完整 commit SHA，并一次发布整套功能。

| 部件 | 仓库产物 | 仓库中能确认的方式 | 发布前要确认 |
| --- | --- | --- | --- |
| Java 后端及开放 API | `admin/target/ROOT.war` | 部署到现有 Tomcat Servlet 容器，生产配置使用 `prod` profile；API 域名为 `api.breadj.com`。 | Tomcat 实际版本/端口、WAR 路径、启动停止方式、日志路径、生产外置配置、XXL-JOB 执行器数量。 |
| 管理前端 | Vite `dist/` 静态文件 | `pnpm build`；配置副本显示 117 Nginx 托管在 `C:/nginx-1.27.0/html/dist`，域名为 `admin.breadj.com`。管理前端使用同源 `VITE_API_URL=/api`。 | 确认运行目录和版本；为管理登录补齐 HTTPS；确认 SPA fallback、发布和回滚方式。 |
| Windows 客户端 | x64 Release 输出及 Inno Setup 安装包 | `src/installer/Script_x64.iss` 读取 `Release\*`，输出名为 `lively_installer`。ADR 0003 规定 Release 使用 `https://api.breadj.com/`。 | #17 实现和验证、既有分发/更新渠道、产品升级身份、签名流程和依赖文件。脚本版本常量为 `2.0.7.2`；当前 checkout 尚未发现脚本引用的 `Release/`、VC redist 和 .NET runtime 安装文件。 |

### 当前生产路由与变更约束

| 域名/服务 | 当前已知路由 | 上线要求 |
| --- | --- | --- |
| `admin.breadj.com` | DNS 指向 117；117 Nginx HTTP 80 提供管理前端，并代理管理 API 到本机 Tomcat。 | 当前 HTTP 登录明文传输；先解决 TLS，才可正式发布。 |
| `api.breadj.com` | DNS 指向 47；47 HTTPS 转发到 117 的 API Nginx 虚拟主机，再到 Tomcat 8080。公开 `/rest/...` 路由探测返回 JSON。 | 47 到 117 当前为公网 HTTP；须先改用受控私网/VPN 或证书校验 HTTPS。客户端业务接口及权限还需随 #17 验收。 |
| `www.breadj.com` | 47 的现有 HTTPS 静态站点；`/rest` 代理到 117。 | 保留现有站点；核对路径映射，避免影响既有接口。 |
| `job.breadj.com` | DNS 指向 117；Nginx 代理到本机 8888 的 XXL-JOB 管理服务。 | 本次不迁移、不改路由；确认现有认证和管理访问方式。 |
| `oss.breadj.com`、`communitydragon.breadj.com` | 按现有 CDN/OSS CNAME 使用。 | 保留，不在本次调整。 |

`api.breadj.com` 的 47 证书副本覆盖 `*.breadj.com`，记录的到期日为 2026-12-16；上线前必须核实运行中的证书和续期。所提供的 Nginx 文件是配置副本，不等同于线上生效配置。

### API 与登录页目标路由（尚未更新）

| 位置 | 路径 | 目标 |
| --- | --- | --- |
| 47 的 `api.breadj.com` HTTPS 虚拟主机 | 所有路径 | 原路径转发到 117 的 `api.breadj.com` 虚拟主机，保留 `Host` 与外部 HTTPS 转发信息。 |
| 117 的 `api.breadj.com` 虚拟主机 | 精确 `/client/login`、`/assets/`、`/index.html` | 从已批准的管理前端 `C:/nginx-1.27.0/html/dist` 提供登录页和静态资源；只有 `/client/login` 进入 SPA，不能用 `/client/` 前缀匹配，以免拦截 `/client/v1/...`。 |
| 117 的 `api.breadj.com` 虚拟主机 | `/api/` | 转发到本机 Tomcat `127.0.0.1:8080` 并去掉 `/api/` 前缀，供登录页确认请求及返回的授权地址使用。 |
| 117 的 `api.breadj.com` 虚拟主机 | `/oauth2/...`、`/client/v1/...`、`/rest/...` | 原路径转发到本机 Tomcat，不改 URI。 |
| 117 的 `api.breadj.com` 虚拟主机 | `/analytics/events` | Windows Release 采集入口，按原路径转发到 Tomcat。 |
| 面包集 Web 站点虚拟主机 | `/api/analytics/events` | Web 同源采集入口，去掉 `/api` 前缀后转发到后端 `/analytics/events`。 |

117 的 API 虚拟主机仅允许 47 实际出站地址访问；Tomcat 8080 不对公网开放。两台服务器先备份有效配置，按上表合并进各自完整 `nginx.conf`，以 `nginx -T` 核对实际生效内容，`nginx -t` 通过后重载并验证路由。不要把会话 Cookie 的 Domain 扩大到整个 `.breadj.com`；登录页与授权接口同在 `api.breadj.com`。47 到 117 当前为公网 HTTP，正式发布前须改为受控私网/VPN 或证书校验的 HTTPS。

采集限流使用 Tomcat 的 `request.getRemoteAddr()`。开放两个采集入口前，核对受信反向代理链和 Tomcat 的客户端地址解析，确认来自不同公网出口的请求使用不同限流桶，外部请求自行设置转发头也无法改变所用地址。代理及容器若启用了访问日志，针对采集路径排除 IP 和请求体的持久化。应用内 Ballcat 已跳过该路径的访问日志。

## 2. 上线前 Go/No-Go

以下各项必须全部完成后才进入发布操作：

- [ ] #13 M0 安全关口已通过；#14/#15 和 #16 的必测项均有当前版本的有效证据。双屏按 #16 记录为设备例外，其余必测不得以推测代替通过。
- [ ] 由发布负责人确认三个仓库的分支、完整 commit SHA、构建工具版本、制品 SHA-256 和目标客户端版本；构建使用干净工作树和已审阅提交。
- [ ] 填完本节之后的生产发布记录。主机、域名、上下文路径、静态文件根目录、服务控制命令、配置文件来源、备份位置、回滚责任人或健康检查任一未知时，停止部署。
- [ ] 两台服务器的有效 Nginx 配置已由执行人核对并备份；`nginx -T`、`nginx -t` 和真实请求验证结果已记录。公开侧 API 探测成功不等同于客户端业务代码或权限验收通过。
- [ ] `admin.breadj.com` 管理登录不再经过明文 HTTP；47 到 117 的 API 上游已改为受控私网/VPN 或证书校验的 HTTPS。当前公开链路的 HTTP 风险未解除前，不分发正式客户端。
- [ ] 47 上现有 wildcard 证书实际覆盖 `api.breadj.com`，已核对私钥、续期并提前处理 2026-12-16 到期日；裸域名 `breadj.com` 的证书名称问题已单独处理或确认不影响本次域名。
- [ ] `job.breadj.com`（XXL-JOB 管理入口）保持既有路由，不在本次发布中修改；确认其账号认证和管理来源限制。
- [ ] MySQL 备份已经完成，恢复演练或已批准的恢复证据可用；迁移状态已确认，不会重复执行已应用的脚本。
- [ ] 后端生产凭据风险确认（首版暂缓外置）：已核实 `LHiaoeng/light-shadow-wallpaper-admin` 为独立私有仓库（无上游 Git 关联）。项目负责人明确接受首版暂缓将 `application.yml` / `application-prod.yml` 中的数据库、Redis、OSS、R2 及外部 OAuth 凭据外置的风险；上线前须确保仓库严格保持私有、最终 `ROOT.war` 仅在受控本机与 117 之间传输且不外流，后续迭代再按 Tomcat 外置配置迁出并轮换密钥。
- [ ] 前端 `.env.production` 的 `VITE_*` 配置按公开浏览器配置审查。`VITE_PASSWORD_SECRET_KEY` 被前端代码读取并编进 JS，客户端可检查到它；不得把它或其他 `VITE_*` 值当作服务器端秘密。管理后台和 API 必须走 HTTPS；若该值承担安全密钥职责，应先修正认证设计。
- [ ] Release API 基址为 `https://api.breadj.com/`；桌面回调为 `http://127.0.0.1:<动态端口>/oauth/callback`，OAuth 注册记录使用 loopback 端口匹配模板；授权页、`/client/login` 和确认接口均在 `api.breadj.com` 同源；这些值已在实际生产配置和 117 Nginx 路由中核对。不得把带签名媒体 URL 或 token 写入日志/截图。
- [ ] 现有 XXL-Job 调度器已核验，确保发布期间同一任务不会因多实例同时运行而重复执行。
- [ ] Windows 安装包的 `AppId`、版本号、x64 依赖和代码签名策略与当前产品分发渠道一致；不要把 fork 误发到上游产品渠道。

**当前判定：NO-GO。** 上述门槛仅供将来人工更新，不因完成构建、生成制品或填写文档自动通过。

## 3. 发布记录（每次部署复制填写）

```text
发布编号/批准人/执行人/时间窗口：
Windows 仓库分支与完整 SHA：
Java 后端分支与完整 SHA：
管理前端分支与完整 SHA：
ROOT.war 文件名与 SHA-256：
管理前端制品与 SHA-256：
Windows 安装包版本、签名状态与 SHA-256：

生产 API 域名 / Servlet 容器 / ROOT.war 目标路径：api.breadj.com -> 47 HTTPS -> 117 API vhost -> Tomcat 8080（上游当前 HTTP，发布阻断）
管理后台域名 / 静态站点目录 / 部署方式：admin.breadj.com -> 117 Nginx HTTP:80；C:/nginx-1.27.0/html/dist（TLS 未配置，发布阻断）
图片/OSS 公网域名：oss.breadj.com（按现有 CNAME/CDN 配置）
Windows 客户端既有分发/更新渠道：
TLS、CORS、WSS、桌面登录回调：admin 当前 HTTP；api 公网 HTTPS、到 117 为 HTTP（阻断）；login-page-url 与登录页静态路由待应用；客户端回调为 127.0.0.1 动态端口
后端外置配置位置（只记路径或密钥项名称，不记值）：
数据库名称、备份文件位置、备份校验及恢复证据：
部署前/部署后服务控制命令：
日志位置、已批准的健康检查/API 检查：
当前制品备份位置与回滚负责人：
上线后测试账号责任人（不得记录密码）：
本地门槛证据与正式用户确认记录链接：
```

## 4. Java 后端

### 4.1 构建与制品

项目 README 要求 JDK 8、Maven 3.6+。在 Java 后端仓库的干净发布 checkout 执行完整测试和打包：

```sh
mvn -pl admin -am clean verify
```

确认 `admin/target/ROOT.war` 与批准的 commit 对应，并记录 SHA-256。运行时使用 `prod` profile；数据库、Redis、OSS 和外部 OAuth 凭据由现有受控配置注入，不得放在命令行、WAR 或日志中。应用文档默认端口为 8080，生产值以实际 Tomcat 配置为准。

### 4.2 Java 后端数据库文件

以下文件由 Java 后端版本管理，应在部署启用相应功能的 WAR 前，由 DBA 在目标生产数据库执行一次：

1. `light-shadow-wallpaper-admin/docs/sql/client-wallpaper-v1-account-m0.sql`：启用桌面账号登录前执行，提供刷新令牌历史和账号安全修订支持；不新增 `sys_user` 账号字段，也不初始化管理员或普通用户账号（非幂等，严禁重复执行）。
2. `light-shadow-wallpaper-admin/docs/sql/client-wallpaper-v1-prod-oauth-client.sql`：首次启用桌面登录时执行，向 `oauth2_registered_client` 注册生产公共客户端 `breadj_windows`。仅当该 `client_id` 不存在时运行；已有记录须先核对，脚本不会覆盖它。
3. `light-shadow-wallpaper-admin/docs/sql/client-wallpaper-v1-customer-registration-origin.sql`：启用普通账号开通或 Windows 自主注册前执行，创建 `customer_account_profile` 表以记录注册来源端、创建方式、注册 IP 与开通人，不修改上游 `sys_user` 表结构（幂等，`CREATE TABLE IF NOT EXISTS`）。
4. `light-shadow-wallpaper-admin/docs/sql/client-wallpaper-v1-favorites.sql`：启用桌面收藏 API 前执行（非幂等，严禁重复执行）。
5. `light-shadow-wallpaper-admin/docs/sql/client-wallpaper-v1-analytics.sql`：发布包含 #22 的 WAR 前执行并核对 `client_analytics_event` 已创建（幂等）。工作台统计接口会查询此表，首批客户端发布前也需要该表。
6. `light-shadow-wallpaper-admin/docs/sql/普通用户管理菜单权限.sql`：在 `sys_menu` 中于「系统用户」同级新增「普通用户管理」菜单并授予 `ROLE_ADMIN`（`system:customer:manage`），用于管理前端动态加载普通用户管理页（幂等；首次执行后管理员须重新登录以刷新权限）。

Java 后端的本次客户端 SQL 文件统一放在 `light-shadow-wallpaper-admin/docs/sql/`，并以 `client-wallpaper-v1-` 前缀区分需求。执行生产迁移前完成数据库备份；文件若已应用，不要重复执行。

生产 OAuth 记录由 `JdbcRegisteredClientRepository` 从 `oauth2_registered_client` 读取。注册约束为：认证方式 `none`，授权类型 `authorization_code` 和 `refresh_token`，scope `profile`，启用 PKCE，访问令牌格式 `REFERENCE` 且不超过 1 小时，刷新令牌不复用且固定有效期 30 天。Windows 客户端运行时使用 `http://127.0.0.1:<动态端口>/oauth/callback`；生产 SQL 中的 `http://127.0.0.1:43822/oauth/callback` 是 loopback 端口匹配模板，`43822` 不是用户电脑或服务器的固定监听端口。开发注册脚本 `client-wallpaper-v1-dev-oauth-client.sql` 和测试夹具 `client-wallpaper-v1-test-only-favorites-schema.sql` 均不得在生产执行。后台管理员登录使用现有账号表，本次 v1 迁移不另建管理员账号表。本节列出生产要运行的 SQL 文件，不展开 SQL 内容。

### 4.3 部署与后端检查

确认 Go/No-Go 门槛通过、数据库备份可恢复后，按以下步骤配置桌面 OAuth 并发布 WAR：

1. 备份当前 WAR 和对应外置配置。
2. 由 DBA 备份并核对生产数据库后，按 4.2 顺序运行尚未应用的 `client-wallpaper-v1-account-m0.sql`、`client-wallpaper-v1-prod-oauth-client.sql`（仅首次启用）、`client-wallpaper-v1-customer-registration-origin.sql`、`client-wallpaper-v1-favorites.sql`、`client-wallpaper-v1-analytics.sql` 与 `普通用户管理菜单权限.sql`（执行后管理员须重新登录加载 `system:customer:manage` 权限）。
3. Java 后端仓库 `admin/src/main/resources/application-prod.yml` 已写入 `client-id=breadj_windows`、`login-page-url=https://api.breadj.com/client/login` 与 `registration-enabled=true`；当前 `enabled=false`，保持桌面账号功能关闭。上述 Go/No-Go 门槛通过后，在本次批准的发布版本中将该 YAML 的 `breadj.client-account.enabled` 改为 `true`，构建 WAR 并核对 `prod` profile 实际加载。`login-page-url` 使用 API 同源地址，让授权页、登录页和确认/注册接口共享会话 Cookie；运营如需紧急关闭自主注册，可将 `breadj.client-account.registration-enabled` 外置覆盖为 `false`（IP 限流可通过 `breadj.client-account.registration.ip-*` 调整）。第 1 节 `/api/` 转发同时覆盖 `/api/client/v1/authorization/{options,register}` 与天爱滑块验证码 `/api/captcha/tianai/**`。
4. 按本手册第 1 节目标路由更新两台服务器的完整 Nginx 配置，确认前端 `dist/` 含 `/client/login` 路由且 `VITE_API_URL=/api`；先备份、检查并重载，再验证静态页、`/api/` 前缀和直通 API 路径。
5. 按现有 Tomcat 流程将批准的 `ROOT.war` 先放到暂存位置，核对 SHA-256 后替换并启动。启动日志必须确认桌面账号功能启用成功；缺少迁移表、触发器或有效 `breadj_windows` 记录时，后端会拒绝启动相关功能。
6. 确认数据库、Redis、OSS 和日志目录正常；避免并行启动重复的 XXL-JOB 执行器。
7. 检查公开目录 API 返回后端 JSON：

   ```sh
   curl --fail --silent --show-error \
     'https://api.breadj.com/rest/wallpaper/page?current=1&size=1' \
     -o /tmp/client-wallpaper-page.json
   ```

   此检查只验证公开 API 路由，不代表客户端登录、令牌权限或个人数据接口验收通过。
8. 使用 Release 客户端的专用测试账号完成一次授权：浏览器应先访问 `https://api.breadj.com/oauth2/authorize`，再打开 `https://api.breadj.com/client/login?transactionId=...`；确认成功后返回 `/api/oauth2/authorize`，最终回调到客户端监听的 `127.0.0.1` 动态端口。不得记录密码、授权码、Token 或完整回调 URL。

### 4.4 Java 后端回滚

通过现有 Tomcat 流程恢复上一份 WAR 和对应配置。应用回滚时保留新增数据库结构及数据；不要把删除数据库对象作为默认回滚。只有 DBA 批准并确认数据恢复点后，才执行经过审核的数据库恢复方案。

## 5. 管理前端

### 5.1 构建与制品

在管理前端仓库按 `package.json` 使用 pnpm 9.0.4，并记录兼容 `engines` 的 Node 版本。生产环境变量按以下规则设置：

- `VITE_API_URL=/api`：同源管理 API；117 Nginx 将此前缀转到本机后端。
- `VITE_API_TIME_OUT`：请求超时。
- `VITE_IMAGE_DOMAIN`：公开图片域名。
- `VITE_PASSWORD_SECRET_KEY`：会进入浏览器构建包，只能按公开配置处理，不能作为服务器密钥。

```sh
pnpm install --frozen-lockfile
pnpm build
```

构建需通过 `vue-tsc` 和 Vite。将 `dist/` 归档并记录 SHA-256 与前端 commit 的对应关系。不要用 `.github/workflows/deploy-preview.yml` 发布生产，该流程面向预览环境并带有 `--delete`。

### 5.2 部署与前端检查

1. 将批准的 `dist/` 发布到 117 已核实的管理站点静态目录，保留上一版本；不要覆盖 47 上 `www` 的独立静态目录。
2. 确认 `admin.breadj.com` 使用 HTTPS、SPA 刷新回退有效，同源 `/api` 正确代理，WebSocket/WSS 可用，OAuth 回调使用受信任的 HTTPS scheme。
3. 由授权管理员检查登录页、登录状态、权限菜单和一个只读页面。

### 5.3 管理前端回滚

将管理站点静态目录恢复为上一份完整 `dist/`。不要对生产目录执行未经确认的 `rsync --delete`。

## 6. Windows 客户端

### 6.1 构建与制品

在 Visual Studio Developer PowerShell 按仓库要求准备完整 WinUI、mpv 等运行时插件，再构建 Release/x64：

```powershell
msbuild src/Lively/Lively.sln /restore /p:RestorePackagesConfig=true /p:Configuration=Release /p:Platform=x64
```

按 `src/installer/Script_x64.iss` 的要求准备完整 `Release/`、VC++ x64 Redistributable 和 .NET Desktop Runtime 9.0.11 文件，再用现有 Inno Setup 编译器生成安装包。核实版本号、`AppId`、升级身份、签名和更新源；当前仓库没有完整生产分发流程，缺少分发目标时停止，不自行上传。

按 [ADR 0003](../adr/0003-windows-client-api-environments.md) 与 #17 验证：Release 固定使用 `https://api.breadj.com/` 并忽略 `LIGHT_SHADOW_WALLPAPER_API_BASE_URL`；Debug 默认本机，只允许 localhost/127.0.0.1 覆盖。新账号令牌按环境隔离，旧未标记令牌升级后不迁移。记录安装包 SHA-256。

### 6.2 分发与客户端检查

发布 #22 客户端前，用受控测试浏览分别核对 Web 同源采集路径和 Windows Release 的直通路径。先确认工作台接口正常返回 7 天两端数据，再核对两条上报路径都能入库、重复事件只计一次，以及采集路径的日志未保存 IP 或请求体。记录真实代理链限流验收结果。

本地门槛通过后，先通过既有内部渠道向指定验收用户提供已签名安装包。验证 Release API 目标、Debug 本地目标和令牌隔离，再用测试账号检查登录/退出、在线目录、图片和视频预览、下载、导入、重启后的本地库及单屏设置桌面。确认游客在退出账号后仍可浏览和使用公开壁纸。

正式分发须等候本地门槛和正式账号检查通过后的明确批准。

### 6.3 Windows 客户端回滚

暂停继续分发，按现有更新渠道提供上一份已签名安装包或受支持的修复版本。不得擅自改变安装产品身份，避免影响升级和卸载。

## 7. 三端联调与发布顺序

只有第 2 节全部 Go/No-Go 项通过后才能执行本节。先进入批准的维护窗口，记录三端 commit、工具版本、制品 SHA-256、当前版本、配置备份、数据库备份和各端回滚负责人。数据库备份须已完成恢复验证。

按以下顺序发布：

1. **Java 后端**：按第 4.3 节根据启用的功能执行尚未应用的数据库文件，再发布并检查 WAR。
2. **管理前端**：按第 5 节发布和检查 117 上的管理站点。
3. **Windows 客户端**：按第 6 节向指定验收用户分发测试包并检查。
4. **跨端验收**：由用户本人使用专用测试账号完成管理员登录、普通用户登录/改密或重置、退出后旧凭据失效、收藏/取消及目录刷新、下载/导入和单屏设置。账号与测试数据必须隔离；不在日志、录屏、截图或工单中写密码、Token 或完整签名媒体 URL。
5. **确认或统一回退**：记录每端版本、验证结果和遗留问题。用户未完成正式关键链路前，不得把首版标为正式验收通过。

如果发布期间需要改 DNS 或 Nginx，先备份两台服务器的有效配置，按第 1 节目标路由核对、执行 `nginx -t`、重载并验证；异常时恢复备份配置并重载。不得用仓库文档代替服务器有效配置核对。

## 8. 发布完成条件

只有在 #16 本地门槛满足、三端制品来自批准版本且可回滚、后端凭据外置或私有仓库暂缓外置风险已确认、数据库迁移核验通过、三端及跨端检查通过、用户本人完成正式关键链路并明确确认后，才可将首版记录为正式验收通过。否则保持 NO-GO，并记录未通过项。
