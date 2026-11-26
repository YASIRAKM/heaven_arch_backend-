-- =====================================================================
-- Heaven Architecture WorkLedger Operations — 03 seed (required data)
-- Creates the Heaven Architecture business, its owner login and the default
-- cash accounts:
--   owner@heavenarchitecture.local / Owner@12345   (change after first login)
-- Safe to run repeatedly. Run after 02_schema.sql inside the target database.
-- =====================================================================

SET @now          = UTC_TIMESTAMP(6);
SET @today        = UTC_DATE();
SET @owner_email  = 'owner@heavenarchitecture.local';
-- ASP.NET Core Identity PasswordHasher (PBKDF2-SHA512) hash of "Owner@12345".
SET @owner_hash   = 'AQAAAAIAAYagAAAAEMspDzZh6ZRuuZnIYRgewZww4NRY5as/jRMYno7ZbFsUiYtNME0YrmDWhbKUNEVOWQ==';

-- 1) Owner user
INSERT INTO `Users` (`Id`, `Email`, `FullName`, `Phone`, `PasswordHash`, `EmailConfirmed`, `GoogleSubject`, `IsActive`, `LastLoginAtUtc`,
                     `PasswordResetTokenHash`, `PasswordResetExpiresAtUtc`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`)
SELECT '11111111-1111-4111-8111-111111111111', @owner_email, 'Heaven Architecture Owner', NULL, @owner_hash, 1, NULL, 1, NULL, NULL, NULL, @now, @now, NULL, NULL
WHERE NOT EXISTS (SELECT 1 FROM `Users` WHERE `Email` = @owner_email);
SET @user_id = (SELECT `Id` FROM `Users` WHERE `Email` = @owner_email);

-- 2) Business (reuse the owner's default business if it already exists)
SET @business_id = (SELECT `BusinessId` FROM `UserBusinessMemberships` WHERE `UserId` = @user_id ORDER BY `IsDefault` DESC, `CreatedAtUtc` LIMIT 1);
INSERT INTO `Businesses` (`Id`, `Name`, `Currency`, `TimeZoneId`, `Address`, `Phone`, `Email`, `IsActive`, `WeekStartsOn`, `HalfDayUnits`, `LeaveUnits`,
                          `MonthlyToDailyDivisor`, `QuotationNumberPrefix`, `NextQuotationSequence`, `SettlementNumberPrefix`, `NextSettlementSequence`,
                          `ConcurrencyStamp`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`)
SELECT '22222222-2222-4222-8222-222222222222', 'Heaven Architecture', 'INR', 'Asia/Kolkata', NULL, NULL, @owner_email, 1, 'Monday', 0.50, 0.00,
       26.00, 'QT', 1, 'ST', 1, UUID(), @now, @now, @user_id, @user_id
WHERE @business_id IS NULL;
SET @business_id = COALESCE(@business_id, '22222222-2222-4222-8222-222222222222');

-- 3) Owner membership
INSERT INTO `UserBusinessMemberships` (`Id`, `UserId`, `BusinessId`, `Role`, `IsDefault`, `IsActive`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`)
SELECT '33333333-3333-4333-8333-333333333333', @user_id, @business_id, 'Owner', 1, 1, @now, @now, @user_id, @user_id
WHERE NOT EXISTS (SELECT 1 FROM `UserBusinessMemberships` WHERE `UserId` = @user_id AND `BusinessId` = @business_id);

-- 4) Default cash accounts
INSERT INTO `CashAccounts` (`Id`, `Name`, `Type`, `OpeningBalance`, `OpeningDate`, `IsDefault`, `IsActive`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`, `BusinessId`)
SELECT '44444444-4444-4444-8444-444444444441', 'Cash in hand', 'Cash', 0.00, '2026-09-01', 1, 1, @now, @now, @user_id, @user_id, @business_id
WHERE NOT EXISTS (SELECT 1 FROM `CashAccounts` WHERE `BusinessId` = @business_id AND `Name` = 'Cash in hand');
INSERT INTO `CashAccounts` (`Id`, `Name`, `Type`, `OpeningBalance`, `OpeningDate`, `IsDefault`, `IsActive`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`, `BusinessId`)
SELECT '44444444-4444-4444-8444-444444444442', 'Bank', 'Bank', 0.00, '2026-09-01', 0, 1, @now, @now, @user_id, @user_id, @business_id
WHERE NOT EXISTS (SELECT 1 FROM `CashAccounts` WHERE `BusinessId` = @business_id AND `Name` = 'Bank');

SELECT @business_id AS BusinessId, @user_id AS OwnerUserId, 'seed complete' AS Status;
