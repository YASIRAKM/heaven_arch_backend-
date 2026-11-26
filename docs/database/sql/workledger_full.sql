-- =====================================================================
-- Heaven Architecture WorkLedger Operations — FULL INSTALL (database + schema + seed)
-- mysql -u root -p < workledger_full.sql      (demo data is separate: 04_demo_data.sql)
-- =====================================================================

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

USE `workledger`;

-- =====================================================================
-- Heaven Architecture WorkLedger Operations — 02 schema (38 tables + history)
-- Generated from the EF Core migrations (Oracle MySql.EntityFrameworkCore 10).
-- Do not edit by hand; regenerate with:
--   dotnet ef migrations script --project src/HeavenArchitecture.Infrastructure --startup-project src/HeavenArchitecture.Api
-- Records the migration in __EFMigrationsHistory so the API and dotnet ef database update
-- treat this database as up to date. Run inside the target database (USE workledger; or defaultdb).
-- Migration: InitialWorkLedger   EF Core 10.0.12   MySQL 8.0 / 8.4
-- =====================================================================
CREATE TABLE IF NOT EXISTS `__EFMigrationsHistory` (
    `MigrationId` varchar(150) NOT NULL,
    `ProductVersion` varchar(32) NOT NULL,
    PRIMARY KEY (`MigrationId`)
);

START TRANSACTION;
CREATE TABLE `AuditEvents` (
    `Id` char(36) NOT NULL,
    `ActorUserId` char(36) NULL,
    `Action` varchar(100) NOT NULL,
    `EntityType` varchar(100) NOT NULL,
    `EntityId` varchar(64) NOT NULL,
    `BeforeJson` longtext NULL,
    `AfterJson` longtext NULL,
    `Reason` varchar(500) NULL,
    `TraceId` varchar(100) NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    `UpdatedAtUtc` datetime(6) NOT NULL,
    `CreatedByUserId` char(36) NULL,
    `UpdatedByUserId` char(36) NULL,
    `BusinessId` char(36) NOT NULL,
    PRIMARY KEY (`Id`)
);

CREATE TABLE `Businesses` (
    `Id` char(36) NOT NULL,
    `Name` varchar(200) NOT NULL,
    `Currency` varchar(3) NOT NULL,
    `TimeZoneId` varchar(100) NOT NULL,
    `Address` varchar(500) NULL,
    `Phone` varchar(50) NULL,
    `Email` varchar(256) NULL,
    `IsActive` tinyint(1) NOT NULL,
    `WeekStartsOn` varchar(40) NOT NULL,
    `HalfDayUnits` decimal(4,2) NOT NULL,
    `LeaveUnits` decimal(4,2) NOT NULL,
    `MonthlyToDailyDivisor` decimal(6,2) NOT NULL,
    `QuotationNumberPrefix` varchar(10) NOT NULL,
    `NextQuotationSequence` int NOT NULL,
    `SettlementNumberPrefix` varchar(10) NOT NULL,
    `NextSettlementSequence` int NOT NULL,
    `ConcurrencyStamp` char(36) NOT NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    `UpdatedAtUtc` datetime(6) NOT NULL,
    `CreatedByUserId` char(36) NULL,
    `UpdatedByUserId` char(36) NULL,
    PRIMARY KEY (`Id`)
);

CREATE TABLE `CaptureRecords` (
    `Id` char(36) NOT NULL,
    `Mode` varchar(40) NOT NULL,
    `Target` varchar(40) NOT NULL,
    `ProjectId` char(36) NULL,
    `VendorId` char(36) NULL,
    `Transcript` longtext NULL,
    `Provider` varchar(100) NULL,
    `OriginalFieldsJson` longtext NULL,
    `ReviewedFieldsJson` longtext NULL,
    `Confidence` decimal(5,4) NULL,
    `State` varchar(40) NOT NULL,
    `ProcessingError` varchar(1000) NULL,
    `ReviewerUserId` char(36) NULL,
    `ReviewedAtUtc` datetime(6) NULL,
    `ConfirmedAtUtc` datetime(6) NULL,
    `RejectedAtUtc` datetime(6) NULL,
    `RejectReason` varchar(500) NULL,
    `ResultMaterialBillId` char(36) NULL,
    `ResultExpenseId` char(36) NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    `UpdatedAtUtc` datetime(6) NOT NULL,
    `CreatedByUserId` char(36) NULL,
    `UpdatedByUserId` char(36) NULL,
    `BusinessId` char(36) NOT NULL,
    PRIMARY KEY (`Id`)
);

CREATE TABLE `CashAccounts` (
    `Id` char(36) NOT NULL,
    `Name` varchar(100) NOT NULL,
    `Type` varchar(40) NOT NULL,
    `OpeningBalance` decimal(18,2) NOT NULL,
    `OpeningDate` date NOT NULL,
    `IsDefault` tinyint(1) NOT NULL,
    `IsActive` tinyint(1) NOT NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    `UpdatedAtUtc` datetime(6) NOT NULL,
    `CreatedByUserId` char(36) NULL,
    `UpdatedByUserId` char(36) NULL,
    `BusinessId` char(36) NOT NULL,
    PRIMARY KEY (`Id`)
);

CREATE TABLE `Clients` (
    `Id` char(36) NOT NULL,
    `Name` varchar(200) NOT NULL,
    `Place` varchar(200) NULL,
    `Phone` varchar(50) NULL,
    `Email` varchar(256) NULL,
    `Notes` varchar(2000) NULL,
    `IsArchived` tinyint(1) NOT NULL,
    `ArchivedAtUtc` datetime(6) NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    `UpdatedAtUtc` datetime(6) NOT NULL,
    `CreatedByUserId` char(36) NULL,
    `UpdatedByUserId` char(36) NULL,
    `BusinessId` char(36) NOT NULL,
    PRIMARY KEY (`Id`)
);

CREATE TABLE `Employees` (
    `Id` char(36) NOT NULL,
    `FullName` varchar(200) NOT NULL,
    `Role` varchar(100) NULL,
    `Phone` varchar(50) NULL,
    `Email` varchar(256) NULL,
    `JoiningDate` date NOT NULL,
    `WageType` varchar(40) NOT NULL,
    `DailyRate` decimal(18,2) NOT NULL,
    `MonthlySalary` decimal(18,2) NOT NULL,
    `HourlyOtRate` decimal(18,2) NOT NULL,
    `ShiftOtRate` decimal(18,2) NOT NULL,
    `PayeeDetails` varchar(300) NULL,
    `IsActive` tinyint(1) NOT NULL,
    `Notes` varchar(2000) NULL,
    `IsDeleted` tinyint(1) NOT NULL,
    `DeletedAtUtc` datetime(6) NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    `UpdatedAtUtc` datetime(6) NOT NULL,
    `CreatedByUserId` char(36) NULL,
    `UpdatedByUserId` char(36) NULL,
    `BusinessId` char(36) NOT NULL,
    PRIMARY KEY (`Id`)
);

CREATE TABLE `ExportJobs` (
    `Id` char(36) NOT NULL,
    `ReportType` varchar(40) NOT NULL,
    `Format` varchar(40) NOT NULL,
    `FiltersJson` longtext NOT NULL,
    `IncludeAttachments` tinyint(1) NOT NULL,
    `Status` varchar(40) NOT NULL,
    `FileAttachmentId` char(36) NULL,
    `CompletedAtUtc` datetime(6) NULL,
    `ExpiresAtUtc` datetime(6) NOT NULL,
    `Error` varchar(1000) NULL,
    `RequestedByUserId` char(36) NOT NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    `UpdatedAtUtc` datetime(6) NOT NULL,
    `CreatedByUserId` char(36) NULL,
    `UpdatedByUserId` char(36) NULL,
    `BusinessId` char(36) NOT NULL,
    PRIMARY KEY (`Id`)
);

