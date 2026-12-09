# 账号浮层 UI 设计与实施说明

状态：已按「Fluent 2 品牌资料卡片」方案更新设计说明、自主注册入口与界面实现，用户本地测试通过。适用范围：Windows WinUI 账号入口及其浮层。尺寸均为有效像素（DIP），线框表达结构，不代表最终像素截图。

新增 UI 须遵守[Windows 客户端 UI 通用设计规范](windows-ui-guidelines.md)；下文规定账号浮层的品牌表面、组件规格、状态语义与例外说明。

## 上游 Windows UI 规范与本组件取舍

- [Flyout 与 Dialog](https://learn.microsoft.com/en-us/windows/apps/develop/ui/controls/dialogs-and-flyouts/)：Flyout 适合短暂、就近的补充信息和操作，可点外部或按 Esc 关闭。`FlyoutPresenter` 显式基于 `DefaultFlyoutPresenterStyle` 并应用 `OverlayCornerRadius`，保留 Windows 11 原生圆角与浮层阴影。
- [菜单与上下文菜单](https://learn.microsoft.com/en-us/windows/apps/develop/ui/controls/menus-and-context-menus)：账号浮层既包含品牌资料头、状态胶囊和等待/改密交互，又包含操作菜单，因此以 `Flyout` 承载资料卡片，并将已登录操作呈现为 46 DIP 高度的圆角图标磁贴行。
- [滚动控件](https://learn.microsoft.com/en-us/windows/apps/develop/ui/controls/scroll-controls)：禁止横向滚动，所有状态、用户名和错误文案在受约束宽度内自动换行；`FlyoutPresenter` 默认宽 320 DIP（范围 288–344 DIP）。
- [排版](https://learn.microsoft.com/en-us/windows/apps/design/signature-experiences/typography)与[设计原则](windows-ui-guidelines.md)：身份名使用 `BodyStrongTextBlockStyle`（16px），状态以语义胶囊（`SystemFillColorSuccessBackgroundBrush` + 在线圆点 + 文字，不单靠颜色）区分，辅助文案使用 `CaptionTextBlockStyle`；浅色、深色与高对比度分别提供主题令牌。

## 设计方向与主题令牌（`Styles/Tokens.xaml`）

设计北极星：**现代 Windows 11 × 面包集品牌资料卡片**。摆脱传统生硬白框菜单感，同时保持克制耐看：

1. **暖橘品牌渐变头部**：头部背景使用语义令牌 `BrandHeaderGradientBrush`，在浅色/深色模式下呈现面包集 v1.4 暖橙柔光（`#D66912` / `#FFF6E8` 系列微渐变），高对比度模式下自动退回 `SystemColorWindowColor`。
2. **品牌渐变首字母头像**：已登录态使用 `48×48` 圆形品牌渐变头像（`BrandAvatarGradientBrush` + Unicode 安全的 `AccountInitial`），右下角嵌带底色描边的 12px 在线绿点环（`SolidBackgroundFillColorBaseBrush` + `SystemFillColorSuccessBrush`）；未登录/无用户名态使用柔和品牌底圆框（`BrandSubtleFillBrush`）配账号字形 `&#xE77B;` 和 `BrandForegroundBrush`。
3. **语义状态胶囊**：已登录展示 `在线圆点 + 已登录` 绿色语义胶囊；游客/等待态展示 `SubtleFillColorSecondaryBrush` 中性状态胶囊。
4. **图标磁贴操作行**：已登录操作采用 `46 DIP` 整行点击区，左侧 `32×32` 圆角底块图标（修改密码用 `SurfaceActionTileBackgroundBrush`，退出登录用 `SystemFillColorCriticalBackgroundBrush`），提升操作层次与辨识度。
5. **无幽灵留白的状态切换**：所有内联 `InfoBar` 同时绑定 `IsOpen` 与 `Visibility`（`HasBannerStatus`），未产生错误/警告/成功横幅时不占用垂直空隙；等待浏览器登录时顶部显示轻量不确定进度条（`ProgressBar`）。

> 局部颜色令牌说明：`BrandHeaderGradientBrush`、`BrandAvatarGradientBrush`、`BrandAvatarForegroundBrush`、`BrandSubtleFillBrush`、`BrandForegroundBrush` 和 `SurfaceActionTileBackgroundBrush` 统一定义于 `Styles/Tokens.xaml`，已覆盖 `Default`（深色）、`Light`（浅色）和 `HighContrast`（高对比度）三套 `ThemeDictionaries`。

## 目标与边界

让使用者打开浮层后立即看清账号身份、在线状态与当前主动作。公开壁纸对游客开放；登录主要用于跨端同步个人收藏。

沿用现有账号服务、浏览器 OAuth 授权、收藏续接、改密与退出流程；自主注册通过系统浏览器承载的注册页面完成，仍不提供找回密码。若视觉细节与安全/账号行为冲突，以账号语义和 [GLOSSARY](../../GLOSSARY.md)、[ADR 0002](../adr/0002-customer-accounts-with-admin-provisioning.md)、[ADR 0003](../adr/0003-windows-client-api-environments.md)、[ADR 0004](../adr/0004-unique-initial-password-without-forced-change.md)、[ADR 0005](../adr/0005-client-self-registration.md) 为准。

### 组件样式规格

下表数值均为 DIP。按钮与密码输入框沿用 WinUI 默认交互反馈（悬停、按下、禁用、焦点框）。

| 元素 | 几何与间距 | 视觉处理 |
| --- | --- | --- |
| Flyout 外框 | `Width=320`（`MinWidth=288`，`MaxWidth=344`，`MaxHeight=560`），`Padding=0` | 继承 `DefaultFlyoutPresenterStyle` + `OverlayCornerRadius`，保留系统圆角与阴影 |
| 身份头部区 | `Padding="18,18,16,16"`，列间距 `14` | `BrandHeaderGradientBrush` 品牌渐变底；全宽 1px `DividerStrokeColorDefaultBrush` 分隔线 |
| 头像与在线环 | `48×48` 圆形（`CornerRadius=24`）；在线环 `12×12`（`Padding=2`） | 已登录用 `BrandAvatarGradientBrush` + 20px 半粗首字母；游客用 `BrandSubtleFillBrush` + 图标 |
| 身份文字与状态胶囊 | 姓名 `16px` `BodyStrongTextBlockStyle`；胶囊 `Padding="8,2"`、`CornerRadius=10` | 已登录为 `SystemFillColorSuccessBackgroundBrush` + 6px 绿点 + `SystemFillColorSuccessBrush` 文字 |
| 已登录操作行 | 容器 `Padding=10`、`Spacing=4`；行高至少 `46`、`Padding="10,6"` | 左侧 `32×32` 圆角底块（`CornerRadius=6`）+ 图标；`ControlCornerRadius` 圆角悬停表面 |
| 游客 / 等待 / 改密正文 | `Padding="16,14,16,16"`、`Spacing=12~14`；主按钮 `MinHeight=40` | 等待态顶部 3px `ProgressBar`；所有状态横幅用内联 `InfoBar` 表达语义 |
| 改密页头部与表单 | 头部 `Padding="8,10,16,10"`、`BrandHeaderGradientBrush`；返回键 `40×40` | 与主面板统一的品牌头部 + 全宽 1px 分隔线；密码不一致用图标 + `SystemFillColorCriticalBrush` |

## 线框与状态

### 游客

```text
╭──────────────────────────────────╮
│  ╭────╮                          │  ← BrandHeaderGradientBrush
│  │ 👤 │  壁纸账号                │
│  ╰────╯  [ 未登录 ]              │
├──────────────────────────────────┤
│  登录后可在不同设备查看收藏。    │
│  浏览和使用公开壁纸无需登录。    │
│                                  │
│  [          登录账号          ]  │  ← AccentButtonStyle
│  [          注册账号          ]  │  ← 默认次要按钮
╰──────────────────────────────────╯
```

点击「登录账号」或「注册账号」启动系统浏览器 OAuth 授权；注册使用 `intent=register`。会话过期、取消或失败时以内联语义 `InfoBar`（警告/错误）提示并提供「重试」，重试沿用最近一次意图；注册失败进入重试态时，次按钮自动切换为「登录账号」避免锁死在单一意图；改密重授权与会话过期恢复自动重置为登录意图。

### 等待浏览器登录或注册

```text
╭──────────────────────────────────╮
│  ╭────╮                          │
│  │ 👤 │  壁纸账号             ◌  │
│  ╰────╯  [ 等待浏览器登录/注册 ] │
├──────────────────────────────────┤
│  ══════════════════════════════  │  ← Indeterminate ProgressBar
│  请在系统浏览器中完成登录或注册。│
│  登录后将继续刚才的收藏操作。    │  ← 仅有待续接收藏时显示
│  [            取消            ]  │
╰──────────────────────────────────╯
```

关闭浮层不取消授权；重新打开继续显示等待状态。loopback 回调等待上限为 5 分钟。

### 已登录

```text
╭──────────────────────────────────╮
│  ╭────╮                          │  ← 48×48 暖橘渐变头像 + 在线环
│  │ T ●│  test2                   │
│  ╰────╯  [ ● 已登录 ]            │  ← 绿色语义状态胶囊
├──────────────────────────────────┤
│  [🔑]  修改密码               ›  │  ← 46 DIP 图标磁贴操作行
│  [↪]   退出登录                  │  ← 柔和红色图标底块 + 警示文字
╰──────────────────────────────────╯
```

退出调用现有流程；服务端撤销或本地凭据清理未确认时，在操作区上方以 `InfoBar`（`Success` / `Warning` / `Error`）如实展示结果。

### 修改密码

```text
╭──────────────────────────────────╮
│  ‹   修改密码                    │  ← 暖橘品牌渐变标题栏
├──────────────────────────────────┤
│  新密码                          │
│  [                            ]  │
│  确认新密码                      │
│  [                            ]  │
│  ⊗ 两次输入的新密码不一致。      │  ← 仅校验失败时显示
│  [          更新密码          ]  │
╰──────────────────────────────────╯
```

点击「修改密码」在同一浮层内切换；返回或关闭时清空两个密码框。改密成功后触发重新授权流程。

## 实施入口

1. `src/Lively/Lively.UI.WinUI/App.xaml`：在 `Default`、`Light`、`HighContrast` 中维护品牌头、头像与操作图标底块画刷。
2. `src/Lively/Lively.UI.Shared/ViewModels/ClientAccountViewModel.cs`：维护 `AccountInitial`、`HasAccountInitial`、`StatusSeverity`、`HasBannerStatus` 与 `HasPlainStatus`。
3. `src/Lively/Lively.UI.WinUI/Views/MainWindow.xaml`：配置 `ClientAccountFlyout` 继承 `DefaultFlyoutPresenterStyle`、宽 320 DIP 且保留 `OverlayCornerRadius`。
4. `src/Lively/Lively.UI.WinUI/Views/Pages/ClientAccountView.xaml`：落地资料卡片布局、状态胶囊、图标磁贴操作行与无幽灵留白的状态切换。
5. `src/Lively/Lively.UI.Shared/Services/ClientAccountService.cs` 与 `ClientAccountViewModel.cs`：通过 `intent=register` 复用 PKCE 注册事务，维护 `RegisterCommand`、`RetryCommand`、`IsRegisterActionVisible`、`IsSignInSecondaryActionVisible` 与最近一次授权意图。

## 验收

- 在深色 / 浅色 / 高对比度主题，以及 700 DIP 最小窗口、100% / 200% 缩放下目检游客、等待登录或注册、已登录（含短名/长名/中文/英文用户名）、修改密码（含不一致报错）状态：确认圆角、品牌渐变、头像居中、状态胶囊与操作行对齐自然，无横向滚动条、无文字截断。
- 验证登录与注册浏览器授权、`intent` 差异、待续接收藏、5 分钟回调等待、修改密码重授权与退出登录（含正常/部分异常）全部状态 `InfoBar` 语义准确。
- 按仓库规范编译 `Lively.sln`（Debug / x64）确认 `[PluginStage] SHA-256 verified`，再在运行实例中逐项验收。
