# Client Wallpaper v1 首版生产上线部署手册

2026-12-13 联合发布请同时使用[壁纸 v1 与联盟日历联合上线单](壁纸v1与联盟日历联合上线单.md)。窗口 A 仍只迁移现网，窗口 B 的数据库变更在本手册 01–06 后增加日历 07 项，首次与升级二选一。联合上线单另列小程序验收、日历调度及回滚。

**文档状态：受门槛约束的上线手册，当前 NO-GO。** 本手册记录当前已知生产拓扑、构建物和部署顺序，不表示获得生产发布批准，也不表示本手册已在生产环境执行。

截至 2026-12-12，四仓已合并至 master。2.2.2.0 Release/x64 staging 已验证生产 HTTPS 目标隔离和顶栏旧 Gallery 隐藏。签名安装包、干净机安装和升级、正式授权链路、数据库恢复及生产核验仍待完成。双屏为设备例外，#20 暂时豁免。

2026-12-13 范围更新。lj、baby、i 已决定废弃，退出迁移和上线验收。目标为将 47 上的保留站点和服务迁至 117，最终退役 47。先迁现有生产版本，独立验收并稳定后再评估 #16 四端发布。两个窗口分别审批、备份、验收和回滚。本记录未执行迁移、变更配置、切流或发布。

## 1. 覆盖范围与已确认的部署方式

在同一批准版本中记录后端、管理端、Web 和 Windows 四仓完整提交及制品哈希。基础设施迁移不顺带启用新功能。

| 部件 | 仓库产物 | 仓库中能确认的方式 | 发布前要确认 |
| --- | --- | --- | --- |
| Java 后端及开放 API | `admin/target/ROOT.war` | 部署到现有 Tomcat Servlet 容器，生产配置使用 `prod` profile；API 域名为 `api.breadj.com`。 | Tomcat 实际版本/端口、WAR 路径、启动停止方式、日志路径、生产外置配置、XXL-JOB 执行器数量。 |
| 管理前端 | 独立 Vite `dist/` | `pnpm build`，同源 `/api`。历史副本为 117 的 `C:/nginx-1.27.0/html/dist`。 | 核实实际目录、SPA fallback、API 域名登录页和两处引用的资源版本。 |
| 用户 Web | 独立 Vite `dist/` | `env/.env.production` 指定根路径和同源 `/api`。 | 确认 www 站点根目录、缓存及旧版归档，与管理端隔离。 |
| Windows 客户端 | x64 暂存及签名安装包 | 构建脚本传入版本，输出 `BreadJWallpaper_<版本>_x64.exe`。 | 校验安装身份、依赖、签名和安装升级证据。 |

### 当前生产路由与变更约束

| 域名/服务 | 当前已知路由 | 上线要求 |
| --- | --- | --- |
| `breadj.com` | 47 裸域 HTTPS 计划跳 www，当前证书名称不匹配。 | 先为裸域配置有效证书，再验证跳转保留路径与参数。 |
| `www.breadj.com` | 47 的 `html/dist`、SPA 回退、`/proxy/gtimg/`、`/rest` 经 HTTP 到 117。 | 分离 Web 与管理端目录，逐项验证代理路径和缓存。副本未见 Web 采集专用路由。 |
| `admin.breadj.com` | 47 HTTPS → HTTP 到 117。 | 核实管理端目录、同源 API、WSS 和登录会话。 |
| `api.breadj.com` | 47 HTTPS → HTTP 到 117，根路径及 index 有单独规则。 | 117 HTTPS → 本机 Tomcat，按 §1.2 单独核对授权页与 API。 |
| `job.breadj.com` | 47 代理到 117 的 8888，根路径跳至 `/xxl-job-admin/`。 | 迁移入口和重定向，核查调度器、回调和访问限制，不重复启动已有服务。 |
| `lj.breadj.com` | 47 本机 8080 服务。 | 已废弃，不迁至 117。核对归档并在退役前清理对应 DNS 记录。 |
| `baby.breadj.com` | 47 的 `html/baby`。 | 已废弃，不迁至 117。核对归档并在退役前清理对应 DNS 记录。 |
| `i.breadj.com` | 47 的 `html/invitation`。 | 已废弃，不迁至 117。核对归档并在退役前清理对应 DNS 记录。 |
| 其他别名、OSS、CDN 和非网站服务 | 47 配置副本未能覆盖完整清单。 | 核实源站、回调、任务及白名单，凡依赖 47 的对象均需登记。 |

