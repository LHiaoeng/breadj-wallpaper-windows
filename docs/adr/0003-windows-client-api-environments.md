---
Status: accepted
---

# Windows 客户端区分生产与本地 API

首版正式安装包的 Release 构建固定使用 `https://api.breadj.com/`；Debug 构建默认使用本机 `http://127.0.0.1:9527/`，仅 Debug 可通过 `LIGHT_SHADOW_WALLPAPER_API_BASE_URL` 覆盖为本机地址。应用启动时确定本次运行的 API 基址，运行中修改环境变量不改变连接目标。这样正式用户无需配置环境变量，开发测试也不会误连生产数据。

新壁纸目录和新账号接口共用该基址；新账号的本地令牌按 API 环境隔离。现有未标记环境的 `ClientAccountTokens.dat` 不自动迁移，升级后要求重新登录，避免将测试令牌送往生产后端。旧 Gallery 保持现状：不修改它的服务地址、功能、登录凭据或环境配置。
