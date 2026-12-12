-- #16 / MySQL 5.7+。仅 SELECT。由 DBA 在已选定的目标库用只读会话分段运行。
-- 不使用自动继续执行模式。先核对 A，再决定是否运行 B、C。无元数据可见性时结果未知。
-- 不导出用户、授权、密码、事件明细。下列编号对应部署手册 §4.2。

-- A. 若目标库为空、库名不符、依赖缺失或无法核实触发器，停止。
SELECT DATABASE() AS target_schema, VERSION() AS db_version;

-- 01 账号，02 OAuth，03 来源，04 收藏，05 统计，06 菜单。
-- 对照原脚本检查缺表、同名视图和引擎。01 的四张表必须全部为 InnoDB。
SELECT expected.step_no, expected.object_name, t.table_type, t.engine,
       CASE WHEN t.table_name IS NULL THEN 'ABSENT_OR_NOT_VISIBLE'
            WHEN t.table_type <> 'BASE TABLE' THEN 'CHECK_TYPE'
            WHEN expected.step_no = '01' AND t.engine <> 'InnoDB' THEN 'CHECK_ENGINE'
            ELSE 'COMPARE_DEFINITION' END AS review
FROM (
    SELECT '01' AS step_no, 'sys_user' AS object_name
    UNION ALL SELECT '01', 'oauth2_authorization'
    UNION ALL SELECT '01', 'client_refresh_token_history'
    UNION ALL SELECT '01', 'client_account_revision'
    UNION ALL SELECT '02', 'oauth2_registered_client'
    UNION ALL SELECT '03', 'customer_account_profile'
    UNION ALL SELECT '04', 'client_wallpaper_favorite'
    UNION ALL SELECT '05', 'client_analytics_event'
    UNION ALL SELECT '06', 'sys_menu'
    UNION ALL SELECT '06', 'sys_role_menu'
) AS expected
LEFT JOIN information_schema.tables AS t
  ON t.table_schema = DATABASE() AND t.table_name = expected.object_name
ORDER BY expected.step_no, expected.object_name;

-- 01/03/04/05 比对列类型、空值、默认值、自增和索引顺序。另核对 02、06 依赖列。
SELECT table_name, ordinal_position, column_name, column_type, is_nullable,
       CASE WHEN table_name IN ('client_refresh_token_history','client_account_revision',
            'customer_account_profile','client_wallpaper_favorite','client_analytics_event')
            THEN column_default END AS migration_default, extra
FROM information_schema.columns
WHERE table_schema = DATABASE()
  AND (table_name IN ('client_refresh_token_history','client_account_revision',
       'customer_account_profile','client_wallpaper_favorite','client_analytics_event',
       'oauth2_registered_client','sys_menu','sys_role_menu')
       OR (table_name = 'sys_user' AND column_name IN
           ('user_id','username','password','status','type','deleted')))
ORDER BY table_name, ordinal_position;

SELECT table_name, index_name, non_unique, seq_in_index, column_name, sub_part
FROM information_schema.statistics
WHERE table_schema = DATABASE() AND table_name IN
      ('client_refresh_token_history','client_account_revision','customer_account_profile',
       'client_wallpaper_favorite','client_analytics_event','oauth2_registered_client',
       'sys_menu','sys_role_menu')
ORDER BY table_name, index_name, seq_in_index;

-- 01 同名且仅一条，sys_user AFTER UPDATE。由 DBA 在受控终端比对触发器正文和执行权限。
-- 不向预检账号授予写权限。无行不代表不存在。
SELECT trigger_name, event_object_table, action_timing, event_manipulation,
       action_orientation, SHA2(action_statement, 256) AS body_sha256
FROM information_schema.triggers
WHERE trigger_schema = DATABASE() AND trigger_name = 'sys_user_client_revision';

-- B. 02 仅在 A 已确认 OAuth 表和列后运行。应为唯一一条且与生产脚本一致。
-- 不显示配置原文。无行、重复、JSON 非法或任一标志非 1 均须核实，不自动覆盖。
SELECT COUNT(*) AS windows_rows
FROM oauth2_registered_client WHERE client_id = 'breadj_windows';

SELECT BINARY client_id = 'breadj_windows' AS exact_client,
       BINARY client_authentication_methods = 'none' AS public_method,
       BINARY authorization_grant_types IN ('authorization_code,refresh_token',
                                          'refresh_token,authorization_code') AS grants_ok,
       BINARY redirect_uris = 'http://127.0.0.1:43822/oauth/callback' AS template_ok,
       BINARY scopes = 'profile' AS scope_ok,
       CASE WHEN JSON_VALID(client_settings) THEN
            JSON_EXTRACT(client_settings, '$."settings.client.require-proof-key"') = CAST('true' AS JSON)
            AND JSON_EXTRACT(client_settings, '$."settings.client.require-authorization-consent"') = CAST('false' AS JSON)
       END AS client_settings_ok,
       CASE WHEN JSON_VALID(token_settings) THEN
            JSON_EXTRACT(token_settings, '$."settings.token.reuse-refresh-tokens"') = CAST('false' AS JSON)
            AND JSON_UNQUOTE(JSON_EXTRACT(token_settings, '$."settings.token.access-token-format".value')) = 'reference'
            AND JSON_EXTRACT(token_settings, '$."settings.token.access-token-time-to-live"[1]') = 1800
            AND JSON_EXTRACT(token_settings, '$."settings.token.refresh-token-time-to-live"[1]') = 2592000
            AND JSON_EXTRACT(token_settings, '$."settings.token.authorization-code-time-to-live"[1]') = 300
       END AS token_settings_ok
FROM oauth2_registered_client WHERE client_id = 'breadj_windows';

-- C. 06 仅在 A 已确认菜单和关联表后运行。父节点唯一，目标同级、有效且仅授权 ROLE_ADMIN。
-- 包含软删除和冲突行。无父节点、歧义或已有错误授权时不要直接运行菜单脚本。
SELECT id, parent_id, uri, permission, type, deleted
FROM sys_menu
WHERE uri IN ('system/user/SysUserPage','system/customer/CustomerUserPage')
   OR permission = 'system:customer:manage'
ORDER BY id;

SELECT m.id, COUNT(r.menu_id) AS bindings,
       COUNT(CASE WHEN r.role_code = 'ROLE_ADMIN' THEN 1 END) AS admin_bindings
FROM sys_menu AS m LEFT JOIN sys_role_menu AS r ON r.menu_id = m.id
WHERE m.permission = 'system:customer:manage' OR m.uri = 'system/customer/CustomerUserPage'
GROUP BY m.id;
