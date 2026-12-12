# 20: 诊断在线壁纸切页后滚动导致 UI 闪退

Status: needs-triage
Type: research

2026-12-12：按用户决定，首版暂时豁免此项，不阻塞 #16 推进。闪退根因仍未定位，保留排查记录和 `needs-triage` 状态。再次复现或取得可用原生栈后恢复排查。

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

### 2026-12-11 实机复查

- 使用基于 `a3cf7969` 并包含 #14 入口修复的 Debug/x64 暂存产物，Windows 实机连接 120 条视频记录的本机夹具。自动化逐次核验在线页、图库与收藏游客页的实际内容，确认在线页请求过第 2、3 页。
- 完成 12 轮切页后滚动，包含收藏游客页往返；另做 6 轮在服务端挂起续页响应、离开在线页后才放行，再切回并继续滚动，其中 3 轮切回后等待约 4 秒。两组均未见 WinUI 进程退出或对应应用程序错误事件。
- 又做 4 轮启动远程视频预览后立即切回图库；每次都核验预览窗口已关闭，未见 WinUI 进程退出或对应应用程序错误事件。本轮没有进入登录后的收藏网格。
- 当前共享卡片只展示静态封面。远程预览窗口持有 `MediaPlayer`，关闭时设置关闭标志、解绑媒体回调、断开播放器并释放；已排队的媒体回调在执行时检查关闭标志。在线和收藏页在导航离开时解绑 `ViewChanged`，ViewModel 丢弃失效的续页结果。
- 指定转储在本机 `%TEMP%\winapp-dumps` 中不存在，本轮也未找到可用的 `cdb` / WinDbg。原始异常栈与根因仍缺，事项继续待分诊。

## Hypotheses to Verify

1. 真正切页后，缓存页面的旧 `Loaded`/`ViewChanged` 回调与新的续页请求重叠。
2. 早期怀疑 GridView 回收卡片时会释放 `MediaPlayer`。当前卡片仅使用静态封面，这条路径不涉及播放器。预览窗口关闭是单独的生命周期路径，当前未复现。

现有证据尚不足以确认闪退根因。

## Next Steps

- 收集用户再次复现时的准确操作时序；若能稳定复现，用可控时序区分“切回后滚动”与“滚动时离开页面”，记录续页请求的开始、取消和完成顺序。
- 再次复现时，记录是否有远程预览窗口，以及崩溃前最后一次成功切页和续页的时间。
- 用 WinDbg 的 XAML/stowed exception 扩展读取转储，或取得可用的原生调用栈。
