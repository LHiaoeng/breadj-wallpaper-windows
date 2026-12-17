# 生态多端引流：Windows 客户端、壁纸官网、面包集主站与「轮换先知」微信小程序

Status: ready-for-agent

日期：2026-12-17

范围：Windows 客户端（本仓落地）以及面向**壁纸官网**与**面包集主站**的跨端「轮换先知」**微信小程序**引流规范。术语严格沿用项目术语表（**壁纸官网**、**面包集主站**、**微信小程序**、**游客**、**用户账号**）。

## Problem Statement

面包集已经形成包含 Windows 桌面壁纸客户端、**壁纸官网**、**面包集主站**以及「轮换先知」**微信小程序**的多端生态，但在现有 Windows 客户端中，这些自有官方入口几乎完全缺位：

- 客户端主界面没有任何通往**微信小程序**或**面包集主站**的入口，使用桌面壁纸的英雄联盟玩家不知道还可以在微信里用「轮换先知」查询神话商城轮换、臻彩原画、云顶商城与圣堂等信息，也不容易发现**面包集主站**的高清原画与光影导航工具。
- 「关于」页只列出了第三方赞助商与 GitHub 开源仓库链接，缺少自有官方入口归档；「帮助」页中现有的「网站」卡片甚至仍然指向 GitHub Releases 而非真正的**壁纸官网**。
- 在**壁纸官网**与**面包集主站**之间，也缺乏面向「轮换先知」**微信小程序**的统一引流形态与独立渠道归因约定，若三端混用同一张小程序码，运营侧将无法分辨各端各自的拉新效果；若把有效期未确认的微信短链硬编码进客户端安装包，还会面临存量客户端 30 天后按钮失效的风险。

## Solution

以「克制不打扰、让壁纸保持画面主角」为原则，建立统一、可归因、零额外网络依赖的多端引流体系：

- **Windows 客户端双层触达（高频轻量 + 完整归档）**：
  - 在顶部工具栏右侧新增紧凑的二维码图标按钮，点击展开轻量浮层（Flyout），上半区以白底安全留白底座展示 `win_client` 专属「轮换先知」太阳码、功能简介与「复制名称」按钮（点击就地切为 `已复制` 反馈），下半区提供**面包集主站**与**壁纸官网**两行直达入口。
  - 在「关于」页新增「官方与小程序」分组（排在「版本与更新」之后、「支持与赞助」之前），完整归档**面包集主站**、**壁纸官网**与默认展开的「轮换先知」扫码展开卡片；同时修正「帮助」页的「网站」卡片，使其真正打开**壁纸官网**。
  - 与现有第三方赞助入口保持清晰边界分离，不新增主导航标签、不做启动弹窗广告、不在壁纸画廊插入推广卡片。
- **零埋点全链路归因与防失效兜底**：
  - 所有从 Windows 客户端打开的**壁纸官网**与**面包集主站**链接自动附带按入口位置区分的 UTM 参数，而悬停提示保持干净域名；客户端不新增任何点击上报接口。
  - 三个端各自使用独立场景参数的永久太阳码（Windows 客户端、**壁纸官网**、**面包集主站**互不混用），且在未确认微信短链永久有效前，Windows 客户端不硬编码 `#小程序://...` 短链，以防存量安装包失效。
- **壁纸官网与面包集主站统一接入规范**：
  - 沉淀可直接跨仓执行的网页端「轮换先知」引流规范，覆盖 PC 浏览器弹窗扫码与移动端长按识别 + 一键复制，无需依赖认证服务号开放标签。

## User Stories

