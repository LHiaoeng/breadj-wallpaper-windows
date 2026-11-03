# Windows 客户端 UI 通用设计规范

状态：仓库级 UI 技术栈说明与视觉基线。适用于 `src/Lively/Lively.UI.WinUI/` 中新增的页面、浮层、卡片、工具栏和控件；修改现有界面时，在受影响区域内逐步对齐。功能设计文档应引用本文件，并记录确有必要的局部例外。

## 原则与依据

**让壁纸成为画面主角，操作界面保持安静、清楚、统一。** 沿用 WinUI / Fluent 的主题控件、图标、字体和交互反馈；同一窗口中，相同职责的元素使用相同的层级、边界和间距。先检查相邻已实现界面，再选择具体尺寸，不为新页面另造一套视觉语言。

本规范归纳自 [`App.xaml`](../../src/Lively/Lively.UI.WinUI/App.xaml)、[`MainWindow.xaml`](../../src/Lively/Lively.UI.WinUI/Views/MainWindow.xaml)、[`LibraryView.xaml`](../../src/Lively/Lively.UI.WinUI/Views/Pages/LibraryView.xaml)、[`OnlineWallpaperView.xaml`](../../src/Lively/Lively.UI.WinUI/Views/Pages/OnlineWallpaperView.xaml)、[`FavoritesView.xaml`](../../src/Lively/Lively.UI.WinUI/Views/Pages/FavoritesView.xaml)、[`AppThemeView.xaml`](../../src/Lively/Lively.UI.WinUI/Views/Pages/AppThemeView.xaml) 和 [`ScreensaverLayoutView.xaml`](../../src/Lively/Lively.UI.WinUI/Views/Pages/ControlPanel/ScreensaverLayoutView.xaml)。仓库目前没有覆盖全部控件的统一设计 token；下文把已有惯例与新增 UI 的约束分开说明。

## 现有 UI 技术栈与职责边界

以下版本与用法来自当前项目文件，是现状记录；升级依赖或改换框架须另行验证，不由本规范暗示。

| 层次 | 当前实现 | 新界面沿用方式 |
| --- | --- | --- |
| 主窗口与页面 | [`Lively.UI.WinUI.csproj`](../../src/Lively/Lively.UI.WinUI/Lively.UI.WinUI.csproj) 使用 .NET 9、WinUI 3（`UseWinUI`）和 Windows App SDK `1.7.250606001`，目标 Windows SDK `22621`、最低 `17763`；页面由 C# 与 XAML 组成 | 新的主窗口页面写在 `Lively.UI.WinUI/`，优先使用已有 WinUI 控件与 XAML 资源 |
| 核心与预览 | [`Lively.csproj`](../../src/Lively/Lively/Lively.csproj) 是 .NET 9 WPF 核心；WinUI 通过 [`Lively.Grpc.Client`](../../src/Lively/Lively.Grpc.Client/IDesktopCoreClient.cs) 调用桌面核心，本地壁纸预览由核心的 WPF 窗口承载 | 不把 WPF 预览误作 WinUI 页面；新增预览先核对本地与远程媒体的既有入口 |
| 窗口与导航 | 主窗口继承 WinUIEx `WindowEx`；[`MainWindow.xaml`](../../src/Lively/Lively.UI.WinUI/Views/MainWindow.xaml) 使用 `NavigationView` 与 `Frame`，[`MainNavigator`](../../src/Lively/Lively.UI.WinUI/Services/MainNavigator.cs) 负责页面映射和导航 | 在现有导航与窗口体系内增加页面或浮层，不另建并行路由 |
| 状态与依赖注入 | [`Lively.UI.Shared`](../../src/Lively/Lively.UI.Shared/Lively.UI.Shared.shproj) 是由 WinUI 项目导入的共享项目；视图模型使用 CommunityToolkit.Mvvm 的 `ObservableObject`、`[ObservableProperty]`、`[RelayCommand]`，包版本 `8.4.0` 声明于 [`Lively.Models.csproj`](../../src/Lively/Lively.Models/Lively.Models.csproj)；[`App.xaml.cs`](../../src/Lively/Lively.UI.WinUI/App.xaml.cs) 用 `ServiceCollection` 注册视图模型和服务 | 页面沿用现有绑定、命令和构造注入方式；行为与状态放入已有职责层 |
| 扩展控件与动效 | WinUI 项目引用 CommunityToolkit.WinUI `8.2.250402` 的 Segmented、SettingsControls、Animations、Behaviors、Converters、Collections、Media 等模块；项目已使用 `Segmented`、`SettingsCard`、`AdvancedCollectionView` 和 Toolkit 动效 | 相同职责先复用已安装控件；动效以现有 Toolkit 能力为基线，不因单页另加依赖 |
| 主题与图标 | [`App.xaml`](../../src/Lively/Lively.UI.WinUI/App.xaml) 合并 `XamlControlsResources`，为 Default、Light、HighContrast 提供少量主题画刷，并注册 `CustomIcons.ttf`；页面还使用 WinUI `FontIcon` 与 `ThemeResource` | 先用系统主题资源和现有图标字体；自定义颜色、字体或高对比度例外应局部说明 |
| 本地化 | [`Strings/*/Resources.resw`](../../src/Lively/Lively.UI.WinUI/Strings/zh-CN/Resources.resw) 配合 XAML `x:Uid`；代码中通过 [`ResourceService`](../../src/Lively/Lively.UI.WinUI/Services/ResourceService.cs) 读取资源并处理运行时语言变化 | 新文案按现有资源键与服务接入，至少同步中文和英文资源，不把界面字符串写死在代码中 |

