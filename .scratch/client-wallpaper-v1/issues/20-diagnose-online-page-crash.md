# 20: 诊断在线壁纸切页后滚动导致 UI 闪退

Status: needs-triage
Type: research

日期：2026-11-04

## Problem Statement

在线壁纸加载多个分页后，切到本地图库，再回到在线壁纸，偶发 UI 进程闪退。

## Reproduction

真实用户曾报告此操作会闪退，且 2026-11-04 02:09 有匹配的历史 WER 记录。不过本轮 WinApp 自动化没有真正切换 Frame，所以下列自动化序列**不是有效复现**：

1. 打开在线壁纸，滚动加载到约 65 条。
2. 切到本地图库，再切回在线壁纸。
3. 等待约 4 秒，再向下滚动一次。
4. UI 进程以 XAML 异常退出。

## Evidence and Current Findings

- 历史及本轮调试转储均报告 `Microsoft.UI.Xaml.dll` / `0xC000027B`。本轮崩溃前有 `COMException 0x8000FFFF`，随后 `Windows.ApplicationModel.Core.UnhandledError` 记录 `COMException 0x80004004`；没有定位到托管页面调用栈。
- WinApp CLI 保存了 `%TEMP%\winapp-dumps\crash-44340-20261104-022924.dmp` 和 `debug-44340-20261104-022631.log`。CLRMD 栈分析在读取异常栈时因 `ArgumentOutOfRangeException` 失败；转储约 1.3 GB，尚未用 WinDbg 检查。
- 后续核对发现，自动化点选/点击收藏只改变了导航选中标记，在线页搜索框仍可见且 `FavoritesGrid` 不存在。调试输出同时报告 `NavigationView.SelectedItem` TwoWay 绑定无法写回 `MainViewModel.SelectedMenuItem`。因此本轮转储只能说明在线页滚动可触发 XAML 崩溃，不能证明用户所述的跨页触发条件。
- 02:41 用新构建实际点击收藏时，另行确认到收藏页的独立加载崩溃：`FavoritesView.xaml` 中 `OnlineWallpaperFilterAll` 的资源试图写入 `ComboBoxItem.Text`，产生 `XamlParseException`。这是筛选控件 UID 共用导致的资源键问题，与在线滚动闪退分开处理。
- 修复导航及筛选 UID 后，真实导航已能加载收藏页。在线页加载到约 60 条后，执行一轮在线 → 本地 → 在线 → 再滚动未闪退；一次通过不能排除用户报告的间歇性问题。
- 单独滚动加载及不滚动的 10 次导航选择未复现。需先修复导航，再用真实页面切换重做用户步骤。

## Hypotheses to Verify

1. 真正切页后，缓存页面的旧 `Loaded`/`ViewChanged` 回调与新的续页请求重叠。
2. GridView 滚动回收卡片时，视频卡片的 `MediaPlayer` 释放与排队媒体回调发生竞态。

以上均为待证假设，不能作为根因结论。

## Next Steps

- 收集用户再次复现时的准确操作时序；若能稳定复现，用可控时序区分“切回后滚动”与“滚动时离开页面”，记录续页请求的开始、取消和完成顺序。
- 若请求时序正常，再隔离在线卡片视频的加载/卸载回调。
- 用 WinDbg 的 XAML/stowed exception 扩展读取转储，或取得可用的原生调用栈。
