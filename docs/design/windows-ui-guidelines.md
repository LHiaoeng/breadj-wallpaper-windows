# Windows 客户端 UI 硬性规范

适用于 `src/Lively/Lively.UI.WinUI/` 中新增或修改的界面（新增页面、弹窗或浮层另先读 [新增页面与浮层开发指南](new-page-guide.md)）。风格锚点为 **Windows 11 Fluent 2 + 面包集（BreadJ）暖橘品牌强调色**，让壁纸成为画面主角。

## 两条铁律

1. **Fluent 2 原生优先，克制边框与套娃**：优先使用 WinUI 3 与 `CommunityToolkit.WinUI.Controls` 原生控件及其主题表面（保持 Mica 与通透层次，不做重边框 Web 后台盒子）；能用纯 `Style` 解决的不包 `UserControl`，布局与 4pt 间距（`4 / 8 / 12 / 16 / 24`）已能分组时不额外包自绘 `Border`。
2. **语义令牌，零硬编码**：禁止在 `Views/` 与 `UserControls/` 中手写十六进制颜色（`#RGB` / `#RRGGBB` / `#AARRGGBB`）。新颜色令牌统一收入 `Styles/Tokens.xaml`，并同时覆盖 `Default`（深色）、`Light`（浅色）与 `HighContrast`（高对比度，系统强调色保持原生 `SystemColor*` 不覆写）；状态不能只靠颜色表达。

## 共享资产单一事实源（直接查文件，不重复造轮子）

- **全局令牌与样式**（由 `App.xaml` 按序并入）：
  - [Tokens.xaml](../../src/Lively/Lively.UI.WinUI/Styles/Tokens.xaml)：面包集暖橘全局强调色、品牌/表面/危险/媒体遮罩画刷与圆角/间距常量（`OverlayCornerRadius` 卡片/浮层、`ControlCornerRadius` 标签、`BreadJCornerRadiusTile` 6px 卡片叠层微件）。
  - [Buttons.xaml](../../src/Lively/Lively.UI.WinUI/Styles/Buttons.xaml)：系统 `AccentButtonStyle`、Toast 胶囊按钮、危险操作按钮与媒体叠层微件样式。
  - [Surfaces.xaml](../../src/Lively/Lively.UI.WinUI/Styles/Surfaces.xaml)：零额外视觉树开销的公共表面样式（品牌头卡 `BreadJBrandHeroCardStyle`、画廊 `GridView` 容器）。
- **7 个共享业务 `UserControl`**（高频跨页复用且原生无现成能力；新增 `UserControl` 须满足原生无替代且 **≥ 2 页复用**或具备独立状态机）：
  - `WallpaperFilterBar`：搜索 + 来源 + 类型分段 + 清除/刷新自适应筛选栏（用于在线壁纸、我的收藏）。
  - `StatusPlaceholder`：无外框居中三段式空态/引导块（用于本地库、在线壁纸、我的收藏）。
  - `OnlineWallpaperCard`：16:9 媒体卡片、延迟扫光加载占位、200ms 封面淡入、悬停揭示微件、互斥状态徽章与贴底进度条。
  - `ShimmerOverlay`：原生 Composition GPU 扫光覆盖层（支持延迟防闪烁、`UISettings.AnimationsEnabled` 减少动画降级与高对比度静默，用于卡片加载态与首屏骨架网格）。
  - `WallpaperSkeletonGrid`：同尺寸 16:9 首屏加载骨架网格（用于在线壁纸、我的收藏）。
  - `ActionToastBar`：底部居中悬浮瞬态提示与一步快捷动作/撤销（`Loaded` 时通过 `AttachShadowReceiver` 绑定非交互承载层）。
  - `MiniProgramQrControl`：工具栏浮层与关于页共用的微信小程序码，三套主题保持白色扫码留白，复制名称后在按钮内显示结果。

## 四级操作反馈与流畅度基线

