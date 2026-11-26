# ADR 0001 — Stack and data decisions

Date: 2026-10-24 · Status: accepted

## Context
The WorkLedger guide allows MySQL or PostgreSQL, .NET 8, and leaves money representation and naming open. The company already runs MySQL 8 locally and will move to a hosted MySQL server later.

## Decisions
1. **MySQL 8 with Pomelo.EntityFrameworkCore.MySql 9.0.0 on EF Core 9, targeting net8.0.** Pomelo had no EF Core 10 release at the time; EF Core 9 supports net8.0. The MySQL server version is pinned in `DesignTimeDbContextFactory` so migrations can be generated without a database.
2. **Solution and namespaces are `HeavenArchitecture.*`**, not `WorkLedger.*`, at the owner's request. The product name stays in API titles and docs.
3. **Money as `decimal(18,2)`**, not integer minor units. Simpler for .NET/MySQL, rounded half-away-from-zero in `Money.Round`. Currency is a per-business setting (default `INR`).
4. **Enums stored as strings** for readable tables and safe reordering.
5. **Single `Expenses` table with `Kind` (Material/Other)** so materials and other expenses share one foundation while `/materials` and `/expenses` stay separate routes.
6. **Soft deletion / voiding** for employees, vehicles, entries, expenses, quotations and bills; payroll payments are cancelled, never deleted.
7. **One active payment per employee per week** enforced by a unique index on `(PayrollWeekId, ActiveEmployeeKey)` where the key is nulled on cancellation (MySQL has no filtered indexes).
8. **Document numbers** allocated inside the creating transaction via the business row's `ConcurrencyStamp`; format `PREFIX-YYYY-0001`.
9. **Reports are cash-basis for bills** (status Paid, by paid date) and only count Confirmed expenses; every response states its included statuses.
10. **Capture providers default to `None`.** Photo/speech always produce review drafts; real OCR/speech services plug in behind `IOcrProvider`/`ISpeechProvider`.
11. **Local file storage** under `%LOCALAPPDATA%\HeavenArchitecture\storage` (or `Storage:LocalPath`) behind `IFileStorage`; signed HMAC links replace public URLs. S3/Azure can replace it without touching the application layer.
12. **Secrets**: development values live in `appsettings.Development.json` with a `CHANGE_ME` password placeholder; outside Development the app refuses to start without `Jwt__SigningKey` and a connection string from the environment.
