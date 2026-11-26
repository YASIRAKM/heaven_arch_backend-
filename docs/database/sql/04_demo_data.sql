-- =====================================================================
-- Heaven Architecture WorkLedger Operations — 04 demo data (OPTIONAL)
-- Generated: every amount below reconciles across the project, vendor and
-- cashbook ledgers, payroll snapshots and the settlement.
--
--   Villa - Whitefield (active)       quotation QT-2026-0001 = 6,56,200 (guide sample)
--                                     variation QT-2026-0003 = 50,000 (submitted, not credited)
--   Office renovation - Indiranagar   QT-2026-0002 = 1,33,500, settled ST-2026-0001, CLOSED
--   Bills: cement 24,923.68 + loading 115.01 = 25,038.69; painting 1,00,445 − 2,640 returns
--          = 97,805; wiring 5,398.50 rounded to 5,398.00 (+ a later 99.70 return)
--   Payroll week 19–25 Oct 2026: approved, two payments paid, one pending
--
-- Also: a Site Supervisor login (supervisor@heavenarchitecture.local / Owner@12345)
-- assigned to the villa, vehicles, assets, overhead, captures, an export and a share.
-- Fixed ids + INSERT IGNORE: safe to re-run. Requires 03_seed.sql first.
-- Do NOT run on a database holding real business data.
-- =====================================================================

SET @now = UTC_TIMESTAMP(6);
SET @u   = (SELECT `Id` FROM `Users` WHERE `Email` = 'owner@heavenarchitecture.local');
SET @b   = (SELECT `BusinessId` FROM `UserBusinessMemberships` WHERE `UserId` = @u ORDER BY `IsDefault` DESC, `CreatedAtUtc` LIMIT 1);
SET @cash = (SELECT `Id` FROM `CashAccounts` WHERE `BusinessId` = @b AND `Name` = 'Cash in hand');
SET @bank = (SELECT `Id` FROM `CashAccounts` WHERE `BusinessId` = @b AND `Name` = 'Bank');
SET @owner_hash = (SELECT `PasswordHash` FROM `Users` WHERE `Id` = @u);

-- ---------------------------------------------------------------- site supervisor login + assignment
INSERT IGNORE INTO `Users` (`Id`, `Email`, `FullName`, `Phone`, `PasswordHash`, `EmailConfirmed`, `GoogleSubject`, `IsActive`, `LastLoginAtUtc`, `PasswordResetTokenHash`, `PasswordResetExpiresAtUtc`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`) VALUES
  ('ac000000-0000-4000-8000-000000000001', 'supervisor@heavenarchitecture.local', 'Suresh (Site Supervisor)', '9845000099', @owner_hash, 1, NULL, 1, NULL, NULL, NULL, @now, @now, @u, @u);

INSERT IGNORE INTO `UserBusinessMemberships` (`Id`, `UserId`, `BusinessId`, `Role`, `IsDefault`, `IsActive`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`) VALUES
  ('ac100000-0000-4000-8000-000000000001', 'ac000000-0000-4000-8000-000000000001', @b, 'SiteSupervisor', 1, 1, @now, @now, @u, @u);

INSERT IGNORE INTO `RefreshTokens` (`Id`, `UserId`, `BusinessId`, `TokenHash`, `FamilyId`, `DeviceId`, `ExpiresAtUtc`, `RevokedAtUtc`, `ReplacedByTokenHash`, `CreatedByIp`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`) VALUES
  ('ac200000-0000-4000-8000-000000000001', 'ac000000-0000-4000-8000-000000000001', @b, SHA2('demo-revoked-token', 256), 'ac300000-0000-4000-8000-000000000001', 'demo-tablet', DATE_SUB(@now, INTERVAL 1 DAY), DATE_SUB(@now, INTERVAL 2 DAY), NULL, '127.0.0.1', @now, @now, @u, @u);

-- ---------------------------------------------------------------- clients and projects
INSERT IGNORE INTO `Clients` (`Id`, `Name`, `Place`, `Phone`, `Email`, `Notes`, `IsArchived`, `ArchivedAtUtc`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`, `BusinessId`) VALUES
  ('c1000000-0000-4000-8000-000000000001', 'Mr. Rahul Sharma', 'Whitefield, Bengaluru', '9880011223', 'rahul.sharma@example.com', 'G+1 residence', 0, NULL, @now, @now, @u, @u, @b),
  ('c1000000-0000-4000-8000-000000000002', 'Ms. Priya Nair', 'Indiranagar, Bengaluru', '9900112233', 'priya.nair@example.com', 'Office interiors', 0, NULL, @now, @now, @u, @u, @b);

INSERT IGNORE INTO `Projects` (`Id`, `ClientId`, `Name`, `Category`, `SiteAddress`, `Place`, `GroundFloorSqft`, `FirstFloorSqft`, `TotalSqft`, `TotalSqftOverridden`, `DesignerName`, `ContractorName`, `Status`, `StartDate`, `EndDate`, `Notes`, `ClosedAtUtc`, `ClosedBySettlementId`, `IsArchived`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`, `BusinessId`) VALUES
  ('a1000000-0000-4000-8000-000000000001', 'c1000000-0000-4000-8000-000000000001', 'Villa - Whitefield', 'NewBuilding', 'Plot 42, Palm Meadows, Whitefield', 'Whitefield', 1250.50, 980.25, 2230.75, 0, 'Ar. Meera Iyer', 'Heaven Architecture', 'Active', '2026-10-01', NULL, NULL, NULL, NULL, 0, @now, @now, @u, @u, @b),
  ('a1000000-0000-4000-8000-000000000002', 'c1000000-0000-4000-8000-000000000002', 'Office renovation - Indiranagar', 'Renovation', '12th Main, HAL 2nd Stage, Indiranagar', 'Indiranagar', 1800.00, 0.00, 1800.00, 0, 'Ar. Meera Iyer', 'Heaven Architecture', 'Closed', '2026-09-10', '2026-10-31', NULL, '2026-10-31 12:00:00.000000', 'a9000000-0000-4000-8000-000000000001', 0, @now, @now, @u, @u, @b);

INSERT IGNORE INTO `ProjectAssignments` (`Id`, `ProjectId`, `UserId`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`, `BusinessId`) VALUES
  ('ac400000-0000-4000-8000-000000000001', 'a1000000-0000-4000-8000-000000000001', 'ac000000-0000-4000-8000-000000000001', @now, @now, @u, @u, @b);

