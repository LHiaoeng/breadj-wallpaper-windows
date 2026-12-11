# 账号浮层 UI 设计与实施说明

状态：已按「Windows 11 Fluent 2 原生账号浮层 + 独立 `ContentDialog` 改密」方案更新设计与实现。适用范围：Windows WinUI 账号入口、浮层及修改密码 / 退出登录确认弹窗。尺寸均为有效像素（DIP），线框表达结构，不代表最终像素截图。

新增 UI 须遵守[Windows 客户端 UI 通用设计规范](windows-ui-guidelines.md)；下文规定账号浮层的视觉层级、组件规格、交互边界与状态语义。

## 上游 Windows UI 规范与本组件取舍

- [Flyout 与 Dialog](https://learn.microsoft.com/en-us/windows/apps/develop/ui/controls/dialogs-and-flyouts/)：Flyout 属于轻量临时浮层，点击外部或切换窗口即自动关闭（light-dismiss），适合承载身份概览、游客引导和短路径操作菜单；**修改密码**属于多字段敏感表单（用户常需切到密码管理器复制密码），必须移出 Flyout，改为原生模态 `ContentDialog`，并在打开任何 `ContentDialog`（改密、退出确认）前先关闭 Flyout，彻底消除浮层与弹窗双层堆叠。
- [菜单与上下文菜单](https://learn.microsoft.com/en-us/windows/apps/develop/ui/controls/menus-and-context-menus)：已登录操作采用 Windows 11 原生 Fluent 2 菜单行节奏（40 DIP 行高、`16px` Segoe Fluent Icons、无多余图标方块底块、危险操作前加内缩分隔线），既与系统设置 / Microsoft Store 账号浮层一致，又能让禁用态自动降不透明度。
- [滚动控件](https://learn.microsoft.com/en-us/windows/apps/develop/ui/controls/scroll-controls)：禁止横向滚动，所有状态、用户名和错误文案在受约束宽度内自动换行；`FlyoutPresenter` 显式继承 `DefaultFlyoutPresenterStyle` 并应用 `OverlayCornerRadius`，默认宽 320 DIP（范围 288–344 DIP）。
- [排版](https://learn.microsoft.com/en-us/windows/apps/design/signature-experiences/typography)与[设计原则](windows-ui-guidelines.md)：身份名使用 `BodyStrongTextBlockStyle`（15px），副标题以 `CaptionTextBlockStyle` + `TextFillColorSecondaryBrush` 呈现状态与价值说明，减少多余装饰胶囊；浅色、深色与高对比度均由语义令牌自动适配。

## 设计方向与主题令牌（`Styles/Tokens.xaml` & `Styles/Buttons.xaml`）

设计北极星：**克制耐看的 Windows 11 原生 Fluent 2 账号浮层**。让原生浮层材质呼吸，仅保留一个温暖的品牌视觉锚点：

1. **去重装饰的身份头部**：移除满宽渐变底色与绿色状态胶囊，头部使用透明背景直接承载在原生 `DefaultFlyoutPresenterStyle` 表面上。已登录态以 `44×44` 圆形品牌渐变头像（`BrandAvatarGradientBrush` + Unicode 安全的 `AccountInitial`）配合右下角 `12×12` 带底色描边在线绿点环（`SolidBackgroundFillColorBaseBrush` + `SystemFillColorSuccessBrush`）作为唯一暖色焦点；游客态使用中性 `SubtleFillColorSecondaryBrush` 圆底与 `&#xE77B;` 图标。
2. **语义副标题替代状态胶囊**：标题下方以单行柔和次级文案直述状态与价值（已登录：`已登录 · 云端收藏已同步`；未登录：`未登录 · 公开壁纸免费使用`；等待态：`等待浏览器登录` / `等待浏览器注册`）。
3. **主次分明的游客引导**：1–2 句精简价值说明 + 全宽 `AccentButtonStyle` 主按钮（`通过浏览器登录` / 失败后为 `重试`）+ 底部居中的轻量行内 `HyperlinkButton`（`还没有账号？ 注册账号`；注册失败进入重试态时自动切换为 `改用已有账号登录`）。仅在警告/错误/成功时显示内联 `InfoBar`，避免幽灵留白。
4. **Win11 原生菜单行**：已登录操作区移除 `32×32` 图标磁贴，采用 `40 DIP` 行高、`16px` 图标与 `12 DIP` 图文间距；`修改密码` 与 `退出登录` 之间以 1px 内缩分隔线（`Margin="10,4"`）隔离；`退出登录` 使用 `BreadJMenuDestructiveRowButtonStyle`（`Styles/Buttons.xaml`），确保悬停态保留 `SystemFillColorCriticalBrush` 警示色且 `IsBusy` 禁用态自动降至 `0.45` 不透明度。
5. **独立 `ContentDialog` 修改密码**：点击「修改密码」先隐藏 Flyout，再打开原生 `ContentDialog`（内容宽 340 DIP）。新密码框下方常驻规则说明（`8–64 位，至少包含字母和数字`，`MaxLength=64`）；支持 `Enter` 键跳转至确认框并触发提交、`Esc` 取消；采用「失焦/提交时校验、修改满足后即时消错」策略（必填项非空即可点击提交，避免静默置灰按钮，校验不通过时就地提示原因并聚焦对应输入框）；提交中显示 2px 进度条并锁定输入；服务端失败时保留弹窗并透传语义化错误（`400/422` 展示后端具体业务消息、`401` 切警告态提示会话过期并锁定继续提交、网络异常给明确连接提示）；关闭时清空密码字段；改密成功后自动关闭弹窗、重新展开账号浮层并进入浏览器重授权等待态。

> 局部令牌与样式：`BrandAvatarGradientBrush` 与 `BrandAvatarForegroundBrush` 定义于 `Styles/Tokens.xaml`（覆盖 `Default`、`Light`、`HighContrast` 三套主题）；`BreadJMenuDestructiveRowButtonStyle` 与 `BreadJDestructiveButtonStyle` 定义于 `Styles/Buttons.xaml`。

## 目标与边界

让使用者打开浮层后一眼看清账号身份、同步状态与当前唯一主动作。公开壁纸对游客开放；登录主要用于跨端同步个人收藏。

沿用现有账号服务、浏览器 OAuth 授权、收藏续接、改密与退出流程；自主注册通过系统浏览器承载的注册页面完成，仍不提供找回密码。若视觉细节与安全/账号行为冲突，以账号语义和 [GLOSSARY](../../GLOSSARY.md)、[ADR 0002](../adr/0002-customer-accounts-with-admin-provisioning.md)、[ADR 0003](../adr/0003-windows-client-api-environments.md)、[ADR 0004](../adr/0004-unique-initial-password-without-forced-change.md)、[ADR 0005](../adr/0005-client-self-registration.md) 为准。

### 组件样式规格

下表数值均为 DIP。按钮与密码输入框沿用 WinUI 默认交互反馈（悬停、按下、禁用、焦点框）。

| 元素 | 几何与间距 | 视觉处理 |
| --- | --- | --- |
| Flyout 外框 | `Width=320`（`MinWidth=288`，`MaxWidth=344`，`MaxHeight=560`），`Padding=0` | 继承 `DefaultFlyoutPresenterStyle` + `OverlayCornerRadius`，保留系统圆角与阴影 |
| 身份头部区 | `Padding="16,16,16,14"`，列间距 `12` | 透明底（直接透出原生浮层表面）；底部全宽 1px `DividerStrokeColorDefaultBrush` |
| 头像与在线环 | `44×44` 圆形（`CornerRadius=24`）；在线环 `12×12`（`Padding=2`、`CornerRadius=6`） | 已登录用 `BrandAvatarGradientBrush` + 18px 半粗首字母；游客用 `SubtleFillColorSecondaryBrush` + 图标 |
| 身份文字与副标题 | 姓名 `15px` `BodyStrongTextBlockStyle`（最多 2 行省略）；副标题 `CaptionTextBlockStyle` | 副标题用 `TextFillColorSecondaryBrush`，不再使用填充状态胶囊 |
| 游客正文区 | `Padding="16,12,16,14"`、`Spacing=12`；主按钮 `MinHeight=36` | 全宽 `AccentButtonStyle` 主 CTA + 居中轻量 `HyperlinkButton` 注册/切换入口 |
| 等待浏览器状态 | 顶部贴边 `2px` `ProgressBar`；正文 `Padding="16,14,16,16"`、`Spacing=12` | 头部不重复显示 `ProgressRing`；提供状态说明、待续接收藏提示与 `取消登录` 按钮 |
| 已登录菜单区 | 容器 `Padding="6,6,6,8"`、`Spacing=2`；行高 `40`、`Padding="10,0"` | 无图标底块，直接用 `16px` Segoe Fluent Icons + `12` 间距；`退出登录` 前加 `Margin="10,4"` 内缩分隔线 |
| 修改密码弹窗 | 原生 `ContentDialog`，内容宽 `340`，`Spacing=12` | 打开前先关闭 Flyout；含说明文案、双 `PasswordBox`（`MaxLength=64`）、常驻规则说明、就地校验提示、内联 `InfoBar` 语义错误与 `2px` 提交进度条 |

## 线框与状态

### 游客

```text
╭──────────────────────────────────╮
│  ╭───╮  壁纸账号                 │
│  │ 👤│  未登录 · 公开壁纸免费使用 │
│  ╰───╯                           │
├──────────────────────────────────┤
│  登录后可在不同设备间同步收藏，  │
│  浏览和使用公开壁纸无需登录。    │
│                                  │
│  [        通过浏览器登录        ]│  ← AccentButtonStyle (36 DIP)
│         还没有账号？ 注册账号     │  ← 轻量 HyperlinkButton
╰──────────────────────────────────╯
```

点击「通过浏览器登录」或「注册账号」启动系统浏览器 OAuth 授权；注册使用 `intent=register`。会话过期、取消或失败时以内联语义 `InfoBar`（警告/错误）提示并将主按钮切换为「重试」（沿用最近一次意图）；注册失败进入重试态时，底部链接自动切换为「改用已有账号登录」避免锁死在单一意图；改密重授权与会话过期恢复自动重置为登录意图。

### 等待浏览器登录或注册

```text
╭──────────────────────────────────╮
│  ╭───╮  壁纸账号                 │
│  │ 👤│  等待浏览器登录           │
│  ╰───╯                           │
├══════════════════════════════════┤  ← 2px 贴边 Indeterminate ProgressBar
│  请在系统浏览器中完成登录。      │
│  登录后将继续刚才的收藏操作。    │  ← 仅有待续接收藏时显示
│  [           取消登录           ]│
╰──────────────────────────────────╯
```

关闭浮层不取消授权；重新打开继续显示等待状态。loopback 回调等待上限为 5 分钟。

### 已登录

```text
╭──────────────────────────────────╮
│  ╭───╮  test2                    │  ← 44×44 暖橘渐变头像 + 在线绿点环
│  │ T●│  已登录 · 云端收藏已同步   │
│  ╰───╯                           │
├──────────────────────────────────┤
│   🔑  修改密码                   │  ← 40 DIP Fluent 2 原生菜单行
│  ──────────────────────────────  │  ← 1px 内缩分隔线
│   ↪   退出登录                   │  ← BreadJMenuDestructiveRowButtonStyle
╰──────────────────────────────────╯
```

点击「退出登录」先隐藏 Flyout 再弹出原生确认 `ContentDialog`；退出调用现有流程，若服务端撤销或本地凭据清理存在 `Warning` / `Error`，自动重新展开浮层并在操作区上方以 `InfoBar` 如实展示结果。

### 修改密码（原生 `ContentDialog`）

```text
╭────────────────────────────────────────╮
│  修改密码                              │
│                                        │
│  更新密码后将打开浏览器重新登录，以刷新 │
│  本机授权。                            │
│                                        │
│  新密码                                │
│  [ 输入新密码                       ]  │
│  8–64 位，至少包含字母和数字           │  ← 常驻规则说明（Caption）
│                                        │
│  确认新密码                            │
│  [ 再次输入新密码                   ]  │
│  密码需为 8–64 位，且至少包含字母和数字。│  ← 失焦/提交不通过时就地显示
│                                        │
│                   [ 更新密码 ] [ 取消 ]│
╰────────────────────────────────────────╯
```

点击「修改密码」先关闭 Flyout 再打开 `ContentDialog`；切到密码管理器不会导致弹窗关闭或输入丢失。弹窗关闭时强制清空两处密码框；改密成功后关闭弹窗、自动展开浮层并启动浏览器重新授权。

## 实施入口

1. `src/Lively/Lively.UI.WinUI/Styles/Buttons.xaml`：新增 `BreadJMenuDestructiveRowButtonStyle`，提供原生菜单行悬停、警示前景与禁用态降不透明度反馈。
2. `src/Lively/Lively.UI.Shared/Services/ClientAccountService.cs`：新增继承自 `HttpRequestException` 的 `ClientAccountApiException`，并在 `EnsureBusinessSuccessAsync` 中先解析服务端 JSON 业务 `code` / `message` 再抛出，避免非 2xx 响应吞掉后端校验原因。
3. `src/Lively/Lively.UI.Shared/ViewModels/ClientAccountViewModel.cs`：维护 `AccountSubtitleText`、`IsHeaderSpinnerVisible` 与与后端对齐的 `IsPasswordPolicySatisfied`（8–64 位且含字母和数字），拆分 `SubmitPasswordChangeAsync` 与 `BeginPostPasswordChangeReauthorizeAsync`，并按 `401` / `400` / 网络异常分层映射改密错误。
4. `src/Lively/Lively.UI.WinUI/Views/MainWindow.xaml` 与 `MainWindow.xaml.cs`：配置 `ClientAccountFlyout` 继承 `DefaultFlyoutPresenterStyle`、宽 320 DIP 且保留 `OverlayCornerRadius`，暴露 `ShowClientAccountFlyout()` 与 `HideClientAccountFlyout()` 防止浮层与弹窗叠加。
5. `src/Lively/Lively.UI.WinUI/Views/Pages/ClientAccountView.xaml` 与 `ClientAccountView.xaml.cs`：落地去重装饰头部、轻量游客引导、2px 贴边进度条、Win11 原生菜单行，以及独立 `ContentDialog` 改密（含常驻规则说明、失焦/提交校验与语义错误 `InfoBar`）和退出确认交互。
6. `src/Lively/Lively.UI.WinUI/Strings/{zh-CN,en-US}/Resources.resw`：同步维护中英文副标题、按钮文案、改密规则说明与错误提示键。

## 验收

- 运行 `powershell -ExecutionPolicy Bypass -File scripts/check-ui-guidelines.ps1 -All` 退出码为 `0`（零硬编码色值、零 `<Style.Resources>`、圆角合规、中英文 `.resw` 键一致）。
- 编译 `Lively.UI.WinUI`（Debug / x64）零错误通过。
- 在深色 / 浅色 / 高对比度主题，以及 700 DIP 最小窗口、100% / 200% 缩放下目检游客、等待登录或注册、已登录（含短名/长名/中文/英文用户名）、修改密码弹窗（含切窗口保活、常驻规则提示、Enter 跳转/提交、规则不符/不一致就地校验与聚焦、后端 `400`/`401`/断网错误透传留窗、成功后自动重授权）与退出登录确认（含 Flyout 先关再弹窗、正常与异常状态提示）。