1. **页级加载失败**：顶部流内 `InfoBar`（`Severity="Error"`、`AutomationProperties.LiveSetting="Assertive"`、带「重试」按钮）。
2. **翻页加载**：`GridView.Footer` 内嵌紧凑 `ProgressRing` + 文案，保持列表顶部位置稳定。
3. **瞬态结果反馈**：常规动作、可逆操作与常规失败统一使用底部 `ActionToastBar`（不跳页、不弹阻塞框）；仅不可逆破坏操作弹 `ContentDialog` 确认。
4. **卡片进行中进度**：暗角遮罩 + 底部单行状态 + 贴底 3px 原生 `ProgressBar`，终态立即切回左上角状态徽章；高频进度回调约 80ms 节流并防止滞后回调覆写终态。
5. **切页与列表稳态**：首屏数据请求经 `DispatcherQueuePriority.Low` 延后一帧启动；筛选/清除按钮优先用 `IsEnabled` 控状态避免工具栏跳动；图片启用 `DecodePixelWidth`，视频卡片列表默认展示静态封面。

## 微文案与双语规范

1. **按钮用动宾短语**：写清具体动作与对象（「设置桌面」「取消收藏」「退出登录」「重试」），不用含糊的「确定」「好的」。
2. **短提示不加句号**：`ActionToastBar` 简短结果语（`已收藏`、`下载完成`）不加句号；长说明与弹窗正文保留标点。
3. **报错说人话 + 给退路**：说明现象与下一步操作，不暴露异常类名、堆栈、HTTP 调试细节或内部重试序号。
4. **排版与双语齐备**：中英文/数字间留半角空格（如 `28 DIP`）；新增界面文案成对维护于 `Strings/zh-CN/Resources.resw` 与 `Strings/en-US/Resources.resw`。

## WinUI 3 / Windows App SDK 1.7 工程避坑清单

- **样式禁区**：禁止在 WinUI 3 中使用 `<Style.Resources>`；套用了 `Styles/Buttons.xaml` 的按钮**不要在内部 `FontIcon` / `TextBlock` 上硬编码 `Foreground`**；自定义 `FlyoutPresenter` 必须 `BasedOn="{StaticResource DefaultFlyoutPresenterStyle}"`；不引用第三方 Toolkit 未导出内部样式（如 `DefaultSegmentedItemStyle`）。
- **API 兼容**：不使用 UWP 已移除属性（如 `MediaTransportControls.IsCastButtonVisible` / `IsFullWindowButtonVisible`）。
- **悬浮阴影与 `InfoBar`**：`Shadow` 与 `Translation` 放在外层宿主 `Grid` 而非 `InfoBar` 上（避免 `WMC0612`），动画保留 Z 深度；`NavigationCacheMode="Enabled"` 页面添加 `ThemeShadow.Receivers` 前先去重；`StackPanel` 内联 `InfoBar` 同步绑定 `IsOpen` 与 `Visibility`；可关闭 `InfoBar` 在 `CloseButtonClick` 清空 ViewModel 状态。
- **线程、生命周期与无障碍**：后台/gRPC 回调经 `IDispatcherService.TryEnqueue` 切回 UI 线程；`Unloaded` / `DataContextChanged` 成对反注册事件；纯图标按钮同步配 `ToolTipService.ToolTip` 与 `AutomationProperties.Name`；工具栏密集控件沿用 Fluent 2 原生 `32 DIP` 高度，Toast 内联操作为 `28 DIP`，其余独立主要触控目标 ≥ `40 DIP`。

## 交付与验收门禁

- **静态检查**：提交前执行 `powershell -ExecutionPolicy Bypass -File scripts/check-ui-guidelines.ps1 -All`（要求退出码 `0`）。
- **实机四维走查**：检查 `700 DIP` 最小窗与常用大窗、`100% / 200%` 缩放、`浅色 / 深色 / 高对比度`、键盘焦点与无横向滚动。窗口尺寸与缩放采用正交覆盖，大窗覆盖至 100% 下的 2560 DIP，200% 以 4K（3840 像素，即 1920 DIP）为验收上限。两档缩放均复验相关布局断点。
- **模块局部说明**：[账号浮层](account-flyout-design.md)、[本地图库](gallery-ui-design.md)、[在线壁纸](online-wallpaper-ui-design.md)。