CREATE TABLE `FileAttachments` (
    `Id` char(36) NOT NULL,
    `StorageKey` varchar(500) NOT NULL,
    `OriginalFileName` varchar(260) NOT NULL,
    `ContentType` varchar(100) NOT NULL,
    `SizeBytes` bigint NOT NULL,
    `Sha256` varchar(64) NULL,
    `PageCount` int NULL,
    `OwnerType` varchar(100) NOT NULL,
    `OwnerId` char(36) NULL,
    `UploadedByUserId` char(36) NULL,
    `RetainUntilUtc` datetime(6) NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    `UpdatedAtUtc` datetime(6) NOT NULL,
    `CreatedByUserId` char(36) NULL,
    `UpdatedByUserId` char(36) NULL,
    `BusinessId` char(36) NOT NULL,
    PRIMARY KEY (`Id`)
);

CREATE TABLE `IdempotencyRecords` (
    `Id` char(36) NOT NULL,
    `IdempotencyKey` varchar(200) NOT NULL,
    `Route` varchar(300) NOT NULL,
    `RequestHash` varchar(128) NOT NULL,
    `StatusCode` int NOT NULL,
    `ResponseBody` longtext NOT NULL,
    `ExpiresAtUtc` datetime(6) NOT NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    `UpdatedAtUtc` datetime(6) NOT NULL,
    `CreatedByUserId` char(36) NULL,
    `UpdatedByUserId` char(36) NULL,
    `BusinessId` char(36) NOT NULL,
    PRIMARY KEY (`Id`)
);

CREATE TABLE `PayrollRuns` (
    `Id` char(36) NOT NULL,
    `WeekStart` date NOT NULL,
    `WeekEnd` date NOT NULL,
    `Status` varchar(40) NOT NULL,
    `TotalRegularPay` decimal(18,2) NOT NULL,
    `TotalOtPay` decimal(18,2) NOT NULL,
    `TotalAdvances` decimal(18,2) NOT NULL,
    `TotalDeductions` decimal(18,2) NOT NULL,
    `TotalNetPay` decimal(18,2) NOT NULL,
    `GeneratedAtUtc` datetime(6) NOT NULL,
    `ApprovedByUserId` char(36) NULL,
    `ApprovedAtUtc` datetime(6) NULL,
    `Notes` varchar(1000) NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    `UpdatedAtUtc` datetime(6) NOT NULL,
    `CreatedByUserId` char(36) NULL,
    `UpdatedByUserId` char(36) NULL,
    `BusinessId` char(36) NOT NULL,
    PRIMARY KEY (`Id`)
);

CREATE TABLE `Shares` (
    `Id` char(36) NOT NULL,
    `ExportJobId` char(36) NULL,
    `FileAttachmentId` char(36) NULL,
    `Label` varchar(200) NULL,
    `ExpiresAtUtc` datetime(6) NOT NULL,
    `RevokedAtUtc` datetime(6) NULL,
    `DownloadCount` int NOT NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    `UpdatedAtUtc` datetime(6) NOT NULL,
    `CreatedByUserId` char(36) NULL,
    `UpdatedByUserId` char(36) NULL,
    `BusinessId` char(36) NOT NULL,
    PRIMARY KEY (`Id`)
);

CREATE TABLE `Users` (
    `Id` char(36) NOT NULL,
    `Email` varchar(256) NOT NULL,
    `FullName` varchar(200) NOT NULL,
    `Phone` varchar(50) NULL,
    `PasswordHash` varchar(500) NOT NULL,
    `EmailConfirmed` tinyint(1) NOT NULL,
    `GoogleSubject` varchar(100) NULL,
    `IsActive` tinyint(1) NOT NULL,
    `LastLoginAtUtc` datetime(6) NULL,
    `PasswordResetTokenHash` varchar(128) NULL,
    `PasswordResetExpiresAtUtc` datetime(6) NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    `UpdatedAtUtc` datetime(6) NOT NULL,
    `CreatedByUserId` char(36) NULL,
    `UpdatedByUserId` char(36) NULL,
    PRIMARY KEY (`Id`)
);

CREATE TABLE `Vendors` (
    `Id` char(36) NOT NULL,
    `Name` varchar(200) NOT NULL,
    `ContactPerson` varchar(200) NULL,
    `Phone` varchar(50) NULL,
    `Email` varchar(256) NULL,
    `Category` varchar(100) NULL,
    `Address` varchar(500) NULL,
    `Gstin` varchar(20) NULL,
    `OpeningBalance` decimal(18,2) NOT NULL,
    `OpeningBalanceDate` date NULL,
    `Notes` varchar(2000) NULL,
    `IsArchived` tinyint(1) NOT NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    `UpdatedAtUtc` datetime(6) NOT NULL,
    `CreatedByUserId` char(36) NULL,
    `UpdatedByUserId` char(36) NULL,
    `BusinessId` char(36) NOT NULL,
    PRIMARY KEY (`Id`)
);

CREATE TABLE `CashbookEntries` (
    `Id` char(36) NOT NULL,
    `CashAccountId` char(36) NOT NULL,
    `EntryDate` date NOT NULL,
    `Direction` varchar(40) NOT NULL,
    `Amount` decimal(18,2) NOT NULL,
    `SourceType` varchar(50) NOT NULL,
    `SourceId` char(36) NOT NULL,
    `Description` varchar(500) NOT NULL,
    `ProjectId` char(36) NULL,
    `ReconciliationState` varchar(40) NOT NULL,
    `ReversesEntryId` char(36) NULL,
    `IsReversed` tinyint(1) NOT NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    `UpdatedAtUtc` datetime(6) NOT NULL,
    `CreatedByUserId` char(36) NULL,
    `UpdatedByUserId` char(36) NULL,
    `BusinessId` char(36) NOT NULL,
    PRIMARY KEY (`Id`),
    CONSTRAINT `FK_CashbookEntries_CashAccounts_CashAccountId` FOREIGN KEY (`CashAccountId`) REFERENCES `CashAccounts` (`Id`) ON DELETE RESTRICT
);

CREATE TABLE `Projects` (
    `Id` char(36) NOT NULL,
    `ClientId` char(36) NOT NULL,
    `Name` varchar(200) NOT NULL,
    `Category` varchar(40) NOT NULL,
    `SiteAddress` varchar(500) NULL,
    `Place` varchar(200) NULL,
    `GroundFloorSqft` decimal(12,2) NOT NULL,
    `FirstFloorSqft` decimal(12,2) NOT NULL,
    `TotalSqft` decimal(12,2) NOT NULL,
    `TotalSqftOverridden` tinyint(1) NOT NULL,
    `DesignerName` varchar(200) NULL,
    `ContractorName` varchar(200) NULL,
    `Status` varchar(40) NOT NULL,
    `StartDate` date NULL,
    `EndDate` date NULL,
    `Notes` varchar(2000) NULL,
    `ClosedAtUtc` datetime(6) NULL,
    `ClosedBySettlementId` char(36) NULL,
    `IsArchived` tinyint(1) NOT NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    `UpdatedAtUtc` datetime(6) NOT NULL,
    `CreatedByUserId` char(36) NULL,
    `UpdatedByUserId` char(36) NULL,
    `BusinessId` char(36) NOT NULL,
    PRIMARY KEY (`Id`),
    CONSTRAINT `FK_Projects_Clients_ClientId` FOREIGN KEY (`ClientId`) REFERENCES `Clients` (`Id`) ON DELETE RESTRICT
);