### 2026-12-12 只读公网核验（北京时间）

已读取 `D:\breadj\生成Nginx配置副本\` 下两份文件。本机 DNS 解析上表八个域名均包含 www 的同一 47 地址。下列判断来自文件副本，不代表运行实例已加载同样的配置。

| 文件与日期 | SHA-256 |
| --- | --- |
| `47 nginx.conf` 2026-12-05 | `B9EFCB34E20D81C2DB05D3154D72668897AA6B1B54CED3F7966C79B5B52159B5` |
| `117 nginx.conf` 2026-11-29 | `B471BC541B1F8D0D65D8E7A61653061647B9E32CC2AE4E72B237223DAD36EEC0` |

- **虚拟主机错配风险**。47 第 285–288 行按 HTTP 转发 API 并将 Host 改为 117 IP。117 第 43–44 行将该 IP 绑定在管理站点，按副本会进入管理站点而非第 112–122 行的 API 站点。管理站点支持 `/rest/` 和 SPA 回退，公开目录通过不足以证明 OAuth、`/client/v1/`、`/analytics/events` 到达 Tomcat。迁移前核对生效配置和脱敏路由日志，区分静态 HTML、API JSON 和授权重定向。
- **117 入口尚未就绪**。副本只见两个 80 端口站点。API 站点仅允许 47 回源，且全路径代理至 Tomcat。直接切 DNS 会面临 TLS、访问限制和登录页缺失风险。先分别验收 117 的 HTTPS 入口、精确登录页和静态资源、去前缀的 `/api/` 与保留路径的 API。保留管理端 `/adrive/`、`/rest/`、WebSocket 路由，检查外部 Host 和 scheme，勿复制旧回源信任规则。
- **过渡兼容**。47 的 www、管理端、任务入口还涉及 HTTP 回源。核实 www 的 `/rest` 尾斜杠、任务入口 8888 的重定向和代理访问范围。先为旧入口准备受保护回源或暂停相关敏感操作，不能把旧明文路径当作可用的安全回退。

使用系统信任链和主机名校验直连。上表七个子域名均协商 TLS 1.3，返回同一张 Let's Encrypt YR1 签发的 `*.breadj.com`，有效期 2026-11-11 09:04:24 至 2027-02-09 09:04:23。旧副本的 2026-12-16 到期日已不适用于本次公网观察。裸域 `breadj.com` 报 `RemoteCertificateNameMismatch`，未绕过校验。尚未验证自动续期或指定源站证书。

| 无凭据请求 | 直连响应 |
| --- | --- |
| 管理端 HTTP 首页 | 301 至同域 HTTPS 首页 |
| 管理端、www 的 HTTPS 首页及 API 域名 `/client/login` | 200 HTML |
| API 域名 `/rest/wallpaper/page?current=1&size=1`、管理端同路径加 `/api` 前缀 | 200 JSON |

响应头均显示 nginx。无 Cookie 直连管理首页与 API 登录页均返回 10435 字节且 SHA-256 相同，共用 SPA 也可产生该结果。未提交表单、登录或上报事件。未取得两机实际加载证据，内部链路及完整服务清单仍待核实。

### 1.1 全量迁移与退役门槛

1. **盘点**。按两机实际运行实例的二进制、前缀和配置路径取得脱敏 `nginx -T`，交叉核对运行命令、最近加载记录与 include 文件。对照 DNS 区域、CDN 源站、已登记服务、任务计划和访问记录。逐项填写下表，覆盖非 HTTP 服务、默认站点、通配符、重写、上传目录、数据存储、消息消费、定时作业、证书续期和外部回调。未知依赖阻断退役。
2. **容量与恢复**。确认 117 的 CPU、内存、磁盘、带宽、端口、运行时和证书权限能承载峰值，评估单机故障影响。备份两机配置、站点、服务定义、数据和 DNS 原值，记录校验值与独立于两机的恢复位置。先验证恢复，列明每项允许中断时间及可丢失数据上限。
3. **预置与验证**。取得单独批准后按现网版本预置 117，使用原域名 Host/SNI 定向验收，不改公共 DNS。逐站检查证书链、HTTP 跳转、首页与深链、静态文件、API、WSS、上传、回调、日志和健康检查。涉及状态的服务先确认同步方式和唯一写入端，防止两个调度器或消费者并行执行。
4. **分批切流**。记录原 TTL，提前降低并等原 TTL 过期。先低风险站点，后有状态服务与 API。每批做增量同步和一致性校验，逐项切换 A、AAAA、CNAME 或 CDN 回源；按实际依赖选择顺序。47 保留旧入口，缓存期只向同一写入端提供服务。跨机转发限受控私网/VPN 或验证上游证书及名称的 HTTPS。核查 Host、SNI、外部协议、重定向和真实来源，不承载明文公网授权流量。
5. **停止和回退**。证书异常、数据不一致、授权异常、重复作业或错误率和延迟越过批准阈值即停。冻结受影响写入，核对切换后增量和队列，确认唯一写入端，再恢复上一批入口、DNS/CDN 原值与代理配置；两侧持续服务缓存流量。数据未追平时禁止将写请求切回旧副本。
6. **退役**。逐项核对权威记录和各入口访问量，至少覆盖原最大 TTL、缓存期及完整业务和任务周期。确认 47 无业务流量、无回源/白名单/续期依赖，117 备份恢复和告警有效。先停旧服务观察，保留可恢复快照。由负责人另行批准后才释放主机、IP 和旧凭据，恢复正常 TTL。退役后不得假定还能回退到 47。

| 站点或服务 / 负责人 | 47 入口、版本、数据和依赖 | 117 目标、证书与健康检查 | 原记录、TTL、备份与回退 | 切换证据、观察期与退役签字 |
| --- | --- | --- | --- | --- |
| 每个对象单列，含非网站任务 | 待填 | 待填 | 待填 | 待填 |

### 1.2 API 与登录页目标路由（待核实）

| 位置 | 路径 | 目标 |
| --- | --- | --- |
| 117 的 HTTPS 入口 | 各站点独立 server_name | 按域名选择站点与证书；47 仅在迁移过渡期按 §1.1 转发。 |
| 117 的 `api.breadj.com` 虚拟主机 | 精确 `/client/login` 和 `/assets/` | 从已批准的管理前端 `C:/nginx-1.27.0/html/dist` 提供登录页和静态资源；只有 `/client/login` 内部读取 index.html，直接访问 / 和 /index.html 保持 404。只允许该精确登录入口进入 SPA，不能用 `/client/` 前缀匹配，以免拦截 `/client/v1/...`。 |
| 117 的 `api.breadj.com` 虚拟主机 | `/api/` | 转发到本机 Tomcat `127.0.0.1:8080` 并去掉 `/api/` 前缀，供登录页确认请求及返回的授权地址使用。 |
| 117 的 `api.breadj.com` 虚拟主机 | `/oauth2/...`、`/client/v1/...`、`/rest/...` | 原路径转发到本机 Tomcat，不改 URI。 |
| 117 的 `api.breadj.com` 虚拟主机 | `/analytics/events` | Windows Release 采集入口，按原路径转发到 Tomcat。 |
| 面包集 Web 站点虚拟主机 | `/api/analytics/events` | Web 同源采集入口，去掉 `/api` 前缀后转发到后端 `/analytics/events`。 |

迁移前区分 47 专用回源入口与 117 面向公网的 HTTPS 入口，避免沿用仅允许 47 的限制导致切流后不可用。Tomcat 8080 不对公网开放。核对实际 server_name、listen、location 优先级、proxy_pass 路径、代理信任范围、Cookie 域与 Secure 属性。仅在批准窗口备份、执行 `nginx -t`、重载和复核。Cookie 不扩展到整个 `.breadj.com`。

采集限流使用 Tomcat 的 `request.getRemoteAddr()`。开放两个采集入口前，核对受信反向代理链和 Tomcat 的客户端地址解析，确认来自不同公网出口的请求使用不同限流桶，外部请求自行设置转发头也无法改变所用地址。代理及容器若启用了访问日志，针对采集路径排除 IP 和请求体的持久化。应用内 Ballcat 已跳过该路径的访问日志。

## 2. 上线前 Go/No-Go

以下各项必须全部完成后才进入发布操作：

- [ ] #13 M0 安全关口已通过；#14/#15 和 #16 的必测项均有当前版本的有效证据。双屏按 #16 记录为设备例外，其余必测不得以推测代替通过。
- [ ] 由发布负责人确认四个仓库的分支、完整 commit SHA、构建工具版本、制品 SHA-256 和目标客户端版本；构建使用干净工作树和已审阅提交。
- [ ] 填完本节之后的生产发布记录。主机、域名、上下文路径、静态文件根目录、服务控制命令、配置文件来源、备份位置、回滚责任人或健康检查任一未知时，停止部署。
- [ ] 迁移前两机及切换后实际入口的有效 Nginx 配置已由执行人核对并备份；`nginx -T`、`nginx -t` 和真实请求验证结果已记录。公开侧 API 探测成功不等同于客户端业务代码或权限验收通过。
- [ ] 47 保留业务迁移按 §1.1 验收稳定，记录是否已退役及仍有效的回退路径。管理登录、授权及过渡回源无公网明文链路。
- [ ] 117 各域名证书、裸域覆盖和续期任务已单独验证，监控能提前告警。
- [ ] `job.breadj.com` 的入口迁移已验证，确认既有路径、账号认证和管理来源限制。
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
用户 Web 分支与完整 SHA、站点根目录及制品 SHA-256：
ROOT.war 文件名与 SHA-256：
管理前端制品与 SHA-256：
Windows 安装包版本、签名状态与 SHA-256：

生产 API 域名 / Servlet 容器 / ROOT.war 目标路径：api.breadj.com，117 实际路径与端口待核
管理后台域名 / 静态站点目录 / 部署方式：admin.breadj.com，117 实际目录与回退位置待核
图片/OSS 公网域名：oss.breadj.com（按现有 CNAME/CDN 配置）
Windows 客户端既有分发/更新渠道：
TLS、CORS、WSS、授权同源及客户端回调验证证据：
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

确认 `admin/target/ROOT.war` 的 SHA-256、批准提交和运行时 `prod` profile。按 §2 复核本次凭据来源。若沿用暂缓外置例外，WAR 视为含密制品，须限制归档、传输和读取权限，无法确认则停止。不得将凭据写入命令行、日志或发布记录。

### 4.2 Java 后端数据库文件

以下文件由 Java 后端版本管理，应在部署启用相应功能的 WAR 前，由 DBA 在目标生产数据库执行一次：

1. `light-shadow-wallpaper-admin/docs/sql/client-wallpaper-v1-account-m0.sql`：启用桌面账号登录前执行，提供刷新令牌历史和账号安全修订支持；不新增 `sys_user` 账号字段，也不初始化管理员或普通用户账号（非幂等，严禁重复执行）。
2. `light-shadow-wallpaper-admin/docs/sql/client-wallpaper-v1-prod-oauth-client.sql`：首次启用桌面登录时执行，向 `oauth2_registered_client` 注册生产公共客户端 `breadj_windows`。仅当该 `client_id` 不存在时运行；已有记录须先核对，脚本不会覆盖它。
3. `light-shadow-wallpaper-admin/docs/sql/client-wallpaper-v1-customer-registration-origin.sql`：启用普通账号开通或 Windows 自主注册前执行，创建 `customer_account_profile` 表以记录注册来源端、创建方式、注册 IP 与开通人，不修改上游 `sys_user` 表结构（幂等，`CREATE TABLE IF NOT EXISTS`）。
4. `light-shadow-wallpaper-admin/docs/sql/client-wallpaper-v1-favorites.sql`：启用桌面收藏 API 前执行（非幂等，严禁重复执行）。
5. `light-shadow-wallpaper-admin/docs/sql/client-wallpaper-v1-analytics.sql`：发布包含 #22 的 WAR 前执行并核对 `client_analytics_event` 已创建（幂等）。工作台统计接口会查询此表，首批客户端发布前也需要该表。
6. `light-shadow-wallpaper-admin/docs/sql/普通用户管理菜单权限.sql`：在 `sys_menu` 中于「系统用户」同级新增「普通用户管理」菜单并授予 `ROLE_ADMIN`（`system:customer:manage`），用于管理前端动态加载普通用户管理页（幂等；首次执行后管理员须重新登录以刷新权限）。

**执行前**由 DBA 用只读会话打开 [MySQL 预检 SQL](client-wallpaper-v1-preflight.sql)，按 A、B、C 分段运行。先核对目标库、版本、元数据可见性及基础表，再查 OAuth 和菜单。触发器不可见时由有权人员核实定义与执行权限。将结果与批准版本的六份脚本和迁移台账比对，每项记录版本、脚本哈希、检查人和结论（未应用、已匹配、部分应用、冲突或未知）。仅明确未应用且前置条件满足的脚本进入变更单；部分应用、冲突或未知立即停下。禁止直接重放整套脚本。

- 01 核对四张 InnoDB 表及修订触发器正文；02 核对唯一注册记录及令牌参数，预检标志不替代完整定义比对。
- 03、05 旧表不因 IF NOT EXISTS 自动补列。工作台依赖两张表，总开关关闭时也要在部署新 WAR 前准备好。04 核对用户与壁纸联合唯一键、分页索引和标题快照。
- 06 确认系统用户父菜单唯一且有效，目标菜单同级、未软删除、角色绑定正确。保存原行及授权关系，避免 MAX(id)+1 与并发写入冲突。迁移后重新预检并核对受影响行，禁止只凭脚本退出码判定成功。

生产 OAuth 记录由 `JdbcRegisteredClientRepository` 从 `oauth2_registered_client` 读取。注册约束为：认证方式 `none`，授权类型 `authorization_code` 和 `refresh_token`，scope `profile`，启用 PKCE，访问令牌格式 `REFERENCE` 且不超过 1 小时，刷新令牌不复用且固定有效期 30 天。Windows 客户端运行时使用 `http://127.0.0.1:<动态端口>/oauth/callback`；生产 SQL 中的 `http://127.0.0.1:43822/oauth/callback` 是 loopback 端口匹配模板，`43822` 不是用户电脑或服务器的固定监听端口。开发注册脚本 `client-wallpaper-v1-dev-oauth-client.sql` 和测试夹具 `client-wallpaper-v1-test-only-favorites-schema.sql` 均不得在生产执行。后台管理员登录使用现有账号表，本次 v1 迁移不另建管理员账号表。本节列出生产要运行的 SQL 文件，不展开 SQL 内容。

