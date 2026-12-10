# 在线壁纸替换隔离自检

在 Windows 的仓库根目录运行，需要 .NET 9 运行时和支持目标框架的 .NET SDK。

```powershell
dotnet run --project src/Lively/SelfChecks/OnlineWallpaperReplacement/OnlineWallpaperReplacement.SelfCheck.csproj
```

自检使用 .NET 控制台项目和自定义断言。场景以 `PASS: <行为>` 命名并逐项输出。断言失败时进程退出码非零。

自检使用独立临时目录，覆盖文件占用、替换回滚、取消、损坏媒体、旧编辑冲突和同目录新旧媒体的播放状态匹配。实际 mpv 播放和在线壁纸、收藏页的状态切换仍需实机验收。