-- ---------------------------------------------------------------- file metadata (bytes live in the API's private storage; missing files return 404)
INSERT IGNORE INTO `FileAttachments` (`Id`, `StorageKey`, `OriginalFileName`, `ContentType`, `SizeBytes`, `Sha256`, `PageCount`, `OwnerType`, `OwnerId`, `UploadedByUserId`, `RetainUntilUtc`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`, `BusinessId`) VALUES
  ('a6000000-0000-4000-8000-000000000001', 'demo/villa-3d-exterior.png', 'villa-3d-exterior.png', 'image/png', 70, '6b7fa434f92a8b80aab02d9bf1a12e49ffcae424e4013a1c4f68b67e3d2bbcd0', NULL, 'ProjectAttachment', 'a1000000-0000-4000-8000-000000000001', @u, NULL, @now, @now, @u, @u, @b),
  ('a6000000-0000-4000-8000-000000000002', 'demo/villa-ground-floor.pdf', 'villa-ground-floor.pdf', 'application/pdf', 261, NULL, 1, 'ProjectAttachment', 'a1000000-0000-4000-8000-000000000001', @u, NULL, @now, @now, @u, @u, @b),
  ('a6000000-0000-4000-8000-000000000003', 'demo/receipt-cement.png', 'receipt-cement.png', 'image/png', 70, '6b7fa434f92a8b80aab02d9bf1a12e49ffcae424e4013a1c4f68b67e3d2bbcd0', NULL, 'CaptureRecord', 'a8000000-0000-4000-8000-000000000001', @u, NULL, @now, @now, @u, @u, @b),
  ('a6000000-0000-4000-8000-000000000004', 'demo/receipt-cement-2.png', 'receipt-cement-2.png', 'image/png', 70, '6b7fa434f92a8b80aab02d9bf1a12e49ffcae424e4013a1c4f68b67e3d2bbcd0', NULL, 'CaptureRecord', 'a8000000-0000-4000-8000-000000000002', 'ac000000-0000-4000-8000-000000000001', NULL, @now, @now, @u, @u, @b),
  ('a6000000-0000-4000-8000-000000000005', 'demo/export-project-statement.csv', 'projectstatement_demo.csv', 'text/csv', 512, NULL, NULL, 'ExportJob', 'aa000000-0000-4000-8000-000000000001', @u, '2026-10-27 00:00:00.000000', @now, @now, @u, @u, @b);

INSERT IGNORE INTO `ProjectAttachments` (`Id`, `ProjectId`, `Type`, `Title`, `FileAttachmentId`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`, `BusinessId`) VALUES
  ('a7000000-0000-4000-8000-000000000001', 'a1000000-0000-4000-8000-000000000001', 'ThreeD', '3D exterior view', 'a6000000-0000-4000-8000-000000000001', @now, @now, @u, @u, @b),
  ('a7000000-0000-4000-8000-000000000002', 'a1000000-0000-4000-8000-000000000001', 'GroundFloor', 'Ground floor plan', 'a6000000-0000-4000-8000-000000000002', @now, @now, @u, @u, @b);

-- ---------------------------------------------------------------- quotations (phases and lines; totals recomputed below)
INSERT IGNORE INTO `Quotations` (`Id`, `ProjectId`, `QuotationNumber`, `Version`, `RootQuotationId`, `PreviousVersionId`, `Kind`, `Title`, `QuotationDate`, `ValidUntil`, `Status`, `ConstructionLaborSubtotal`, `ConstructionMaterialSubtotal`, `DesignFees`, `GrandTotal`, `Notes`, `SubmittedAtUtc`, `ApprovedByUserId`, `ApprovedAtUtc`, `RejectedAtUtc`, `RejectReason`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`, `BusinessId`) VALUES
  ('b1000000-0000-4000-8000-000000000001', 'a1000000-0000-4000-8000-000000000001', 'QT-2026-0001', 1, 'b1000000-0000-4000-8000-000000000001', NULL, 'Initial', 'G+1 residence — construction and design', '2026-10-02', NULL, 'Approved', 212700, 415000, 28500, 656200, NULL, '2026-10-02 18:00:00.000000', @u, '2026-10-03 10:00:00.000000', NULL, NULL, @now, @now, @u, @u, @b),
  ('b1000000-0000-4000-8000-000000000002', 'a1000000-0000-4000-8000-000000000002', 'QT-2026-0002', 1, 'b1000000-0000-4000-8000-000000000002', NULL, 'Initial', 'Office renovation', '2026-09-12', NULL, 'Approved', 40000, 85000, 8500, 133500, NULL, '2026-10-02 18:00:00.000000', @u, '2026-09-15 10:00:00.000000', NULL, NULL, @now, @now, @u, @u, @b),
  ('b1000000-0000-4000-8000-000000000003', 'a1000000-0000-4000-8000-000000000001', 'QT-2026-0003', 1, 'b1000000-0000-4000-8000-000000000003', NULL, 'Additional', 'Compound wall variation', '2026-10-20', NULL, 'Submitted', 18000, 32000, 0, 50000, NULL, '2026-10-02 18:00:00.000000', NULL, NULL, NULL, NULL, @now, @now, @u, @u, @b);

INSERT IGNORE INTO `QuotationPhases` (`Id`, `QuotationId`, `Name`, `Kind`, `SortOrder`, `LaborSubtotal`, `MaterialSubtotal`, `Subtotal`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`) VALUES
  ('b2000000-0000-4000-8000-000000000001', 'b1000000-0000-4000-8000-000000000001', 'RCC Belt', 'Construction', 1, 24000, 42000, 66000, @now, @now, @u, @u),
  ('b2000000-0000-4000-8000-000000000002', 'b1000000-0000-4000-8000-000000000001', 'Super Structure', 'Construction', 2, 54500, 200000, 254500, @now, @now, @u, @u),
  ('b2000000-0000-4000-8000-000000000003', 'b1000000-0000-4000-8000-000000000001', 'Bay Window Structure', 'Construction', 3, 6000, 8500, 14500, @now, @now, @u, @u),
  ('b2000000-0000-4000-8000-000000000004', 'b1000000-0000-4000-8000-000000000001', 'RCC Lintel, M-20', 'Construction', 4, 50000, 60000, 110000, @now, @now, @u, @u),
  ('b2000000-0000-4000-8000-000000000005', 'b1000000-0000-4000-8000-000000000001', 'RCC Roof Slab, M-20', 'Construction', 5, 75000, 100000, 175000, @now, @now, @u, @u),
  ('b2000000-0000-4000-8000-000000000006', 'b1000000-0000-4000-8000-000000000001', 'Parapet Wall', 'Construction', 6, 3200, 4500, 7700, @now, @now, @u, @u),
  ('b2000000-0000-4000-8000-000000000007', 'b1000000-0000-4000-8000-000000000001', 'Design / Permissions', 'DesignPermission', 7, 0, 28500, 28500, @now, @now, @u, @u),
  ('b2000000-0000-4000-8000-000000000008', 'b1000000-0000-4000-8000-000000000002', 'Renovation works', 'Construction', 1, 40000, 85000, 125000, @now, @now, @u, @u),
  ('b2000000-0000-4000-8000-000000000009', 'b1000000-0000-4000-8000-000000000002', 'Design / Permissions', 'DesignPermission', 2, 0, 8500, 8500, @now, @now, @u, @u),
  ('b2000000-0000-4000-8000-000000000010', 'b1000000-0000-4000-8000-000000000003', 'Compound wall', 'Construction', 1, 18000, 32000, 50000, @now, @now, @u, @u);

INSERT IGNORE INTO `QuotationLines` (`Id`, `PhaseId`, `ItemNo`, `Description`, `LaborAmount`, `MaterialAmount`, `LineTotal`, `SortOrder`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`) VALUES
  ('b3000000-0000-4000-8000-000000000001', 'b2000000-0000-4000-8000-000000000001', '1.1', 'Belt concrete', 20000, 40000, 60000, 1, @now, @now, @u, @u),
  ('b3000000-0000-4000-8000-000000000002', 'b2000000-0000-4000-8000-000000000001', '1.2', 'Plinth waterproofing / DPC', 4000, 2000, 6000, 2, @now, @now, @u, @u),
  ('b3000000-0000-4000-8000-000000000003', 'b2000000-0000-4000-8000-000000000002', '2.1', 'Doors / window frames', 9500, 80000, 89500, 1, @now, @now, @u, @u),
  ('b3000000-0000-4000-8000-000000000004', 'b2000000-0000-4000-8000-000000000002', '2.2', 'Laterite wall and 4-inch solid hollow bricks', 45000, 120000, 165000, 2, @now, @now, @u, @u),
  ('b3000000-0000-4000-8000-000000000005', 'b2000000-0000-4000-8000-000000000003', '3.1', 'Bay window concrete', 6000, 8500, 14500, 1, @now, @now, @u, @u),
  ('b3000000-0000-4000-8000-000000000006', 'b2000000-0000-4000-8000-000000000004', '4.1', 'Staircase upper chain design, rack, sunshade and column', 50000, 60000, 110000, 1, @now, @now, @u, @u),
  ('b3000000-0000-4000-8000-000000000007', 'b2000000-0000-4000-8000-000000000005', '5.1', '4-inch slab work', 60000, 80000, 140000, 1, @now, @now, @u, @u),
  ('b3000000-0000-4000-8000-000000000008', 'b2000000-0000-4000-8000-000000000005', '5.2', 'PCC and board work, M-15', 15000, 20000, 35000, 2, @now, @now, @u, @u),
  ('b3000000-0000-4000-8000-000000000009', 'b2000000-0000-4000-8000-000000000006', '6.1', '5-inch hollow-brick masonry', 3200, 4500, 7700, 1, @now, @now, @u, @u),
  ('b3000000-0000-4000-8000-000000000010', 'b2000000-0000-4000-8000-000000000007', '7.1', '2D Plan', 0, 3000, 3000, 1, @now, @now, @u, @u),
  ('b3000000-0000-4000-8000-000000000011', 'b2000000-0000-4000-8000-000000000007', '7.2', '3D Exterior', 0, 8500, 8500, 2, @now, @now, @u, @u),
  ('b3000000-0000-4000-8000-000000000012', 'b2000000-0000-4000-8000-000000000007', '7.3', 'Panchayath Permission and Completion', 0, 17000, 17000, 3, @now, @now, @u, @u),
  ('b3000000-0000-4000-8000-000000000013', 'b2000000-0000-4000-8000-000000000008', '1.1', 'Partition walls and false ceiling', 40000, 85000, 125000, 1, @now, @now, @u, @u),
  ('b3000000-0000-4000-8000-000000000014', 'b2000000-0000-4000-8000-000000000009', '2.1', '3D interior views', 0, 8500, 8500, 1, @now, @now, @u, @u),
  ('b3000000-0000-4000-8000-000000000015', 'b2000000-0000-4000-8000-000000000010', '1.1', 'Compound wall with gate pillars', 18000, 32000, 50000, 1, @now, @now, @u, @u);

-- ---------------------------------------------------------------- vendors, material bills, return, payments
INSERT IGNORE INTO `Vendors` (`Id`, `Name`, `ContactPerson`, `Phone`, `Email`, `Category`, `Address`, `Gstin`, `OpeningBalance`, `OpeningBalanceDate`, `Notes`, `IsArchived`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`, `BusinessId`) VALUES
  ('d1000000-0000-4000-8000-000000000001', 'Sri Ganesh Traders', 'Ganesh', '9845012345', NULL, 'Cement', 'Hoodi, Bengaluru', '29ABCDE1234F1Z5', 5000.00, '2026-09-30', NULL, 0, @now, @now, @u, @u, @b),
  ('d1000000-0000-4000-8000-000000000002', 'Asian Paints Dealer - Indiranagar', 'Ravi', '9845098765', NULL, 'Paint', 'Indiranagar, Bengaluru', NULL, 0.00, '2026-09-30', NULL, 0, @now, @now, @u, @u, @b),
  ('d1000000-0000-4000-8000-000000000003', 'Bright Electricals', 'Anil', '9886012345', NULL, 'Electrical', 'KR Puram, Bengaluru', NULL, 0.00, '2026-09-30', NULL, 0, @now, @now, @u, @u, @b);

INSERT IGNORE INTO `MaterialBills` (`Id`, `ProjectId`, `VendorId`, `BillNumber`, `BillDate`, `Category`, `SiteReference`, `CaptureMode`, `Status`, `GrossAmount`, `Freight`, `Loading`, `OtherCharges`, `ReturnTotal`, `OtherAdjustment`, `Rounding`, `NetAmount`, `PostedReturnTotal`, `Notes`, `SourceCaptureId`, `ReviewedByUserId`, `ReviewedAtUtc`, `PostedByUserId`, `PostedAtUtc`, `VoidedAtUtc`, `VoidReason`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`, `BusinessId`) VALUES
  ('e1000000-0000-4000-8000-000000000001', 'a1000000-0000-4000-8000-000000000001', 'd1000000-0000-4000-8000-000000000001', 'C-1001', '2026-10-08', 'Cement', NULL, 'Image', 'Posted', 24923.68, 0, 115.01, 0, 0, 0, 0, 25038.69, 0, NULL, 'a8000000-0000-4000-8000-000000000001', @u, '2026-10-08 17:00:00.000000', @u, '2026-10-08 18:00:00.000000', NULL, NULL, @now, @now, @u, @u, @b),
  ('e1000000-0000-4000-8000-000000000002', 'a1000000-0000-4000-8000-000000000002', 'd1000000-0000-4000-8000-000000000002', 'AP-2045', '2026-10-10', 'Paint', NULL, 'Manual', 'Posted', 100445.00, 0, 0, 0, 2640.00, 0, 0, 97805.00, 0, NULL, NULL, @u, '2026-10-10 17:00:00.000000', @u, '2026-10-10 18:00:00.000000', NULL, NULL, @now, @now, @u, @u, @b),
  ('e1000000-0000-4000-8000-000000000003', 'a1000000-0000-4000-8000-000000000001', 'd1000000-0000-4000-8000-000000000003', 'W-501', '2026-10-12', 'Electrical', NULL, 'Manual', 'Posted', 5398.50, 0, 0, 0, 0, 0, -0.50, 5398.00, 99.70, NULL, NULL, @u, '2026-10-12 17:00:00.000000', @u, '2026-10-12 18:00:00.000000', NULL, NULL, @now, @now, @u, @u, @b),
  ('e1000000-0000-4000-8000-000000000004', 'a1000000-0000-4000-8000-000000000001', 'd1000000-0000-4000-8000-000000000001', 'C-1002', '2026-10-24', 'Cement', NULL, 'Manual', 'Draft', 5000.00, 0, 0, 0, 0, 0, 0, 5000.00, 0, NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, @now, @now, @u, @u, @b);

INSERT IGNORE INTO `MaterialBillLines` (`Id`, `MaterialBillId`, `ItemName`, `Quantity`, `Unit`, `Rate`, `Amount`, `IsReturn`, `SortOrder`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`) VALUES
  ('e1100000-0000-4000-8000-000000000001', 'e1000000-0000-4000-8000-000000000001', 'OPC 53 grade cement', 50, 'BAG', 498.4736, 24923.68, 0, 1, @now, @now, @u, @u),
  ('e1100000-0000-4000-8000-000000000002', 'e1000000-0000-4000-8000-000000000002', 'Exterior emulsion 20L', 5, 'NOS', 18000, 90000.00, 0, 1, @now, @now, @u, @u),
  ('e1100000-0000-4000-8000-000000000003', 'e1000000-0000-4000-8000-000000000002', 'Primer 10L', 5, 'NOS', 2089, 10445.00, 0, 2, @now, @now, @u, @u),
  ('e1100000-0000-4000-8000-000000000004', 'e1000000-0000-4000-8000-000000000002', 'Primer 10L (returned)', 1, 'NOS', 2640, 2640.00, 1, 3, @now, @now, @u, @u),
  ('e1100000-0000-4000-8000-000000000005', 'e1000000-0000-4000-8000-000000000003', '2.5 sq mm FR wire', 2, 'ROL', 2450, 4900.00, 0, 1, @now, @now, @u, @u),
  ('e1100000-0000-4000-8000-000000000006', 'e1000000-0000-4000-8000-000000000003', 'PVC insulation tape', 10, 'NOS', 49.85, 498.50, 0, 2, @now, @now, @u, @u),
  ('e1100000-0000-4000-8000-000000000007', 'e1000000-0000-4000-8000-000000000003', 'Sample switch (free)', 1, 'NOS', 0, 0.00, 0, 3, @now, @now, @u, @u),
  ('e1100000-0000-4000-8000-000000000008', 'e1000000-0000-4000-8000-000000000004', 'OPC 53 grade cement', 10, 'BAG', 500, 5000.00, 0, 1, @now, @now, @u, @u);

INSERT IGNORE INTO `MaterialReturns` (`Id`, `MaterialBillId`, `ReturnDate`, `Amount`, `Reason`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`, `BusinessId`) VALUES
  ('e2000000-0000-4000-8000-000000000001', 'e1000000-0000-4000-8000-000000000003', '2026-10-14', 99.70, 'Excess tape returned', @now, @now, @u, @u, @b);

INSERT IGNORE INTO `MaterialReturnLines` (`Id`, `MaterialReturnId`, `ItemName`, `Quantity`, `Unit`, `Rate`, `Amount`, `SortOrder`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`) VALUES
  ('e2100000-0000-4000-8000-000000000001', 'e2000000-0000-4000-8000-000000000001', 'PVC insulation tape', 2, 'NOS', 49.85, 99.70, 1, @now, @now, @u, @u);

INSERT IGNORE INTO `VendorPayments` (`Id`, `VendorId`, `PaymentDate`, `Amount`, `Mode`, `CashAccountId`, `ProjectId`, `Reference`, `Notes`, `Status`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`, `BusinessId`) VALUES
  ('e3000000-0000-4000-8000-000000000001', 'd1000000-0000-4000-8000-000000000001', '2026-10-15', 20000.00, 'Bank', @bank, 'a1000000-0000-4000-8000-000000000001', 'NEFT 26101500421', NULL, 'Active', @now, @now, @u, @u, @b),
  ('e3000000-0000-4000-8000-000000000002', 'd1000000-0000-4000-8000-000000000002', '2026-10-18', 97805.00, 'Bank', @bank, 'a1000000-0000-4000-8000-000000000002', 'NEFT 26101800777', NULL, 'Active', @now, @now, @u, @u, @b);

-- ---------------------------------------------------------------- employees, attendance, advance, deduction, payroll run
INSERT IGNORE INTO `Employees` (`Id`, `FullName`, `Role`, `Phone`, `Email`, `JoiningDate`, `WageType`, `DailyRate`, `MonthlySalary`, `HourlyOtRate`, `ShiftOtRate`, `PayeeDetails`, `IsActive`, `Notes`, `IsDeleted`, `DeletedAtUtc`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`, `BusinessId`) VALUES
  ('f1000000-0000-4000-8000-000000000001', 'Arjun Mehta', 'Site Engineer', '9845000001', 'arjun@heavenarchitecture.local', '2025-04-01', 'Monthly', 0.00, 39000.00, 180.00, 600.00, 'HDFC ****1201', 1, NULL, 0, NULL, @now, @now, @u, @u, @b),
  ('f1000000-0000-4000-8000-000000000002', 'Imran Khan', 'Mason / Driver', '9845000003', NULL, '2026-01-10', 'Daily', 900.00, 0.00, 120.00, 400.00, 'UPI imran@upi', 1, NULL, 0, NULL, @now, @now, @u, @u, @b),
  ('f1000000-0000-4000-8000-000000000003', 'Lakshmi Rao', 'Draughtsperson', '9845000002', 'lakshmi@heavenarchitecture.local', '2025-07-15', 'Daily', 1100.00, 0.00, 150.00, 500.00, 'SBI ****3302', 1, NULL, 0, NULL, @now, @now, @u, @u, @b);

INSERT IGNORE INTO `AttendanceRecords` (`Id`, `EmployeeId`, `WorkDate`, `Status`, `Units`, `ProjectId`, `OvertimeHours`, `OvertimeShifts`, `Note`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`, `BusinessId`) VALUES
  ('f6000000-0000-4000-8000-000000000001', 'f1000000-0000-4000-8000-000000000001', '2026-10-19', 'FullDay', 1, 'a1000000-0000-4000-8000-000000000001', 2, 0, NULL, @now, @now, @u, @u, @b),
  ('f6000000-0000-4000-8000-000000000002', 'f1000000-0000-4000-8000-000000000001', '2026-10-20', 'FullDay', 1, 'a1000000-0000-4000-8000-000000000001', 0, 0, NULL, @now, @now, @u, @u, @b),
  ('f6000000-0000-4000-8000-000000000003', 'f1000000-0000-4000-8000-000000000001', '2026-10-21', 'FullDay', 1, 'a1000000-0000-4000-8000-000000000001', 1, 0, NULL, @now, @now, @u, @u, @b),
  ('f6000000-0000-4000-8000-000000000004', 'f1000000-0000-4000-8000-000000000001', '2026-10-22', 'HalfDay', 0.5, 'a1000000-0000-4000-8000-000000000001', 0, 0, NULL, @now, @now, @u, @u, @b),
  ('f6000000-0000-4000-8000-000000000005', 'f1000000-0000-4000-8000-000000000001', '2026-10-23', 'FullDay', 1, 'a1000000-0000-4000-8000-000000000001', 0, 0, NULL, @now, @now, @u, @u, @b),
  ('f6000000-0000-4000-8000-000000000006', 'f1000000-0000-4000-8000-000000000001', '2026-10-24', 'FullDay', 1, 'a1000000-0000-4000-8000-000000000001', 0, 1, NULL, @now, @now, @u, @u, @b),
  ('f6000000-0000-4000-8000-000000000007', 'f1000000-0000-4000-8000-000000000002', '2026-10-19', 'FullDay', 1, 'a1000000-0000-4000-8000-000000000001', 2, 0, NULL, @now, @now, @u, @u, @b),
  ('f6000000-0000-4000-8000-000000000008', 'f1000000-0000-4000-8000-000000000002', '2026-10-20', 'FullDay', 1, 'a1000000-0000-4000-8000-000000000001', 0, 1, NULL, @now, @now, @u, @u, @b),
  ('f6000000-0000-4000-8000-000000000009', 'f1000000-0000-4000-8000-000000000002', '2026-10-21', 'HalfDay', 0.5, 'a1000000-0000-4000-8000-000000000001', 0, 0, NULL, @now, @now, @u, @u, @b),
  ('f6000000-0000-4000-8000-000000000010', 'f1000000-0000-4000-8000-000000000002', '2026-10-22', 'Absent', 0, NULL, 0, 0, NULL, @now, @now, @u, @u, @b),
  ('f6000000-0000-4000-8000-000000000011', 'f1000000-0000-4000-8000-000000000002', '2026-10-23', 'FullDay', 1, 'a1000000-0000-4000-8000-000000000001', 1, 0, NULL, @now, @now, @u, @u, @b),
  ('f6000000-0000-4000-8000-000000000012', 'f1000000-0000-4000-8000-000000000002', '2026-10-24', 'FullDay', 1, 'a1000000-0000-4000-8000-000000000001', 0, 0, NULL, @now, @now, @u, @u, @b),
  ('f6000000-0000-4000-8000-000000000013', 'f1000000-0000-4000-8000-000000000003', '2026-10-19', 'FullDay', 1, NULL, 0, 0, NULL, @now, @now, @u, @u, @b),
  ('f6000000-0000-4000-8000-000000000014', 'f1000000-0000-4000-8000-000000000003', '2026-10-20', 'FullDay', 1, NULL, 0, 0, NULL, @now, @now, @u, @u, @b),
  ('f6000000-0000-4000-8000-000000000015', 'f1000000-0000-4000-8000-000000000003', '2026-10-21', 'Leave', 0, NULL, 0, 0, NULL, @now, @now, @u, @u, @b),
  ('f6000000-0000-4000-8000-000000000016', 'f1000000-0000-4000-8000-000000000003', '2026-10-22', 'FullDay', 1, NULL, 2, 0, NULL, @now, @now, @u, @u, @b),
  ('f6000000-0000-4000-8000-000000000017', 'f1000000-0000-4000-8000-000000000003', '2026-10-23', 'FullDay', 1, NULL, 0, 0, NULL, @now, @now, @u, @u, @b),
  ('f6000000-0000-4000-8000-000000000018', 'f1000000-0000-4000-8000-000000000003', '2026-10-24', 'Absent', 0, NULL, 0, 0, NULL, @now, @now, @u, @u, @b);

INSERT IGNORE INTO `EmployeeAdvances` (`Id`, `EmployeeId`, `AdvanceDate`, `Amount`, `Reason`, `Status`, `CashAccountId`, `RecoveredInPaymentId`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`, `BusinessId`) VALUES
  ('f2000000-0000-4000-8000-000000000001', 'f1000000-0000-4000-8000-000000000002', '2026-10-18', 1000.00, 'Festival advance', 'Recovered', @cash, 'f5000000-0000-4000-8000-000000000002', @now, @now, @u, @u, @b);

INSERT IGNORE INTO `PayrollDeductions` (`Id`, `EmployeeId`, `DeductionDate`, `Amount`, `Reason`, `IsApproved`, `AppliedToPaymentId`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`, `BusinessId`) VALUES
  ('f3000000-0000-4000-8000-000000000001', 'f1000000-0000-4000-8000-000000000003', '2026-10-22', 200.00, 'Damaged drawing tablet stylus', 1, 'f5000000-0000-4000-8000-000000000003', @now, @now, @u, @u, @b);

INSERT IGNORE INTO `PayrollRuns` (`Id`, `WeekStart`, `WeekEnd`, `Status`, `TotalRegularPay`, `TotalOtPay`, `TotalAdvances`, `TotalDeductions`, `TotalNetPay`, `GeneratedAtUtc`, `ApprovedByUserId`, `ApprovedAtUtc`, `Notes`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`, `BusinessId`) VALUES
  ('f4000000-0000-4000-8000-000000000001', '2026-10-19', '2026-10-25', 'Approved', 16700.00, 2200.00, 1000, 200, 17700.00, '2026-10-25 06:00:00.000000', @u, '2026-10-25 07:00:00.000000', 'Week 43', @now, @now, @u, @u, @b);

INSERT IGNORE INTO `PayrollPayments` (`Id`, `PayrollRunId`, `EmployeeId`, `EmployeeNameSnapshot`, `WageTypeSnapshot`, `DailyRateSnapshot`, `HourlyOtRateSnapshot`, `ShiftOtRateSnapshot`, `PayeeDetailsSnapshot`, `AttendanceIdsJson`, `AllocationJson`, `PayableUnits`, `RegularPay`, `OvertimeHours`, `OvertimeShifts`, `OtPay`, `GrossPay`, `Advances`, `Deductions`, `NetPay`, `CalculationNotes`, `Status`, `PaidAtUtc`, `PaidDate`, `PaymentMode`, `CashAccountId`, `PaymentReference`, `CancelledAtUtc`, `CancelReason`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`, `BusinessId`) VALUES
  ('f5000000-0000-4000-8000-000000000001', 'f4000000-0000-4000-8000-000000000001', 'f1000000-0000-4000-8000-000000000001', 'Arjun Mehta', 'Monthly', 1500.00, 180, 600, 'HDFC ****1201', '["f6000000-0000-4000-8000-000000000001", "f6000000-0000-4000-8000-000000000002", "f6000000-0000-4000-8000-000000000003", "f6000000-0000-4000-8000-000000000004", "f6000000-0000-4000-8000-000000000005", "f6000000-0000-4000-8000-000000000006"]', '[{"projectId": "a1000000-0000-4000-8000-000000000001", "units": 5.5, "overtimeHours": 3.0, "overtimeShifts": 1.0, "amount": 9390.0}]', 5.5, 8250.00, 3, 1, 1140.00, 9390.00, 0, 0, 9390.00, 'units 5.5 x 1500.00; OT 3h x 180 + 1 shift(s) x 600.', 'Paid', '2026-10-25 09:00:00.000000', '2026-10-25', 'Bank', @bank, 'IMPS 2610250881', NULL, NULL, @now, @now, @u, @u, @b),
  ('f5000000-0000-4000-8000-000000000002', 'f4000000-0000-4000-8000-000000000001', 'f1000000-0000-4000-8000-000000000002', 'Imran Khan', 'Daily', 900, 120, 400, 'UPI imran@upi', '["f6000000-0000-4000-8000-000000000007", "f6000000-0000-4000-8000-000000000008", "f6000000-0000-4000-8000-000000000009", "f6000000-0000-4000-8000-000000000010", "f6000000-0000-4000-8000-000000000011", "f6000000-0000-4000-8000-000000000012"]', '[{"projectId": "a1000000-0000-4000-8000-000000000001", "units": 4.5, "overtimeHours": 3.0, "overtimeShifts": 1.0, "amount": 4810.0}]', 4.5, 4050.00, 3, 1, 760.00, 4810.00, 1000, 0, 3810.00, 'units 4.5 x 900; OT 3h x 120 + 1 shift(s) x 400.', 'Paid', '2026-10-25 09:00:00.000000', '2026-10-25', 'Upi', @cash, 'UPI 2610250992', NULL, NULL, @now, @now, @u, @u, @b),
  ('f5000000-0000-4000-8000-000000000003', 'f4000000-0000-4000-8000-000000000001', 'f1000000-0000-4000-8000-000000000003', 'Lakshmi Rao', 'Daily', 1100, 150, 500, 'SBI ****3302', '["f6000000-0000-4000-8000-000000000013", "f6000000-0000-4000-8000-000000000014", "f6000000-0000-4000-8000-000000000015", "f6000000-0000-4000-8000-000000000016", "f6000000-0000-4000-8000-000000000017", "f6000000-0000-4000-8000-000000000018"]', '[{"projectId": null, "units": 4.0, "overtimeHours": 2.0, "overtimeShifts": 0.0, "amount": 4700.0}]', 4, 4400.00, 2, 0, 300.00, 4700.00, 0, 200, 4500.00, 'units 4 x 1100; OT 2h x 150 + 0 shift(s) x 500.', 'Pending', NULL, NULL, NULL, NULL, NULL, NULL, NULL, @now, @now, @u, @u, @b);

-- ---------------------------------------------------------------- vehicles and transactions
INSERT IGNORE INTO `Vehicles` (`Id`, `Name`, `VehicleType`, `RegistrationNumber`, `Model`, `Ownership`, `OperatorEmployeeId`, `OperatorName`, `Status`, `Notes`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`, `BusinessId`) VALUES
  ('a2000000-0000-4000-8000-000000000001', 'Tata 407', 'Truck', 'KA01AB1234', 'Tata 407 Gold SFC', 'Owned', 'f1000000-0000-4000-8000-000000000002', 'Imran Khan', 'Active', 'Site material transport', @now, @now, @u, @u, @b),
  ('a2000000-0000-4000-8000-000000000002', 'JCB 3DX', 'Excavator', 'KA05MN7788', 'JCB 3DX Super', 'Hired', NULL, 'Hired operator', 'Active', 'Hired monthly from Sai Earthmovers', @now, @now, @u, @u, @b);

INSERT IGNORE INTO `VehicleTransactions` (`Id`, `VehicleId`, `TransactionDate`, `Direction`, `Category`, `Amount`, `ProjectId`, `AttachmentId`, `CashAccountId`, `Mode`, `Description`, `Status`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`, `BusinessId`) VALUES
  ('a5000000-0000-4000-8000-000000000001', 'a2000000-0000-4000-8000-000000000001', '2026-10-20', 'Income', 'Income', 12000.00, NULL, NULL, @bank, 'Bank', 'Hire to a neighbouring site', 'Active', @now, @now, @u, @u, @b),
  ('a5000000-0000-4000-8000-000000000002', 'a2000000-0000-4000-8000-000000000001', '2026-10-20', 'Expense', 'Fuel', 2500.00, 'a1000000-0000-4000-8000-000000000001', NULL, @cash, 'Cash', 'Diesel for villa material runs', 'Active', @now, @now, @u, @u, @b),
  ('a5000000-0000-4000-8000-000000000003', 'a2000000-0000-4000-8000-000000000001', '2026-10-21', 'Expense', 'Toll', 350.00, NULL, NULL, @cash, 'Cash', 'NH toll', 'Active', @now, @now, @u, @u, @b),
  ('a5000000-0000-4000-8000-000000000004', 'a2000000-0000-4000-8000-000000000002', '2026-10-23', 'Income', 'Income', 18000.00, NULL, NULL, @bank, 'Bank', 'Excavation hire, 6 hours', 'Active', @now, @now, @u, @u, @b),
  ('a5000000-0000-4000-8000-000000000005', 'a2000000-0000-4000-8000-000000000002', '2026-10-23', 'Expense', 'DriverBata', 1500.00, NULL, NULL, @cash, 'Cash', 'Operator bata', 'Active', @now, @now, @u, @u, @b),
  ('a5000000-0000-4000-8000-000000000006', 'a2000000-0000-4000-8000-000000000002', '2026-10-24', 'Expense', 'Maintenance', 2200.00, NULL, NULL, @cash, 'Cash', 'Hydraulic hose replaced', 'Active', @now, @now, @u, @u, @b);

-- ---------------------------------------------------------------- assets, overhead and site expenses
INSERT IGNORE INTO `AssetsAndExpenses` (`Id`, `Kind`, `Name`, `Category`, `EntryDate`, `Quantity`, `Amount`, `VendorId`, `VendorName`, `Condition`, `Status`, `AttachmentId`, `ProjectId`, `VehicleId`, `CashAccountId`, `Mode`, `Notes`, `SourceMode`, `VoidedAtUtc`, `VoidReason`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`, `BusinessId`) VALUES
  ('a4000000-0000-4000-8000-000000000001', 'Overhead', 'Office rent - October', 'Rent', '2026-10-05', 1, 12000.00, NULL, NULL, NULL, 'Active', NULL, NULL, NULL, @bank, 'Bank', NULL, 'Manual', NULL, NULL, @now, @now, @u, @u, @b),
  ('a4000000-0000-4000-8000-000000000002', 'Asset', 'Concrete mixer (half bag)', 'Equipment', '2026-10-06', 1, 45000.00, NULL, NULL, 'New', 'Active', NULL, NULL, NULL, @bank, 'Bank', NULL, 'Manual', NULL, NULL, @now, @now, @u, @u, @b),
  ('a4000000-0000-4000-8000-000000000003', 'SiteExpense', 'Debris removal', 'Site services', '2026-10-11', 1, 3000.00, NULL, NULL, NULL, 'Active', NULL, 'a1000000-0000-4000-8000-000000000002', NULL, @cash, 'Cash', NULL, 'Manual', NULL, NULL, @now, @now, @u, @u, @b),
  ('a4000000-0000-4000-8000-000000000004', 'SiteExpense', 'Diesel for site generator', 'Fuel', '2026-10-22', 1, 1450.00, NULL, NULL, NULL, 'Active', NULL, 'a1000000-0000-4000-8000-000000000001', NULL, @cash, 'Cash', NULL, 'Voice', NULL, NULL, @now, @now, @u, @u, @b);

-- ---------------------------------------------------------------- client advances
INSERT IGNORE INTO `ClientAdvances` (`Id`, `ProjectId`, `ReceivedDate`, `Amount`, `Mode`, `CashAccountId`, `Reference`, `Notes`, `Status`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`, `BusinessId`) VALUES
  ('a1100000-0000-4000-8000-000000000001', 'a1000000-0000-4000-8000-000000000002', '2026-09-20', 100000.00, 'Bank', @bank, 'NEFT 26092011234', 'Mobilisation advance', 'Active', @now, @now, @u, @u, @b),
  ('a1100000-0000-4000-8000-000000000002', 'a1000000-0000-4000-8000-000000000001', '2026-10-05', 200000.00, 'Bank', @bank, 'RTGS 26100500987', 'First advance', 'Active', @now, @now, @u, @u, @b);

-- ---------------------------------------------------------------- project ledger (credits − debits = balance)
INSERT IGNORE INTO `ProjectLedgerEntries` (`Id`, `ProjectId`, `EntryDate`, `Direction`, `Kind`, `Amount`, `SourceType`, `SourceId`, `Description`, `ReversesEntryId`, `IsReversed`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`, `BusinessId`) VALUES
  ('b4000000-0000-4000-8000-000000000001', 'a1000000-0000-4000-8000-000000000002', '2026-09-15', 'Credit', 'QuotationApproved', 133500.00, 'Quotation', 'b1000000-0000-4000-8000-000000000002', 'Approved quotation QT-2026-0002 v1', NULL, 0, @now, @now, @u, @u, @b),
  ('b4000000-0000-4000-8000-000000000002', 'a1000000-0000-4000-8000-000000000002', '2026-09-20', 'Credit', 'ClientAdvance', 100000.00, 'ClientAdvance', 'a1100000-0000-4000-8000-000000000001', 'Client advance (NEFT 26092011234)', NULL, 0, @now, @now, @u, @u, @b),
  ('b4000000-0000-4000-8000-000000000003', 'a1000000-0000-4000-8000-000000000002', '2026-10-10', 'Debit', 'MaterialCost', 97805.00, 'MaterialBill', 'e1000000-0000-4000-8000-000000000002', 'Bill AP-2045 — Asian Paints Dealer - Indiranagar', NULL, 0, @now, @now, @u, @u, @b),
  ('b4000000-0000-4000-8000-000000000004', 'a1000000-0000-4000-8000-000000000002', '2026-10-11', 'Debit', 'SiteExpense', 3000.00, 'AssetOrExpense', 'a4000000-0000-4000-8000-000000000003', 'SiteExpense Site services: Debris removal', NULL, 0, @now, @now, @u, @u, @b),
  ('b4000000-0000-4000-8000-000000000005', 'a1000000-0000-4000-8000-000000000001', '2026-10-03', 'Credit', 'QuotationApproved', 656200.00, 'Quotation', 'b1000000-0000-4000-8000-000000000001', 'Approved quotation QT-2026-0001 v1', NULL, 0, @now, @now, @u, @u, @b),
  ('b4000000-0000-4000-8000-000000000006', 'a1000000-0000-4000-8000-000000000001', '2026-10-05', 'Credit', 'ClientAdvance', 200000.00, 'ClientAdvance', 'a1100000-0000-4000-8000-000000000002', 'Client advance (RTGS 26100500987)', NULL, 0, @now, @now, @u, @u, @b),
  ('b4000000-0000-4000-8000-000000000007', 'a1000000-0000-4000-8000-000000000001', '2026-10-08', 'Debit', 'MaterialCost', 25038.69, 'MaterialBill', 'e1000000-0000-4000-8000-000000000001', 'Bill C-1001 — Sri Ganesh Traders', NULL, 0, @now, @now, @u, @u, @b),
  ('b4000000-0000-4000-8000-000000000008', 'a1000000-0000-4000-8000-000000000001', '2026-10-12', 'Debit', 'MaterialCost', 5398.00, 'MaterialBill', 'e1000000-0000-4000-8000-000000000003', 'Bill W-501 — Bright Electricals', NULL, 0, @now, @now, @u, @u, @b),
  ('b4000000-0000-4000-8000-000000000009', 'a1000000-0000-4000-8000-000000000001', '2026-10-14', 'Credit', 'MaterialReturn', 99.70, 'MaterialReturn', 'e2000000-0000-4000-8000-000000000001', 'Return against bill W-501 — Bright Electricals', NULL, 0, @now, @now, @u, @u, @b),
  ('b4000000-0000-4000-8000-000000000010', 'a1000000-0000-4000-8000-000000000001', '2026-10-20', 'Debit', 'VehicleCost', 2500.00, 'VehicleTransaction', 'a5000000-0000-4000-8000-000000000002', 'Tata 407 Fuel: Diesel for villa material runs', NULL, 0, @now, @now, @u, @u, @b),
  ('b4000000-0000-4000-8000-000000000011', 'a1000000-0000-4000-8000-000000000001', '2026-10-22', 'Debit', 'SiteExpense', 1450.00, 'AssetOrExpense', 'a4000000-0000-4000-8000-000000000004', 'SiteExpense Fuel: Diesel for site generator', NULL, 0, @now, @now, @u, @u, @b),
  ('b4000000-0000-4000-8000-000000000012', 'a1000000-0000-4000-8000-000000000001', '2026-10-25', 'Debit', 'LaborAllocation', 9390.00, 'PayrollPayment', 'f5000000-0000-4000-8000-000000000001', 'Labour Arjun Mehta', NULL, 0, @now, @now, @u, @u, @b),
  ('b4000000-0000-4000-8000-000000000013', 'a1000000-0000-4000-8000-000000000001', '2026-10-25', 'Debit', 'LaborAllocation', 4810.00, 'PayrollPayment', 'f5000000-0000-4000-8000-000000000002', 'Labour Imran Khan', NULL, 0, @now, @now, @u, @u, @b);

-- ---------------------------------------------------------------- vendor ledger (payable = credits − debits)
INSERT IGNORE INTO `VendorLedgerEntries` (`Id`, `VendorId`, `EntryDate`, `Direction`, `Kind`, `Amount`, `SourceType`, `SourceId`, `Description`, `ProjectId`, `ReversesEntryId`, `IsReversed`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`, `BusinessId`) VALUES
  ('b5000000-0000-4000-8000-000000000001', 'd1000000-0000-4000-8000-000000000001', '2026-09-30', 'Credit', 'OpeningBalance', 5000.00, 'VendorOpeningBalance', 'd1000000-0000-4000-8000-000000000001', 'Opening balance', NULL, NULL, 0, @now, @now, @u, @u, @b),
  ('b5000000-0000-4000-8000-000000000002', 'd1000000-0000-4000-8000-000000000001', '2026-10-08', 'Credit', 'BillPosted', 25038.69, 'MaterialBill', 'e1000000-0000-4000-8000-000000000001', 'Bill C-1001 — Sri Ganesh Traders', 'a1000000-0000-4000-8000-000000000001', NULL, 0, @now, @now, @u, @u, @b),
  ('b5000000-0000-4000-8000-000000000003', 'd1000000-0000-4000-8000-000000000001', '2026-10-15', 'Debit', 'Payment', 20000.00, 'VendorPayment', 'e3000000-0000-4000-8000-000000000001', 'Payment to Sri Ganesh Traders (NEFT 26101500421)', 'a1000000-0000-4000-8000-000000000001', NULL, 0, @now, @now, @u, @u, @b),
  ('b5000000-0000-4000-8000-000000000004', 'd1000000-0000-4000-8000-000000000002', '2026-10-10', 'Credit', 'BillPosted', 97805.00, 'MaterialBill', 'e1000000-0000-4000-8000-000000000002', 'Bill AP-2045 — Asian Paints Dealer - Indiranagar', 'a1000000-0000-4000-8000-000000000002', NULL, 0, @now, @now, @u, @u, @b),
  ('b5000000-0000-4000-8000-000000000005', 'd1000000-0000-4000-8000-000000000002', '2026-10-18', 'Debit', 'Payment', 97805.00, 'VendorPayment', 'e3000000-0000-4000-8000-000000000002', 'Payment to Asian Paints Dealer - Indiranagar (NEFT 26101800777)', 'a1000000-0000-4000-8000-000000000002', NULL, 0, @now, @now, @u, @u, @b),
  ('b5000000-0000-4000-8000-000000000006', 'd1000000-0000-4000-8000-000000000003', '2026-10-12', 'Credit', 'BillPosted', 5398.00, 'MaterialBill', 'e1000000-0000-4000-8000-000000000003', 'Bill W-501 — Bright Electricals', 'a1000000-0000-4000-8000-000000000001', NULL, 0, @now, @now, @u, @u, @b),
  ('b5000000-0000-4000-8000-000000000007', 'd1000000-0000-4000-8000-000000000003', '2026-10-14', 'Debit', 'Return', 99.70, 'MaterialReturn', 'e2000000-0000-4000-8000-000000000001', 'Return against bill W-501 — Bright Electricals', 'a1000000-0000-4000-8000-000000000001', NULL, 0, @now, @now, @u, @u, @b);

-- ---------------------------------------------------------------- cashbook (closing = opening + inflows − outflows)
INSERT IGNORE INTO `CashbookEntries` (`Id`, `CashAccountId`, `EntryDate`, `Direction`, `Amount`, `SourceType`, `SourceId`, `Description`, `ProjectId`, `ReconciliationState`, `ReversesEntryId`, `IsReversed`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`, `BusinessId`) VALUES
  ('b6000000-0000-4000-8000-000000000001', @bank, '2026-09-20', 'Inflow', 100000.00, 'ClientAdvance', 'a1100000-0000-4000-8000-000000000001', 'Client advance — Office renovation - Indiranagar', 'a1000000-0000-4000-8000-000000000002', 'Reconciled', NULL, 0, @now, @now, @u, @u, @b),
  ('b6000000-0000-4000-8000-000000000002', @bank, '2026-10-01', 'Outflow', 25000.00, 'CashTransfer', 'ad000000-0000-4000-8000-000000000001', 'Transfer Bank → Cash in hand', NULL, 'Reconciled', NULL, 0, @now, @now, @u, @u, @b),
  ('b6000000-0000-4000-8000-000000000003', @cash, '2026-10-01', 'Inflow', 25000.00, 'CashTransfer', 'ad000000-0000-4000-8000-000000000001', 'Transfer Bank → Cash in hand', NULL, 'Unreconciled', NULL, 0, @now, @now, @u, @u, @b),
  ('b6000000-0000-4000-8000-000000000004', @bank, '2026-10-05', 'Inflow', 200000.00, 'ClientAdvance', 'a1100000-0000-4000-8000-000000000002', 'Client advance — Villa - Whitefield', 'a1000000-0000-4000-8000-000000000001', 'Reconciled', NULL, 0, @now, @now, @u, @u, @b),
  ('b6000000-0000-4000-8000-000000000005', @bank, '2026-10-05', 'Outflow', 12000.00, 'AssetOrExpense', 'a4000000-0000-4000-8000-000000000001', 'Overhead Rent: Office rent - October', NULL, 'Unreconciled', NULL, 0, @now, @now, @u, @u, @b),
  ('b6000000-0000-4000-8000-000000000006', @bank, '2026-10-06', 'Outflow', 45000.00, 'AssetOrExpense', 'a4000000-0000-4000-8000-000000000002', 'Asset Equipment: Concrete mixer (half bag)', NULL, 'Unreconciled', NULL, 0, @now, @now, @u, @u, @b),
  ('b6000000-0000-4000-8000-000000000007', @cash, '2026-10-11', 'Outflow', 3000.00, 'AssetOrExpense', 'a4000000-0000-4000-8000-000000000003', 'SiteExpense Site services: Debris removal', 'a1000000-0000-4000-8000-000000000002', 'Unreconciled', NULL, 0, @now, @now, @u, @u, @b),
  ('b6000000-0000-4000-8000-000000000008', @bank, '2026-10-15', 'Outflow', 20000.00, 'VendorPayment', 'e3000000-0000-4000-8000-000000000001', 'Payment to Sri Ganesh Traders (NEFT 26101500421)', 'a1000000-0000-4000-8000-000000000001', 'Unreconciled', NULL, 0, @now, @now, @u, @u, @b),
  ('b6000000-0000-4000-8000-000000000009', @bank, '2026-10-18', 'Outflow', 97805.00, 'VendorPayment', 'e3000000-0000-4000-8000-000000000002', 'Payment to Asian Paints Dealer - Indiranagar (NEFT 26101800777)', 'a1000000-0000-4000-8000-000000000002', 'Unreconciled', NULL, 0, @now, @now, @u, @u, @b),
  ('b6000000-0000-4000-8000-000000000010', @cash, '2026-10-18', 'Outflow', 1000.00, 'EmployeeAdvance', 'f2000000-0000-4000-8000-000000000001', 'Salary advance — Imran Khan', NULL, 'Unreconciled', NULL, 0, @now, @now, @u, @u, @b),
  ('b6000000-0000-4000-8000-000000000011', @bank, '2026-10-20', 'Inflow', 12000.00, 'VehicleTransaction', 'a5000000-0000-4000-8000-000000000001', 'Tata 407 Income: Hire to a neighbouring site', NULL, 'Unreconciled', NULL, 0, @now, @now, @u, @u, @b),
  ('b6000000-0000-4000-8000-000000000012', @cash, '2026-10-20', 'Outflow', 2500.00, 'VehicleTransaction', 'a5000000-0000-4000-8000-000000000002', 'Tata 407 Fuel: Diesel for villa material runs', 'a1000000-0000-4000-8000-000000000001', 'Unreconciled', NULL, 0, @now, @now, @u, @u, @b),
  ('b6000000-0000-4000-8000-000000000013', @cash, '2026-10-21', 'Outflow', 350.00, 'VehicleTransaction', 'a5000000-0000-4000-8000-000000000003', 'Tata 407 Toll: NH toll', NULL, 'Unreconciled', NULL, 0, @now, @now, @u, @u, @b),
  ('b6000000-0000-4000-8000-000000000014', @cash, '2026-10-22', 'Outflow', 1450.00, 'AssetOrExpense', 'a4000000-0000-4000-8000-000000000004', 'SiteExpense Fuel: Diesel for site generator', 'a1000000-0000-4000-8000-000000000001', 'Unreconciled', NULL, 0, @now, @now, @u, @u, @b),
  ('b6000000-0000-4000-8000-000000000015', @bank, '2026-10-23', 'Inflow', 18000.00, 'VehicleTransaction', 'a5000000-0000-4000-8000-000000000004', 'JCB 3DX Income: Excavation hire, 6 hours', NULL, 'Unreconciled', NULL, 0, @now, @now, @u, @u, @b),
  ('b6000000-0000-4000-8000-000000000016', @cash, '2026-10-23', 'Outflow', 1500.00, 'VehicleTransaction', 'a5000000-0000-4000-8000-000000000005', 'JCB 3DX DriverBata: Operator bata', NULL, 'Unreconciled', NULL, 0, @now, @now, @u, @u, @b),
  ('b6000000-0000-4000-8000-000000000017', @cash, '2026-10-24', 'Outflow', 2200.00, 'VehicleTransaction', 'a5000000-0000-4000-8000-000000000006', 'JCB 3DX Maintenance: Hydraulic hose replaced', NULL, 'Unreconciled', NULL, 0, @now, @now, @u, @u, @b),
  ('b6000000-0000-4000-8000-000000000018', @bank, '2026-10-25', 'Outflow', 9390.00, 'PayrollPayment', 'f5000000-0000-4000-8000-000000000001', 'Wages Arjun Mehta (19 Oct–25 Oct 2026)', NULL, 'Unreconciled', NULL, 0, @now, @now, @u, @u, @b),
  ('b6000000-0000-4000-8000-000000000019', @cash, '2026-10-25', 'Outflow', 3810.00, 'PayrollPayment', 'f5000000-0000-4000-8000-000000000002', 'Wages Imran Khan (19 Oct–25 Oct 2026)', NULL, 'Unreconciled', NULL, 0, @now, @now, @u, @u, @b);

-- ---------------------------------------------------------------- captures (image confirmed / image awaiting review / voice confirmed / pdf rejected)
INSERT IGNORE INTO `CaptureRecords` (`Id`, `Mode`, `Target`, `ProjectId`, `VendorId`, `Transcript`, `Provider`, `OriginalFieldsJson`, `ReviewedFieldsJson`, `Confidence`, `State`, `ProcessingError`, `ReviewerUserId`, `ReviewedAtUtc`, `ConfirmedAtUtc`, `RejectedAtUtc`, `RejectReason`, `ResultMaterialBillId`, `ResultExpenseId`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`, `BusinessId`) VALUES
  ('a8000000-0000-4000-8000-000000000001', 'Image', 'MaterialBill', 'a1000000-0000-4000-8000-000000000001', 'd1000000-0000-4000-8000-000000000001', NULL, 'None', '{"vendorId": "d1000000-0000-4000-8000-000000000001", "vendorName": null, "projectId": "a1000000-0000-4000-8000-000000000001", "billNumber": null, "date": null, "category": null, "freight": 0, "loading": 0, "otherCharges": 0, "otherAdjustment": 0, "rounding": 0, "lines": [], "expenseKind": null, "expenseName": null, "amount": null, "notes": null}', '{"vendorId": "d1000000-0000-4000-8000-000000000001", "vendorName": "Sri Ganesh Traders", "projectId": "a1000000-0000-4000-8000-000000000001", "billNumber": "C-1001", "date": "2026-10-08", "category": "Cement", "freight": 0, "loading": 115.01, "otherCharges": 0, "otherAdjustment": 0, "rounding": 0, "lines": [{"itemName": "OPC 53 grade cement", "quantity": 50, "unit": "BAG", "rate": 498.4736, "isReturn": false}], "expenseKind": null, "expenseName": null, "amount": null, "notes": null}', NULL, 'Confirmed', 'No OCR provider configured (None). The original is stored; enter the details manually.', @u, '2026-10-08 16:00:00.000000', '2026-10-08 17:00:00.000000', NULL, NULL, 'e1000000-0000-4000-8000-000000000001', NULL, @now, @now, @u, @u, @b),
  ('a8000000-0000-4000-8000-000000000002', 'Image', 'MaterialBill', 'a1000000-0000-4000-8000-000000000001', 'd1000000-0000-4000-8000-000000000001', NULL, 'None', '{"vendorId": "d1000000-0000-4000-8000-000000000001", "vendorName": null, "projectId": "a1000000-0000-4000-8000-000000000001", "billNumber": null, "date": null, "category": null, "freight": 0, "loading": 0, "otherCharges": 0, "otherAdjustment": 0, "rounding": 0, "lines": [], "expenseKind": null, "expenseName": null, "amount": null, "notes": null}', '{"vendorId": "d1000000-0000-4000-8000-000000000001", "vendorName": null, "projectId": "a1000000-0000-4000-8000-000000000001", "billNumber": null, "date": null, "category": null, "freight": 0, "loading": 0, "otherCharges": 0, "otherAdjustment": 0, "rounding": 0, "lines": [], "expenseKind": null, "expenseName": null, "amount": null, "notes": null}', NULL, 'NeedsReview', 'No OCR provider configured (None). The original is stored; enter the details manually.', NULL, NULL, NULL, NULL, NULL, NULL, NULL, @now, @now, @u, @u, @b),
  ('a8000000-0000-4000-8000-000000000003', 'Voice', 'Expense', 'a1000000-0000-4000-8000-000000000001', NULL, 'Paid one thousand four hundred fifty for diesel for the site generator today', 'None', '{"vendorId": null, "vendorName": null, "projectId": "a1000000-0000-4000-8000-000000000001", "billNumber": null, "date": "2026-10-22", "category": "Fuel", "freight": 0, "loading": 0, "otherCharges": 0, "otherAdjustment": 0, "rounding": 0, "lines": [], "expenseKind": "SiteExpense", "expenseName": "Diesel for the site generator", "amount": 1450, "notes": null}', '{"vendorId": null, "vendorName": null, "projectId": "a1000000-0000-4000-8000-000000000001", "billNumber": null, "date": "2026-10-22", "category": "Fuel", "freight": 0, "loading": 0, "otherCharges": 0, "otherAdjustment": 0, "rounding": 0, "lines": [], "expenseKind": "SiteExpense", "expenseName": "Diesel for site generator", "amount": 1450, "notes": null}', 0.8500, 'Confirmed', NULL, @u, '2026-10-22 12:00:00.000000', '2026-10-22 12:05:00.000000', NULL, NULL, NULL, 'a4000000-0000-4000-8000-000000000004', @now, @now, @u, @u, @b),
  ('a8000000-0000-4000-8000-000000000004', 'Pdf', 'MaterialBill', NULL, NULL, NULL, 'None', '{"vendorId": null, "vendorName": null, "projectId": null, "billNumber": null, "date": null, "category": null, "freight": 0, "loading": 0, "otherCharges": 0, "otherAdjustment": 0, "rounding": 0, "lines": [], "expenseKind": null, "expenseName": null, "amount": null, "notes": null}', '{"vendorId": null, "vendorName": null, "projectId": null, "billNumber": null, "date": null, "category": null, "freight": 0, "loading": 0, "otherCharges": 0, "otherAdjustment": 0, "rounding": 0, "lines": [], "expenseKind": null, "expenseName": null, "amount": null, "notes": null}', NULL, 'Rejected', NULL, NULL, NULL, NULL, '2026-10-23 09:00:00.000000', 'Duplicate upload', NULL, NULL, @now, @now, @u, @u, @b);

-- ---------------------------------------------------------------- final settlement for the renovation (project closed)
INSERT IGNORE INTO `Settlements` (`Id`, `ProjectId`, `SettlementNumber`, `Version`, `Status`, `SettlementDate`, `ApprovedQuotations`, `ApprovedVariations`, `ContractValue`, `ClientAdvances`, `MaterialCostNet`, `LaborAllocated`, `SiteExpenses`, `VehicleCosts`, `TotalProjectCost`, `PriorSettlements`, `NetAmount`, `Direction`, `ProjectMargin`, `SnapshotJson`, `Notes`, `CertificateAttachmentId`, `FinalizedByUserId`, `FinalizedAtUtc`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`, `BusinessId`) VALUES
  ('a9000000-0000-4000-8000-000000000001', 'a1000000-0000-4000-8000-000000000002', 'ST-2026-0001', 1, 'Finalized', '2026-10-31', 133500, 0, 133500, 100000, 97805.00, 0, 3000, 0, 100805.00, 0, 33500, 'Receivable', 32695.00, '{"quotationsJson": "[{\\"id\\": \\"b1000000-0000-4000-8000-000000000002\\", \\"quotationNumber\\": \\"QT-2026-0002\\", \\"version\\": 1, \\"kind\\": \\"Initial\\", \\"title\\": \\"Office renovation\\", \\"quotationDate\\": \\"2026-09-12\\", \\"status\\": \\"Approved\\", \\"grandTotal\\": 133500.0, \\"approvedAtUtc\\": \\"2026-09-15T10:00:00Z\\"}]", "computedAtUtc": "2026-10-31T12:00:00Z"}', 'Balance due on handover', NULL, @u, '2026-10-31 12:00:00.000000', @now, @now, @u, @u, @b);

-- ---------------------------------------------------------------- export job (expired), revoked share, audit trail, idempotency record
INSERT IGNORE INTO `ExportJobs` (`Id`, `ReportType`, `Format`, `FiltersJson`, `IncludeAttachments`, `Status`, `FileAttachmentId`, `CompletedAtUtc`, `ExpiresAtUtc`, `Error`, `RequestedByUserId`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`, `BusinessId`) VALUES
  ('aa000000-0000-4000-8000-000000000001', 'ProjectStatement', 'Csv', '{"reportType": "ProjectStatement", "format": "Csv", "projectId": "a1000000-0000-4000-8000-000000000001", "from": "2026-10-01", "to": "2026-10-31"}', 0, 'Expired', 'a6000000-0000-4000-8000-000000000005', '2026-10-26 08:00:00.000000', '2026-10-27 08:00:00.000000', NULL, @u, @now, @now, @u, @u, @b);

INSERT IGNORE INTO `Shares` (`Id`, `ExportJobId`, `FileAttachmentId`, `Label`, `ExpiresAtUtc`, `RevokedAtUtc`, `DownloadCount`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`, `BusinessId`) VALUES
  ('ab000000-0000-4000-8000-000000000001', 'aa000000-0000-4000-8000-000000000001', NULL, 'Statement for Mr. Sharma', '2026-10-27 08:00:00.000000', '2026-10-26 18:00:00.000000', 1, @now, @now, @u, @u, @b);

INSERT IGNORE INTO `AuditEvents` (`Id`, `ActorUserId`, `Action`, `EntityType`, `EntityId`, `BeforeJson`, `AfterJson`, `Reason`, `TraceId`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`, `BusinessId`) VALUES
  ('b7000000-0000-4000-8000-000000000001', @u, 'quotation.approved', 'Quotation', 'b1000000-0000-4000-8000-000000000001', '{"status":"Submitted"}', '{"status":"Approved","grandTotal":656200,"version":1}', NULL, 'demo-seed', @now, @now, @u, @u, @b),
  ('b7000000-0000-4000-8000-000000000002', @u, 'project.advance_received', 'ClientAdvance', 'a1100000-0000-4000-8000-000000000002', NULL, '{"amount":200000,"mode":"Bank"}', NULL, 'demo-seed', @now, @now, @u, @u, @b),
  ('b7000000-0000-4000-8000-000000000003', @u, 'material_bill.posted', 'MaterialBill', 'e1000000-0000-4000-8000-000000000001', NULL, '{"billNumber":"C-1001","netAmount":25038.69}', NULL, 'demo-seed', @now, @now, @u, @u, @b),
  ('b7000000-0000-4000-8000-000000000004', @u, 'material_bill.return_recorded', 'MaterialReturn', 'e2000000-0000-4000-8000-000000000001', NULL, '{"amount":99.70}', 'Excess tape returned', 'demo-seed', @now, @now, @u, @u, @b),
  ('b7000000-0000-4000-8000-000000000005', @u, 'vendor.payment_recorded', 'VendorPayment', 'e3000000-0000-4000-8000-000000000001', NULL, '{"amount":20000}', NULL, 'demo-seed', @now, @now, @u, @u, @b),
  ('b7000000-0000-4000-8000-000000000006', @u, 'payroll.generated', 'PayrollRun', 'f4000000-0000-4000-8000-000000000001', NULL, '{"weekStart":"2026-10-19","created":3}', NULL, 'demo-seed', @now, @now, @u, @u, @b),
  ('b7000000-0000-4000-8000-000000000007', @u, 'payroll.approved', 'PayrollRun', 'f4000000-0000-4000-8000-000000000001', NULL, '{"totalNetPay":17700.00}', NULL, 'demo-seed', @now, @now, @u, @u, @b),
  ('b7000000-0000-4000-8000-000000000008', @u, 'payroll.payment_paid', 'PayrollPayment', 'f5000000-0000-4000-8000-000000000001', '{"status":"Pending"}', '{"status":"Paid","netPay":9390.00}', NULL, 'demo-seed', @now, @now, @u, @u, @b),
  ('b7000000-0000-4000-8000-000000000009', @u, 'capture.confirmed', 'CaptureRecord', 'a8000000-0000-4000-8000-000000000001', NULL, '{"mode":"Image","target":"MaterialBill"}', NULL, 'demo-seed', @now, @now, @u, @u, @b),
  ('b7000000-0000-4000-8000-000000000010', @u, 'settlement.finalized', 'Settlement', 'a9000000-0000-4000-8000-000000000001', NULL, '{"settlementNumber":"ST-2026-0001","netAmount":33500}', NULL, 'demo-seed', @now, @now, @u, @u, @b),
  ('b7000000-0000-4000-8000-000000000011', @u, 'project.closed', 'Project', 'a1000000-0000-4000-8000-000000000002', '{"status":"Open"}', '{"status":"Closed"}', NULL, 'demo-seed', @now, @now, @u, @u, @b),
  ('b7000000-0000-4000-8000-000000000012', @u, 'share.revoked', 'Share', 'ab000000-0000-4000-8000-000000000001', NULL, NULL, 'Sent the PDF instead', 'demo-seed', @now, @now, @u, @u, @b);

INSERT IGNORE INTO `IdempotencyRecords` (`Id`, `IdempotencyKey`, `Route`, `RequestHash`, `StatusCode`, `ResponseBody`, `ExpiresAtUtc`, `CreatedAtUtc`, `UpdatedAtUtc`, `CreatedByUserId`, `UpdatedByUserId`, `BusinessId`) VALUES
  ('b8000000-0000-4000-8000-000000000001', 'demo-generate-2026-10-19', 'POST /api/v1/payroll/weeks/generate', SHA2('demo-generate-2026-10-19', 256), 200, '{"data":{"note":"demo replay body"},"meta":{}}', DATE_ADD(@now, INTERVAL 24 HOUR), @now, @now, @u, @u, @b);

-- ---------------------------------------------------------------- keep server-side numbering ahead of the demo documents
UPDATE `Businesses` SET `NextQuotationSequence` = GREATEST(`NextQuotationSequence`, 4), `NextSettlementSequence` = GREATEST(`NextSettlementSequence`, 2),
  `ConcurrencyStamp` = UUID(), `UpdatedAtUtc` = @now WHERE `Id` = @b;

SELECT 'Villa ledger balance' AS Check_, 807713.01 AS Expected,
  (SELECT ROUND(SUM(CASE WHEN `Direction`='Credit' THEN `Amount` ELSE -`Amount` END),2) FROM `ProjectLedgerEntries` WHERE `ProjectId`='a1000000-0000-4000-8000-000000000001') AS Actual
UNION ALL SELECT 'Bank closing', 120805.00, (SELECT ROUND(SUM(CASE WHEN `Direction`='Inflow' THEN `Amount` ELSE -`Amount` END),2) FROM `CashbookEntries` WHERE `CashAccountId`=@bank)
UNION ALL SELECT 'Cash closing', 9190.00, (SELECT ROUND(SUM(CASE WHEN `Direction`='Inflow' THEN `Amount` ELSE -`Amount` END),2) FROM `CashbookEntries` WHERE `CashAccountId`=@cash)
UNION ALL SELECT 'Payroll net (run)', 17700.00, (SELECT `TotalNetPay` FROM `PayrollRuns` WHERE `Id`='f4000000-0000-4000-8000-000000000001')
UNION ALL SELECT 'Settlement net', 33500, (SELECT `NetAmount` FROM `Settlements` WHERE `Id`='a9000000-0000-4000-8000-000000000001');