CREATE TABLE `EmployeeAdvances` (
    `Id` char(36) NOT NULL,
    `EmployeeId` char(36) NOT NULL,
    `AdvanceDate` date NOT NULL,
    `Amount` decimal(18,2) NOT NULL,
    `Reason` varchar(300) NULL,
    `Status` varchar(40) NOT NULL,
    `CashAccountId` char(36) NOT NULL,
    `RecoveredInPaymentId` char(36) NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    `UpdatedAtUtc` datetime(6) NOT NULL,
    `CreatedByUserId` char(36) NULL,
    `UpdatedByUserId` char(36) NULL,
    `BusinessId` char(36) NOT NULL,
    PRIMARY KEY (`Id`),
    CONSTRAINT `FK_EmployeeAdvances_CashAccounts_CashAccountId` FOREIGN KEY (`CashAccountId`) REFERENCES `CashAccounts` (`Id`) ON DELETE RESTRICT,
    CONSTRAINT `FK_EmployeeAdvances_Employees_EmployeeId` FOREIGN KEY (`EmployeeId`) REFERENCES `Employees` (`Id`) ON DELETE RESTRICT
);

CREATE TABLE `PayrollDeductions` (
    `Id` char(36) NOT NULL,
    `EmployeeId` char(36) NOT NULL,
    `DeductionDate` date NOT NULL,
    `Amount` decimal(18,2) NOT NULL,
    `Reason` varchar(500) NOT NULL,
    `IsApproved` tinyint(1) NOT NULL,
    `AppliedToPaymentId` char(36) NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    `UpdatedAtUtc` datetime(6) NOT NULL,
    `CreatedByUserId` char(36) NULL,
    `UpdatedByUserId` char(36) NULL,
    `BusinessId` char(36) NOT NULL,
    PRIMARY KEY (`Id`),
    CONSTRAINT `FK_PayrollDeductions_Employees_EmployeeId` FOREIGN KEY (`EmployeeId`) REFERENCES `Employees` (`Id`) ON DELETE RESTRICT
);

CREATE TABLE `Vehicles` (
    `Id` char(36) NOT NULL,
    `Name` varchar(200) NOT NULL,
    `VehicleType` varchar(100) NULL,
    `RegistrationNumber` varchar(50) NOT NULL,
    `Model` varchar(200) NULL,
    `Ownership` varchar(40) NOT NULL,
    `OperatorEmployeeId` char(36) NULL,
    `OperatorName` varchar(200) NULL,
    `Status` varchar(40) NOT NULL,
    `Notes` varchar(2000) NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    `UpdatedAtUtc` datetime(6) NOT NULL,
    `CreatedByUserId` char(36) NULL,
    `UpdatedByUserId` char(36) NULL,
    `BusinessId` char(36) NOT NULL,
    PRIMARY KEY (`Id`),
    CONSTRAINT `FK_Vehicles_Employees_OperatorEmployeeId` FOREIGN KEY (`OperatorEmployeeId`) REFERENCES `Employees` (`Id`) ON DELETE SET NULL
);

CREATE TABLE `PayrollPayments` (
    `Id` char(36) NOT NULL,
    `PayrollRunId` char(36) NOT NULL,
    `EmployeeId` char(36) NOT NULL,
    `EmployeeNameSnapshot` varchar(200) NOT NULL,
    `WageTypeSnapshot` varchar(40) NOT NULL,
    `DailyRateSnapshot` decimal(18,2) NOT NULL,
    `HourlyOtRateSnapshot` decimal(18,2) NOT NULL,
    `ShiftOtRateSnapshot` decimal(18,2) NOT NULL,
    `PayeeDetailsSnapshot` varchar(300) NULL,
    `AttendanceIdsJson` longtext NOT NULL,
    `AllocationJson` longtext NOT NULL,
    `PayableUnits` decimal(8,2) NOT NULL,
    `RegularPay` decimal(18,2) NOT NULL,
    `OvertimeHours` decimal(8,2) NOT NULL,
    `OvertimeShifts` decimal(8,2) NOT NULL,
    `OtPay` decimal(18,2) NOT NULL,
    `GrossPay` decimal(18,2) NOT NULL,
    `Advances` decimal(18,2) NOT NULL,
    `Deductions` decimal(18,2) NOT NULL,
    `NetPay` decimal(18,2) NOT NULL,
    `CalculationNotes` varchar(1000) NULL,
    `Status` varchar(40) NOT NULL,
    `PaidAtUtc` datetime(6) NULL,
    `PaidDate` date NULL,
    `PaymentMode` varchar(40) NULL,
    `CashAccountId` char(36) NULL,
    `PaymentReference` varchar(200) NULL,
    `CancelledAtUtc` datetime(6) NULL,
    `CancelReason` varchar(500) NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    `UpdatedAtUtc` datetime(6) NOT NULL,
    `CreatedByUserId` char(36) NULL,
    `UpdatedByUserId` char(36) NULL,
    `BusinessId` char(36) NOT NULL,
    PRIMARY KEY (`Id`),
    CONSTRAINT `FK_PayrollPayments_Employees_EmployeeId` FOREIGN KEY (`EmployeeId`) REFERENCES `Employees` (`Id`) ON DELETE RESTRICT,
    CONSTRAINT `FK_PayrollPayments_PayrollRuns_PayrollRunId` FOREIGN KEY (`PayrollRunId`) REFERENCES `PayrollRuns` (`Id`) ON DELETE RESTRICT
);

CREATE TABLE `RefreshTokens` (
    `Id` char(36) NOT NULL,
    `UserId` char(36) NOT NULL,
    `BusinessId` char(36) NOT NULL,
    `TokenHash` varchar(128) NOT NULL,
    `FamilyId` char(36) NOT NULL,
    `DeviceId` varchar(100) NULL,
    `ExpiresAtUtc` datetime(6) NOT NULL,
    `RevokedAtUtc` datetime(6) NULL,
    `ReplacedByTokenHash` varchar(128) NULL,
    `CreatedByIp` varchar(64) NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    `UpdatedAtUtc` datetime(6) NOT NULL,
    `CreatedByUserId` char(36) NULL,
    `UpdatedByUserId` char(36) NULL,
    PRIMARY KEY (`Id`),
    CONSTRAINT `FK_RefreshTokens_Users_UserId` FOREIGN KEY (`UserId`) REFERENCES `Users` (`Id`) ON DELETE CASCADE
);

CREATE TABLE `UserBusinessMemberships` (
    `Id` char(36) NOT NULL,
    `UserId` char(36) NOT NULL,
    `BusinessId` char(36) NOT NULL,
    `Role` varchar(40) NOT NULL,
    `IsDefault` tinyint(1) NOT NULL,
    `IsActive` tinyint(1) NOT NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    `UpdatedAtUtc` datetime(6) NOT NULL,
    `CreatedByUserId` char(36) NULL,
    `UpdatedByUserId` char(36) NULL,
    PRIMARY KEY (`Id`),
    CONSTRAINT `FK_UserBusinessMemberships_Businesses_BusinessId` FOREIGN KEY (`BusinessId`) REFERENCES `Businesses` (`Id`) ON DELETE CASCADE,
    CONSTRAINT `FK_UserBusinessMemberships_Users_UserId` FOREIGN KEY (`UserId`) REFERENCES `Users` (`Id`) ON DELETE CASCADE
);