1. As a Windows client user (游客 or logged-in 用户账号), I want a subtle icon button in the top toolbar to open an ecosystem flyout without leaving my current wallpaper view, so that I can discover official BreadJ destinations without interrupting browsing.
2. As a Windows client user on a compact 700 DIP window, I want the new toolbar button to stay compact and icon-only with a clear tooltip and accessible name, so that the top navigation bar never overflows or feels crowded.
3. As a League of Legends player using the Windows client, I want to scan the 「轮换先知」 WeChat Mini Program QR code directly inside the toolbar flyout, so that I can immediately check Mythic Shop rotations, Chroma splash arts, TFT Shop, and Sanctum info on my phone.
4. As a Windows client user in Dark mode or High Contrast mode, I want the Mini Program QR code to always sit inside a white rounded quiet-zone container, so that WeChat on my phone can scan it reliably regardless of my Windows theme.
5. As a Windows client user who prefers searching in WeChat instead of scanning a QR code, I want a one-click button to copy the exact Mini Program name 「轮换先知」, so that I do not have to type it manually.
6. As a Windows client user who clicks the copy button inside the toolbar flyout or the About dialog, I want the button label itself to switch inline to 「已复制」 for about two seconds before resetting, so that I get immediate confirmation even when overlays would obscure a bottom toast.
7. As a Windows client user, I want direct links to 面包集主站 and 壁纸官网 in the lower section of the toolbar flyout with concise descriptions, so that I understand what each site offers before opening my browser.
8. As a Windows client user hovering over the 面包集主站 or 壁纸官网 links, I want the tooltip to show the clean canonical domain instead of a long tracking query string, so that the link looks clean and trustworthy.
9. As a Windows client user opening the About dialog, I want an 「官方与小程序」 section placed between Updates and Sponsors containing 面包集主站, 壁纸官网, and an expanded 「轮换先知」 QR card, so that all official BreadJ destinations are easy to find in one archive.
10. As a Windows client user opening the Help dialog and clicking the Website card, I want my browser to open 壁纸官网 rather than GitHub Releases, so that the entry matches its label and description.
11. As a Windows client user viewing the client in English (`en-US`), I want all three official destinations (面包集主站, 壁纸官网, and 「轮换先知」 WeChat Mini Program) to remain visible with natural English descriptions, so that switching UI language never hides features.
12. As an English-UI user clicking the copy button for the Mini Program, I want the clipboard to still receive the exact Chinese name 「轮换先知」, so that pasting it into WeChat search actually finds the Mini Program.
13. As a Windows client user browsing offline or on a restricted network, I want the QR code and official entry labels to render immediately without waiting on any remote config request, so that the flyout and About page feel instantaneous and never fail to load.
14. As a Windows client user who relies on keyboard navigation or screen readers, I want the toolbar button, flyout actions, About cards, and copy buttons to have proper tooltips, accessible names, and keyboard focus order, so that every destination is usable without a mouse.
15. As a Windows client user, I want official BreadJ destinations kept clearly separate from third-party Sponsor links, so that I can distinguish first-party products from partner sponsorships.
16. As a Windows client user who values a distraction-free wallpaper app, I want zero startup popups, zero promotional banners in the gallery, and zero extra top-level navigation tabs for cross-promotion, so that wallpapers remain the focal point.
17. As a product operator analyzing web traffic, I want clicks from the Windows client to 面包集主站 and 壁纸官网 to carry `utm_source=breadj_windows`, `utm_medium=client`, and placement-specific `utm_content` values (`toolbar`, `about`, `help`), so that I can measure which placement converts best without building a custom client telemetry endpoint.
18. As a product operator analyzing WeChat Mini Program acquisition, I want the Windows client to embed only the `from=win_client` permanent QR code, while 壁纸官网 embeds `from=wallpaper_site` and 面包集主站 embeds `from=main_site`, so that Mini Program channel analytics accurately separate desktop client, official website, and main site traffic.
19. As a product operator protecting installed clients from broken links, I want the Windows client to avoid hardcoding any unverified `#小程序://...` short link that might expire after 30 days, so that older installations never ship a dead copy button.
20. As a PC browser visitor to 壁纸官网 or 面包集主站, I want a lightweight entry that opens a QR modal for 「轮换先知」 with a one-line explanation and one-click name copy, so that I can jump to the Mini Program from the web without visual clutter.
21. As a mobile browser or WeChat in-app browser visitor to 壁纸官网 or 面包集主站, I want the 「轮换先知」 QR image to support long-press recognition alongside a one-click copy button without requiring WeChat JS-SDK open-tag authentication, so that opening the Mini Program works reliably across all mobile browsers.

## Implementation Decisions

- **产品边界与标准术语**：
  - 明确区分三个独立官方目标端，所有文案与模块命名统一沿用术语表：
    - **壁纸官网**：规范基址 `https://wallpaper.breadj.com/`，定位为桌面客户端介绍、最新版本下载与更新说明。
    - **面包集主站**：规范基址 `https://www.breadj.com/`（直连 `www` 子域，规避裸域跳转与证书风险），定位为英雄联盟高清原画、光影导航与更多玩家工具。
    - **微信小程序（「轮换先知」）**：面向英雄联盟玩家的微信小程序，侧重神话商城轮换、臻彩原画、云顶商城与圣堂等信息查询，而非手机壁纸同步端。
  - 自有官方生态入口与第三方赞助商模块完全隔离，不并入现有赞助链接控件，也不移除或改动现有赞助按钮与页面。

