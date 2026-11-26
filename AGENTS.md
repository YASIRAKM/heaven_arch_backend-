# Heaven Architecture WorkLedger Operations — Project Rules

This is an ASP.NET Core 10 Web API using Clean Architecture, on MySQL 8.0/8.4 via EF Core 10 with
Oracle's `MySql.EntityFrameworkCore` provider (local or Aiven). Read this before any change. Skills
in `.agents/skills/` hold the step-by-step recipes and operational workflows (`add-feature`,
`api-conventions`, `architecture-review`, `database-migrations`, `add-migration`, `arch-check`,
`run-api`, `test-all`, `sync-api-docs`). Design decisions are in `docs/decisions/` (`0002` is the
current domain).

## Layering (never violated)

```
Api  ->  Application  ->  Domain
Api  ->  Infrastructure  ->  Application + Domain
Tests -> anything
```

- **Domain** (`src/HeavenArchitecture.Domain`):
  - Entities, enums, and exceptions.
  - Pure calculators in `Calculations/`: `Money`, `QuotationCalculator`, `MaterialBillCalculator`,
    `PayrollCalculator`, `LedgerMath`, `CashbookMath`, `VehicleMargin`, `SettlementCalculator`,
    `WeekBoundaries`.
  - No NuGet packages, no EF, no DTOs.
- **Application** (`src/HeavenArchitecture.Application`):
  - One folder per feature under `Features/<Module>/`, each with `<Module>Contracts.cs` (DTOs,
    requests, FluentValidation validators, explicit mappers) and `<Module>Service.cs`.
  - Talks to the database only through `IAppDbContext`. Interfaces for everything external live in
    `Interfaces/`.
  - Cross-cutting services are in `Common/`: `LedgerPostingService`, `ProjectAccessService`,
    `DocumentNumberService`, and `AttachmentService`.
  - Register services in `DependencyInjection.cs`.
- **Infrastructure** (`src/HeavenArchitecture.Infrastructure`):
  - `AppDbContext`, entity configurations, migrations, `MySqlProvider` (`UseWorkLedgerMySql`), value
    converters.
  - JWT, storage, QuestPDF, ClosedXML, capture providers, `MaintenanceJob`.
  - Implements Application interfaces. Register in `DependencyInjection.cs`.
- **Api** (`src/HeavenArchitecture.Api`):
  - Thin controllers, middleware, filters, security policies, Google auth, `Program.cs`.
  - Controllers call one service method and wrap the result. No business rules, no `IAppDbContext`, no EF.

`tests/HeavenArchitecture.UnitTests/ArchitectureTests.cs` enforces these references, the
thin-controller rule, and "every request record has a validator". Keep it green.

## Request/response contract

- Success is `ApiResponse.Ok(dto)` or `ApiResponse.Paged(pagedResult)`, giving `{ data, meta }`. Errors
  come only from `ExceptionHandlingMiddleware` as `{ error: { code, message, fields, traceId } }`.
  Never return `ProblemDetails` or ad-hoc shapes.
- Throw domain exceptions from services, never catch-and-return error objects:

  | Exception | Result |
  |---|---|
  | `ValidationException` | 400 |
  | `BusinessRuleException` | 400 |
  | `NotFoundException` | 404 |
  | `ForbiddenException` | 403 |
  | `ConflictException.Duplicate` | 409 |
  | `InvalidStateException` (status transitions) | 409 |
  | `ProjectClosedException` | 409 |
  | `FileUploadException` | 400 |
- JSON bodies use `record` request types validated by an `AbstractValidator<T>` in the same Contracts
  file, and the global `ValidationFilter` runs it.
  - Enums are strings.
  - Dates are `DateOnly` (`yyyy-MM-dd`).
  - Timestamps are UTC `DateTime`, named with a `Utc` suffix.
- Uploads use `[Consumes("multipart/form-data")]` plus `[FromForm] SomeForm form`, where the form
  class has a `List<IFormFile> Files` or `IFormFile?` property. Never take `[FromForm] IFormFile`
  parameters. Convert with `FormHelpers`, then pass to `AttachmentService`, which checks type, magic
  bytes, size, and PDF pages/active content.
