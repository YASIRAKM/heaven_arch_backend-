---
name: database-migrations
description: >-
  How to change the WorkLedger MySQL schema safely with EF Core 10 migrations (Oracle MySql.EntityFrameworkCore
  provider) — entity, configuration, migration, update, rollback — and how local vs online database
  connections are configured in HeavenArchitecture. Use for any table/column/index change or database
  connection question.
---

# Database changes

1. Change the entity in `src/HeavenArchitecture.Domain/Entities` and its `IEntityTypeConfiguration<T>`
   in `src/HeavenArchitecture.Infrastructure/Persistence/Configurations`. Conventions already set:
   `decimal(18,2)`, strings max 500, enums as strings, `datetime(6)` read as UTC (`UtcDateTimeConverter`),
   `DateOnly` via `DateOnlyToDateTimeConverter`, every `Id` `ValueGeneratedNever` (application-generated
   GUIDs). Quantities `HasPrecision(18,3)`, rates `(18,4)`. Override per property only when needed
   (`HasPrecision`, `HasMaxLength`, `HasColumnType("longtext")`).
2. Tenant tables implement `ITenantEntity` (index on `BusinessId` is added automatically) and usually
   `ISoftDeletable`.
3. Generate the migration from the `HeavenArchitecture/` repo root (or via the `add-migration` skill):
   ```powershell
   dotnet ef migrations add <PascalName> --project src/HeavenArchitecture.Infrastructure --startup-project src/HeavenArchitecture.Api --output-dir Persistence/Migrations
   ```
   `migrations add` needs no reachable database. For `database update`, `DesignTimeDbContextFactory`
   reads only the `ConnectionStrings__DefaultConnection` environment variable (`dotnet ef` does not read
   user-secrets).
4. Review the generated `Up`/`Down`: no unintended drops, correct unique indexes (MySQL has no filtered
   indexes: enforce "one active row" rules in the service inside `InTransactionAsync`, as `PayrollService`
   does for one active run per week, or with a nullable key column).
5. Apply locally:
   ```powershell
   dotnet ef database update --project src/HeavenArchitecture.Infrastructure --startup-project src/HeavenArchitecture.Api
   ```
   Roll back one: `dotnet ef database update <PreviousMigrationName> ...`; remove an unapplied migration:
   `dotnet ef migrations remove ...`.
6. Update `docs/database/schema.md`, regenerate `docs/database/sql/02_schema.sql` (`dotnet ef migrations script ... -o docs/database/sql/02_schema.sql`),
   and extend `04_demo_data.sql` if new tables need demo rows.

## Connections
- Local: `src/HeavenArchitecture.Api/appsettings.Development.json` → `ConnectionStrings:DefaultConnection`
  (`CHANGE_ME` placeholder for the root password; never commit the real one).
- Aiven (current online DB, `defaultdb`): user-secrets `ConnectionStrings:DefaultConnection` on the Api
  project. Never write it into tracked files. Free Aiven services power off when idle (DNS returns
  NXDOMAIN); power them on in the console.
- Online/production: environment variable `ConnectionStrings__DefaultConnection` (add `SslMode=Required;`),
  plus `Jwt__SigningKey`. Set `Database__MigrateOnStartup=true` or run `database update` as a deploy
  step. Never mix providers; the app is MySQL-only.
- Tests: `WORKLEDGER_TEST_CONNECTION` or `WORKLEDGER_TEST_PASSWORD`; the API tests drop and recreate
  `workledger_test`.