CREATE TABLE `VendorLedgerEntries` (
    `Id` char(36) NOT NULL,
    `VendorId` char(36) NOT NULL,
    `EntryDate` date NOT NULL,
    `Direction` varchar(40) NOT NULL,
    `Kind` varchar(40) NOT NULL,
    `Amount` decimal(18,2) NOT NULL,
    `SourceType` varchar(50) NOT NULL,
    `SourceId` char(36) NOT NULL,
    `Description` varchar(500) NOT NULL,
    `ProjectId` char(36) NULL,
    `ReversesEntryId` char(36) NULL,
    `IsReversed` tinyint(1) NOT NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    `UpdatedAtUtc` datetime(6) NOT NULL,
    `CreatedByUserId` char(36) NULL,
    `UpdatedByUserId` char(36) NULL,
    `BusinessId` char(36) NOT NULL,
    PRIMARY KEY (`Id`),
    CONSTRAINT `FK_VendorLedgerEntries_Vendors_VendorId` FOREIGN KEY (`VendorId`) REFERENCES `Vendors` (`Id`) ON DELETE RESTRICT
);

CREATE TABLE `VendorPayments` (
    `Id` char(36) NOT NULL,
    `VendorId` char(36) NOT NULL,
    `PaymentDate` date NOT NULL,
    `Amount` decimal(18,2) NOT NULL,
    `Mode` varchar(40) NOT NULL,
    `CashAccountId` char(36) NOT NULL,
    `ProjectId` char(36) NULL,
    `Reference` varchar(200) NULL,
    `Notes` varchar(1000) NULL,
    `Status` varchar(40) NOT NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    `UpdatedAtUtc` datetime(6) NOT NULL,
    `CreatedByUserId` char(36) NULL,
    `UpdatedByUserId` char(36) NULL,
    `BusinessId` char(36) NOT NULL,
    PRIMARY KEY (`Id`),
    CONSTRAINT `FK_VendorPayments_CashAccounts_CashAccountId` FOREIGN KEY (`CashAccountId`) REFERENCES `CashAccounts` (`Id`) ON DELETE RESTRICT,
    CONSTRAINT `FK_VendorPayments_Vendors_VendorId` FOREIGN KEY (`VendorId`) REFERENCES `Vendors` (`Id`) ON DELETE RESTRICT
);

CREATE TABLE `AttendanceRecords` (
    `Id` char(36) NOT NULL,
    `EmployeeId` char(36) NOT NULL,
    `WorkDate` date NOT NULL,
    `Status` varchar(40) NOT NULL,
    `Units` decimal(4,2) NOT NULL,
    `ProjectId` char(36) NULL,
    `OvertimeHours` decimal(6,2) NOT NULL,
    `OvertimeShifts` decimal(4,2) NOT NULL,
    `Note` varchar(1000) NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    `UpdatedAtUtc` datetime(6) NOT NULL,
    `CreatedByUserId` char(36) NULL,
    `UpdatedByUserId` char(36) NULL,
    `BusinessId` char(36) NOT NULL,
    PRIMARY KEY (`Id`),
    CONSTRAINT `FK_AttendanceRecords_Employees_EmployeeId` FOREIGN KEY (`EmployeeId`) REFERENCES `Employees` (`Id`) ON DELETE RESTRICT,
    CONSTRAINT `FK_AttendanceRecords_Projects_ProjectId` FOREIGN KEY (`ProjectId`) REFERENCES `Projects` (`Id`) ON DELETE RESTRICT
);

CREATE TABLE `ClientAdvances` (
    `Id` char(36) NOT NULL,
    `ProjectId` char(36) NOT NULL,
    `ReceivedDate` date NOT NULL,
    `Amount` decimal(18,2) NOT NULL,
    `Mode` varchar(40) NOT NULL,
    `CashAccountId` char(36) NOT NULL,
    `Reference` varchar(200) NULL,
    `Notes` varchar(1000) NULL,
    `Status` varchar(40) NOT NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    `UpdatedAtUtc` datetime(6) NOT NULL,
    `CreatedByUserId` char(36) NULL,
    `UpdatedByUserId` char(36) NULL,
    `BusinessId` char(36) NOT NULL,
    PRIMARY KEY (`Id`),
    CONSTRAINT `FK_ClientAdvances_CashAccounts_CashAccountId` FOREIGN KEY (`CashAccountId`) REFERENCES `CashAccounts` (`Id`) ON DELETE RESTRICT,
    CONSTRAINT `FK_ClientAdvances_Projects_ProjectId` FOREIGN KEY (`ProjectId`) REFERENCES `Projects` (`Id`) ON DELETE RESTRICT
);

CREATE TABLE `MaterialBills` (
    `Id` char(36) NOT NULL,
    `ProjectId` char(36) NULL,
    `VendorId` char(36) NOT NULL,
    `BillNumber` varchar(60) NOT NULL,
    `BillDate` date NOT NULL,
    `Category` varchar(100) NULL,
    `SiteReference` varchar(200) NULL,
    `CaptureMode` varchar(40) NOT NULL,
    `Status` varchar(40) NOT NULL,
    `GrossAmount` decimal(18,2) NOT NULL,
    `Freight` decimal(18,2) NOT NULL,
    `Loading` decimal(18,2) NOT NULL,
    `OtherCharges` decimal(18,2) NOT NULL,
    `ReturnTotal` decimal(18,2) NOT NULL,
    `OtherAdjustment` decimal(18,2) NOT NULL,
    `Rounding` decimal(18,2) NOT NULL,
    `NetAmount` decimal(18,2) NOT NULL,
    `PostedReturnTotal` decimal(18,2) NOT NULL,
    `Notes` varchar(2000) NULL,
    `SourceCaptureId` char(36) NULL,
    `ReviewedByUserId` char(36) NULL,
    `ReviewedAtUtc` datetime(6) NULL,
    `PostedByUserId` char(36) NULL,
    `PostedAtUtc` datetime(6) NULL,
    `VoidedAtUtc` datetime(6) NULL,
    `VoidReason` varchar(500) NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    `UpdatedAtUtc` datetime(6) NOT NULL,
    `CreatedByUserId` char(36) NULL,
    `UpdatedByUserId` char(36) NULL,
    `BusinessId` char(36) NOT NULL,
    PRIMARY KEY (`Id`),
    CONSTRAINT `FK_MaterialBills_Projects_ProjectId` FOREIGN KEY (`ProjectId`) REFERENCES `Projects` (`Id`) ON DELETE RESTRICT,
    CONSTRAINT `FK_MaterialBills_Vendors_VendorId` FOREIGN KEY (`VendorId`) REFERENCES `Vendors` (`Id`) ON DELETE RESTRICT
);

CREATE TABLE `ProjectAssignments` (
    `Id` char(36) NOT NULL,
    `ProjectId` char(36) NOT NULL,
    `UserId` char(36) NOT NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    `UpdatedAtUtc` datetime(6) NOT NULL,
    `CreatedByUserId` char(36) NULL,
    `UpdatedByUserId` char(36) NULL,
    `BusinessId` char(36) NOT NULL,
    PRIMARY KEY (`Id`),
    CONSTRAINT `FK_ProjectAssignments_Projects_ProjectId` FOREIGN KEY (`ProjectId`) REFERENCES `Projects` (`Id`) ON DELETE CASCADE,
    CONSTRAINT `FK_ProjectAssignments_Users_UserId` FOREIGN KEY (`UserId`) REFERENCES `Users` (`Id`) ON DELETE CASCADE
);