- **静态托管与统一链接归因模块**：
  - 所有官方基址、小程序固定搜索名称（`轮换先知`）与 UTM 归因构造逻辑统一收口在公共层（`Lively.Common`），零远端配置请求、零客户端点击上报接口。
  - 对外提供清晰的双视图输出：
    - **干净展示地址**：用于界面 Tooltip 悬停提示（不含查询参数）。
    - **归因跳转地址**：根据触发位置枚举（`toolbar` / `about` / `help`）附加标准参数 `utm_source=breadj_windows&utm_medium=client&utm_content=<placement>`，确保不产生重复参数且输出合法 HTTPS URI。
  - 在未确认 `#小程序://轮换先知/3Nczky3d9paZWsu` 为永久有效短链之前，公共层与界面层均不写入该短链，仅使用「太阳码 + 复制小程序名 `轮换先知`」。

- **太阳码图像资产规范化**：
  - 将 Windows 客户端专属太阳码（`from=win_client`，`430×430`）按其真实 JPEG 字节编码零重压缩引入 WinUI 静态资源目录，统一扩展名为 `.jpg` 以消除扩展名与编码不一致风险，并设置合理的解码像素宽度以控制内存占用。
  - 无论系统处于浅色、深色还是高对比度主题，太阳码均放置在带充足四周留白的纯白圆角容器内呈现，确保手机微信扫码识别率。

- **Windows 客户端三处界面接入**：
  - **主窗口右上角工具栏入口**：在现有赞助按钮旁、分隔线之前新增无字紧凑图标按钮（采用 Fluent 2 原生二维码字形，配置 Tooltip 与无障碍名称）。点击展开继承默认浮层样式、宽度 `320 DIP`（与账号浮层视觉宽度一致）的 `Flyout`：
    - 上半区：小程序码展示块（白底留白太阳码 + 标题 + 一句话功能简介 + 「复制名称」按钮）。
    - 分割线。
    - 下半区：两行紧凑 Fluent 2 跳转行（**面包集主站**、**壁纸官网**），左侧使用 Fluent 2 原生图标，右侧外链箭头，悬停显示干净域名，点击在默认浏览器打开 `utm_content=toolbar` 归因地址。
  - **「关于」页归档**：在「版本与更新」分组之后、「支持与赞助」分组之前新增「官方与小程序」分组，包含**面包集主站**与**壁纸官网**两张原生设置卡片（跳转携带 `utm_content=about`），以及一张默认展开的原生展开卡片呈现「轮换先知」太阳码、简介与「复制名称」按钮。
  - **「帮助」页修复**：将现有「网站」设置卡片的点击目标从 GitHub Releases 修正为**壁纸官网**（跳转携带 `utm_content=help`），同步核对其中英文描述与干净域名 Tooltip。
  - **共享小程序展示组件与就地复制反馈**：工具栏浮层与「关于」页两处均展示小程序码与复制动作，满足跨 ≥ 2 处复用原则，可将小程序码展示与复制状态机收敛为独立共享控件；点击「复制名称」后写入剪贴板 `轮换先知`，按钮文案就地切换为「已复制」并保持约 2 秒后恢复，组件卸载时取消未完成的恢复计时器，避免跨页/弹窗遮挡与内存泄漏。

- **双语资源与 Fluent 2 视觉一致性**：
  - 所有新增标题、副文案、按钮标签、Tooltip 与无障碍名称成对维护于简体中文与英文资源表；英文界面保留全部三个入口并展示自然英文说明，小程序标题保留中文原名（`轮换先知 (WeChat Mini Program)`），复制内容始终固定为 `轮换先知`。
  - 入口卡片图标优先采用 Fluent 2 原生图标，自动适配浅色、深色与高对比度三套主题；零硬编码色值，严格遵循客户端 UI 硬性规范。

- **跨仓落地规范（壁纸官网与面包集主站）**：
  - **壁纸官网**与**面包集主站**各自引入独立渠道太阳码（分别对应 `from=wallpaper_site` 与 `from=main_site`，按真实 `.jpg` 格式保存，严禁复用 `from=win_client`）。
  - 网页端统一采用「轻量入口触发二维码弹窗 + 手机端可长按识别 + 一键复制 `轮换先知`」模式，不引入依赖认证服务号的微信 JS-SDK 开放标签。
  - 若后续确认 `#小程序://轮换先知/3Nczky3d9paZWsu` 为永久短链，可在网页端与客户端增量增加「复制微信链接」辅助动作，无需改动整体架构。

