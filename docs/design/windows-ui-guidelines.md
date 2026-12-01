# Windows 客户端 UI 通用设计规范

适用于 `src/Lively/Lively.UI.WinUI/` 中新增或修改的界面；存量界面在受影响区域逐步对齐。让壁纸成为画面主角，同一模块相同职责的元素保持一致。功能设计文档引用本规范，并记录局部例外。

## 两条铁律

1. **语义令牌，杜绝硬编码**：原生控件沿用 WinUI 默认主题样式即符合要求。显式设置颜色、笔刷、圆角或字体样式时，引用 `Styles/Tokens.xaml`、`Styles/Buttons.xaml` 或语义相符的系统资源；禁止在 `Views/` 与 `UserControls/` 中手写十六进制颜色（`#RRGGBB` / `#AARRGGBB`）。新颜色令牌统一沉淀到 `Styles/Tokens.xaml` 并完整覆盖 `Default`（深色）、`Light`（浅色）与 `HighContrast`（高对比度）；状态不能只靠颜色表达。
2. **优先系统表面，克制边框套边框**：先用已有系统控件及其主题表面，以及 `Styles/Buttons.xaml` 中的共享按钮样式。布局、间距或排版已能分组时，不额外包自绘 `Border`。系统控件无法承载所需内容时，可用引用主题资源的自绘容器处理图片裁切、媒体遮罩或特殊交互，并说明目的；避免重复边框和装饰性分隔线。

## 设计价值观、原则与两条红线

