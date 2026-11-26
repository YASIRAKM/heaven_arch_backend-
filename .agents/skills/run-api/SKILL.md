---
name: run-api
description: >-
  Build, start, and smoke-test the WorkLedger ASP.NET Core API locally on port 5020, probing health,
  Swagger, and optionally Postman/Newman. Use when the user asks to run, start, or smoke-test the backend API.
---

# Run API locally

Start the WorkLedger API locally in `HeavenArchitecture/` and verify it.

## Steps

1. Stop any running instance so the build is not DLL-locked:
   ```powershell
   taskkill /F /IM HeavenArchitecture.Api.exe 2>$null
   ```
2. Build and start the API in the background with `ASPNETCORE_ENVIRONMENT=Development`:
   ```powershell
   dotnet build HeavenArchitecture.slnx
   dotnet run --project src/HeavenArchitecture.Api --launch-profile http
   ```
3. Probe `http://localhost:5020/health/ready` and `http://localhost:5020/swagger/v1/swagger.json`.
   - If health is `Unhealthy`, check the MySQL connection (`dotnet user-secrets list --project src/HeavenArchitecture.Api`
     for `ConnectionStrings:DefaultConnection`; remember free Aiven services power off when idle) and
     verify the schema exists (`dotnet ef database update` with `ConnectionStrings__DefaultConnection`,
     or `docs/database/sql/`).
4. If the database is up and a smoke test is desired, log in as `owner@heavenarchitecture.local` /
   `Owner@12345` and run `src/HeavenArchitecture.Api/HeavenArchitecture.Api.http` or the Postman
   collection (`npx newman run HeavenArchitecture.postman_collection.json -e WorkLedger.local.postman_environment.json --working-dir .`
   from `docs/postman/`).
5. Report what passed and leave the API running unless asked otherwise.
