---
name: architecture-review
description: >-
  Checklist to review a change to the WorkLedger .NET API for Clean Architecture layering, security,
  tenant isolation, validation, idempotency, audit, and documentation before considering it done.
  Use after implementing any feature or when asked to review or refactor HeavenArchitecture.
---

# Architecture review checklist

Run `dotnet build HeavenArchitecture.slnx` and `dotnet test tests/HeavenArchitecture.UnitTests` first
from `HeavenArchitecture/`; `ArchitectureTests` must pass.

## Layering
- [ ] Domain has no project/package references; calculations in `Calculations/` are pure and unit-tested.
- [ ] Application references only Domain (+ EF abstractions through `IAppDbContext`); no ASP.NET types
      (`IFormFile`, `HttpContext`, `IActionResult`).
- [ ] Infrastructure implements Application interfaces; nothing in Api is referenced.
- [ ] Controllers inject services only (no `IAppDbContext`, no `DbContext`, no LINQ to entities) and
      contain no business rules.
- [ ] New services registered in `Application/DependencyInjection.cs`; new infrastructure in
      `Infrastructure/DependencyInjection.cs`.

## Contract
- [ ] Status transitions throw `InvalidStateException` (409); closed projects reject postings (`PROJECT_CLOSED`).
- [ ] Responses use `ApiResponse.Ok/Paged`; errors via exceptions mapped in `ExceptionHandlingMiddleware`.
- [ ] Every request record has a validator; lists use `PagingQuery`; uploads use form model classes.
- [ ] Routes are `api/v1/...`, documented in `docs/api/endpoints.md` and `openapi.json`, covered in
      `docs/postman/build_postman.py`, with `/// <summary>` for Swagger.

## Security and data
- [ ] `[Authorize]` on the controller; correct policy (`OwnerOnly`/`ManageOperations`/`SiteWork`) per
      action; anonymous only where the design allows.
- [ ] Project-scoped reads/writes go through `ProjectAccessService` (assignment check for `SiteSupervisor`/`Viewer`).
- [ ] `BusinessId` never read from the client; cross-tenant access impossible (add an API test).
- [ ] Money-changing actions: transaction, `[Idempotent]`, `LedgerPostingService` only (no direct ledger
      writes; corrections as reversals), audit event, idempotent re-run semantics.
- [ ] Soft delete/void for anything in reports; snapshots for generated financial records.
- [ ] Migration generated, reviewed, and `docs/database/schema.md` updated.
- [ ] No secrets, no sensitive logging, uploads validated and served via signed links only.

## Tests
- [ ] Unit tests for rules; `[DbFact]` API tests for the workflow (happy path, validation 400, not
      found 404, forbidden role 403, duplicate 409).