吸收成熟设计体系（[Ant Design 设计概览](https://ant.design/docs/spec/overview-cn.md)）的四层系统化思维（一般概念 → 基本组件 → 业务模块 → 页面模板），结合 **Windows 11 Fluent 2 + 面包集（BreadJ）暖橘品牌视觉**，形成本客户端的 8 条落地原则：

1. **亲密性与模块层次**：关联控件（如筛选区中的搜索框、来源筛选、类型分段与刷新键）收拢进极轻薄半透明功能托盘（`BreadJFilterBarSurfaceStyle`），用 4pt 网格（`4 / 8 / 12 / 16 / 24`）区分主次关系。
2. **严格对齐基准线**：同卡片/同栏内的兄弟元素共享边缘基准（如卡片右上收藏与右下「更多」均采用 `32×32`、`CornerRadius="6"`、距边界 `10px` 垂直共线）。
3. **重复统一形状语言**：卡片（`OverlayCornerRadius` 12）、标签（`ControlCornerRadius` 4）与叠层微件（`BreadJCornerRadiusTile` 6）统一采用圆角矩形语言，避免同一视觉单元内方圆混杂冲突。
4. **对比区分交互层级**：主动作（暖橘实心）→ 次级/可逆动作（柔和淡底或系统默认）→ 幽灵/关闭（透明底），状态胶囊以图标/状态点 + 文字双重表达。
5. **直截了当、足不出户**：能页内解决的设置桌面、取消下载、收藏与「撤销」直接在卡片或底部 `ActionToastBar` 完成，不额外跳页打断心流。
6. **克制提供邀请与过渡**：未收藏心形平时隐去把画面留给壁纸，悬停卡片或键盘聚焦时以统一 `120 / 150 / 180ms`（淡出 / 悬停揭示 / 心形弹性缩放）平滑响应，尊重系统减少动效设置。
7. **确定性与即时反应**：切页延后一帧、高频进度节流、防并发篡改，让每一次点击都有可预测、零布局跳动的反馈。
8. **可访问性与全主题覆盖**：全部自定义颜色仅存于 `Styles/Tokens.xaml` 的 `Default` / `Light` / `HighContrast` 三套词典；纯图标按钮必配 `ToolTipService.ToolTip` 与 `AutomationProperties.Name`。

> **两条桌面端反过度红线**：
> 1. **不抄 Web 后台强边框风**：保持 Windows 11 的通透、克制与 Mica 层次，功能区只用极轻 `LayerFillColorDefaultBrush` + 1px 淡线或无框居中留白，绝不层层加框抢占壁纸主角地位。
> 2. **不在 WinUI 3 里过度套娃**：WinUI 视觉树开销远高于 DOM，能用纯粹 `Style`（`Styles/Buttons.xaml`、`Styles/Surfaces.xaml`）解决的绝不包一层 `UserControl`，复合业务组件全应用严格收敛在高频复用的少数核心（`ActionToastBar`、`OnlineWallpaperCard`、`WallpaperFilterBar`、`StatusPlaceholder`）。

## 设计系统速查（Route A：面包集暖橘统一主色）

全应用采用 **Route A（面包集暖橘统一主强调色）**，单一事实源位于 [Tokens.xaml](file:///d:/breadj-wallpaper-windows/src/Lively/Lively.UI.WinUI/Styles/Tokens.xaml)、[Buttons.xaml](file:///d:/breadj-wallpaper-windows/src/Lively/Lively.UI.WinUI/Styles/Buttons.xaml) 与 [Surfaces.xaml](file:///d:/breadj-wallpaper-windows/src/Lively/Lively.UI.WinUI/Styles/Surfaces.xaml)，由 [App.xaml](file:///d:/breadj-wallpaper-windows/src/Lively/Lively.UI.WinUI/App.xaml) 按序并入。

- **全局强调色策略**：`Styles/Tokens.xaml` 统一覆写 `SystemAccentColor*` 色阶，并在 `Default`（深色：`#FFF0A35E` / `#FFD97828`）与 `Light`（浅色：`#FFB8550A` / `#FFA14807`）词典强化 `AccentFillColor*`、`AccentTextFillColor*` 与 `SystemFillColorAttentionBrush`；**`HighContrast` 保持原生 `SystemColor*` 高对比度规则不覆写**，成功/警告/危险等状态仍沿用系统语义色。
- **语义令牌速查（`Styles/Tokens.xaml`）**：

| 类别 | 常用资源 Key | 用途说明 |
| --- | --- | --- |
| 品牌画刷 | `BrandHeaderGradientBrush`、`BrandAvatarGradientBrush`、`BrandAvatarForegroundBrush`、`BrandForegroundBrush`、`BrandSubtleHoverForegroundBrush` | 资料卡片头图渐变、首字母头像、品牌前景色 |
| 品牌按钮底色 | `BrandSolidFillBrush` / `PointerOver` / `Pressed` / `BrandSolidForegroundBrush`、`BrandSubtleFillBrush` / `PointerOver` / `Pressed` | 实心暖橘主动作与淡暖橘辅助/撤销动作 |
| 表面与交互 | `SurfaceActionTileBackgroundBrush`、`SurfaceElevatedBrush`、`SurfaceElevatedBorderBrush`、`SurfaceSubtleHoverBrush` / `Pressed` / `Foreground` | 浮层/Toast 抬升白灰表面、图标磁贴与幽灵态 |
| 危险/破坏操作 | `DestructiveSolidFillBrush` / `PointerOver` / `Pressed` / `DestructiveSolidForegroundBrush`、`DestructiveSubtleFillBrush` / `PointerOver` / `Pressed`、`DestructiveForegroundBrush` / `DestructiveHoverForegroundBrush` | 删除账号、删除项目、移除订阅等高危/不可逆操作 |
| 媒体封面遮罩 | `MediaOverlayGradientBrush`、`MediaOverlayTitleBrush`、`MediaOverlaySubtitleBrush`、`MediaOverlayPill*`、`MediaOverlayGlassButton*`、`MediaOverlaySubtle*`、`MediaOverlayFavoriteActive*`、`MediaOverlayHoverHighlightBrush`、`MediaOverlayDimBrush`、`MediaOverlayProgressTrackBrush`、`MediaStageBackgroundBrush` | 壁纸封面图上的深色渐变、玻璃微件、徽章、贴底进度轨与预览暗舞台底色 |
| 圆角、间距与动效 | `BreadJCornerRadiusSmall`（4）、`BreadJCornerRadiusTile`（6）、`BreadJCornerRadiusMedium`（8）、`BreadJCornerRadiusLarge`（12）、`BreadJCornerRadiusCompactPill`（14）、`BreadJCornerRadiusPill`（20）、`BreadJPagePadding`、`BreadJCardSpacing` | 统一四档圆角 + 微件 6px 圆角与 4pt 网格常量；微交互动效统一 `120ms`（隐去）/ `150ms`（悬停）/ `180ms`（弹性缩放） |

- **共享按钮与表面样式**：
  - `Styles/Buttons.xaml`：系统 `AccentButtonStyle` / 默认 `Button`；Toast 紧凑胶囊按钮 `BreadJToastPrimaryButtonStyle` / `BreadJToastUndoButtonStyle` / `BreadJToastCloseButtonStyle`（28 DIP 局部紧凑例外）；危险按钮 `BreadJDestructiveButtonStyle` / `BreadJDestructiveSubtleButtonStyle`；媒体叠层微件 `BreadJMediaOverlayGlassButtonStyle`（`32×32`、`CornerRadius="6"` 深色玻璃方钮）、`BreadJMediaOverlayIconButtonStyle`（`32×32`、`CornerRadius="6"` 透明方钮，悬停呈半透暗方底）、`BreadJMediaOverlayPillButtonStyle`（暗舞台视频预览大胶囊主钮）。应用自定义样式的按钮**不要在内部 `FontIcon` 或 `TextBlock` 上硬编码 `Foreground`**。
  - `Styles/Surfaces.xaml`（零额外视觉树开销）：`BreadJFilterBarSurfaceStyle`（轻表面筛选托盘）、`BreadJToolbarSearchTextBoxStyle`、`BreadJGalleryGridViewItemContainerStyle`、`BreadJSelectableGalleryGridViewItemContainerStyle`。

## 公共组件目录与页面模板

| 组件 / 样式 | 职责与核心插槽 | 适用场景（禁止在页面内另起炉灶） |
| --- | --- | --- |
| `WallpaperFilterBar` | 自适应宽窄布局（≥880 单行 / 否则两行）、搜索框、来源下拉、类型分段、清除筛选与刷新；暴露 `SearchText`、`HasActiveFilters` 与 5 个语义事件 | 所有带搜索 + 多维筛选的壁纸列表页（在线壁纸、我的收藏） |
| `StatusPlaceholder` | 无外框居中空态/引导块：`Glyph`、`Tone`（`Neutral` / `Brand` / `Warning`）、`Title`、`Description`、`ActionContent` 插槽 | 空图库、未登录引导、筛选无结果（已覆盖本地库、在线壁纸、我的收藏） |
| `OnlineWallpaperCard` | 统一 16:9 封面、右下梯度、150ms 悬停轻高光 + 暖橘边框、`32×32` `CornerRadius="6"` 右侧对齐微件（未收藏悬停/聚焦显现）、左上互斥徽章与贴底 3px `ProgressBar` | 在线公开壁纸与云端收藏列表 |
| `ActionToastBar` | 底部居中 40 DIP 悬浮胶囊、非交互 `ThemeShadow` 承载、原生双层语义圆图标、悬停暂停自动收起、28 DIP 分级操作与关闭键 | 全部瞬态操作结果反馈与一步「设置桌面」「撤销」 |

- **标准页面模板骨架**：
  - **画廊列表页模板**：`WallpaperFilterBar`（轻表面托盘，可选）→ 页级错误 `InfoBar` → `GridView`（自适应 16:9 槽位 + 公共 `ItemContainerStyle` + 轻量加载底栏）+ `StatusPlaceholder`（空态/未登录态）→ 底部悬浮 `ActionToastBar`。
  - **信息卡片页模板**：品牌头图/应用标识区 → 分组 `SettingsCard` / 支撑入口块，保留通透留白。
  - **浮层 / 弹窗模板**：继承 `DefaultFlyoutPresenterStyle` + `OverlayCornerRadius`，内联横幅同步绑定 `IsOpen` 与 `Visibility`。
- **静态门禁**：每次提交或验证 UI 改动前运行 `powershell -ExecutionPolicy Bypass -File scripts/check-ui-guidelines.ps1`；全仓 `scripts/check-ui-guidelines.ps1 -All` 须持续保持 **0 违规**。

## 设计与验收

- 新增控件或改变用法时，对照 [WinUI Gallery](https://github.com/microsoft/WinUI-Gallery) 的示例与源码，并记录依据。`winui-design` 技能可通过 `winapp find-ui` 检索 Gallery 示例；Gallery 是参考应用，无需作为插件加入项目。以本项目实际依赖核对 API，不照搬实验性示例。
- 先复用项目已有的 WinUI、CommunityToolkit 控件、导航、主题资源和视图模型。[DevWinUI](https://github.com/ghost1372/DevWinUI) 只作参考；明确缺口后再评估单个组件的兼容性和依赖。
- 字体、圆角、间距和图标风格与同模块相邻界面一致；操作控件保留悬停、按下、焦点和禁用反馈及可访问名称。关键操作可用键盘与触屏到达，点击目标至少 40 DIP 高。
- 最小窗口和 200% 缩放下保留关键操作，长文本可换行，不产生意外横向滚动。加载、空态、失败和完成有明确反馈；中英文资源同步维护，错误不暴露敏感信息。
- 设计走查和代码评审逐项检查两条铁律；不符合时修正，或记录经验证的例外。从真实入口检查 700 DIP 最小窗口与常用大窗口、100% / 200% 缩放、浅色 / 深色 / 高对比度，并记录截图、结果和未测项。构建成功不能代替视觉验收；构建期 XAML 字面值检查待存量用例分类后再决定。

## 品牌与视觉把控

- **品牌一致性**：涉及品牌头图、头像、网页登录与本地 OAuth 回调页时，统一采用 **面包集（BreadJ）** 品牌视觉语言（暖橘主色 `#B8550A` / `#D97828` 系列、官方 `logo.svg` 与中文「面包集壁纸」命名），并在 `App.xaml` 中为 `Default`（深色）、`Light`（浅色）与 `HighContrast`（高对比度）三套 `ThemeDictionaries` 提供完整语义画刷。
- **Fluent 2 现代质感**：浮层、卡片与面板使用克制的留白、圆角层次（`OverlayCornerRadius` / `ControlCornerRadius`）、统一对齐基准线、语义状态胶囊（图标/状态点 + 文字，不单靠颜色）与图标磁贴操作行，体现现代 Windows 11 原生应用质感。
- **局部文档演进**：当 `docs/design/` 中的旧局部线框或设计约束与更佳的现代审美/交互冲突时，以最佳实践为准直接实现，并同步更新对应设计文档。

## 交互反馈与流畅度基线

- **四级操作反馈分层（零网格跳动）**：
  1. **页级持久横幅**：页面数据加载失败使用顶部流内 `InfoBar`（`Severity="Error"`、`LiveSetting="Assertive"`、带「重试」按钮）。
  2. **翻页加载指示**：列表触底加载使用 `GridView.Footer` 内嵌紧凑 `ProgressRing` + 文案，滚动加载时保持网格顶部位置稳定。
  3. **瞬态结果浮层（`ActionToastBar`）**：收藏、取消收藏、下载结果、设置桌面结果及常规异常统一使用底部居中可复用 `ActionToastBar`（`MinHeight="40"`、`CornerRadius="20"` 悬浮胶囊，采用非交互 `IsHitTestVisible="False"` 同形阴影承载 `ThemeShadow` 与平滑动效，支持悬停暂停自动收起），按 `Success` / `Informational`（3.5s）、含快捷操作（5s）与 `Warning` / `Error`（6s）自动收起，并采用原生双层 `InfoBar` 实心语义圆形图标（`18px`）；内联操作作为轻量悬浮胶囊的局部紧凑例外统一采用 `28 DIP` 高度与 `14` 圆角（「设置桌面」使用面包集暖橘实心主按钮、「撤销」使用无边框淡暖橘底按钮、`×` 使用 `28×28` 圆形幽灵按钮，仅在存在操作按钮时以 `1×14` 细竖线分隔并附一步快捷操作）。常规失败用非阻塞悬浮提示，仅不可逆破坏操作使用确认弹窗。
  4. **卡片进行中进度**：下载/导入期间用轻度暗角遮罩 + 底部单行状态文本 + 贴底 3px 原生 `ProgressBar` 表达，避免全卡模糊或状态框高度跳动，也避免暴露内部重试序号；终态立即清除进行中文本，交由左上角互斥语义徽章（`使用中` / `已下载`）同步反映真实状态。
- **工具栏稳态**：筛选与清除类按钮优先通过 `IsEnabled` 控制可用态，保持控件占位稳定，减少布局跳动。
- **丝滑流畅度基线**：
  - 导航切换首屏加载使用 `DispatcherQueuePriority.Low` 延后一帧启动，保证切页响应即时；
  - 列表页先展示核心卡片，已下载/收藏状态在后台异步回填，批量增删集合合并属性通知，列表图启用缓存校验与 `DecodePixelWidth` 解码上限，视频卡片列表默认展示静态高清封面并按需在预览窗播放；
  - 高频下载进度回调进行约 80ms 节流，并在进入导入/取消终态后阻止滞后回调覆写状态文案。

## WinUI 3 / Windows App SDK 1.7 工程避坑清单

- **样式继承与资源存在性**：自定义 `FlyoutPresenter` 样式需使用 `BasedOn="{StaticResource DefaultFlyoutPresenterStyle}"` 以保留原生圆角与阴影；只引用系统 `generic.xaml`、`Styles/Tokens.xaml`、`Styles/Buttons.xaml` 或本仓库明确导出的样式资源，避免引用第三方 Toolkit 内部未导出样式（如 `DefaultSegmentedItemStyle`）。新页面或控件统一复用 `Styles/Buttons.xaml`，避免在页面内反复编写 `<Button.Resources>`，且**不要在 WinUI 3 中使用 `<Style.Resources>`**。
- **API 兼容性**：避免使用仅存在于 UWP、在 Windows App SDK 1.7 `Microsoft.WinUI.dll` 中已移除的控件属性（如 `MediaTransportControls.IsCastButtonVisible` / `IsFullWindowButtonVisible`）。
- **悬浮 `InfoBar` 阴影与动画**：将 `Shadow` 与 `Translation` 放在外层宿主 `Grid` 上而非直接写在 `InfoBar` 上（规避 XBF 编译器 `WMC0612`）；入场 `TranslationAnimation` 需保留 Z 深度（如 `From="0,12,32" To="0,0,32"`）以维持 `ThemeShadow`；对 `NavigationCacheMode="Enabled"` 的页面在 `ThemeShadow.Receivers.Add(...)` 前做去重判断。
- **`InfoBar` 状态与交互细节**：位于 `StackPanel` 内的内联 `InfoBar` 需同步绑定 `IsOpen` 与 `Visibility`，避免折叠时产生幽灵间距；可关闭 `InfoBar` 需在 `CloseButtonClick` 中同步清空 ViewModel 状态；重复触发相同提示文案时通过递增版本号属性重置自动隐藏计时器；`InfoBar.ActionButton` 仅承载单个 `ButtonBase` 控件。
- **线程与可访问性**：`desktopCore.WallpaperChanged` 等 gRPC 或后台事件回调需经 `IDispatcherService.TryEnqueue` 切回 UI 线程再更新可绑定状态；纯图标按钮同步提供 `ToolTipService.ToolTip` 与 `AutomationProperties.Name`。

局部规则见[账号浮层](account-flyout-design.md)、[本地图库](gallery-ui-design.md)和[在线壁纸](online-wallpaper-ui-design.md)设计说明；局部例外须说明原因并在真实界面验证。
