---
name: add-migration
description: >-
  Generate, review, and document an EF Core MySQL migration in HeavenArchitecture. Use when the user
  asks to create or add a database migration after entity or configuration changes.
---

# Add migration

Follow the `database-migrations` skill. Ask for a PascalCase migration name if not provided.

## Steps

1. From `HeavenArchitecture/`, run:
   ```powershell
   dotnet ef migrations add <PascalName> --project src/HeavenArchitecture.Infrastructure --startup-project src/HeavenArchitecture.Api --output-dir Persistence/Migrations
   ```
2. Open the newly generated migration file in `src/HeavenArchitecture.Infrastructure/Persistence/Migrations/`.
3. Summarize the `Up` and `Down` operations and flag any column/table drops, missing indexes, or
   precision overrides that need attention.
4. Update `docs/database/schema.md` and regenerate `docs/database/sql/02_schema.sql` if tables or
   columns changed.
5. Tell the user the exact `dotnet ef database update --project src/HeavenArchitecture.Infrastructure --startup-project src/HeavenArchitecture.Api`
   command (with `ConnectionStrings__DefaultConnection` env var) to apply it.
