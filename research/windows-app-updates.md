# 个人开发者的 Windows 应用更新方案

核对日期：2026-11-04。结合当前 WPF 核心、WinUI 界面、独立播放器和 Inno Setup 安装器。本文是建议，未修改更新代码或安装脚本。

## 选择

当前采用：**自己的 GitHub Releases + 已签名的 Inno x64 完整安装包 + 应用内提示更新、打开下载页 + 用户手动覆盖安装**。

这是针对当前项目和个人维护成本的判断。先让升级可靠，不自建更新服务器、常驻更新服务、差分补丁或自动回滚系统。GitHub Releases 支持分发安装包附件；微软也支持应用自行分发并负责更新。[GitHub Releases](https://docs.github.com/en/repositories/releasing-projects-on-github/about-releases)、[微软分发路径](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/choose-distribution-path)。

个人开发与企业团队的安全底线相同：验证发布身份、保留数据、能处理失败。企业有多人审批、分批发布、审计和集中部署需求时再增加相应流程；这些目前不必建设。企业客户若通过 Intune 管理安装，可使用 Win32 supersedence 更新关系，届时避免应用内自行安装与 IT 策略冲突。[Intune 更新关系](https://learn.microsoft.com/en-us/intune/app-management/deployment/configure-win32-supersedence)。

## 当前项目必须先处理的事情

| 位置与事实 | 最小处理 |
| --- | --- |
| `GithubUpdaterService.GetLatestRelease` 仍读取 `rocksdanister/lively` 或 `lively-beta`；附件匹配也是上游命名 | 改成自己的仓库；核验自有正式安装包存在后才提示。首版按钮打开自己的 Releases 页面。 |
| `GithubUtil.GetLatestRelease` 使用 `GetAll()[0]`，没有显式过滤预发布版 | 正式通道使用 GitHub latest release 接口，或显式排除 draft/prerelease；不增加新的测试通道。GitHub latest release 排除草稿和预发布版。[GitHub API](https://docs.github.com/en/rest/releases/releases#get-the-latest-release) |
| `AppUpdateViewModel.IsUpdateFileExists` 只检查文件存在；核心 `AppUpdateServer.StartUpdate` 和 `SwitchReleaseChannel` 下载/执行路径未做签名与预期发布者校验 | 手动下载方案中停用这两条自动安装入口，不能只隐藏按钮。将来恢复时统一在执行边界校验，不以文件存在作为可信依据。 |
| `Script_x64.iss` 的名称、发布者、AppId 仍沿用上游 | 确定自己的产品身份。自己的 AppId 一经正式发布就稳定保持；已有安装需明确迁移，不能随每次版本改变。产品名也参与 AppData 路径，不宜顺手改名造成数据“消失”。[Inno AppId](https://jrsoftware.org/ishelp/topic_setup_appid.htm) |
| 安装器版本为 `2.2.1.4`，核心程序集为 `2.2.1.5` | 每次发布统一程序集、安装器与 tag 的版本；沿用当前数字版本规则，不另引入版本体系。 |
| `CurStepChanged` 在安装前调用 `UnInstallOldVersion`，调用方未处理卸载结果；卸载还有强制终止进程逻辑 | 普通升级采用同一 AppId、同一路径覆盖安装，取消默认先卸载旧版；仅定向清理确认废弃的程序文件。覆盖升级仍需测中断与锁文件，不能承诺原子回滚。[Inno 升级说明](https://jrsoftware.org/isfaq.php#update) |

脚本未配置 `SignTool` / `SignedUninstaller`；这不等于已核验成品一定没有外部签名步骤。正式分发前配置 Authenticode 签名、时间戳并验证签名。SHA-256 用于完整性检查，不能替代可信发布者验证。没有签名预算时，只应将其作为明确标注的内测阶段，不引导用户关闭 Windows 防护。[SignTool](https://learn.microsoft.com/en-us/windows/win32/seccrypto/signtool)、[Inno 签名](https://jrsoftware.org/ishelp/topic_setup_signtool.htm)、[WinVerifyTrust](https://learn.microsoft.com/en-us/windows/win32/api/wintrust/nf-wintrust-winverifytrust)。

签名服务先核对地区与身份资格，不默认推荐购买 Azure Artifact Signing。当前微软列出的 Public Trust 个人资格仅限美国、加拿大，组织也有地区限制；不符合时应另评估接受该身份和所在地的 CA。Store MSIX 可由 Store 签名托管，但需先验证本项目兼容性。[Artifact Signing 资格](https://learn.microsoft.com/en-us/azure/artifact-signing/quickstart)、[微软分发路径](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/choose-distribution-path)。

## 每次发版只做这几步

1. 统一版本，构建完整 Release/x64 包，带齐核心、WinUI UI、mpv 与所需依赖；不能只替换主 EXE 或 UI DLL。
2. 打包、签名、验证，在干净环境检查首次安装，再从上一版覆盖升级。
3. 确认设置、本地库、壁纸布局和自定义壁纸目录保持；普通升级不主动清理账号令牌。已有 ADR 0003 规定未标记环境的旧令牌不自动迁移，此例外继续生效。
4. 验证运行中安装会要求正常退出，并确认 UI、核心和播放器全部释放文件；先复用退出流程，不能仅凭核心退出就推定所有子进程已结束。
5. 在自己的 GitHub 创建草稿 Release，上传带版本号的完整安装包，填写简体中文变更、系统要求、已知问题、签名发布者及 SHA-256；核验后发布。历史版本附件保留，不替换旧制品。[GitHub 管理 Release](https://docs.github.com/en/repositories/releasing-projects-on-github/managing-releases-in-a-repository)。
6. 出问题先停止推荐坏版本，再发更高版本修复。保留上一版安装器用于人工恢复，但降级前须确认配置与 API 兼容；二进制降级不等于数据迁移可逆。

最低验收：首次安装；上一版升级；运行中升级；安装取消/失败；断网仍可使用已安装版本；多屏播放、暂停恢复、重启后的布局和设置。用户手动下载取消不应影响旧版。Inno 支持安装日志，遇到失败时可用 `/LOG` 收集，不必首版建设遥测平台。[Inno 参数](https://jrsoftware.org/ishelp/topic_setupcmdline.htm)。

## 以后再考虑

- 用户确实受手动安装困扰时，再增加“下载后点击安装”：临时文件下载、长度/哈希校验、签名及预期发布者验证、执行前重新验证、安装结果记录；同时覆盖切换通道入口。
- 需要 Store 自动更新时评估 MSIX；仅将现有 EXE 上架 Store，更新责任仍属于发布方。非 Store MSIX 可通过 `.appinstaller` 配置更新，但要先验证桌面集成、播放器、启动项和用户数据迁移，不能因为用了 WinUI 就假定已满足。[微软分发路径](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/choose-distribution-path)、[App Installer 更新](https://learn.microsoft.com/en-us/windows/msix/app-installer/update-settings)。

## 近期运行时事项与边界

项目当前目标为 .NET 9，x64 安装器内嵌 Desktop Runtime 9.0.11。.NET 9 将于 **2026-11-10** 结束支持；应尽快安排迁移到受支持的 .NET 10 LTS 并验证依赖和目标 Windows 版本。这是独立维护事项，不需要为此同时重做更新架构。[微软生命周期公告](https://devblogs.microsoft.com/dotnet/dotnet-8-9-end-of-support/)。

本次仅阅读源码并核对官方资料；未构建、签名、运行安装器，未实测升级或 MSIX。上述最小改动仍需实施和验收后才能视为可交付的更新功能。
