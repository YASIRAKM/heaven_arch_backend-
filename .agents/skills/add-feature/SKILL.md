---
name: add-feature
description: >-
  Add a new module/feature (entity, EF config, migration, contracts, service, thin controller, tests,
  and API/DB docs) to the WorkLedger .NET API following Clean Architecture layering, validation,
  tenant isolation, authorization, and audit conventions. Use when asked to add a new business concept,
  table, or set of endpoints in HeavenArchitecture.
---

# Add a feature end-to-end

Follow the layers in order. Mirror an existing module (`Clients` is the simplest complete example;
`MaterialBills` the richest: draft/review/post/void with ledger postings).

## 1. Domain (`src/HeavenArchitecture.Domain`)
- Entity in `Entities/`: inherit `TenantEntity` (business-owned) and add `ISoftDeletable` when the
  record influences reports. Enums go in `Enums/Enums.cs`.
- Pure calculations go in `Calculations/` as static classes with record inputs/outputs; round money
  with `Money.Round`. Throw `BusinessRuleException` for rule breaches.
- No references to Application, Infrastructure, EF, or ASP.NET.

## 2. Infrastructure persistence
- Add `DbSet<T>` to `IAppDbContext` (Application) and `AppDbContext`.
- Add an `IEntityTypeConfiguration<T>` in `Persistence/Configurations/`: table name, string lengths,
  precision overrides, indexes (`BusinessId` + the natural key; unique where the guide requires),
  relationships with `Restrict`/`SetNull`/`Cascade` chosen deliberately.
- Run the `add-migration` skill and review the generated migration.

## 3. Application (`Features/<Module>/`)
- `<Module>Contracts.cs`: `sealed record` DTO, `sealed record` request(s), a `PagingQuery` subclass
  for lists, `AbstractValidator<TRequest>` for each request, and a static mapper (`ToDto`, `Apply`).
  Never expose entities.
- `<Module>Service.cs`: `sealed class` taking `IAppDbContext`, `IAuditService`, `IClock`,
  `ICurrentUser`, `ProjectAccessService` (anything project-scoped), and `LedgerPostingService`
  (anything that moves money) as needed. Methods: `ListAsync(query, ct)` → `PagedResult<TDto>` via
  `ToPagedAsync`, `GetAsync`, `CreateAsync`, `UpdateAsync`, `DeleteAsync` (soft delete/void), plus
  workflow actions.
  - Not found → `throw new NotFoundException("Thing", id)`; duplicates → `ConflictException.Duplicate(...)`;
    status transitions → `InvalidStateException` (409); other rule breaches → `BusinessRuleException`;
    project-scoped access/writes go through `ProjectAccessService` (closed project → `PROJECT_CLOSED`).
  - Validate referenced ids exist in the same business (the query filter does the tenant part).
  - Never write ledger rows directly: call `LedgerPostingService` (corrections are reversals, not edits).
  - Multi-entity writes inside `_db.InTransactionAsync(async token => { ... }, ct)`.
  - Money-changing or destructive actions call `_audit.Record("module.action", nameof(Entity), id, before, after)`
    before `SaveChangesAsync`.
- Register the service in `Application/DependencyInjection.cs` (`services.AddScoped<XService>()`).
  Validators are discovered automatically.

## 4. Api (`Controllers/<Module>Controller.cs`)
- `[ApiController] [Route("api/v1/<module>")] [Authorize] [Produces("application/json")]`, constructor
  takes the service only.
- Each action is one line: `=> Ok(ApiResponse.Ok(await _svc.XAsync(..., ct)))`, `ApiResponse.Paged(...)`
  for lists, `CreatedAtAction` for POST, `NoContent()` for DELETE.
- Policies: operational writes `[Authorize(Policy = Policies.ManageOperations)]`; site work (attendance,
  captures, bill drafts) `Policies.SiteWork`; settings/members/reopen `Policies.OwnerOnly`; reads need
  no policy.
- Add `[Idempotent]` to any action that creates money records or changes payment/issue state. Add
  `[EnableRateLimiting("uploads")]` to upload endpoints (`exports` for export creation).
- Uploads: `[Consumes("multipart/form-data")]` with a `[FromForm] XForm form` class holding
  `List<IFormFile> Files` (see `CapturesController`, `FormHelpers`).
- Add `/// <summary>` comments; they feed Swagger.

## 5. Tests, review, and docs
- Unit tests for any `Calculations/` logic in `tests/HeavenArchitecture.UnitTests`.
- One `[DbFact]` API test per workflow in `tests/HeavenArchitecture.ApiTests` using `TestClient`
  helpers (register a fresh business per test; assert envelope codes and tenant isolation).
- Run the `sync-api-docs` skill to update `docs/api/endpoints.md`, `docs/api/openapi.json`,
  `docs/postman/build_postman.py`, and `docs/database/schema.md`.
- Run the `architecture-review` checklist, then run `dotnet build HeavenArchitecture.slnx` and
  `dotnet test tests/HeavenArchitecture.UnitTests` (`ArchitectureTests` guards layering). Report the
  endpoints added and any remaining user steps (e.g. applying the migration).
