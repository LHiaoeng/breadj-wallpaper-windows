# Client Wallpaper v1 本地验收记录（2026-10-31）

## 范围与版本

- 范围：按用户指示完成本地业务验收并区分主链与剩余边界；未部署正式环境。
- Windows：分支 `codex/client-wallpaper-v1`，验收基点 `219c693a2d0c0889242cd5d2d8b94f59913d2712`，播放器解绑修复在该基点工作树中构建并运行。
- Java 后端：`D:\IdeaProjects\light-shadow-wallpaper-admin`，分支 `codex/client-wallpaper-v1`，HEAD `ec9864ae0c2c5edb330348e4dcafe8256bc044d9`；已有本地 `application-dev.yml` 和 `admin/logs/` 未改动。
- 管理前端：`D:\WebstormProjects\light-shadow-wallpaper-client-admin`，分支 `codex/client-wallpaper-v1`，HEAD `81495716d3a1833694abe9a4636027df5a381aac`，工作树干净。
- 本机应用、服务使用已运行的本地配置；后端端口 9527，管理前端 5173。账号页保持 `test4` 登录状态；未修改账号、密码或收藏数据。
- 构建：`dotnet build src/Lively/Lively.UI.WinUI/Lively.UI.WinUI.csproj -c Debug -p:Platform=x64 --no-restore --verbosity minimal --nologo`，0 错误、306 警告。仓库无自动化测试工程；用本机 UI 复验改动触及的导航/播放生命周期。

## 执行人与共享环境

- 执行人：主 agent；在 Windows 实机通过 CUA 操作 Lively 界面，并检查本机应用事件日志和布局文件。表中 UI 证据引用本会话 2026-10-31 的 CUA 截图/可访问性树输出（`UI-1` 至 `UI-5`）；目前只保留在会话记录，未导出为仓库图片。
- 共享环境：单显示器 Windows；Lively Debug/x64，构建输出复制到本机 `src/Lively/Lively/Plugins/UI/` 后启动；本地 Java 服务使用 9527 端口，管理前端使用 5173 端口。操作时 `test4` 已登录，只读未改账号或收藏。各项目版本见上表。
- 可复核证据：UI 构建命令及退出码见本会话工具输出；修复前后崩溃依据 Windows Application Error 1000；设置与恢复依据 `WallpaperLayout.json` 的 SHA-256。没有把未测试的项目推定为通过。

## 本地业务主链

| 步骤 | 结果与证据 |
| --- | --- |
| 在线目录、类型筛选与搜索 | 通过（UI-1）。在线目录加载真实条目；搜索“战斗学院 霞 雄狮”显示视频与图片各一项，并标出类型和已下载状态。 |
| 详情与预览 | 通过（UI-2、UI-5）。视频需用户主动点“播放预览”，控制条推进至 2 秒；图片详情预览正常。 |
| 下载并导入本地库 | 通过（UI-3）。图片条目 `online-wallpaper-15542` 下载成功，UI 显示“已下载到本地”，重启后在线条目和本地库均能识别该壁纸。下载后的副本按用户环境保留。 |
| 设置桌面 | 通过（UI-4）。单屏设置图片成功，随后将原视频 `online-wallpaper-25085` 重新设回。`WallpaperLayout.json` 最终 SHA-256 与验收前一致：`5FAAAEBAF6F56BBCC50E162970169170C773454BA1B0217FBDCB14D6B3D9941E`。 |
| 在线视频详情预览后切换图库 | 修复后通过（UI-5），见下节。 |

## 修复并复验的崩溃

- 修复前可稳定复现：在线视频详情启动预览后点击“图库”，`Lively.UI.WinUI.exe` 在 `CoreMessagingXP.dll` 以 `0xc000027b` 退出；Windows Application Error 1000 时间为 2026-10-31 17:57:24。
- 根因路径：`OnlineWallpaperView.OnNavigatedFrom()` 释放 `MediaPlayer` 前，`MediaPlayerElement` 仍绑定该对象。修复是在释放前调用 `VideoPreview.SetMediaPlayer(null)`。
- 修复后按同一路径复验：启动本次构建、打开在线视频详情、主动播放至 2 秒、切换“图库”；UI 进程仍在，图库正常呈现。17:57:25 之后未发现新的 `Lively.UI.WinUI.exe` Application Error 1000。

## 仍未覆盖与门槛

主链（在线发现/预览、下载导入、单屏设置）已在本机通过；这不等于总验收或上线门槛通过。下列项目继续引用各任务的未完成记录，不由本轮推定通过：

- **M0 安全关口（阻断上线）**：#13 仍未完成 Windows 断网及恢复联网后不延期实测；按该票要求，M0 尚未通过。
- **下载/导入边界（功能验收未完）**：#14 的安全重新下载成功替换、手工本地文件导入、取消/损坏媒体/磁盘不足等边界未在本轮补测。它们不否定首次下载并设置的主路径，但仍是已实现功能的验收缺口。
- **收藏交互（功能验收未完）**：#15 的 HTTP/持久层证据见原票；本轮只读确认页面状态，没有写 test4 的收藏数据，故 Windows 收藏/取消及会话活动联动仍未验收。
- **设备与界面回归**：单屏已实测；双屏、主题及键盘操作未测。双屏按 #16 规格记为设备缺失例外，其余 UI 回归继续待补。
- **截图留存**：本会话 CUA 已观察关键页面与预览截图，但没有将其导出为仓库文件；#16 要求的持久截图证据仍待补。
- 正式环境管理员/普通用户链路及部署未执行；由用户后续按 #16 亲自核验，本记录不代表正式验收。

## 结论

本地首条用户业务主链通过，播放器导航崩溃已修复并通过同操作复验。整体本地发布门槛仍未通过，主要原因是 M0 安全实测和数个功能验收缺项；#13、#14、#15 与本票继续保持未解决状态，不部署、不宣布首版验收通过。
