# Windows 客户端发布方案调研

调研日期：2026-11-02。范围：本仓库的 WPF 核心、WinUI 界面、Inno Setup x64 安装包；以下是方案研究，不是发布批准。

## 结论

近期使用**自有官网 HTTPS 下载的 Inno Setup x64 完整安装包**，将同一版本的不可变安装包提交 winget；完成发布身份、签名、更新源、运行时和升级验收后再面向用户分发。需要 Microsoft Store 曝光时，可先评估提交现有 EXE；只有需要 Store 托管、自动更新等 MSIX 能力时，才为当前桌面集成和插件做 MSIX 兼容验证。[微软分发路径](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/choose-distribution-path)、[Win32 应用入驻 Store](https://learn.microsoft.com/en-us/windows/apps/distribute-through-store/how-to-distribute-your-win32-app-through-microsoft-store)。

| 路径 | 本项目适用性 | 更新与签名责任 |
| --- | --- | --- |
| 官网 Inno EXE | 沿用现有 `src/installer/Script_x64.iss`，最少改动 | 发布方负责签名、托管和更新。 |
| winget | 为同一官网安装包增加发现和命令行安装渠道 | Manifest 记录版本、HTTPS URL、SHA-256；仍需发布方维护制品。[winget 提交与验证](https://learn.microsoft.com/en-us/windows/package-manager/package/repository)。 |
| Store 收录现有 EXE | 可沿用安装器；需满足离线完整包、静默安装、版本化 HTTPS URL 和代码签名要求 | 发布方继续负责托管和更新，Store 不给 EXE 提供自动更新。[Store EXE 要求](https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msi/app-package-requirements)。 |
| Store MSIX | 有托管、签名、更新优势；本项目需先验证插件、桌面集成、启动项、卸载和数据目录 | Store 托管并重新签名，提供更新。[微软分发路径](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/choose-distribution-path)、[WPF MSIX 打包](https://learn.microsoft.com/en-us/windows/apps/desktop/modernize/dotnet/package-app)。 |

## 当前仓库的发布阻断项

1. `src/installer/Script_x64.iss` 的 `MyAppName`、`MyAppPublisher`、URL、`AppId` 仍是上游 Lively 值。Inno 的 `AppId` 决定升级和卸载身份；如果这是独立产品，应在首次正式发布前确定自己的永久 AppId，并明确已有安装用户的迁移方案。[Inno AppId](https://jrsoftware.org/ishelp/topic_setup_appid.htm)。
2. `src/Lively/Lively.Common.Services/GithubUpdaterService.cs` 的 Release 更新检查仍读取 `rocksdanister/lively`。新产品的安装包不能引导用户下载上游包。确定自己的版本源；在其签名与完整性验证就绪前，先关闭自动下载/安装入口。
3. `Script_x64.iss` 固定引用 .NET Desktop Runtime `9.0.11`，而核心和 WinUI 目标是 `net9.0`。微软列出的 .NET 9 支持结束日为 **2026-11-10**（2026-11-04 核对更正）；应在公开发布前规划迁移到受支持的 .NET 10 LTS，或至少明确短期维护窗口与补丁更新。Framework-dependent 应用可使用同主版本的最新已安装补丁；self-contained 应用要随应用重发运行时安全补丁。[.NET 生命周期公告](https://devblogs.microsoft.com/dotnet/dotnet-8-9-end-of-support/)、[.NET 部署](https://learn.microsoft.com/en-us/dotnet/core/deploying/)。
4. `docs/deployment/client-wallpaper-v1-production.md` 当前判定 **NO-GO**，包含未完成的客户端验收、管理登录 HTTP 和 API 上游 HTTP 等正式发布门槛。先关闭这些门槛，再分发正式安装包。

## 建议的发布流水线

1. 从已审阅的干净 commit 构建 Release/x64，记录源码 SHA、SDK/工具版本和统一产品版本；准备完整 WinUI、mpv、VC++ 和 .NET 运行依赖。核查安装包与应用显示版本一致。
2. 将本产品的名称、发布者、支持链接、AppId 和更新源固定下来；为同一发布渠道保持稳定身份。升级时保留用户壁纸、设置和登录状态；卸载删除用户数据须由用户明确选择。
3. 对随包可执行文件、安装器和卸载器进行 Authenticode 签名及时间戳，并在独立步骤验证签名；签名证书和权限不进入仓库。Inno 支持配置 `SignTool`、`SignedUninstaller` 和文件签名标志；Windows SDK 的 SignTool 支持 SHA-256 签名、时间戳与验证。[Inno SignTool](https://jrsoftware.org/ishelp/topic_setup_signtool.htm)、[Inno SignedUninstaller](https://jrsoftware.org/ishelp/topic_setup_signeduninstaller.htm)、[微软 SignTool](https://learn.microsoft.com/en-us/windows/desktop/seccrypto/signtool)。新签名程序仍可能触发 SmartScreen 声誉提示，不能承诺首发完全无警告。[SmartScreen 声誉](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation)。
4. 在干净虚拟机验证首次安装、无管理员权限安装、静默安装、覆盖升级、跨版本回退、运行中升级、卸载和重装；再测壁纸播放、暂停恢复、多屏、屏保、登录/退出、在线下载及断网恢复。验证更新只指向本产品，并确认安装目录和用户数据的行为。
5. 上传到自有 HTTPS 的**版本化不可变路径**，公布版本说明、SHA-256 和签名发布者；先内部或小范围分发，确认无重大回归后扩大。winget/Store EXE 均应引用该不可变文件；winget 校验下载哈希，Store 要求更新时使用新的版本化 URL。[winget 提交验证](https://learn.microsoft.com/en-us/windows/package-manager/package/repository)、[Store EXE 要求](https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msi/app-package-requirements)。
6. 保留上一版已签名制品、哈希和回滚说明。软件回滚同时核对后端 API 兼容性；发生严重问题时先停发并撤下更新入口，再按既定发布记录回退。

## 首发渠道：GitHub Releases

本仓库的 [Releases 页面](https://github.com/LHiaoeng/breadj-wallpaper-windows/releases) 截至调研时没有已发布版本。首发可先只维护 GitHub Releases，无需同步建设官网托管或 winget。GitHub 自动提供的 “Source code (zip/tar.gz)” 是源码，不是可安装的 Windows 程序；必须将签名后的完整 `.exe` 安装包作为 Release Asset 上传。[GitHub Releases 说明](https://docs.github.com/en/repositories/releasing-projects-on-github/about-releases)。

建议流程：

1. 在干净且已验收的发布 commit 上确定唯一版本；安装器、应用程序集版本与 tag 对应。当前更新器用 `System.Version` 解析 tag 并比较程序集版本，故接入更新器前应统一为四段数字版本，例如 `v2.2.2.0`；实际首发版本以产品版本决策为准。先建立 tag，避免由发布工具自动选取默认分支当前提交。[GitHub CLI 创建 Release](https://cli.github.com/manual/gh_release_create)。
2. 本地构建并签名完整 x64 安装包，做干净机器安装与升级验证，计算 SHA-256。附件命名包含产品、版本、架构，例如 `BreadJ-Wallpaper-Setup-2.2.2.0-x64.exe`；不要覆盖同名旧附件。若更新器依赖固定资产名前缀，先调整更新器与附件命名契约。
3. 创建 **Draft Release**，上传安装包，填写简体中文说明：主要变化、系统要求、安装/升级方式、已知问题、安装包 SHA-256 与签名发布者。核对 tag 对应的 commit、附件可下载、签名和哈希后，再发布为正式版。测试版标记为 **Pre-release**。GitHub 对不可变 Release 建议先建草稿、传齐附件后发布。[管理 Release](https://docs.github.com/en/repositories/releasing-projects-on-github/managing-releases-in-a-repository)、[不可变 Release](https://docs.github.com/en/code-security/concepts/supply-chain-security/immutable-releases)。
4. 发布后将 `README.md` 中的上游安装包链接改为本仓库的 `https://github.com/LHiaoeng/breadj-wallpaper-windows/releases/latest`。现有上游 Microsoft Store 徽章和下载入口应删除或明确标注为上游项目，避免用户误装。GitHub 支持 `/releases/latest` 和固定附件名的 `/releases/latest/download/<文件名>`；若附件名带版本号，README 用 Release 页面链接更稳妥。[GitHub Release 链接](https://docs.github.com/en/repositories/releasing-projects-on-github/linking-to-releases)。
5. 首发后如需自动更新，先把 `GithubUpdaterService` 从上游仓库切到本仓库，确保版本解析和附件名匹配，并在执行安装前校验制品签名/完整性。当前 `GithubUtil.GetLatestRelease` 取 `GetAll()[0]`，需确认它不会把 Pre-release 当成正式更新。若暂不做更新校验，暂时关闭应用内下载和安装入口；用户仍可在 Releases 页面手动下载新版。

GitHub 每个 Release 可附至多 1000 个文件，单个文件须小于 2 GiB；安装包超过该上限时需改变托管方式。[GitHub Releases 配额](https://docs.github.com/en/repositories/releasing-projects-on-github/about-releases)。

## 未验证

未生成安装包、未测试静默安装和升级、未验证 MSIX 兼容性或 Store 认证。官网发布与 winget/Store 提交仍须以实际产品身份和分发权限为准。
