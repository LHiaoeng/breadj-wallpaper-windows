# Windows 客户端生态入口验收

2026-12-17

## 自动检查与构建证据

- **全仓 UI 静态规范门禁**（`scripts/check-ui-guidelines.ps1 -All`）：扫描 56 个 XAML 文件 + `zh-CN` / `en-US` 资源键核对，退出码 `0`（0 违规）。
- **生态链接与归因自检**（`Lively.Common.Services.Checks`）：退出码 `0`，覆盖 `toolbar` / `about` / `help` 六条归因链接、已有 UTM 参数去重、其他查询项与片段保留、非 HTTPS 拒绝、干净展示域名以及固定小程序搜索名 `轮换先知`。
- **增量构建与自动暂存校验**（`MSBuild Debug / x64`）：
  - `Lively.UI.WinUI`、`Lively` 及整套解决方案均为 0 错误，且新增/修改 XAML 零 `WUI2011` 分析器告警。
  - 日志确认：`[PluginStage] SHA-256 verified 'D:\breadj-wallpaper-windows\src\Lively\Lively.UI.WinUI\bin\x64\Debug\net9.0-windows10.0.22621.0\' -> 'D:\breadj-wallpaper-windows\src\Lively\Lively\bin\x64\Debug\net9.0-windows10.0.18362.0\Plugins\UI\'`。
  - 源资产 `src/Lively/Lively.UI.WinUI/Assets/qr-miniprogram-lunhuanxianzhi.jpg` 与暂存产物 `Plugins/UI/Assets/qr-miniprogram-lunhuanxianzhi.jpg` 的 SHA-256 一致（`B64B62B8BC4E65A7AE68E7F0C60BDDBDC6A7B6326835E34048E2F06D08B6375F`）。

## Gemini UI 专项审计与修复清单

1. **消除 `{x:Bind}` 与 `x:Uid` 的 OneTime 初始化竞态**：将工具栏 `ecosystemBtn` 及浮层两行链接按钮的无障碍名称与 Tooltip 从 `{x:Bind}` 改为标准 `.resw` `x:Uid` 声明，并为静态网址 Tooltip 显式标注 `Mode=OneTime` 以同时清零 `WUI2011` 与 `WMC1506` 告警。
2. **去除冗余 `Border` 套娃与统一 4pt 间距节奏**：移除浮层中包裹 `MiniProgramQrControl` 的多余外层 `Border`，将 `MiniProgramQrControl` 视觉层次收紧为「太阳码 — 12 DIP —（标题 + 4 DIP + 副文案 `LineHeight=18`）— 12 DIP — 复制按钮」，并将浮层双链行对齐至与账号浮层一致的 `ColumnSpacing="12"`、`Spacing="2"`、`VerticalAlignment="Center"`。
3. **触控目标、图标比例与无障碍反馈**：将独立复制按钮高度提升至 `MinHeight="36"`（`Padding="14,0"`、14px 图标），为复制状态文本补充 `AutomationProperties.LiveSetting="Polite"`；复制失败改用错误徽章字形 `\uE783` 避免与默认图标混淆，并补充 `Loaded` 刷新以适配运行时语言切换；同时将 `HelpView` 的网站 Tooltip 统一绑定至 `EcosystemLinks.WebsiteDisplayUrl`。

## 实机验收与待人工复核场景

- **已验证（首轮 F5 + UIA）**：700 DIP、100% 缩放下的工具栏入口、320 DIP 浮层太阳码与双链行、「关于」页默认展开的横排二维码卡片、「帮助」页网站卡片及新版描述。
- **尚未实机复核（建议 F5 顺手走查）**：UI 精修后的最终视觉效果、真机微信实扫 `from=win_client`、剪贴板实际写入与 2 秒自动恢复、200% 缩放、`浅色 / 深色 / 高对比度` 三主题对比、英文运行界面切换、完整键盘焦点顺序以及实际唤起浏览器后的落地页检查。