### 4.3 部署与后端检查

确认 Go/No-Go 门槛通过、数据库备份可恢复后，按以下步骤配置桌面 OAuth 并发布 WAR：

1. 备份当前 WAR 和对应外置配置。
2. 由 DBA 备份并核对生产数据库后，按 4.2 顺序运行尚未应用的 `client-wallpaper-v1-account-m0.sql`、`client-wallpaper-v1-prod-oauth-client.sql`（仅首次启用）、`client-wallpaper-v1-customer-registration-origin.sql`、`client-wallpaper-v1-favorites.sql`、`client-wallpaper-v1-analytics.sql` 与 `普通用户管理菜单权限.sql`（执行后管理员须重新登录加载 `system:customer:manage` 权限）。
3. 核实 `application-prod.yml` 的 `breadj.client-account`。后端 d9cc87f 的 prod 文件为 `enabled=true`、`registration-enabled=true`、`client-id=breadj_windows`、`login-page-url=https://api.breadj.com/client/login`。仅在 M0 通过且批准发布后才允许该配置生效，核对 prod 的实际覆盖值及注册限流。需单独暂停注册时关闭注册子开关并验证。不要将关闭总开关当作撤销旧授权。
4. 按 §1.2 核对实际入口，确保管理前端授权页、验证码、确认接口和返回的授权地址在 API 域名同源可用。涉及代理变更时独立留存备份与验证结果。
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