CREATE TABLE `ProjectAttachments` (
    `Id` char(36) NOT NULL,
    `ProjectId` char(36) NOT NULL,
    `Type` varchar(40) NOT NULL,
    `Title` varchar(200) NULL,
    `FileAttachmentId` char(36) NOT NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    `UpdatedAtUtc` datetime(6) NOT NULL,
    `CreatedByUserId` char(36) NULL,
    `UpdatedByUserId` char(36) NULL,
    `BusinessId` char(36) NOT NULL,
    PRIMARY KEY (`Id`),
    CONSTRAINT `FK_ProjectAttachments_FileAttachments_FileAttachmentId` FOREIGN KEY (`FileAttachmentId`) REFERENCES `FileAttachments` (`Id`) ON DELETE RESTRICT,
    CONSTRAINT `FK_ProjectAttachments_Projects_ProjectId` FOREIGN KEY (`ProjectId`) REFERENCES `Projects` (`Id`) ON DELETE RESTRICT
);

CREATE TABLE `ProjectLedgerEntries` (
    `Id` char(36) NOT NULL,
    `ProjectId` char(36) NOT NULL,
    `EntryDate` date NOT NULL,
    `Direction` varchar(40) NOT NULL,
    `Kind` varchar(40) NOT NULL,
    `Amount` decimal(18,2) NOT NULL,
    `SourceType` varchar(50) NOT NULL,
    `SourceId` char(36) NOT NULL,
    `Description` varchar(500) NOT NULL,
    `ReversesEntryId` char(36) NULL,
    `IsReversed` tinyint(1) NOT NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    `UpdatedAtUtc` datetime(6) NOT NULL,
    `CreatedByUserId` char(36) NULL,
    `UpdatedByUserId` char(36) NULL,
    `BusinessId` char(36) NOT NULL,
    PRIMARY KEY (`Id`),
    CONSTRAINT `FK_ProjectLedgerEntries_Projects_ProjectId` FOREIGN KEY (`ProjectId`) REFERENCES `Projects` (`Id`) ON DELETE RESTRICT
);

CREATE TABLE `Quotations` (
    `Id` char(36) NOT NULL,
    `ProjectId` char(36) NOT NULL,
    `QuotationNumber` varchar(40) NOT NULL,
    `Version` int NOT NULL,
    `RootQuotationId` char(36) NOT NULL,
    `PreviousVersionId` char(36) NULL,
    `Kind` varchar(40) NOT NULL,
    `Title` varchar(200) NOT NULL,
    `QuotationDate` date NOT NULL,
    `ValidUntil` date NULL,
    `Status` varchar(40) NOT NULL,
    `ConstructionLaborSubtotal` decimal(18,2) NOT NULL,
    `ConstructionMaterialSubtotal` decimal(18,2) NOT NULL,
    `DesignFees` decimal(18,2) NOT NULL,
    `GrandTotal` decimal(18,2) NOT NULL,
    `Notes` varchar(2000) NULL,
    `SubmittedAtUtc` datetime(6) NULL,
    `ApprovedByUserId` char(36) NULL,
    `ApprovedAtUtc` datetime(6) NULL,
    `RejectedAtUtc` datetime(6) NULL,
    `RejectReason` varchar(500) NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    `UpdatedAtUtc` datetime(6) NOT NULL,
    `CreatedByUserId` char(36) NULL,
    `UpdatedByUserId` char(36) NULL,
    `BusinessId` char(36) NOT NULL,
    PRIMARY KEY (`Id`),
    CONSTRAINT `FK_Quotations_Projects_ProjectId` FOREIGN KEY (`ProjectId`) REFERENCES `Projects` (`Id`) ON DELETE RESTRICT
);

CREATE TABLE `Settlements` (
    `Id` char(36) NOT NULL,
    `ProjectId` char(36) NOT NULL,
    `SettlementNumber` varchar(40) NOT NULL,
    `Version` int NOT NULL,
    `Status` varchar(40) NOT NULL,
    `SettlementDate` date NOT NULL,
    `ApprovedQuotations` decimal(18,2) NOT NULL,
    `ApprovedVariations` decimal(18,2) NOT NULL,
    `ContractValue` decimal(18,2) NOT NULL,
    `ClientAdvances` decimal(18,2) NOT NULL,
    `MaterialCostNet` decimal(18,2) NOT NULL,
    `LaborAllocated` decimal(18,2) NOT NULL,
    `SiteExpenses` decimal(18,2) NOT NULL,
    `VehicleCosts` decimal(18,2) NOT NULL,
    `TotalProjectCost` decimal(18,2) NOT NULL,
    `PriorSettlements` decimal(18,2) NOT NULL,
    `NetAmount` decimal(18,2) NOT NULL,
    `Direction` varchar(40) NOT NULL,
    `ProjectMargin` decimal(18,2) NOT NULL,
    `SnapshotJson` longtext NOT NULL,
    `Notes` varchar(2000) NULL,
    `CertificateAttachmentId` char(36) NULL,
    `FinalizedByUserId` char(36) NULL,
    `FinalizedAtUtc` datetime(6) NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    `UpdatedAtUtc` datetime(6) NOT NULL,
    `CreatedByUserId` char(36) NULL,
    `UpdatedByUserId` char(36) NULL,
    `BusinessId` char(36) NOT NULL,
    PRIMARY KEY (`Id`),
    CONSTRAINT `FK_Settlements_Projects_ProjectId` FOREIGN KEY (`ProjectId`) REFERENCES `Projects` (`Id`) ON DELETE RESTRICT
);

CREATE TABLE `AssetsAndExpenses` (
    `Id` char(36) NOT NULL,
    `Kind` varchar(40) NOT NULL,
    `Name` varchar(200) NOT NULL,
    `Category` varchar(100) NOT NULL,
    `EntryDate` date NOT NULL,
    `Quantity` decimal(18,3) NOT NULL,
    `Amount` decimal(18,2) NOT NULL,
    `VendorId` char(36) NULL,
    `VendorName` varchar(200) NULL,
    `Condition` varchar(100) NULL,
    `Status` varchar(40) NOT NULL,
    `AttachmentId` char(36) NULL,
    `ProjectId` char(36) NULL,
    `VehicleId` char(36) NULL,
    `CashAccountId` char(36) NULL,
    `Mode` varchar(40) NULL,
    `Notes` varchar(2000) NULL,
    `SourceMode` varchar(40) NOT NULL,
    `VoidedAtUtc` datetime(6) NULL,
    `VoidReason` varchar(500) NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    `UpdatedAtUtc` datetime(6) NOT NULL,
    `CreatedByUserId` char(36) NULL,
    `UpdatedByUserId` char(36) NULL,
    `BusinessId` char(36) NOT NULL,
    PRIMARY KEY (`Id`),
    CONSTRAINT `FK_AssetsAndExpenses_Projects_ProjectId` FOREIGN KEY (`ProjectId`) REFERENCES `Projects` (`Id`) ON DELETE RESTRICT,
    CONSTRAINT `FK_AssetsAndExpenses_Vehicles_VehicleId` FOREIGN KEY (`VehicleId`) REFERENCES `Vehicles` (`Id`) ON DELETE SET NULL,
    CONSTRAINT `FK_AssetsAndExpenses_Vendors_VendorId` FOREIGN KEY (`VendorId`) REFERENCES `Vendors` (`Id`) ON DELETE RESTRICT
);

