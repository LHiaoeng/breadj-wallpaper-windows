# 本地图库 UI 设计说明

状态：已按面包集统一画廊设计语言更新 [LibraryView.xaml](../../src/Lively/Lively.UI.WinUI/Views/Pages/LibraryView.xaml) 与代码后置（自适应 16:9 网格、统一圆角/遮罩/`ProgressBar`/悬停描边与拖放/忙碌浮层），待停用旧实例并 F5 实机视觉验收。适用范围是主窗口的「本地库」页面及其直接入口，不涉及「在线壁纸」、云端收藏或旧版 `Views/Pages/Gallery/` 在线图库子页面。尺寸均为有效像素（DIP）。

本页面遵守 [Windows 客户端 UI 通用设计规范](windows-ui-guidelines.md)。主要实现见 [`LibraryView.xaml`](../../src/Lively/Lively.UI.WinUI/Views/Pages/LibraryView.xaml)、[`LibraryView.xaml.cs`](../../src/Lively/Lively.UI.WinUI/Views/Pages/LibraryView.xaml.cs)、[`LibraryViewModel.cs`](../../src/Lively/Lively.UI.Shared/ViewModels/LibraryViewModel.cs) 和 [`MainWindow.xaml`](../../src/Lively/Lively.UI.WinUI/Views/MainWindow.xaml)。

## 设计方向

**让已在设备上的壁纸成为主角，单击卡片就能应用到桌面。** 页面以封面网格为主体；搜索、添加和更多操作保持次级。预览是查看效果的独立命令，不改变卡片单击的既有含义。壁纸缩略图承担主要色彩，控件沿用 WinUI 主题资源、系统字体与 Fluent 图标。

本地图库的对象是已导入当前设备的壁纸。添加、编辑、导出、删除作用于本地内容；选中或设置壁纸会影响桌面。它不等同于在线公开壁纸列表，也不表达账号收藏状态。

## 页面结构

```text
┌────────────────────────────────────────────────────────────┐
│ Lively Wallpaper       [搜索本地壁纸               ]         │
├────────────────────────────────────────────────────────────┤
│ 本地库                 其他内容入口                          │
├────────────────────────────────────────────────────────────┤
│ ┌──────────────┐  ┌──────────────┐  ┌──────────────┐       │
│ │  壁纸封面    │  │  壁纸封面    │  │  壁纸封面    │       │
│ │ 标题  ⋯     │  │ 标题  ⋯     │  │ 标题  ⋯     │       │
│ │ 简短描述    │  │ 简短描述    │  │ 简短描述    │       │
│ └──────────────┘  └──────────────┘  └──────────────┘       │
│                           网格继续向下滚动                 │
├────────────────────────────────────────────────────────────┤
│ 添加壁纸                 活动壁纸 / 其他全局操作             │
└────────────────────────────────────────────────────────────┘
```

标题栏的 `AutoSuggestBox` 只在本地库显示。输入时即时过滤，匹配标题、描述和标签，清空后恢复全部内容；搜索不发起在线请求。主窗口的「添加壁纸」按钮通往已有添加页；本地库页面也接收拖入的文件和网页链接。导入期间使用现有进度提示及取消入口，不用全屏遮挡代替明确的导入结果。

## 卡片设计

