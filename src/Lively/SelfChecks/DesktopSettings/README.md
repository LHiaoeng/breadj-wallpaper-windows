# 任务栏和自动屏保自检

使用 .NET 9 Windows 控制台程序，无第三方测试框架。在仓库根目录执行

    dotnet run --project src/Lively/SelfChecks/DesktopSettings

每个 `Check` 用英文场景和预期行为命名，成功打印 PASS，失败抛出异常并以非零状态退出。默认检查版本边界、音频归属、自动屏保的启动和取消，不修改系统设置。

可选实机探测会读取当前输出设备的会话状态和瞬时峰值。先不传 PID 做对照，再传已确认的壁纸宿主 PID（示例中的 1234 需替换）。

    dotnet run --project src/Lively/SelfChecks/DesktopSettings -- --probe
    dotnet run --project src/Lively/SelfChecks/DesktopSettings -- --probe 1234

只有壁纸发声时，预期依次为 True 和 False。其他应用同时输出声音时均为 True。复用缓存的 WebView2 浏览器时，探针无法自行读取壁纸窗口句柄，需要额外传入已从该窗口确认的浏览器 PID。此结果仅代表采样当时的声音归属，完整验收见[演示方案](../../../../.scratch/upstream-taskbar-screensaver/spec.md)。
