---
name: test-all
description: >-
  Build and run the full HeavenArchitecture .NET test suite (UnitTests and ApiTests) and diagnose
  failures. Use when asked to test the backend API or verify .NET changes.
---

# Test all (.NET API)

Run from `HeavenArchitecture/` and report results honestly.

## Steps

1. Build the solution:
   ```powershell
   dotnet build HeavenArchitecture.slnx
   ```
2. Run unit tests (includes `ArchitectureTests`):
   ```powershell
   dotnet test tests/HeavenArchitecture.UnitTests
   ```
3. Run API integration tests:
   ```powershell
   dotnet test tests/HeavenArchitecture.ApiTests
   ```
   `ApiTests` requires `WORKLEDGER_TEST_PASSWORD` or `WORKLEDGER_TEST_CONNECTION` and skips when MySQL
   is unreachable — state explicitly in your report whether `[DbFact]` tests ran or skipped.
4. For any failure, show the assertion message, locate the root cause, fix genuine bugs, and rerun.
   Never weaken a test assertion just to make it pass without explaining why the old expectation was wrong.