先按 §7.1 隔离入口和旧授权，再恢复兼容 WAR、运行参数和配置。保留新增表及数据，评估旧版本与修订触发器、OAuth 注册、菜单权限的兼容性。DBA 单独审核需要恢复的对象，禁止默认删表、删触发器或整库覆盖。

## 5. 管理前端和用户 Web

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

1. 将批准的管理端静态包切换到核实的独立目录，保留上一版本，同时核对 API 域名登录页引用；不得覆盖 www 目录。
2. 确认 `admin.breadj.com` 使用 HTTPS、SPA 刷新回退有效，同源 `/api` 正确代理，WebSocket/WSS 可用，OAuth 回调使用受信任的 HTTPS scheme。
3. 由授权管理员检查登录页、登录状态、权限菜单和一个只读页面。

### 5.3 管理前端回滚

恢复上一份完整管理端 `dist/` 及授权页资源映射，复核缓存、登录、菜单和权限。不要对生产目录执行未经确认的 `rsync --delete`。

### 5.4 用户 Web 构建、验证及回滚

在 `breadj-client-web` 的独立干净目录按锁文件安装依赖，执行 `node --test src/services/analyticsTracking.test.mjs` 和 `pnpm build`。使用支持项目 TypeScript 测试的 Node 版本。核对 `env/.env.production` 的根路径及 `VITE_API_URL=/api`。只归档 `dist/`，记录哈希，不混入分析报告或管理端资源。

