-- =====================================================================
-- Heaven Architecture WorkLedger Operations — 01 create database (MySQL 8.0 / 8.4)
-- Run as an admin user (root locally, avnadmin on Aiven).
-- On Aiven you can skip this file and use the existing `defaultdb`.
-- =====================================================================

CREATE DATABASE IF NOT EXISTS `workledger`
  CHARACTER SET utf8mb4
  COLLATE utf8mb4_0900_ai_ci;

-- Optional: a dedicated application user instead of root/avnadmin.
-- Uncomment, choose a strong password, then use User=workledger in the connection string.
--
-- CREATE USER IF NOT EXISTS 'workledger'@'%' IDENTIFIED BY 'change-this-password';
-- GRANT ALL PRIVILEGES ON `workledger`.* TO 'workledger'@'%';
-- GRANT ALL PRIVILEGES ON `workledger_test`.* TO 'workledger'@'%';   -- for the API tests
-- FLUSH PRIVILEGES;
