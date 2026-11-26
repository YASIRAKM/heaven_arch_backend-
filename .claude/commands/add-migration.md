Create an EF Core migration named: $ARGUMENTS

Follow the `database-migrations` skill. From the repo root run:

```
dotnet ef migrations add $ARGUMENTS --project src/HeavenArchitecture.Infrastructure --startup-project src/HeavenArchitecture.Api --output-dir Persistence/Migrations
```

Then open the generated migration, summarize the Up/Down operations, flag any drops or missing indexes, update `docs/database/schema.md` if tables changed, and tell the user the exact `dotnet ef database update` command to apply it.
