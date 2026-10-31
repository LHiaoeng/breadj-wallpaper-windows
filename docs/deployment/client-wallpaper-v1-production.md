# Client Wallpaper v1 生产部署手册

**文档状态：受门槛约束的部署草案。** 本手册记录现有项目的构建物和部署顺序，不表示获得生产发布批准，也不表示本手册已在生产环境执行。

截至 2026-10-31，#16 本地发布门槛为 **NO-GO**：#13 的 Windows 断网/恢复联网不延期安全实测未完成，#14/#15 仍有功能验收缺项。门槛关闭前不得部署。部署目标主机、域名、服务管理命令和静态目录在当前仓库没有完整记录，执行人必须从现行生产环境确认并填写本手册的发布记录；不得猜测或新建部署平台。

## 1. 覆盖范围与已确认的部署方式

首版同时包含 Java 后端、Vue 管理前端和 Windows 客户端。按同一批准版本记录三个仓库的完整 commit SHA，并一次发布整套功能。

| 部件 | 仓库产物 | 仓库中能确认的方式 | 发布前要确认 |
| --- | --- | --- | --- |
| Java 后端及开放 API | `admin/target/ROOT.war` | README 说明部署到现有 Servlet 容器；生产配置使用 `prod` profile。依赖 MySQL、Redis、XXL-Job 和 OSS。 | 现行 Servlet 容器、Java 8 运行时、WAR 路径、启动/停止方式、日志路径、XXL-Job 执行器数量。 |
| 管理前端 | Vite `dist/` 静态文件 | `pnpm build`。仓库现有 GitHub Actions 是预览服务器部署，使用 `PREVIEW_SERVER_*` 密钥和带 `--delete` 的 rsync；它不是生产部署流程。 | 现行静态站点、生产域名、上传路径、回滚方式、SPA fallback、HTTPS/WSS 与 API 跨域配置。 |
| Windows 客户端 | x64 Release 输出及 Inno Setup 安装包 | `src/installer/Script_x64.iss` 读取 `Release\*`，输出名为 `lively_installer`。 | 既有分发/更新渠道、产品升级身份、签名流程和依赖文件。当前脚本版本常量为 `2.0.7.2`；仓库 checkout 中尚未发现脚本引用的 `Release/`、VC redist 和 .NET runtime 安装文件。 |

## 2. 上线前 Go/No-Go

以下各项必须全部完成后才进入发布操作：

- [ ] #13 M0 安全关口已通过；#14/#15 和 #16 的必测项均有当前版本的有效证据。双屏按 #16 记录为设备例外，其余必测不得以推测代替通过。
- [ ] 由发布负责人确认三个仓库的分支、完整 commit SHA、构建工具版本、制品 SHA-256 和目标客户端版本；构建使用干净工作树和已审阅提交。
- [ ] 填完本节之后的生产发布记录。主机、域名、上下文路径、静态文件根目录、服务控制命令、配置文件来源、备份位置、回滚责任人或健康检查任一未知时，停止部署。
- [ ] MySQL 备份已经完成，恢复演练或已批准的恢复证据可用；迁移对象已检查，确认不会重复创建表/触发器。
- [ ] 后端生产凭据已从仓库和构建制品外置到现有受控配置途径。`light-shadow-wallpaper-admin/admin/src/main/resources/application-prod.yml` 含数据库、Redis、OSS 和外部 OAuth 等敏感配置项；OSS 对接文档明确记录生产配置存在明文 `access-key` / `access-secret`。父 POM 会将 YAML 资源打包进 WAR。发布前须外置真实凭据、轮换已暴露凭据，并检查最终 WAR 不含有效密钥。
- [ ] 前端 `.env.production` 的 `VITE_*` 配置按公开浏览器配置审查。`VITE_PASSWORD_SECRET_KEY` 被前端代码读取并编进 JS，客户端可检查到它；不得把它或其他 `VITE_*` 值当作服务器端秘密。管理后台和 API 必须走 HTTPS；若该值承担安全密钥职责，应先修正认证设计。
- [ ] OAuth/桌面客户端回调 URI、API 基址、图片/OSS 域名、CORS 与 HTTPS/WSS 反向代理规则已在现有生产配置中核对；不得把带签名媒体 URL 或 token 写入日志/截图。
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