CREATE TABLE `VehicleTransactions` (
    `Id` char(36) NOT NULL,
    `VehicleId` char(36) NOT NULL,
    `TransactionDate` date NOT NULL,
    `Direction` varchar(40) NOT NULL,
    `Category` varchar(40) NOT NULL,
    `Amount` decimal(18,2) NOT NULL,
    `ProjectId` char(36) NULL,
    `AttachmentId` char(36) NULL,
    `CashAccountId` char(36) NOT NULL,
    `Mode` varchar(40) NOT NULL,
    `Description` varchar(1000) NULL,
    `Status` varchar(40) NOT NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    `UpdatedAtUtc` datetime(6) NOT NULL,
    `CreatedByUserId` char(36) NULL,
    `UpdatedByUserId` char(36) NULL,
    `BusinessId` char(36) NOT NULL,
    PRIMARY KEY (`Id`),
    CONSTRAINT `FK_VehicleTransactions_CashAccounts_CashAccountId` FOREIGN KEY (`CashAccountId`) REFERENCES `CashAccounts` (`Id`) ON DELETE RESTRICT,
    CONSTRAINT `FK_VehicleTransactions_Projects_ProjectId` FOREIGN KEY (`ProjectId`) REFERENCES `Projects` (`Id`) ON DELETE RESTRICT,
    CONSTRAINT `FK_VehicleTransactions_Vehicles_VehicleId` FOREIGN KEY (`VehicleId`) REFERENCES `Vehicles` (`Id`) ON DELETE RESTRICT
);

CREATE TABLE `MaterialBillLines` (
    `Id` char(36) NOT NULL,
    `MaterialBillId` char(36) NOT NULL,
    `ItemName` varchar(300) NOT NULL,
    `Quantity` decimal(18,3) NOT NULL,
    `Unit` varchar(20) NOT NULL,
    `Rate` decimal(18,4) NOT NULL,
    `Amount` decimal(18,2) NOT NULL,
    `IsReturn` tinyint(1) NOT NULL,
    `SortOrder` int NOT NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    `UpdatedAtUtc` datetime(6) NOT NULL,
    `CreatedByUserId` char(36) NULL,
    `UpdatedByUserId` char(36) NULL,
    PRIMARY KEY (`Id`),
    CONSTRAINT `FK_MaterialBillLines_MaterialBills_MaterialBillId` FOREIGN KEY (`MaterialBillId`) REFERENCES `MaterialBills` (`Id`) ON DELETE CASCADE
);

CREATE TABLE `MaterialReturns` (
    `Id` char(36) NOT NULL,
    `MaterialBillId` char(36) NOT NULL,
    `ReturnDate` date NOT NULL,
    `Amount` decimal(18,2) NOT NULL,
    `Reason` varchar(500) NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    `UpdatedAtUtc` datetime(6) NOT NULL,
    `CreatedByUserId` char(36) NULL,
    `UpdatedByUserId` char(36) NULL,
    `BusinessId` char(36) NOT NULL,
    PRIMARY KEY (`Id`),
    CONSTRAINT `FK_MaterialReturns_MaterialBills_MaterialBillId` FOREIGN KEY (`MaterialBillId`) REFERENCES `MaterialBills` (`Id`) ON DELETE RESTRICT
);

CREATE TABLE `QuotationPhases` (
    `Id` char(36) NOT NULL,
    `QuotationId` char(36) NOT NULL,
    `Name` varchar(200) NOT NULL,
    `Kind` varchar(40) NOT NULL,
    `SortOrder` int NOT NULL,
    `LaborSubtotal` decimal(18,2) NOT NULL,
    `MaterialSubtotal` decimal(18,2) NOT NULL,
    `Subtotal` decimal(18,2) NOT NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    `UpdatedAtUtc` datetime(6) NOT NULL,
    `CreatedByUserId` char(36) NULL,
    `UpdatedByUserId` char(36) NULL,
    PRIMARY KEY (`Id`),
    CONSTRAINT `FK_QuotationPhases_Quotations_QuotationId` FOREIGN KEY (`QuotationId`) REFERENCES `Quotations` (`Id`) ON DELETE CASCADE
);

CREATE TABLE `MaterialReturnLines` (
    `Id` char(36) NOT NULL,
    `MaterialReturnId` char(36) NOT NULL,
    `ItemName` varchar(300) NOT NULL,
    `Quantity` decimal(18,3) NOT NULL,
    `Unit` varchar(20) NOT NULL,
    `Rate` decimal(18,4) NOT NULL,
    `Amount` decimal(18,2) NOT NULL,
    `SortOrder` int NOT NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    `UpdatedAtUtc` datetime(6) NOT NULL,
    `CreatedByUserId` char(36) NULL,
    `UpdatedByUserId` char(36) NULL,
    PRIMARY KEY (`Id`),
    CONSTRAINT `FK_MaterialReturnLines_MaterialReturns_MaterialReturnId` FOREIGN KEY (`MaterialReturnId`) REFERENCES `MaterialReturns` (`Id`) ON DELETE CASCADE
);

CREATE TABLE `QuotationLines` (
    `Id` char(36) NOT NULL,
    `PhaseId` char(36) NOT NULL,
    `ItemNo` varchar(20) NOT NULL,
    `Description` varchar(500) NOT NULL,
    `LaborAmount` decimal(18,2) NOT NULL,
    `MaterialAmount` decimal(18,2) NOT NULL,
    `LineTotal` decimal(18,2) NOT NULL,
    `SortOrder` int NOT NULL,
    `CreatedAtUtc` datetime(6) NOT NULL,
    `UpdatedAtUtc` datetime(6) NOT NULL,
    `CreatedByUserId` char(36) NULL,
    `UpdatedByUserId` char(36) NULL,
    PRIMARY KEY (`Id`),
    CONSTRAINT `FK_QuotationLines_QuotationPhases_PhaseId` FOREIGN KEY (`PhaseId`) REFERENCES `QuotationPhases` (`Id`) ON DELETE CASCADE
);

CREATE INDEX `IX_AssetsAndExpenses_BusinessId` ON `AssetsAndExpenses` (`BusinessId`);

CREATE INDEX `IX_AssetsAndExpenses_BusinessId_Kind_EntryDate` ON `AssetsAndExpenses` (`BusinessId`, `Kind`, `EntryDate`);

CREATE INDEX `IX_AssetsAndExpenses_BusinessId_ProjectId` ON `AssetsAndExpenses` (`BusinessId`, `ProjectId`);

CREATE INDEX `IX_AssetsAndExpenses_ProjectId` ON `AssetsAndExpenses` (`ProjectId`);

CREATE INDEX `IX_AssetsAndExpenses_VehicleId` ON `AssetsAndExpenses` (`VehicleId`);

CREATE INDEX `IX_AssetsAndExpenses_VendorId` ON `AssetsAndExpenses` (`VendorId`);

CREATE INDEX `IX_AttendanceRecords_BusinessId` ON `AttendanceRecords` (`BusinessId`);

CREATE UNIQUE INDEX `IX_AttendanceRecords_BusinessId_EmployeeId_WorkDate` ON `AttendanceRecords` (`BusinessId`, `EmployeeId`, `WorkDate`);

CREATE INDEX `IX_AttendanceRecords_BusinessId_ProjectId_WorkDate` ON `AttendanceRecords` (`BusinessId`, `ProjectId`, `WorkDate`);

