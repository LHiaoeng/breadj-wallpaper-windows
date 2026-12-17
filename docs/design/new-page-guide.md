# 新增页面与浮层开发指南

新增任何页面、弹窗或浮层时按以下 4 步执行。全部通用硬约束、微文案与 WinUI 3 避坑见 [Windows 客户端 UI 硬性规范](windows-ui-guidelines.md)（本指南不重复展开）。

## 第 1 步：选定页面原型（4 选 1，直接照样板页拼装）

| 页面原型 | 适用场景 | 标配结构 | 实时 XAML 样板（直接参照） |
| --- | --- | --- | --- |
| **1. 画廊列表页** | 专题、榜单、历史、媒体管理流 | `WallpaperFilterBar`（可选）+ 错误 `InfoBar` + 自适应 16:9 `GridView`（`OnlineWallpaperLayoutHelper`）+ `StatusPlaceholder` + `ActionToastBar` | [OnlineWallpaperView.xaml](../../src/Lively/Lively.UI.WinUI/Views/Pages/OnlineWallpaperView.xaml)、[FavoritesView.xaml](../../src/Lively/Lively.UI.WinUI/Views/Pages/FavoritesView.xaml)、[LibraryView.xaml](../../src/Lively/Lively.UI.WinUI/Views/Pages/LibraryView.xaml) |
| **2. 信息 / 设置卡片页** | 关于、赞助、帮助、设置子页、详情分组 | `ScrollViewer` + `BreadJBrandHeroCardStyle`（可选头卡）+ 分组标题 + 原生 `SettingsCard` / `SettingsExpander` | [AboutView.xaml](../../src/Lively/Lively.UI.WinUI/Views/Pages/AboutView.xaml)、[SponsorView.xaml](../../src/Lively/Lively.UI.WinUI/Views/Pages/SponsorView.xaml) |
| **3. 轻量浮层 / 对话框** | 账号卡、快捷编辑、危险确认 | `FlyoutPresenter` 继承 `DefaultFlyoutPresenterStyle` + `OverlayCornerRadius`；确认操作用 `ContentDialog` | [ClientAccountView.xaml](../../src/Lively/Lively.UI.WinUI/Views/Pages/ClientAccountView.xaml)、[MainWindow.xaml](../../src/Lively/Lively.UI.WinUI/Views/MainWindow.xaml) |
| **4. 全屏媒体舞台** | 大图/视频预览、独立播放器 | `MediaStageBackgroundBrush`（`RequestedTheme="Dark"`）+ 媒体叠层玻璃/胶囊按钮 | [OnlineWallpaperPreviewWindow.xaml](../../src/Lively/Lively.UI.WinUI/Views/OnlineWallpaperPreviewWindow.xaml) |

## 第 2 步：Fluent 2 原生组件优先选型（4 级顺位）

不确定有哪些 Fluent 2 控件可选、怎么写 XAML 或某属性在当前版本是否存在时，按 [winui-fluent-lookup](../../.agents/skills/winui-fluent-lookup/SKILL.md) 实时检索（不凭记忆猜）：

```powershell
winapp find-ui "<需求关键词>" --json                                                  # 搜最新 WinUI 3 Gallery / Toolkit 控件（--list 看全表，--refresh 强制刷新）
winapp find-ui --id <id> --json                                                       # 拉官方 XAML + C# 示例
winapp find-api --project-dir src/Lively/Lively.UI.WinUI check-property <控件> <属性> --json  # 验当前 SDK 1.7 / 已装包属性
```

按顺位自上而下选用，仅在上一顺位存在明确能力缺口时才降级：

1. **Fluent 2 原生 / `CommunityToolkit.WinUI.Controls`（覆盖 ~90% 场景）**：

| UI 需求 | 首选原生控件 | 避免手写 |
| --- | --- | --- |
| 导航 / 层级 / 标签 | `NavigationView`、`BreadcrumbBar`、`TabView` | 自绘侧栏按钮组或假面包屑 |
| 搜索 / 筛选 / 分段 | `AutoSuggestBox` / `TextBox`、`ComboBox`、`controls:Segmented` | 自绘下拉层或手拼分段按钮 |
| 设置项 / 信息链接行 | `controls:SettingsCard`、`controls:SettingsExpander`、`Expander` | `Border + Grid + HyperlinkButton` 手拼行 |
| 开关 / 数值 / 滑块 | `ToggleSwitch`、`NumberBox`、`Slider`、`CheckBox`、`RadioButtons` | 自绘开关或纯文本框校验数字 |
| 提示 / 引导 / 弹窗 | `InfoBar`、`TeachingTip`、`Flyout`、`MenuFlyout`、`ContentDialog` | 手写静态警告框或假模态遮罩 |
| 进度 / 徽章 / 头像 / 媒体 | `ProgressBar`、`ProgressRing`、`InfoBadge`、`PersonPicture`、`MediaPlayerElement` | 自绘加载动画或自定义状态点 |

2. **共享纯样式**：套用 `Styles/Tokens.xaml`、`Styles/Buttons.xaml`、`Styles/Surfaces.xaml`（不包 `UserControl`）。
3. **仓库共享组件**：`WallpaperFilterBar`、`StatusPlaceholder`、`OnlineWallpaperCard`、`ShimmerOverlay`、`WallpaperSkeletonGrid`、`ActionToastBar`、`MiniProgramQrControl`。
4. **新建自定义资产**：仅当原生无替代且 **≥ 2 页复用**或具备独立状态机时才建 `UserControl`；新颜色令牌统一入 `Styles/Tokens.xaml` 并覆盖三套主题。

## 第 3 步：6 态完备核对清单

每个新数据页或功能页交付前逐项确认：

- [ ] **首次加载**：首屏数据请求经 `DispatcherQueuePriority.Low` 延后一帧，画廊类页面展示 `WallpaperSkeletonGrid` 同尺寸骨架网格，其余页面展示轻量 `ProgressRing`，切页不卡顿。
- [ ] **正常内容**：4pt 间距对齐、长文本自动换行/省略、无意外横向滚动条。
- [ ] **空态**：使用 `StatusPlaceholder` 呈现三段式（图标 + 标题 + 破局辅句或主动作）。
- [ ] **筛选 / 搜索无结果**：区分“本来无数据”与“筛选无匹配”，提供重置筛选入口。
- [ ] **加载失败**：流内 `InfoBar`（`Severity="Error"`、`LiveSetting="Assertive"`）+「重试」按钮。
- [ ] **瞬态反馈**：常规操作走底部 `ActionToastBar`，不可逆破坏操作走 `ContentDialog` 确认。

## 第 4 步：交付门禁

1. 中英文案成对写入 `Strings/zh-CN/Resources.resw` 与 `Strings/en-US/Resources.resw`。
2. 后台/gRPC 回调切回 UI 线程并在 `Unloaded` / `DataContextChanged` 反注册事件。
3. 运行 `powershell -ExecutionPolicy Bypass -File scripts/check-ui-guidelines.ps1 -All` 确认退出码 `0`。
4. 按 `AGENTS.md` 执行 **Debug / x64 → Lively → F5**，确认 `[PluginStage] SHA-256 verified` 后完成 `700 DIP` / 大窗、`100% / 200%` 缩放与三主题实机走查。
