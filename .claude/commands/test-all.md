Run the full test suite and report results.

1. `dotnet build HeavenArchitecture.slnx`.
2. `dotnet test tests/HeavenArchitecture.UnitTests`.
3. `dotnet test tests/HeavenArchitecture.ApiTests` (needs `WORKLEDGER_TEST_PASSWORD` or `WORKLEDGER_TEST_CONNECTION`; tests skip when MySQL is unreachable, so say explicitly whether they ran or were skipped).
4. For any failure, show the assertion message, locate the cause, fix it if it is a genuine bug, and rerun. Never weaken a test to make it pass without explaining why the old expectation was wrong. $ARGUMENTS