CREATE INDEX `IX_AttendanceRecords_EmployeeId` ON `AttendanceRecords` (`EmployeeId`);

CREATE INDEX `IX_AttendanceRecords_ProjectId` ON `AttendanceRecords` (`ProjectId`);

CREATE INDEX `IX_AuditEvents_BusinessId` ON `AuditEvents` (`BusinessId`);

CREATE INDEX `IX_AuditEvents_BusinessId_CreatedAtUtc` ON `AuditEvents` (`BusinessId`, `CreatedAtUtc`);

CREATE INDEX `IX_AuditEvents_BusinessId_EntityType_EntityId` ON `AuditEvents` (`BusinessId`, `EntityType`, `EntityId`);

CREATE INDEX `IX_CaptureRecords_BusinessId` ON `CaptureRecords` (`BusinessId`);

CREATE INDEX `IX_CaptureRecords_BusinessId_ProjectId` ON `CaptureRecords` (`BusinessId`, `ProjectId`);

CREATE INDEX `IX_CaptureRecords_BusinessId_State` ON `CaptureRecords` (`BusinessId`, `State`);

CREATE INDEX `IX_CashAccounts_BusinessId` ON `CashAccounts` (`BusinessId`);

CREATE UNIQUE INDEX `IX_CashAccounts_BusinessId_Name` ON `CashAccounts` (`BusinessId`, `Name`);

CREATE INDEX `IX_CashbookEntries_BusinessId` ON `CashbookEntries` (`BusinessId`);

CREATE INDEX `IX_CashbookEntries_BusinessId_CashAccountId_EntryDate` ON `CashbookEntries` (`BusinessId`, `CashAccountId`, `EntryDate`);

CREATE INDEX `IX_CashbookEntries_CashAccountId` ON `CashbookEntries` (`CashAccountId`);

CREATE INDEX `IX_CashbookEntries_SourceType_SourceId` ON `CashbookEntries` (`SourceType`, `SourceId`);

CREATE INDEX `IX_ClientAdvances_BusinessId` ON `ClientAdvances` (`BusinessId`);

CREATE INDEX `IX_ClientAdvances_BusinessId_ProjectId_ReceivedDate` ON `ClientAdvances` (`BusinessId`, `ProjectId`, `ReceivedDate`);

CREATE INDEX `IX_ClientAdvances_CashAccountId` ON `ClientAdvances` (`CashAccountId`);

CREATE INDEX `IX_ClientAdvances_ProjectId` ON `ClientAdvances` (`ProjectId`);

CREATE INDEX `IX_Clients_BusinessId` ON `Clients` (`BusinessId`);

CREATE INDEX `IX_Clients_BusinessId_Name` ON `Clients` (`BusinessId`, `Name`);

CREATE INDEX `IX_EmployeeAdvances_BusinessId` ON `EmployeeAdvances` (`BusinessId`);

CREATE INDEX `IX_EmployeeAdvances_BusinessId_EmployeeId_Status` ON `EmployeeAdvances` (`BusinessId`, `EmployeeId`, `Status`);

CREATE INDEX `IX_EmployeeAdvances_CashAccountId` ON `EmployeeAdvances` (`CashAccountId`);

CREATE INDEX `IX_EmployeeAdvances_EmployeeId` ON `EmployeeAdvances` (`EmployeeId`);

CREATE INDEX `IX_Employees_BusinessId` ON `Employees` (`BusinessId`);

CREATE INDEX `IX_Employees_BusinessId_IsActive_FullName` ON `Employees` (`BusinessId`, `IsActive`, `FullName`);

CREATE INDEX `IX_ExportJobs_BusinessId` ON `ExportJobs` (`BusinessId`);

CREATE INDEX `IX_ExportJobs_BusinessId_CreatedAtUtc` ON `ExportJobs` (`BusinessId`, `CreatedAtUtc`);

CREATE INDEX `IX_ExportJobs_ExpiresAtUtc` ON `ExportJobs` (`ExpiresAtUtc`);

CREATE INDEX `IX_FileAttachments_BusinessId` ON `FileAttachments` (`BusinessId`);

CREATE INDEX `IX_FileAttachments_BusinessId_OwnerType_OwnerId` ON `FileAttachments` (`BusinessId`, `OwnerType`, `OwnerId`);

CREATE INDEX `IX_IdempotencyRecords_BusinessId` ON `IdempotencyRecords` (`BusinessId`);

CREATE UNIQUE INDEX `IX_IdempotencyRecords_BusinessId_IdempotencyKey` ON `IdempotencyRecords` (`BusinessId`, `IdempotencyKey`);

CREATE INDEX `IX_IdempotencyRecords_ExpiresAtUtc` ON `IdempotencyRecords` (`ExpiresAtUtc`);

CREATE INDEX `IX_MaterialBillLines_MaterialBillId` ON `MaterialBillLines` (`MaterialBillId`);

CREATE INDEX `IX_MaterialBills_BusinessId` ON `MaterialBills` (`BusinessId`);

CREATE INDEX `IX_MaterialBills_BusinessId_ProjectId_BillDate` ON `MaterialBills` (`BusinessId`, `ProjectId`, `BillDate`);

CREATE INDEX `IX_MaterialBills_BusinessId_Status` ON `MaterialBills` (`BusinessId`, `Status`);

CREATE UNIQUE INDEX `IX_MaterialBills_BusinessId_VendorId_BillNumber` ON `MaterialBills` (`BusinessId`, `VendorId`, `BillNumber`);

CREATE INDEX `IX_MaterialBills_ProjectId` ON `MaterialBills` (`ProjectId`);

CREATE INDEX `IX_MaterialBills_VendorId` ON `MaterialBills` (`VendorId`);

CREATE INDEX `IX_MaterialReturnLines_MaterialReturnId` ON `MaterialReturnLines` (`MaterialReturnId`);

CREATE INDEX `IX_MaterialReturns_BusinessId` ON `MaterialReturns` (`BusinessId`);

CREATE INDEX `IX_MaterialReturns_BusinessId_MaterialBillId` ON `MaterialReturns` (`BusinessId`, `MaterialBillId`);

CREATE INDEX `IX_MaterialReturns_MaterialBillId` ON `MaterialReturns` (`MaterialBillId`);

CREATE INDEX `IX_PayrollDeductions_BusinessId` ON `PayrollDeductions` (`BusinessId`);

CREATE INDEX `IX_PayrollDeductions_BusinessId_EmployeeId_DeductionDate` ON `PayrollDeductions` (`BusinessId`, `EmployeeId`, `DeductionDate`);

CREATE INDEX `IX_PayrollDeductions_EmployeeId` ON `PayrollDeductions` (`EmployeeId`);

CREATE INDEX `IX_PayrollPayments_BusinessId` ON `PayrollPayments` (`BusinessId`);

CREATE INDEX `IX_PayrollPayments_BusinessId_Status` ON `PayrollPayments` (`BusinessId`, `Status`);

CREATE INDEX `IX_PayrollPayments_EmployeeId` ON `PayrollPayments` (`EmployeeId`);

CREATE INDEX `IX_PayrollPayments_PayrollRunId_EmployeeId` ON `PayrollPayments` (`PayrollRunId`, `EmployeeId`);

CREATE INDEX `IX_PayrollRuns_BusinessId` ON `PayrollRuns` (`BusinessId`);

CREATE INDEX `IX_PayrollRuns_BusinessId_WeekStart_Status` ON `PayrollRuns` (`BusinessId`, `WeekStart`, `Status`);

