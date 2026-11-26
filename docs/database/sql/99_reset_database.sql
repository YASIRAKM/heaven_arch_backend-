-- =====================================================================
-- Heaven Architecture WorkLedger Operations — 99 RESET (DESTRUCTIVE)
-- Drops every WorkLedger table in the CURRENT database (works for `workledger`
-- or Aiven `defaultdb`) so 02_schema.sql can be applied to an empty schema.
-- Permanently deletes all data. Never run against a database with real records.
-- Usage:  mysql ... -D <database> < 99_reset_database.sql
-- =====================================================================

SET FOREIGN_KEY_CHECKS = 0;
SET SESSION group_concat_max_len = 1000000;
SET @tables = (SELECT GROUP_CONCAT(CONCAT('`', table_name, '`')) FROM information_schema.tables
               WHERE table_schema = DATABASE() AND table_type = 'BASE TABLE');
SET @sql = IF(@tables IS NULL, 'SELECT ''nothing to drop'' AS Status', CONCAT('DROP TABLE IF EXISTS ', @tables));
PREPARE stmt FROM @sql;
EXECUTE stmt;
DEALLOCATE PREPARE stmt;
SET FOREIGN_KEY_CHECKS = 1;
SELECT DATABASE() AS ResetDatabase, COUNT(*) AS RemainingTables FROM information_schema.tables WHERE table_schema = DATABASE();
