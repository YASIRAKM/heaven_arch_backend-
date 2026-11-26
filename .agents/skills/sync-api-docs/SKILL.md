---
name: sync-api-docs
description: >-
  Synchronize WorkLedger API documentation, OpenAPI spec, Postman collection, and database schema SQL
  in HeavenArchitecture after route, DTO, or schema changes. Use whenever endpoints, request/response
  contracts, or EF Core tables change.
---

# Sync API and database docs

Keep `HeavenArchitecture/docs/` aligned with code so the Flutter client (`../heavens_architecture`) and
API consumers never read stale contracts.

## Steps

1. **API routes & contracts** (when controllers or Contracts change):
   - Update `docs/api/endpoints.md` (route, `Access` policy, idempotency, ledger effects, error codes).
   - Start or probe the local API (`run-api` skill) and export `/swagger/v1/swagger.json` into
     `docs/api/openapi.json`.
   - Update `docs/api/api-examples.json` if new payloads or fields were introduced.
2. **Postman collection**:
   - Update `docs/postman/build_postman.py` for added/changed endpoints and regenerate
     `docs/postman/HeavenArchitecture.postman_collection.json`.
   - From `docs/postman/`, run:
     ```powershell
     npx newman run HeavenArchitecture.postman_collection.json -e WorkLedger.local.postman_environment.json --working-dir .
     ```
3. **Database schema** (when entities or configurations change):
   - Update `docs/database/schema.md`.
   - Regenerate `docs/database/sql/02_schema.sql` using `dotnet ef migrations script` (per `database-migrations`).
   - Update `docs/database/sql/04_demo_data.sql` if new tables need seeded demo rows.
4. **Architecture decisions**:
   - Record significant domain or stack changes in `docs/decisions/`.
