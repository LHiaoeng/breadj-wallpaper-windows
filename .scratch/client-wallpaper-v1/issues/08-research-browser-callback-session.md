# 核实随机回调与浏览器重新认证的接入边界

Type: research
Labels: wayfinder:research
Mode: AFK
Status: resolved
Parent: ../map.md
Blocked by: 03

## Question

核实本项目实际 Ballcat 1.4.2 / SAS 0.4.2 与当前部署形态下，公共 Windows 客户端能否使用随机可用的 `127.0.0.1` loopback 端口，并在退出本机后即使浏览器保留 Cookie 也要求重新确认身份。核对现有授权服务的回调匹配、公共客户端注册、系统浏览器登录页、浏览器会话及退出扩展点；提出保持管理端登录兼容的最小适配路线与必须验证的反例。首次改密撤销临时授权后重新取得正常授权也纳入接入链核查。

依据 [RFC 8252 §7.3](https://www.rfc-editor.org/rfc/rfc8252.html#section-7.3) 与实际项目版本，不按上游 2.x 推断 1.x 行为。只读调查后端和管理端源码，不执行真实登录、改配置或迁移；结论引用源码与行号，区分已验证事实、建议和目标部署未知项，保存独立研究成果供首版验收票使用。

## Comments

前置决策：[确定 M0 登录与普通用户账号操作方案](03-decide-account-route.md)。

## Answer

核查结果见[随机回调与浏览器重新认证接入边界](../../../research/client-wallpaper-v1/browser-callback-session.md)。实际 Ballcat 1.4.2 依赖 SAS 0.4.2；该版授权请求已允许 `127.0.0.1` loopback 回调使用动态端口，换码仍要求与发码时回调 URI 完全一致。现有固定端口测试不构成目标部署或动态端口端到端证明。

桌面退出后撤销令牌不能保证浏览器重验身份；SAS 0.4.2 不会仅凭 `prompt=login` 对已认证 principal 强制重新登录。建议为桌面公共客户端增加一次性授权前身份确认，并在发码前重新检查 CUSTOMER 当前状态与安全版本；首次改密撤销临时授权后以新密码启动新的授权事务。保持管理员登录链独立。实际公共客户端注册、浏览器会话、网关与完整安全链仍需部署验证；本票未执行真实登录或迁移。
