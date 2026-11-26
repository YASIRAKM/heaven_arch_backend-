Review the current working-tree changes (or the whole solution if nothing changed) against the `architecture-review` skill checklist.

Steps: run `dotnet build HeavenArchitecture.slnx` and `dotnet test tests/HeavenArchitecture.UnitTests`; inspect changed files for layering violations, missing validators, missing `[Authorize]`/policies, BusinessId taken from the client, missing `[Idempotent]`/audit on money actions, missing migrations or docs. Report findings as a checklist with file:line references and fix anything mechanical (registration, docs) directly.
