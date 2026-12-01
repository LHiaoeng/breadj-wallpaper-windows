# Windows 客户端 UI 通用设计规范

适用于 `src/Lively/Lively.UI.WinUI/` 中新增或修改的界面；存量界面在受影响区域逐步对齐。让壁纸成为画面主角，同一模块相同职责的元素保持一致。功能设计文档引用本规范，并记录局部例外。

## 两条铁律

1. **语义令牌，杜绝硬编码**：原生控件沿用 WinUI 默认主题样式即符合要求。显式设置普通 UI 的颜色、笔刷、圆角或字体样式时，引用语义相符的系统资源或已命名的项目资源；禁止十六进制颜色、固定颜色名及与主题无关的样式字面量。系统资源不足时，才在 `App.xaml` 按需定义项目资源；颜色和笔刷须覆盖浅色、深色、高对比度。壁纸遮罩、媒体预览、品牌素材等固定色，以及与内容尺寸绑定的布局几何值，须说明用途并验证相应界面效果；状态不能只靠颜色表达。
2. **优先系统表面，克制边框套边框**：先用已有系统控件及其主题表面。布局、间距或排版已能分组时，不额外包自绘 `Border`。系统控件无法承载所需内容时，可用引用主题资源的自绘容器处理图片裁切、媒体遮罩或特殊交互，并说明目的；避免重复边框和装饰性分隔线。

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

- **样式继承与资源存在性**：自定义 `FlyoutPresenter` 样式需使用 `BasedOn="{StaticResource DefaultFlyoutPresenterStyle}"` 以保留原生圆角与阴影；只引用系统 `generic.xaml` 或本仓库明确导出的样式资源，避免引用第三方 Toolkit 内部未导出样式（如 `DefaultSegmentedItemStyle`）。
- **API 兼容性**：避免使用仅存在于 UWP、在 Windows App SDK 1.7 `Microsoft.WinUI.dll` 中已移除的控件属性（如 `MediaTransportControls.IsCastButtonVisible` / `IsFullWindowButtonVisible`）。
- **悬浮 `InfoBar` 阴影与动画**：将 `Shadow` 与 `Translation` 放在外层宿主 `Grid` 上而非直接写在 `InfoBar` 上（规避 XBF 编译器 `WMC0612`）；入场 `TranslationAnimation` 需保留 Z 深度（如 `From="0,12,32" To="0,0,32"`）以维持 `ThemeShadow`；对 `NavigationCacheMode="Enabled"` 的页面在 `ThemeShadow.Receivers.Add(...)` 前做去重判断。
- **`InfoBar` 状态与交互细节**：位于 `StackPanel` 内的内联 `InfoBar` 需同步绑定 `IsOpen` 与 `Visibility`，避免折叠时产生幽灵间距；可关闭 `InfoBar` 需在 `CloseButtonClick` 中同步清空 ViewModel 状态；重复触发相同提示文案时通过递增版本号属性重置自动隐藏计时器；`InfoBar.ActionButton` 仅承载单个 `ButtonBase` 控件。
- **线程与可访问性**：`desktopCore.WallpaperChanged` 等 gRPC 或后台事件回调需经 `IDispatcherService.TryEnqueue` 切回 UI 线程再更新可绑定状态；纯图标按钮同步提供 `ToolTipService.ToolTip` 与 `AutomationProperties.Name`。

局部规则见[账号浮层](account-flyout-design.md)、[本地图库](gallery-ui-design.md)和[在线壁纸](online-wallpaper-ui-design.md)设计说明；局部例外须说明原因并在真实界面验证。