批准后在 117 的 www 独立目录按版本切换。检查首页、深链刷新、旧静态资源、原有 `/rest` 及同源采集路由。授权验收时核对事件去重和采集失败不阻塞页面。回滚时恢复上一份完整 Web 包和相应代理映射，复核入口 HTML 缓存与版本化资源，保留仍被旧页面引用的文件。

## 6. Windows 客户端

### 6.1 构建与制品

按批准版本运行仓库构建和验证脚本。现有 2.2.2.0 证据只覆盖 `-SkipInstaller` 和 `-StageOnly`。正式包需核对 Inno Setup、VC++ x64、Desktop Runtime 9.0.11 和 netcorecheck，校验脚本传入版本及 AppId `0655DC89-FE91-4FAD-B61F-0DBE08546CA9`，完成正式签名、签名验证、干净机安装及覆盖升级。禁止将 staging 归档作为正式安装包。

按 [ADR 0003](../adr/0003-windows-client-api-environments.md) 与 #17 验证：Release 固定使用 `https://api.breadj.com/` 并忽略 `LIGHT_SHADOW_WALLPAPER_API_BASE_URL`；Debug 默认本机，只允许 localhost/127.0.0.1 覆盖。新账号令牌按环境隔离，旧未标记令牌升级后不迁移。记录安装包 SHA-256。

