# Postman collection

| File | Purpose |
|---|---|
| `HeavenArchitecture.postman_collection.json` | Collection v2.1 with 164 requests covering all 138 API operations, with example bodies, descriptions and test scripts. The scripts check status codes and key figures and save tokens and ids into collection variables. |
| `WorkLedger.local.postman_environment.json` | Environment **WorkLedger Local**: `baseUrl=http://localhost:5020` plus the seeded owner login |
| `samples/receipt.png`, `samples/plan.pdf` | Files used by the multipart upload requests |
| `build_postman.py` | Generator for both JSON files. Edit it instead of hand-editing the collection. |

## Import and run in Postman

1. Click **Import** and drop in both JSON files. Select the environment **WorkLedger Local**.
2. Under **Settings → General → Working directory**, choose this `docs/postman` folder so the upload requests find `samples/…`.
3. Start the API against a seeded database (`03_seed.sql`, or Development seeding).
4. Run the collection from top to bottom (**Run collection**). It logs in as `owner@heavenarchitecture.local` / `Owner@12345`, then creates and saves its own data in order: client, project, quotations, cash accounts, vendor, bills, captures, employee, a random past payroll week, vehicle, expenses, exports, shares and a settlement. You can run it again; each run uses fresh names and a different week.

Folders follow the guide:

| Folders | Area |
|---|---|
| 00–02 | Health, auth (including Google), business and members |
| 03–07 | Clients, projects, quotations, project ledger and advances, cashbook |
| 08–10 | Vendors, material bills, captures |
| 11–13 | Employees, attendance, payroll |
| 14–15 | Vehicles, assets and expenses |
| 16–19 | Reports; exports, shares and files; settlement and reopen; audit and archiving |
| 20 | Error examples: 400, 401, 404, 409 `INVALID_STATE`, cross-tenant 404 |
| 21 | Logout |

## Command line

```bash
cd docs/postman
npx newman run HeavenArchitecture.postman_collection.json -e WorkLedger.local.postman_environment.json --working-dir .
```
Last verified 2026-10-26 against the local demo database: 164 requests, 181 assertions, 0 failures, on two consecutive runs.

## Conventions shown

- The success envelope is `{ data, meta }`. The error envelope is `{ error: { code, message, fields, traceId } }`.
- Posting requests send `Idempotency-Key: {{$guid}}`. Resend one with a fixed key to see `Idempotent-Replayed: true`.
- Collection-level Bearer auth uses `{{accessToken}}`. Anonymous requests (login, health, signed downloads, shares) set *No auth*.
- Roles per endpoint are listed in [`../api/endpoints.md`](../api/endpoints.md).

## Regenerating

```bash
python docs/postman/build_postman.py docs/postman      # from the repo root
```

## Against another server

Duplicate the environment and change `baseUrl` (use https for hosted servers). If that database has a different owner login, change `ownerEmail` and `ownerPassword` too.
