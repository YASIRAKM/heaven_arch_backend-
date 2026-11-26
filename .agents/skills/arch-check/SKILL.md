---
name: arch-check
description: >-
  Run a full architecture, security, and contract review on current working-tree changes or the whole
  HeavenArchitecture .NET solution. Use when asked to check architecture, audit backend changes, or
  verify layering and security rules.
---

# Architecture check

Review current working-tree changes (or the whole solution if nothing changed) against the
`architecture-review` skill checklist.

## Steps

1. From `HeavenArchitecture/`, run:
   ```powershell
   dotnet build HeavenArchitecture.slnx
   dotnet test tests/HeavenArchitecture.UnitTests
   ```
2. Inspect changed files (or target feature modules) for:
   - Layering violations (Domain/Application/Infrastructure/Api boundaries)
   - Missing FluentValidation validators on request records
   - Missing `[Authorize]` or incorrect authorization policies (`OwnerOnly`, `ManageOperations`, `SiteWork`)
   - `BusinessId` read from client payloads instead of `ICurrentUser`
   - Missing `[Idempotent]`, `InTransactionAsync`, `LedgerPostingService`, or audit events on money actions
   - Missing migrations or out-of-sync docs (`docs/api/endpoints.md`, `openapi.json`, `docs/database/schema.md`)
3. Report findings as a checklist with `file:line` references, and fix mechanical gaps (missing DI
   registrations, docs) directly when appropriate.