### 6.2 分发与客户端检查

发布 #22 客户端前，用受控测试浏览分别核对 Web 同源采集路径和 Windows Release 的直通路径。先确认工作台接口正常返回 7 天两端数据，再核对两条上报路径都能入库、重复事件只计一次，以及采集路径的日志未保存 IP 或请求体。记录真实代理链限流验收结果。

本地门槛通过后，先通过既有内部渠道向指定验收用户提供已签名安装包。验证 Release API 目标、Debug 本地目标和令牌隔离，再用测试账号检查登录/退出、在线目录、图片和视频预览、下载、导入、重启后的本地库及单屏设置桌面。确认游客在退出账号后仍可浏览和使用公开壁纸。

正式分发须等候本地门槛和正式账号检查通过后的明确批准。

### 6.3 Windows 客户端回滚

暂停分发。先核实上一已签名版本与当前数据及服务兼容，再按已验证路径恢复。首发无上一版时保持停发并提供受支持的修复版本，保留本地库、设置及布局，不借卸载清理用户数据。

## 7. 四端联调与发布顺序

只有第 2 节全部 Go/No-Go 项通过后才能执行本节。先进入批准的维护窗口，记录四端 commit、工具版本、制品 SHA-256、当前版本、配置备份、数据库备份和各端回滚负责人。数据库备份须已完成恢复验证。