## Testing Decisions

好测试只验证外部可观测行为（归因链接输出、干净展示域名、复制内容与状态反馈、静态规范合规、实机三主题扫码与跳转结果），不绑定内部私有实现细节。本特性复用仓库现有接缝，不新增测试框架或额外测试项目：

1. **生态链接归因与配置契约自检接缝（复用 `Lively.Common.Services.Checks` 控制台自检，参照现有环境解析、更新清单与在线壁纸 URL 解析自检模式）**：
   - 验证**面包集主站**与**壁纸官网**在 `toolbar`、`about`、`help` 三种位置下生成的归因地址均具备正确的 `utm_source`、`utm_medium`、`utm_content` 且为合法 HTTPS URI、无重复参数；
   - 验证干净展示地址不含查询串；
   - 验证小程序固定复制名称为 `轮换先知`，且不包含未确认永久有效期的 `#小程序://...` 短链。
2. **WinUI 界面静态门禁与构建暂存校验接缝（复用 UI 规范检查脚本与 `Debug / x64` 解决方案构建）**：
   - 运行全仓 UI 静态规范检查确认 0 违规（无硬编码色值、浮层样式继承正确、双语资源键成对）；
   - 验证解决方案构建成功、核心自动暂存日志输出 `[PluginStage] SHA-256 verified`，且规范化后的 `.jpg` 太阳码随包出现在运行产物中。
3. **Windows 客户端实机四维走查接缝（复用仓库 F5 验收基线）**：
   - 在 `700 DIP` 最小窗与常用大窗、`100% / 200%` 缩放、`浅色 / 深色 / 高对比度` 三主题下逐项验证：工具栏按钮无挤压、浮层与「关于」页无横向滚动、白底留白太阳码经真机微信扫码可正常进入「轮换先知」（`from=win_client`）、点击「复制名称」剪贴板正确写入 `轮换先知` 且按钮就地切为 `已复制` 并在约 2 秒后恢复、中英文切换完整生效、以及工具栏 / 关于 / 帮助三处网页链接均打开对应正确地址（确认「帮助 → 网站」不再打开 GitHub Releases）。
4. **跨仓网页端验收接缝（在壁纸官网与面包集主站仓库实施时执行）**：
   - 验证**壁纸官网**仅打包 `from=wallpaper_site` 太阳码、**面包集主站**仅打包 `from=main_site` 太阳码，且 PC 端微信扫码与手机端长按识别、一键复制均可正常完成。

## Out of Scope

- 在本次 Windows 客户端任务中直接修改**壁纸官网**或**面包集主站**的外部代码仓库（这两个仓库按本规格中的跨仓规范另行实施）。
- 在 Windows 客户端静态硬编码有效期未确认的 `#小程序://轮换先知/3Nczky3d9paZWsu` 短链。
- 在 `api.breadj.com` 新增客户端点击埋点上报接口或远程动态下发推广配置接口。
- 微信 JS-SDK 开放标签接入或依赖认证服务号的 H5 直拉小程序能力。
- 启动弹窗广告、顶部常驻推广横幅、在线壁纸/本地库画廊插卡，或新增主导航标签页。
- 修改、合并或移除现有的第三方赞助商按钮与赞助商展示列表。

## Further Notes

- **三张已核验的渠道太阳码源素材**（均已实测为 `430×430`、实际二进制编码为 JPEG `FF D8 FF E0`，落入各仓时建议按真实 `.jpg` 零重压缩保存）：
  - Windows 客户端（`from=win_client`，93,386 字节）：`C:\Users\54990\Pictures\轮换先知（from=win_client）.png`
  - **壁纸官网**（`from=wallpaper_site`，95,285 字节）：`C:\Users\54990\Pictures\轮换先知（from=wallpaper_site）.png`
  - **面包集主站**（`from=main_site`，91,343 字节）：`C:\Users\54990\Pictures\轮换先知（from=main_site）.png`
- **微信直达短链后续增强备忘**：当前已知短链 `#小程序://轮换先知/3Nczky3d9paZWsu` 尚未确认是否为永久有效短链。如后续在微信公众平台或服务端确认其为永久有效短链，可在后续小版本中将桌面端/网页端的复制操作升级或补充为「复制微信直达链接」（提示粘贴到微信聊天窗口发送即可直接点开）。
