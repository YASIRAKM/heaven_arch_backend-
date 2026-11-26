# ADR 0002 — WorkLedger Operations redesign

Date: 2026-10-26 · Status: accepted · Supersedes parts of ADR 0001 (items 1, 5, 7, 9)

## Context
The *WorkLedger Operations Backend — ASP.NET Core / .NET Implementation Guide* replaces the first guide. The domain now centres on **clients → projects**, with these additions:
- versioned phase-based quotations
- separate project, vendor and cashbook ledgers
- material bills with returns, charges and rounding
- day-rate payroll with advances and OT shifts
- vehicle transactions, assets and overheads, and final settlement with close/reopen
- export jobs, revocable shares, Google sign-in, and project-assigned roles

.NET 8 support ends on 10 Nov 2026.

## Decisions
1. **.NET 10 LTS, EF Core 10.0.12 and Oracle `MySql.EntityFrameworkCore` 10.0.12.** Pomelo had no EF Core 10 release. Oracle's provider was risk-checked first against DateOnly, Guid as `char(36)`, `ExecuteUpdate/Delete`, concurrency tokens, the retry strategy, and `SslMode=Required` on Aiven 8.4. The planned fallback, EF Core 9 with Pomelo on net10.0, was not needed. The check found three provider gaps, now handled in code:
   - **DateOnly** is mapped through `DateOnlyToDateTimeConverter`.
   - **DateTime values read back unspecified**, so `UtcDateTimeConverter` marks them UTC.
   - **Generated keys:** the provider treated non-default Guid keys as generated, which broke child inserts. All keys are now `ValueGeneratedNever`.
2. **Replace, don't migrate, the old modules.**
   - Materials and Expenses became MaterialBills and AssetsAndExpenses.
   - The old quotations became project quotations with phases and versions.
   - Client bills became settlement certificates.
   - PayrollWeeks became PayrollRuns.

   The old routes and tables are gone, and the database is reset to a single fresh migration, `InitialWorkLedger`.
3. **Three append-only ledgers with one writer.** Only `LedgerPostingService` writes ledger rows. It posts the linked project, vendor and cashbook entries in one transaction with an audit event. Corrections append reversals, and nothing is edited in place. Reports read only from the ledgers, so the dashboard, PDF, XLSX and CSV always agree.
4. **Accrual by posting, cash by cashbook.** A posted bill is a project cost on its bill date, whether or not it is paid. The cashbook records actual money movement. Profit and loss uses project ledger costs plus overheads.
5. **Roles become Owner / Administrator / SiteSupervisor / Viewer.** Policies are `OwnerOnly`, `ManageOperations` and `SiteWork`. Supervisors and Viewers are limited to assigned projects through `ProjectAccessService` (resource-based). Out-of-scope projects return 404, not 403, so their existence is not revealed.
6. **Errors follow guide §8.** Validation is 400 (was 422). Status transitions return 409 `INVALID_STATE`, and postings to a closed project return 409 `PROJECT_CLOSED`.
7. **Payroll snapshots are immutable.** Generating a run copies rates, units, OT, attendance ids, advances and deductions into `PayrollPayments`. Later edits to employees or attendance never change a generated run, and a corrected run means cancelling and regenerating. One active run per week is enforced in the service, since MySQL has no filtered unique indexes.
8. **Captures never post on their own.** OCR, PDF and voice output is a `NeedsReview` draft. Confirm requires the reviewer to repeat the bill's net amount (`confirmedNetAmount`) before posting.
9. **Exports are generated inline** and stored as `FileAttachments` with a 24 h expiry, which `MaintenanceJob` cleans up. They are delivered through HMAC-signed URLs. A queue can be added later without changing the contract, because `ExportJob.Status` already exists.
10. **Google sign-in is built but off until configured.** Without `Authentication:Google:ClientId/ClientSecret`, the endpoints return 400 `GOOGLE_NOT_CONFIGURED`. Sign-in links only to existing members by verified email, and there is no self-registration through Google.
11. **Kept from ADR 0001:** the `HeavenArchitecture.*` names, `decimal(18,2)` money, string enums, local signed storage, `CHANGE_ME` development placeholders, and secrets supplied only from the environment or user-secrets.