生产 API 域名 / Servlet 容器 / ROOT.war 目标路径：
管理后台域名 / 静态站点目录 / 部署方式：
图片/OSS 公网域名：
Windows 客户端既有分发/更新渠道：
TLS、CORS、WSS、桌面登录回调 URI：
后端外置配置位置（只记路径或密钥项名称，不记值）：
数据库名称、备份文件位置、备份校验及恢复证据：
部署前/部署后服务控制命令：
日志位置、已批准的健康检查/API 检查：
当前制品备份位置与回滚负责人：
上线后测试账号责任人（不得记录密码）：
本地门槛证据与正式用户确认记录链接：
```

## 4. 构建与制品准备

在发布分支从干净 checkout 构建，不使用开发机的 `bin/`、`obj/`、`node_modules/` 或本地配置覆盖正式制品。

### 4.1 Java 后端

项目 README 要求 JDK 8、Maven 3.6+。先运行完整测试并打包：

```sh
# 在 Java 后端仓库根目录执行
mvn -pl admin -am clean verify
```

确认 `admin/target/ROOT.war` 存在并与批准的 commit 对应。部署包运行时使用 `prod` profile；数据库、Redis、OSS、外部 OAuth 凭据必须由现行生产配置注入，不能写在命令行、构建日志或文档中。应用默认端口在项目文档中为 8080，生产容器/反向代理是否沿用该端口须以现行配置为准。

### 4.2 管理前端

在管理前端仓库根目录按 `package.json` 中的 `packageManager` 使用 pnpm 9.0.4；Node 版本须同时兼容该 pnpm 版本和仓库 `engines`，并记录实际版本。为该制品准备经审批的生产环境变量：

- `VITE_API_URL`：HTTPS API 基址；Vite 的开发代理只用于本地，不会代替生产反向代理。
- `VITE_API_TIME_OUT`：请求超时。
- `VITE_IMAGE_DOMAIN`：公开图片域名。
- `VITE_PASSWORD_SECRET_KEY`：当前前端实现会把该值编入浏览器代码；只能按公开客户端配置处理，不能承载服务器秘密。

```sh
# 在管理前端仓库根目录执行
pnpm install --frozen-lockfile
pnpm build
```

构建应同时通过 `vue-tsc` 类型检查和 Vite 打包。部署 `dist/` 到已确认的静态站点目录，并确认前端路由刷新回退至 `index.html`。**不要**用 `.github/workflows/deploy-preview.yml` 发布生产：该流程的目标是预览服务器，且同步参数带删除目标多余文件的 `--delete`。

### 4.3 Windows 客户端

在 Visual Studio Developer PowerShell，按仓库要求准备完整 UI、mpv 等运行时插件，再构建 Release/x64：

```powershell
# 在 Windows 客户端仓库根目录执行
msbuild src/Lively/Lively.sln /restore /p:RestorePackagesConfig=true /p:Configuration=Release /p:Platform=x64
```

使用 `src/installer/Script_x64.iss` 前，按仓库调试说明准备完整 WinUI 输出及 mpv 插件，然后构建核心项目；再由既有打包流程准备脚本所需的 `src/installer/Release/` 目录、VC++ x64 Redistributable 和 .NET Desktop Runtime 9.0.11 安装文件。确认版本常量、升级身份、签名和更新源；在 `src/installer/` 运行现有 Inno Setup 编译器（`ISCC.exe Script_x64.iss`）产出安装包。当前仓库没有完整的 Windows 生产发布 workflow 或分发目标，缺少其中任一信息就停止，不自行上传到公共渠道。

### 4.4 制品清单

记录每个制品对应的仓库 SHA、构建时间、工具版本、文件大小和 SHA-256。对 WAR 检查打包内容，不得含生产密码、OSS access secret、OAuth client secret 或开发机配置。前端 `dist/` 可用客户端查看，扫描时不得把 `VITE_*` 误判为机密保管方式。

```powershell
$BackendRepo = '<Java backend repository root>'
$InstallerPath = '<signed Windows installer path>'
Get-FileHash -LiteralPath (Join-Path $BackendRepo 'admin/target/ROOT.war') -Algorithm SHA256
Get-FileHash -LiteralPath $InstallerPath -Algorithm SHA256
```

前端可先打包成带版本号的归档，再对归档计算 SHA-256；发布记录中保留归档和 `dist/` 对应关系。

示例（Windows PowerShell；路径按发布工作区填写）：

```powershell
$FrontendRepo = '<admin frontend repository root>'
$DistArchive = '<versioned dist archive path>.zip'
Compress-Archive -Path (Join-Path $FrontendRepo 'dist/*') -DestinationPath $DistArchive
Get-FileHash -LiteralPath $DistArchive -Algorithm SHA256
```

## 5. 数据库备份与一次性迁移

迁移前冻结数据库变更窗口，使用有权限的 DBA 账号备份目标数据库；密码通过交互提示或现有密钥管理器提供，不写入命令参数、脚本、CI 日志或本手册。示例（Linux shell；先替换变量）：

```sh
mysqldump --host="$DB_HOST" --user="$BACKUP_USER" --password \
  --single-transaction --routines --events --triggers "$DB_NAME" \
  > "$BACKUP_DIR/pre-client-wallpaper-v1.sql"
