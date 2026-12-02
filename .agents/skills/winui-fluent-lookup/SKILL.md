---
name: winui-fluent-lookup
description: Discover the latest Fluent 2 / WinUI 3 Gallery and Windows Community Toolkit controls, fetch verified XAML/C# usage, and validate APIs against this repo's installed packages. Use when choosing WinUI controls, checking whether a Fluent 2 component exists, inspecting control properties, or looking up default WinUI styles.
---

# WinUI 3 / Fluent 2 组件发现与最佳实践选型

用 `winapp` CLI 实时查最新控件目录、官方示例与项目实际 API 表面，不凭记忆猜控件名或属性。

## 1. 发现最新 Fluent 2 / Toolkit 控件并拉取官方用法

`winapp find-ui` 内置并联网同步 **WinUI 3 Gallery** 与 **Windows Community Toolkit** 全量官方控件（勿传 `--source reactor`，那是 C# MVU 语法）：

```powershell
# 查看全部可选控件与场景 ID（需要强制拉最新列表时加 --refresh）
winapp find-ui --list

# 按交互需求检索候选控件（如 "teaching tip"、"settings card"、"segmented"、"info badge"）
winapp find-ui "<需求关键词>" --max 5 --json

# 拉取指定场景的真实 XAML / C# 代码与前置依赖
winapp find-ui --id <scenario-id> --json
```

## 2. 按本项目实际依赖核对可用性与属性（防幻觉）

所有命令固定指向本仓库 WinUI 项目目录 `src/Lively/Lively.UI.WinUI`（基于实际还原的 NuGet / Windows App SDK 1.7 元数据）：

```powershell
# 查看本项目已安装的 UI/Toolkit 包（选到未装的 Toolkit 子包前须先找已装替代，不擅自加包）
winapp find-api --project-dir src/Lively/Lively.UI.WinUI packages --json

# 批量查询候选控件的属性、事件、方法与注释
winapp find-api --project-dir src/Lively/Lively.UI.WinUI members <ControlA> <ControlB> --json

# 写 XAML 前批量校验属性是否存在（不存在会非零退出并给相近提示）
winapp find-api --project-dir src/Lively/Lively.UI.WinUI check-property <Control> <Prop1> <Prop2> --json
```

## 3. 查默认样式与主题资源 Key

需要 `BasedOn` 继承原生样式（如 `DefaultFlyoutPresenterStyle`）或核对系统画刷名时，按顺序查两处事实源：
1. 本仓库品牌令牌与公共样式：`src/Lively/Lively.UI.WinUI/Styles/Tokens.xaml`、`Buttons.xaml`、`Surfaces.xaml`。
2. 本机 NuGet 缓存中当前 SDK 版本对应的 `generic.xaml`（例如 `$env:USERPROFILE\.nuget\packages\microsoft.windowsappsdk\*\lib\...\Themes\generic.xaml`）。

## 4. 最佳实践选型判断（4 级顺位）

在 `find-ui` 返回的候选中按以下顺序拍板，满足即可止步：

1. **WinUI 3 原生控件优先**：系统内置控件能满足语义（如 `InfoBar`、`TeachingTip`、`ContentDialog`、`NavigationView`、`BreadcrumbBar`、`AutoSuggestBox`、`NumberBox`、`ToggleSwitch`、`ProgressBar`、`InfoBadge`、`Expander`），直接选用。
2. **本项目已装 Toolkit 控件次之**：复用已安装的 `SettingsCard`、`SettingsExpander`、`Segmented`、`WrapPanel` 等；若命中未安装的 Toolkit 子包，优先用第 1 级原生组合替代，确有刚需再由用户确认引入新包。
3. **品牌化走纯 `Style`，不额外套 `UserControl`**：外观微调复用或沉淀到 `Styles/Tokens.xaml`、`Buttons.xaml`、`Surfaces.xaml`。
4. **共享业务组件最后**：仅原生确有缺口时复用仓库 4 个共享 `UserControl`（`WallpaperFilterBar`、`StatusPlaceholder`、`OnlineWallpaperCard`、`ActionToastBar`）；仅在跨 **≥ 2 页复用**或具备独立状态机时才新建 `UserControl`。

## 完成标准

- 所选控件已通过 `winapp find-ui` 核对官方推荐用法，并通过 `winapp find-api` 确认类型与关键属性存在于本项目当前 SDK / Toolkit 版本中；
- 符合 `docs/design/windows-ui-guidelines.md` 约束，并通过 `scripts/check-ui-guidelines.ps1`。