- Lists take a `PagingQuery` subclass bound with `[FromQuery]`. Reports take `ReportQuery` (`from`,
  `to`, at most 3 years apart, plus filters).

## Security

- Every controller is `[Authorize]`. The only anonymous endpoints are auth (rate limited), health,
  `/files/{id}?token=` (signed), and `/shared/{token}`.
- Roles are `Owner`, `Administrator`, `SiteSupervisor`, and `Viewer`. Use the policies in
  `Api/Security/Policies.cs`:

  | Policy | Roles | Used for |
  |---|---|---|
  | `OwnerOnly` | Owner | settings, members, reopen |
  | `ManageOperations` | Owner, Administrator | CRUD, approvals, posting, payroll, cashbook, settlements, exports |
  | `SiteWork` | adds SiteSupervisor | attendance, captures, bill drafts |
  | (none) | any member | reads |
- Project-scoped queries and writes must go through `ProjectAccessService`, which restricts
  Supervisors and Viewers to assigned projects with a 404 otherwise, and rejects postings to closed
  projects.
- Tenant isolation: `BusinessId` always comes from the token (`ICurrentUser`), never from the payload.
  `AppDbContext` filters every `ITenantEntity` query and stamps `BusinessId` on insert.
- Tokens: short-lived JWTs, rotating hashed refresh tokens, family revocation on reuse. Google sign-in
  stays off until `Authentication:Google:*` is set in user-secrets. Never log tokens, passwords, or
  file contents.
- Money-changing actions carry `[Idempotent]`, run in `InTransactionAsync`, post through
  `LedgerPostingService`, and write an audit event (with a reason for voids and reopen).
- Rate-limit policies are `auth`, `password`, `uploads`, and `exports`.
- Secrets come only from the environment or user-secrets. The Aiven connection lives in user-secrets
  (`heaven-architecture-workledger-api`). `appsettings.Development.json` keeps the `CHANGE_ME`
  placeholder.

## Data rules

- **Ledgers are append-only.** Never update or delete a ledger row; add a reversal instead. Only
  `LedgerPostingService` writes `ProjectLedgerEntries`, `VendorLedgerEntries`, and `CashbookEntries`.
- **Number types:** money is `decimal(18,2)` rounded with `Money.Round`, quantity is `decimal(18,3)`,
  and rate is `decimal(18,4)`.
- **Ids** are application-generated GUIDs (`ValueGeneratedNever`). Enums are stored as strings.
- **No physical deletes for history.** Void or archive anything that affects reports. Payroll payments
  are immutable snapshots.
- **Transactions:** multi-step writes go through `IAppDbContext.InTransactionAsync`. Document numbers
  (`QT`, `ST`) are allocated through `DocumentNumberService` inside that transaction.
- **Schema changes:** edit the entity and its `IEntityTypeConfiguration`, then run the `add-migration`
  skill. Never hand-edit migrations or the snapshot. Regenerate `docs/database/sql/02_schema.sql` when
  the schema changes.

## Workflow

- **Build:** `dotnet build HeavenArchitecture.slnx`.
- **Tests:** always run `dotnet test tests/HeavenArchitecture.UnitTests`. Also run
  `dotnet test tests/HeavenArchitecture.ApiTests`, which needs `WORKLEDGER_TEST_CONNECTION` or
  `WORKLEDGER_TEST_PASSWORD` and skips otherwise.
- **Run:** `dotnet run --project src/HeavenArchitecture.Api` → `http://localhost:5020/swagger`. Stop
  any running API before building, because it locks DLLs.
- **Postman:** `docs/postman` is generated from `docs/postman/build_postman.py`. Run it with
  `npx newman run HeavenArchitecture.postman_collection.json -e WorkLedger.local.postman_environment.json --working-dir .`
  from `docs/postman`.
- **Docs to keep in sync:** use the `sync-api-docs` skill when routes or tables change (`docs/api/endpoints.md`,
  `docs/api/openapi.json`, `docs/postman/`, `docs/database/schema.md`, `docs/database/sql/02_schema.sql`,
  `docs/decisions/`).
