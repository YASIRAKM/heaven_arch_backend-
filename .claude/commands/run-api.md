Start the WorkLedger API locally and verify it.

1. Stop any running instance (`taskkill /F /IM HeavenArchitecture.Api.exe` on Windows) so the build is not blocked.
2. `dotnet build HeavenArchitecture.slnx`, then `dotnet run --project src/HeavenArchitecture.Api` in the background with `ASPNETCORE_ENVIRONMENT=Development`.
3. Probe `http://localhost:5020/health/ready` and `http://localhost:5020/swagger/v1/swagger.json`. If health is Unhealthy, check the connection (user-secrets `ConnectionStrings:DefaultConnection`; Aiven free services power off when idle) and that the schema exists (`dotnet ef database update` with the env var, or `docs/database/sql`).
4. If the database is up, log in as `owner@heavenarchitecture.local` / `Owner@12345` and run `src/HeavenArchitecture.Api/HeavenArchitecture.Api.http` or the Postman collection (`npx newman run ...` from `docs/postman`) as a smoke test: $ARGUMENTS
5. Report what passed and leave the API running unless asked otherwise.