按以下顺序发布：

1. **后端**。按 §4 复核预检与备份，执行批准的差量迁移，复核后发布 WAR。检查健康、账号边界及工作台。
2. **管理端**。检查授权页、管理登录、密码操作和权限。
3. **用户 Web**。独立切换静态包，检查既有页面与统计链路。
4. **Windows**。只向指定验收用户提供已通过门槛的签名包。
5. **用户验收**。本人用隔离账号检查管理员与普通用户登录、注册、改密或重置、旧授权失效、收藏与取消、目录、图片和视频预览、下载、导入及单屏设置。记录四端版本与结论，未经确认不公开分发。

### 7.1 四端联合回滚

出现越权、旧凭据仍有效、用户数据异常、迁移不一致、登录失败或关键服务不可用时，立即停发并记录时间、影响范围和负责人。保持已验证的基础设施基线，避免同时回切 DNS 和应用。

1. 暂停新增授权和相关写入，隔离桌面入口及旧授权。总开关还控制账号边界过滤器。恢复服务前用隔离账号验证旧访问令牌不能进入管理或个人接口，旧刷新令牌不能换发，管理员权限不扩张。无法确认时保持入口隔离。
2. 按 §6.3 停止客户端扩散，按 §5 回退 Web 和管理端，再按 §4.4 恢复兼容 WAR 与代理配置。若版本不能交叉运行，保持维护窗口至整组恢复。核对调度任务只有一个执行端。
3. 数据库优先保留兼容的增量结构。必要时由 DBA 先在隔离环境恢复到批准时间点，核对新增账号、密码变更、撤销记录、收藏与统计增量，防止旧授权复活或新数据丢失。经批准后才执行数据修复，再查六项预检、权限、健康和关键链路。
4. 记录实际恢复点、耗时、差异及剩余风险。由负责人确认后恢复流量；失败项修复和复验前保持 NO-GO。

## 8. 发布完成条件

只有在 #16 本地门槛满足、四端制品来自批准版本且可回滚、后端凭据外置或私有仓库暂缓外置风险已确认、数据库迁移核验通过、四端及跨端检查通过、用户本人完成正式关键链路并明确确认后，才可将首版记录为正式验收通过。否则保持 NO-GO，并记录未通过项。