CREATE INDEX `IX_ProjectAssignments_BusinessId` ON `ProjectAssignments` (`BusinessId`);

CREATE INDEX `IX_ProjectAssignments_BusinessId_UserId` ON `ProjectAssignments` (`BusinessId`, `UserId`);

CREATE UNIQUE INDEX `IX_ProjectAssignments_ProjectId_UserId` ON `ProjectAssignments` (`ProjectId`, `UserId`);

CREATE INDEX `IX_ProjectAssignments_UserId` ON `ProjectAssignments` (`UserId`);

CREATE INDEX `IX_ProjectAttachments_BusinessId` ON `ProjectAttachments` (`BusinessId`);

CREATE INDEX `IX_ProjectAttachments_BusinessId_ProjectId` ON `ProjectAttachments` (`BusinessId`, `ProjectId`);

CREATE INDEX `IX_ProjectAttachments_FileAttachmentId` ON `ProjectAttachments` (`FileAttachmentId`);

CREATE INDEX `IX_ProjectAttachments_ProjectId` ON `ProjectAttachments` (`ProjectId`);

CREATE INDEX `IX_ProjectLedgerEntries_BusinessId` ON `ProjectLedgerEntries` (`BusinessId`);

CREATE INDEX `IX_ProjectLedgerEntries_BusinessId_ProjectId_EntryDate` ON `ProjectLedgerEntries` (`BusinessId`, `ProjectId`, `EntryDate`);

CREATE INDEX `IX_ProjectLedgerEntries_ProjectId` ON `ProjectLedgerEntries` (`ProjectId`);

CREATE INDEX `IX_ProjectLedgerEntries_SourceType_SourceId` ON `ProjectLedgerEntries` (`SourceType`, `SourceId`);

CREATE INDEX `IX_Projects_BusinessId` ON `Projects` (`BusinessId`);

CREATE INDEX `IX_Projects_BusinessId_ClientId` ON `Projects` (`BusinessId`, `ClientId`);

CREATE INDEX `IX_Projects_BusinessId_Status` ON `Projects` (`BusinessId`, `Status`);

CREATE INDEX `IX_Projects_ClientId` ON `Projects` (`ClientId`);

CREATE INDEX `IX_QuotationLines_PhaseId` ON `QuotationLines` (`PhaseId`);

CREATE INDEX `IX_QuotationPhases_QuotationId` ON `QuotationPhases` (`QuotationId`);

CREATE INDEX `IX_Quotations_BusinessId` ON `Quotations` (`BusinessId`);

CREATE INDEX `IX_Quotations_BusinessId_ProjectId_Status` ON `Quotations` (`BusinessId`, `ProjectId`, `Status`);

CREATE UNIQUE INDEX `IX_Quotations_BusinessId_QuotationNumber_Version` ON `Quotations` (`BusinessId`, `QuotationNumber`, `Version`);

CREATE INDEX `IX_Quotations_ProjectId` ON `Quotations` (`ProjectId`);

CREATE INDEX `IX_Quotations_RootQuotationId` ON `Quotations` (`RootQuotationId`);

CREATE UNIQUE INDEX `IX_RefreshTokens_TokenHash` ON `RefreshTokens` (`TokenHash`);

CREATE INDEX `IX_RefreshTokens_UserId_FamilyId` ON `RefreshTokens` (`UserId`, `FamilyId`);

CREATE INDEX `IX_Settlements_BusinessId` ON `Settlements` (`BusinessId`);

CREATE INDEX `IX_Settlements_BusinessId_ProjectId_Status` ON `Settlements` (`BusinessId`, `ProjectId`, `Status`);

CREATE UNIQUE INDEX `IX_Settlements_BusinessId_SettlementNumber` ON `Settlements` (`BusinessId`, `SettlementNumber`);

CREATE INDEX `IX_Settlements_ProjectId` ON `Settlements` (`ProjectId`);

CREATE INDEX `IX_Shares_BusinessId` ON `Shares` (`BusinessId`);

CREATE INDEX `IX_Shares_BusinessId_ExpiresAtUtc` ON `Shares` (`BusinessId`, `ExpiresAtUtc`);

CREATE INDEX `IX_UserBusinessMemberships_BusinessId` ON `UserBusinessMemberships` (`BusinessId`);

CREATE UNIQUE INDEX `IX_UserBusinessMemberships_UserId_BusinessId` ON `UserBusinessMemberships` (`UserId`, `BusinessId`);

CREATE UNIQUE INDEX `IX_Users_Email` ON `Users` (`Email`);

CREATE UNIQUE INDEX `IX_Users_GoogleSubject` ON `Users` (`GoogleSubject`);

CREATE INDEX `IX_Vehicles_BusinessId` ON `Vehicles` (`BusinessId`);

CREATE UNIQUE INDEX `IX_Vehicles_BusinessId_RegistrationNumber` ON `Vehicles` (`BusinessId`, `RegistrationNumber`);

CREATE INDEX `IX_Vehicles_OperatorEmployeeId` ON `Vehicles` (`OperatorEmployeeId`);

CREATE INDEX `IX_VehicleTransactions_BusinessId` ON `VehicleTransactions` (`BusinessId`);

CREATE INDEX `IX_VehicleTransactions_BusinessId_ProjectId` ON `VehicleTransactions` (`BusinessId`, `ProjectId`);

CREATE INDEX `IX_VehicleTransactions_BusinessId_VehicleId_TransactionDate` ON `VehicleTransactions` (`BusinessId`, `VehicleId`, `TransactionDate`);

CREATE INDEX `IX_VehicleTransactions_CashAccountId` ON `VehicleTransactions` (`CashAccountId`);

CREATE INDEX `IX_VehicleTransactions_ProjectId` ON `VehicleTransactions` (`ProjectId`);

CREATE INDEX `IX_VehicleTransactions_VehicleId` ON `VehicleTransactions` (`VehicleId`);

CREATE INDEX `IX_VendorLedgerEntries_BusinessId` ON `VendorLedgerEntries` (`BusinessId`);

CREATE INDEX `IX_VendorLedgerEntries_BusinessId_VendorId_EntryDate` ON `VendorLedgerEntries` (`BusinessId`, `VendorId`, `EntryDate`);

CREATE INDEX `IX_VendorLedgerEntries_SourceType_SourceId` ON `VendorLedgerEntries` (`SourceType`, `SourceId`);

CREATE INDEX `IX_VendorLedgerEntries_VendorId` ON `VendorLedgerEntries` (`VendorId`);

CREATE INDEX `IX_VendorPayments_BusinessId` ON `VendorPayments` (`BusinessId`);

CREATE INDEX `IX_VendorPayments_BusinessId_VendorId_PaymentDate` ON `VendorPayments` (`BusinessId`, `VendorId`, `PaymentDate`);

CREATE INDEX `IX_VendorPayments_CashAccountId` ON `VendorPayments` (`CashAccountId`);

CREATE INDEX `IX_VendorPayments_VendorId` ON `VendorPayments` (`VendorId`);

CREATE INDEX `IX_Vendors_BusinessId` ON `Vendors` (`BusinessId`);

CREATE INDEX `IX_Vendors_BusinessId_Name` ON `Vendors` (`BusinessId`, `Name`);

INSERT INTO `__EFMigrationsHistory` (`MigrationId`, `ProductVersion`)
VALUES ('20261026173608_InitialWorkLedger', '10.0.12');

COMMIT;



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
