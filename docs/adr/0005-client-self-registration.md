---
Status: accepted
---

# Windows 客户端支持自主注册

Windows 客户端在现有 PKCE 授权事务中打开系统浏览器承载的自助注册页面；注册页面完成后仍回到 loopback 回调并自动登录。注册只通过现有 `/oauth2/authorize` 请求的 `intent=register` 表达，保持回调、PKCE、状态校验和令牌存储不变。

自主注册复用 `sys_user` 的 CUSTOMER 类型，不授予任何后端角色。后端以 `breadj.client-account.registration-enabled` 主开关控制能力，并使用天爱滑块验证码与按 IP 限流。用户名为 3–32 位字母、数字或下划线，密码为 8–64 位且必须同时包含字母和数字；不收集邮箱或手机号，也不提供自助找回密码，密码由管理员在后端重置。管理员开通、重置和冻结能力继续保留。

本决策 supersedes ADR 0002 中“首版正式运营暂不提供自行注册”的部分；ADR 0002 关于复用 CUSTOMER 身份和权限边界的其余决策仍然有效。