sha256sum "$BACKUP_DIR/pre-client-wallpaper-v1.sql"
```

将备份恢复到隔离数据库验证可读后再继续。检查 `sys_user` 结构、以下表和触发器是否已存在；若对象已存在，先核验结构与迁移记录，不要重复执行 `CREATE` 脚本。

1. `light-shadow-wallpaper-admin/admin/src/main/resources/db/client-account-m0.sql`：在启用桌面认证前执行一次，创建 `client_refresh_token_history`、`client_account_revision` 和 `sys_user_client_revision` 触发器。
2. `light-shadow-wallpaper-admin/docs/sql/client-wallpaper-favorites.sql`：在启用收藏 API 前执行一次，创建 `client_wallpaper_favorite`。

这些 SQL 不是可重复迁移脚本。由 DBA 在已确认的生产 schema 上执行；不得直接用于未知数据库，也不得在没有恢复计划时删除表或触发器。保存执行人、时间、结果和迁移后对象检查，不记录数据库密码。

## 6. 部署顺序

使用现有服务控制、配置注入、静态托管和传输方式；以下步骤中的所有尖括号项必须由发布记录替换。

1. **冻结与备份**：进入批准的维护窗口；记录当前后端 WAR、静态站点版本、Windows 当前安装包及配置版本。备份后端配置、静态文件和数据库；确认每项回退负责人。
2. **应用数据库迁移**：先部署上节中缺失的加法型表/触发器，再检查对象。保存数据库迁移完成证据。
3. **发布后端**：停止现有 ROOT 部署，备份当前 WAR；通过原有 Servlet 容器机制将新 `ROOT.war` 放到暂存位置，校验 SHA-256 后替换原路径并启动。确认生效 profile 为 `prod`、外部配置已加载、DB/Redis/OSS 连接成功、日志目录可写。避免同时启动多个 XXL-Job 执行器，除非现有调度配置支持并发发布。
4. **发布管理前端**：将批准的 `dist/` 发布到现有静态根目录；保留上一版本，确认 HTTPS、SPA 回退、API 域名、CORS、WebSocket/WSS 和 OAuth 回调与发布记录一致。
5. **发布 Windows 客户端**：先通过内部/既有渠道向指定验收用户提供已签名、校验过哈希的安装包；确认客户端能连接刚发布的 API 和公开媒体域名。正式分发须等候本地门槛和正式账号检查通过后的明确批准。
6. **冒烟与观察**：按第 7 节执行，只用专用测试账号和测试壁纸。检查后端日志、错误率、数据库连接、Redis、OSS 访问、登录/收藏和媒体下载；观察期及指标按现行运维约定填写发布记录。
7. **确认或回退**：执行人记录结果；正式管理员/普通用户关键链路由用户本人按 #16 亲自核验。未经用户确认不得将首版标为正式验收通过。

## 7. 上线后检查

仓库没有可确认的 Actuator 健康端点配置；不要把未经验证的 `/actuator/health` 作为上线成功条件。至少检查：

1. HTTPS API 返回公开壁纸分页数据（路由来自 `WallpaperRestController`）：

   ```sh
   curl --fail --silent --show-error \
     "https://<API_HOST>/rest/wallpaper/page?current=1&size=1" \
     -o /tmp/client-wallpaper-page.json
   ```

2. 管理站点 HTTPS 登录页返回预期页面；由授权管理员用专用测试账号登录，检查权限菜单和一个只读页面。
3. 用户本人使用专用普通测试账号核验首次登录/改密或重置、退出后旧凭据失效、收藏/取消及跨设备刷新；不在日志、录屏、截图或工单中写入密码、token 或签名媒体 URL。
4. Windows 客户端核验账号登录/退出、在线目录、图片与视频详情预览、下载、导入、重新启动后的本地库，以及单屏设置桌面。确认客户端公开浏览和本地壁纸在账号退出后仍可用。
5. 检查 `client_wallpaper_favorite` 和认证会话相关 API 的归属隔离；只用测试用户验证，不用真实客户账号。
6. 记录后端启动日志、API 状态码、前端版本、客户端版本和屏幕截图。截图遮盖个人信息，不包含秘密、token、完整带签名 URL。

## 8. 回滚

- 后端异常：通过现有 Servlet 容器恢复上一份 WAR 和其对应外部配置，重新启动后验证数据库、Redis 和旧客户端兼容性。
- 管理前端异常：将静态站点切回上一份完整 `dist/`，不要用未经确认的 `rsync --delete` 清理线上目录。
- Windows 客户端异常：暂停继续分发，按现有更新渠道提供上一份已签名安装包或受支持的修复版本；不得擅自更改安装产品身份导致无法升级/卸载。
- 数据库：本手册列出的 M0/收藏迁移增加了表和触发器；部署前还必须把同一发布包含的其他数据库变更补进发布记录。应用回滚时先保留这些对象，确认旧版兼容后再评估；**不要把删表/删触发器当作默认回滚**，这会丢失收藏和撤销历史。只有 DBA 批准且确认数据恢复点后，才执行经过审核的数据库恢复方案。
- 回滚后重跑第 7 节检查并记录触发条件、制品 SHA、恢复操作和剩余影响。

## 9. 发布完成条件

只有在 #16 本地门槛满足、三个制品版本一致并可回滚、生产凭据外置、数据库迁移核验通过、上述冒烟测试通过、用户本人完成正式关键链路并明确确认后，才可把首版记录为正式验收通过。否则保持任务未完成并记录具体失败项。