WinUI 主界面可按项目配置以非打包方式运行，发布配置也保留 MSIX 分支；具体打包方式见 WinUI 项目文件。以上技术栈说明界面应接入哪里，不要求把 WPF 核心或旧图库子页面整体迁移到 WinUI。

## 必须遵守的通用规则

| 维度 | 规则 |
| --- | --- |
| 主题与颜色 | 优先用 `ThemeResource` 和 `XamlControlsResources` 的主题资源。页面背景、卡片表面、文字、分隔线、强调及禁用态按语义选资源；不要为普通页面或控件写固定浅色/深色。高对比度不能只靠颜色表达状态。 |
| 字体与层级 | 沿用系统字体。页面标题、正文名称、辅助说明分别优先用 `TitleTextBlockStyle`、`BodyTextBlockStyle`、`CaptionTextBlockStyle`；次级文字可配现有主题次级文字画刷。同一层级不临时发明多个字号或字重。 |
| 圆角 | 原生 Button、TextBox、PasswordBox、Flyout 先保持主题默认圆角。自绘容器参照所在模块：设置/控制面板常用 5 DIP，图库及在线/收藏卡片约 5–6 DIP；同一组容器只选一个值。`ScreensaverLayoutView` 有 5 DIP 的局部 Flyout 先例，这不等于所有 Flyout 必须硬编码 5。头像圆形按尺寸的一半设圆角。 |
| 间距 | 采用相邻组件的现有节奏。局部紧密关系常见 4–5 DIP，控件与网格间距常见 8–10 DIP，设置组间距已有 15 DIP 资源，大面板可见 25 DIP 内边距。先用布局容器统一分组间距；同一段距离不要由父子两层重复叠加。新数值需在功能设计文档说明原因并看实机。 |
| 图标与入口 | 同一导航/工具栏沿用 `AppBarButton`、`FontIcon` 的画布、字形大小和对齐。主工具栏现有按钮宽度上限约 50 DIP、标签收起，并由 ToolTip/可访问名称说明用途。不要混用 Emoji、文字图形和另一套描边风格。 |
| 操作控件 | 优先使用原生 Button、AppBarButton、Flyout、PasswordBox 等控件及其悬停、按下、焦点、禁用反馈。相同职责的按钮共用尺寸与对齐；一个状态突出一个主动作，次要操作降低视觉权重。可点击区域至少 40 DIP 高，触屏和键盘都能到达。 |
| 表面与分隔 | 卡片只在需要分组或承载内容时使用主题卡片画刷；Flyout 沿用主题表面与阴影。留白足以分组时不加线；确需分隔时一处只用一条主题细线，避免内外边框叠加。 |
| 布局与滚动 | 以可用视口约束内容，长文本换行并让容器增高。固定宽度必须计入父容器和 FlyoutPresenter 的内边距。优先纵向滚动，不让页面或浮层产生意外横向滚动；窗口边缘、最小窗口及 200% 缩放均应保持关键操作可见。 |
| 文案与状态 | 中文和英文资源同步维护。加载、空态、失败、禁用和完成状态有明确反馈；错误不暴露密码、令牌或原始敏感异常。重要名称、错误和结果不能靠单行固定高度裁掉。 |

在线壁纸与收藏页的空状态文案在内容区域水平、垂直居中；有结果且列表到底时，「没有更多了」保留在网格末尾，不用空状态替代。

## 已有界面的尺度参考

这些是观察值，用于找相邻基线，不要求把所有页面改成同一数值：

- `App.xaml` 合并 `XamlControlsResources`，仅定义少量应用级资源，例如 `SettingGroupControlSpacing=15`；没有统一覆盖 Button 圆角或字号。
- 设置列表的容器常用 5 DIP 圆角、5–10 DIP 内部间距；在线壁纸与收藏卡片使用 6 DIP 圆角、8 DIP 网格间距；图库与在线内容的卡片尺寸和遮罩应在同一模块内对齐。
- 主工具栏以文字收起的 `AppBarButton` 和 `FontIcon` 为基线；页面内的图片和卡片承担色彩，操作区不另加高饱和装饰。
- 已有局部做法不一定都是全局最佳实践。若两处旧页面不一致，以当前页面所属模块的邻近控件为准，并在新界面的设计说明中记录选择。

## 新 UI 的设计与验收

1. 功能设计文档先写明主内容、主动作、相邻参照页面、布局尺寸、主题资源、关键状态与必要例外；同一模块的卡片、操作行、标题和图标须并排对照。
2. 实现时先使用已有控件和资源。仅当当前模块的既有样式无法满足需求时，局部增加样式；不要因一个页面调整全局模板。
3. 从真实入口在运行中的 Lively 检查 700 DIP 最小窗口与常用大窗口、100% / 200% 缩放、浅色 / 深色 / 高对比度。检查文本换行、焦点、悬停、触屏目标、边缘浮层和横向滚动。
4. 界面验收与功能验收分别记录。构建成功不能代替实机视觉检查；未能实测的主题、缩放或状态明确列出。

账号浮层的局部尺寸和状态见 [账号浮层实施文档](account-flyout-design.md)，本地图库与在线壁纸分别见 [本地图库设计说明](gallery-ui-design.md) 和 [在线壁纸设计说明](online-wallpaper-ui-design.md)。局部文档可细化本规范，但改变同类控件的既有视觉规则时，必须说明理由并在真实画面中验证。