卡片采用与「在线壁纸」「我的收藏」一致的视觉体系：通过 `OnlineWallpaperLayoutHelper.UpdateAdaptiveGridItemSize` 在 `Loaded` 与 `SizeChanged` 时自适应计算 16:9 横向封面槽位（外距 `8` DIP、卡间距 `16` DIP、内边距 `8,8,8,24`），`OverlayCornerRadius`（`12` DIP）裁切与 `CardStrokeColorDefaultBrush` 1px 细边，网格项容器统一引用 `BreadJSelectableGalleryGridViewItemContainerStyle`。封面上叠统一语义画刷 `MediaOverlayGradientBrush` 下半区轻柔渐变、150ms 悬停轻高光（`MediaOverlayHoverHighlightBrush`）与克制中性悬停外框（`1px` `MediaOverlayCardHoverBorderBrush`，将 `2px` 暖橘外框专留选中态），左下以 `MediaOverlayTitleBrush` / `MediaOverlaySubtitleBrush` 单行截断显示标题与描述。右下角采用 `BreadJMediaOverlayIconButtonStyle`（`32×32` 圆角方钮、`CornerRadius="6"`、右下边距 `10px` 与右上角位置严格对齐）呈现「更多」（⋯）或下载中的「取消下载」（`×`，配双语可访问名称/ToolTip）；下载中改用暗角遮罩 `MediaOverlayDimBrush`、左上角进度胶囊（`MediaOverlayPillBackgroundBrush`）与贴底 3px 原生 `ProgressBar`（`MediaOverlayProgressTrackBrush` + 暖橘强调色）；云端订阅项在右上角显示圆角小徽章。

单击可用卡片会设置桌面壁纸。若启用了「记住选中的屏幕」，卡片选中态通过 `ListViewItemPresenter` 的 `2px` 圆角暖橘外框（`AccentFillColorDefaultBrush` + `OverlayCornerRadius`）与该屏幕当前壁纸关联；否则在需要时选择目标显示器。拖入覆盖层 `AddFilePanel` 使用圆角暖橘虚线框（`RadiusX="12"`）与大号主题字形，忙碌遮罩 `BusyPanel` 居中显示 `40×40` `ProgressRing`。更多按钮及右键菜单提供「关于」「设置壁纸」「预览」「自定义」「在文件夹中显示」「导出」「删除」「编辑」等现有命令；不支持的命令按条目状态禁用。

卡片交互保持 150ms 平滑透明度反馈，不放大溢出格子从而避免遮挡相邻卡片操作；减少动态效果设置下仍能通过对比边框辨认焦点与选中。卡片、更多/取消下载按钮和菜单均应可由键盘到达且具完整可访问名称。

## 关键状态与反馈

| 状态 | 界面要求 |
| --- | --- |
| 本地库为空 | 通过共享 `StatusPlaceholder`（`Tone="Brand"`）居中展示图标徽章、引导文案与「添加壁纸」主按钮；不显示空网格或在线内容。 |
| 搜索无结果 | 通过共享 `StatusPlaceholder`（`Tone="Neutral"`）居中说明没有匹配的本地壁纸，并提示更换关键词或清空顶部搜索框。 |
| 拖入文件或链接 | 只在拖入时显示页面覆盖提示与可见投放区域；离开或完成后收起，成功、取消和失败沿用现有导入流程反馈。 |
| 导入／下载中 | 条目显示进度与取消；全局批量导入显示导入进度。取消或失败不能让半成品看起来可设置。 |
| 壁纸已应用 | 与当前目标显示器的实际桌面状态一致；切换显示器或布局后更新选中提示。 |
| 删除 | 先显示现有确认对话框；确认后才移除本地条目与文件。失败时保留条目并给出错误，不以视觉移除冒充成功。 |
| 预览或编辑 | 从菜单进入原有流程；返回图库后保留可识别的卡片位置与焦点。 |

## 验收

从主窗口「本地库」进入，检查搜索标题／描述／标签、清空、卡片单击设置、目标显示器选择、更多菜单、独立预览、添加文件／链接、拖入、导入进度与取消、删除确认及失败反馈。删除、编辑和设置桌面应验证实际结果，不能只看界面变化。多显示器至少覆盖逐屏、跨屏和复制布局。

在主窗口最小 700 × 700 DIP 与常用大窗口、100%／200% 缩放、浅色／深色／高对比度下检查封面比例、文字对比、焦点、菜单位置、拖入覆盖层和横向滚动。保留运行截图与未验证项。本文只整理现有设计并提出两处空态补齐建议；没有修改 XAML 或交互，也未进行实机视觉与播放验收。
