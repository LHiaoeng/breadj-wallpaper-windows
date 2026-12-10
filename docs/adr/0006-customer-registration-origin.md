---
Status: accepted
---

# 使用独立扩展表记录用户账号注册来源端与创建方式

随着 BreadJ 生态逐步扩展到多端（Windows 壁纸端、Web 端、微信小程序及管理后台），需要可靠记录每个普通用户账号（`sys_user` 的 `CUSTOMER` 类型）的注册来源与开通路径。为继续保持与上游 Ballcat `sys_user` 表结构零耦合（与 `client_account_revision` 保持一致），不在 `sys_user` 加列，而是新增以 `user_id` 为主键的 `1:1` 扩展表 `customer_account_profile`，在创建账号的同一数据库事务内写入。

表内将来源拆分为两个不可变出生属性，使用可读的稳定字符串编码而非 `ENUM` 或数字码，以便未来接入新应用时无需改表：
- `register_client`（注册来源端，`VARCHAR(100)`）：与服务端可信的 OAuth `client_id`（对齐上游 `oauth2_registered_client.client_id` 长度）或应用标识对齐，首批约定 `admin_console`、`breadj_windows`，后续自然扩展 `breadj_web`、`breadj_weapp`。
- `register_method`（创建方式，`VARCHAR(64)`）：首批约定 `admin_provisioned`、`password`，后续自然扩展 `wechat_miniprogram`、`phone_sms`。
- 同时记录轻量审计字段 `register_ip`（自主注册来源 IP）、`provisioned_by`（管理员开通操作人 `user_id`）及 `create_time`。所有来源字段均由后端根据受信任入口上下文直接决定，不接受前端表单透传；营销推广或邀请归因留作未来独立字段。

本决策同时明确以下边界：
- **跨端身份互通**：注册来源端与创建方式仅用于管理后台展示、筛选、统计与风控审计，不作为跨端登录隔离条件。
- **与外部身份绑定分离**：`customer_account_profile` 严禁存放微信 `openid` / `unionid` 等第三方身份标识；未来接入微信等第三方登录时，另建 `1:N` 外部身份绑定表（如 `customer_external_identity`），老账号绑定微信后其原始注册来源不变。
- **存量账号处理**：扩展表无对应记录的历史 `CUSTOMER` 账号统一按未知展示，不做不可靠反推（若需标注历史管理员开通账号，由显式运维 SQL 处理）。
- **管理端查询权衡**：放弃直接复用上游 `sysUserService.queryPage` 单表分页，改为在 `CustomerProvisioningService` 中 `LEFT JOIN customer_account_profile` 并对 `(register_client, register_method)` 建索引，以支持后台普通用户列表的来源展示与下拉筛选。
