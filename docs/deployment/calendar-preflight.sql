-- 联合上线第 07 项。MySQL 5.7+，仅 SELECT。由 DBA 分段运行，不含写入。
-- D1 在 01–06 前、06 后、07 后分别核对。库名不符、元数据不可见或依赖不全时停止。
SELECT DATABASE() AS target_db, VERSION() AS mysql_version, NOW() AS checked_at;
SELECT table_name, table_type, engine, table_collation
FROM information_schema.tables
WHERE table_schema=DATABASE() AND table_name IN
 ('sys_dict','sys_dict_item','sys_menu','sys_role_menu','lol_calendar_activity');
SELECT column_name, column_type, is_nullable, column_default, collation_name, extra
FROM information_schema.columns
WHERE table_schema=DATABASE() AND table_name='lol_calendar_activity'
ORDER BY ordinal_position;
SELECT index_name, non_unique, GROUP_CONCAT(column_name ORDER BY seq_in_index) AS indexed_columns
FROM information_schema.statistics
WHERE table_schema=DATABASE() AND table_name='lol_calendar_activity'
GROUP BY index_name, non_unique;

-- D2 仅在 D1 确认四张基础表和访问权限后运行。含逻辑删除行，避免误判可复用。
SELECT id,parent_id,title,permission,path,uri,sort,type,deleted
FROM sys_menu
WHERE id=160000 OR parent_id=160000 OR id BETWEEN 160900 AND 160903
 OR id BETWEEN 161200 AND 161203 OR parent_id IN (160900,161200)
 OR permission LIKE 'lol:calendar:%' OR uri='lol/calendar/CalendarActivityPage'
ORDER BY id;
SELECT MAX(id)+1 AS next_customer_candidate FROM sys_menu;
SELECT menu_id,role_code FROM sys_role_menu
WHERE menu_id=160000 OR menu_id BETWEEN 160900 AND 160903 OR menu_id BETWEEN 161200 AND 161203
ORDER BY menu_id,role_code;
SELECT code,title,deleted FROM sys_dict WHERE code IN ('lol_calendar_game_line','lol_calendar_category');
SELECT dict_code,`value`,name,sort,status,deleted FROM sys_dict_item
WHERE dict_code IN ('lol_calendar_game_line','lol_calendar_category') ORDER BY dict_code,sort;

-- D3 仅在 07 完整版结构确认后运行。同步前后各保存一份汇总，不导出快照或口令。
SELECT source,publish_status,deleted<>0 AS is_deleted,COUNT(*) AS rows_total,
 SUM(system_offline=1) AS system_hidden, SUM(missing_count>0) AS missing_rows
FROM lol_calendar_activity GROUP BY source,publish_status,deleted<>0;
SELECT source,COUNT(*) AS invalid_rows FROM lol_calendar_activity
WHERE source<>'MANUAL' AND (source_activity_id IS NULL OR official_snapshot IS NULL
 OR (source='LOL_WEBSITE' AND website_id IS NULL)) GROUP BY source;
SELECT source,COUNT(*) AS duplicate_groups FROM (
 SELECT source,source_activity_id FROM lol_calendar_activity WHERE source_activity_id IS NOT NULL
 GROUP BY source,source_activity_id HAVING COUNT(*)>1
) AS duplicates GROUP BY source;
