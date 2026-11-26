# WorkLedger Operations API — reference (v1)

ASP.NET Core 10 Web API for Heaven Architecture: clients and projects, versioned quotations, material bills and vendors, cashbook, attendance and payroll, vehicles, assets and expenses, capture review, settlements, reports and exports.

- **Base URL:** `http://localhost:5020` in development. Every route below is relative to `/api/v1`.
- **PDF:** [`WorkLedger-API-Documentation.pdf`](WorkLedger-API-Documentation.pdf) is the complete reference plus connection guide (client apps, database, configuration, Postman). Regenerate it with `python docs/api/build_api_pdf.py`.
- **Clients PDF:** [`WorkLedger-Client-API-Documentation.pdf`](WorkLedger-Client-API-Documentation.pdf) covers the Clients API, its sub-APIs and all 93 connected operations (`python docs/api/build_client_api_pdf.py`).
- **Swagger UI:** `/swagger` in Development. Machine-readable spec: [`openapi.json`](openapi.json).
- **Postman:** [`../postman/HeavenArchitecture.postman_collection.json`](../postman/HeavenArchitecture.postman_collection.json) with environment `WorkLedger.local.postman_environment.json`. The collection has 164 requests, covers every route, and passes end to end with `npx newman run` against a seeded database.
- **Health (anonymous):** `GET /health/live` (process up), `GET /health/ready` (database reachable), `GET /health` (alias of ready).

## 1. Authentication

| Item | Behaviour |
|---|---|
| Access token | JWT, `Authorization: Bearer <token>`, 15 minutes (`Jwt:AccessTokenMinutes`). Carries user id, business id and role. |
| Refresh token | Opaque, stored hashed, 30 days. `POST /auth/refresh` **rotates** it. Reusing an old refresh token revokes the whole token family. |
| Multi-business | `POST /auth/login` accepts an optional `businessId`. `POST /auth/switch-business` issues tokens for another membership. |
| Password reset | `POST /auth/forgot-password` always returns 202. The code goes out through `IEmailSender`, and `POST /auth/reset-password` uses it. |
| Google sign-in | `GET /auth/google/start` → Google → `/auth/google/callback` (middleware, validates state) → `GET /auth/google/complete`. Only existing members can sign in, matched by verified email. Returns **400 `GOOGLE_NOT_CONFIGURED`** until `Authentication:Google:ClientId` and `ClientSecret` are set (user-secrets). |

Seeded development login: `owner@heavenarchitecture.local` / `Owner@12345`. The demo data also adds `supervisor@heavenarchitecture.local` / `Owner@12345`.

## 2. Roles and access

| Role | Can do |
|---|---|
| **Owner** | Everything, including business settings, members and roles, and reopening a closed project. |
| **Administrator** (contractor/office) | All operations: CRUD, approvals, posting bills and payments, payroll, cashbook, vehicles, expenses, settlements, exports. |
| **SiteSupervisor** | Site work on **assigned projects only**: attendance, captures and their review, draft and review material bills, reading project data. |
| **Viewer** | Read-only, on **assigned projects only**. |

Policies in `Api/Security/Policies.cs` are listed in the **Access** column below.

| Access value | Roles |
|---|---|
| `Owner` | `OwnerOnly` |
| `Owner, Admin` | `ManageOperations` |
| `Owner, Admin, Supervisor` | `SiteWork` |
| `any member` | Any authenticated member |

Project-scoped reads and writes also go through `ProjectAccessService`. Site Supervisors and Viewers get **404** for projects they are not assigned to. Tenant isolation follows the same rule: the business always comes from the token, and records from another business return 404.

## 3. Request and response conventions

**Success envelope**
```json
{ "data": { ... }, "meta": { } }
```
Paged lists add the paging fields to `meta`.
```json
{ "data": [ ... ], "meta": { "page": 1, "pageSize": 25, "totalCount": 42, "totalPages": 2 } }
```
`page` defaults to 1 and `pageSize` defaults to 25, with a maximum of 200.

**Error envelope.** All errors come from `ExceptionHandlingMiddleware`, the idempotency filter or the rate limiter.
```json
{ "error": { "code": "VALIDATION_ERROR", "message": "One or more fields are invalid.",
             "fields": { "name": ["'Name' must not be empty."] }, "traceId": "00-…" } }
```

| HTTP | Code | When |
|---|---|---|
| 400 | `VALIDATION_ERROR` | FluentValidation failure (with `fields`), malformed body, or a date range over 3 years |
| 400 | `BUSINESS_RULE_VIOLATION` | A rule failed, e.g. `confirmedNetAmount` does not match the calculated bill net, or a return exceeds what was billed |
| 400 | `FILE_UPLOAD_FAILED` | Wrong type, signature mismatch, too large (413), too many pages or files, or active content in a PDF |
| 400 | `GOOGLE_NOT_CONFIGURED` | Google sign-in requested without credentials |
| 401 | `UNAUTHENTICATED` | Missing, expired or invalid token, or bad credentials |
| 403 | `FORBIDDEN` | Role not allowed by the endpoint's policy |
| 404 | `NOT_FOUND` | Missing, in another business, or outside the caller's project assignments |
| 409 | `DUPLICATE_RECORD` | Unique key clash, e.g. attendance for the same employee and date, or the same vendor bill number |
| 409 | `INVALID_STATE` | Status transition not allowed, e.g. editing a posted bill, or cancelling a paid payment |
| 409 | `PROJECT_CLOSED` | Posting to a project closed by a finalized settlement (reopen it first) |
| 409 | `IDEMPOTENCY_CONFLICT` | The same `Idempotency-Key` was reused with a different body |
| 409 | `CONFLICT` | Concurrent modification (optimistic concurrency) |
| 429 | `RATE_LIMITED` | Rate limit exceeded |
| 502 | `PROCESSING_FAILED` | OCR or transcription provider failure |
| 500 | `INTERNAL_ERROR` | Unexpected; details are logged against `traceId` |

**Formats**
- JSON is camelCase and enums are strings (`"FullDay"`, `"Posted"`).
- Dates are `yyyy-MM-dd` (`DateOnly`). Timestamps are UTC ISO-8601, and their names end in `Utc`.
- Money is a decimal with 2 places, quantities have 3 and rates have 4. The currency is the business currency (INR by default); there are no tax fields.
- **Uploads** use `multipart/form-data`, and the `files` field may repeat (up to 10 per request). Allowed types are JPEG, PNG, WebP, HEIC, PDF and audio, each up to 25 MB. PDFs are capped at 50 pages, and magic bytes are checked.

**Idempotency.** Endpoints marked *idempotent* accept an optional `Idempotency-Key` header of up to 200 characters, scoped to the business and kept for 24 h.
- A replay with the same key and body returns the stored response.
- The same key with a different body returns 409 `IDEMPOTENCY_CONFLICT`.
- Quotation approval and settlement finalize are also idempotent by state, so a second call does not post twice.

**Rate limits** apply per client, per minute.

| Policy | Limit | Applies to |
|---|---|---|
| `auth` | 10 | login, register, refresh, Google |
| `password` | 5 | forgot and reset password |
| `uploads` | 30 | all multipart uploads and captures |
| `exports` | 10 | export creation |

## 4. Money model: three ledgers

Each ledger is append-only. Corrections and voids add **reversal** entries and never edit existing rows. `LedgerPostingService` is the only writer, and it posts all linked entries in one transaction with an audit event.

| Ledger | Credit | Debit | Balance |
|---|---|---|---|
| **Project** | Approved quotations and variations, client advances, material returns | Material cost, labour allocation, site expenses, vehicle costs | Project position (credits − debits) |
| **Vendor** (payable) | Opening balance, posted bills (we owe more) | Payments, returns (we owe less) | `closingPayable` = credits − debits |
| **Cashbook** | Inflow: client advances, vehicle income | Outflow: vendor payments, payroll, expenses, advances to staff | Closing = opening + inflows − outflows, per account |

**Posting rules**

| Action | Project | Vendor | Cashbook |
|---|---|---|---|
| Approve quotation (once per version) | + QuotationApproved | | |
| Record client advance | + ClientAdvance | | + inflow |
| Post material bill | − MaterialCost (net) | + bill | |
| Return after posting | + MaterialReturn | − return | |
| Void posted bill / transaction / expense | reversal | reversal | reversal |
| Pay vendor | | − payment | − outflow |
| Mark payroll payment paid | − LaborAllocation, split by attendance units per project | | − outflow; recovered advances are marked |
| Pay employee advance | | | − outflow |
| Vehicle income / expense | − VehicleCost when allocated | | ± |
| Asset / overhead / site expense | − SiteExpense (SiteExpense kind only) | + when on credit from a vendor | − outflow when paid from an account |
| Finalize settlement | closes the project; PDF certificate | | |

**Calculations.** These are pure functions in `Domain/Calculations` and are unit-tested.
- **Quotation:** line total = labour + material. Phase subtotals roll up to the grand total, with design and permission fees kept separate. The sample template is ₹2,12,700 labour + ₹4,43,500 materials and design = **₹6,56,200**.
- **Material bill:** net = gross + freight + loading + other charges − returns + adjustment ± rounding. Posting requires `confirmedNetAmount` to equal the calculated net.
- **Payroll** (weekly run, an immutable snapshot per employee):
  - Units come from attendance: FullDay = 1, HalfDay = 0.5, Leave = 0, Absent = 0. These values are configurable on the business.
  - Regular pay = units × daily rate, where a monthly wage gives a daily rate of monthly ÷ 26. OT = hours × hourly OT rate + shifts × shift OT rate.
  - Net = regular + OT − open advances − approved deductions, floored at 0.
- **Vehicle margin:** income − expenses for the range.
- **Settlement:** compares approved quotations and variations with material net, labour, site and vehicle costs, then with client advances received. The result is a net amount with direction **Receivable** or **Payable**. Finalizing closes the project, and `POST /projects/{id}/reopen` (Owner, reason required) reopens it.

**Lifecycles**

| Document | States |
|---|---|
| Quotation | Draft → Submitted → Approved \| Rejected. `revise` creates a new Draft version, and approving it supersedes the previous approved version. Kind `Initial` or `Additional` (variation). |
| Material bill | Draft → Reviewed → Posted → (returns) \| Voided |
| Capture | Processing → NeedsReview → Confirmed \| Rejected \| Failed. OCR or voice output is only ever a draft. |
| Payroll run | Draft → Approved → Paid (all payments paid) \| Cancelled. Payments are Pending → Paid \| Cancelled. |
| Settlement | Draft → Finalized (project closed) → Superseded on a later settlement |
| Export | Generated inline → Completed \| Failed; Expired after 24 h (MaintenanceJob removes the file) |

## 5. Reports, exports and sharing

Reports take `from` and `to` (at most 3 years apart) plus filters. Every report's `meta` states the range, timezone, currency, filters applied and what is included or excluded, so dashboard, PDF, XLSX and CSV figures agree.

`POST /exports` takes `reportType` and `format` and returns the job with a short-lived signed `downloadUrl`.
- `reportType` is one of Dashboard, ProjectStatement, VendorStatement, Payroll, PayrollRun, Vehicles, Cashbook, ProfitLoss, Quotation or Settlement.
- `format` is `Pdf`, `Xlsx` or `Csv`.
- The signed URL is `/files/{id}?token=…` and works without a bearer token for 30 minutes.

`POST /shares` creates a revocable, expiring public link (`/shared/{token}`) to an export or an attachment. `DELETE /shares/{id}` revokes it immediately, after which the link returns 404.

## 6. Endpoints

The **Access** column uses the role sets from §2. Request body schemas are named after the C# records in `openapi.json`. *idempotent* means the endpoint honours `Idempotency-Key`. *rate:x* names the rate-limit policy that applies.

### 6.1 Access and business

#### Auth — `/auth`

| Method | Path | Access | Body / query | Notes |
|---|---|---|---|---|
| POST | `/auth/register` | anonymous | `RegisterRequest` | *rate:auth* Creates a business and its owner account, returning tokens. |
| POST | `/auth/login` | anonymous | `LoginRequest` | *rate:auth* |
| POST | `/auth/refresh` | anonymous | `RefreshRequest` | *rate:auth* Rotates the refresh token and returns a new access token. |
| POST | `/auth/logout` | any member | `LogoutRequest` | Revokes the given refresh token, or all of the caller's tokens when none is supplied. |
| GET | `/auth/me` | any member |  |  |
| POST | `/auth/switch-business` | any member | `SwitchBusinessRequest` | Issues tokens for another business the caller belongs to. |
| POST | `/auth/change-password` | any member | `ChangePasswordRequest` |  |
| POST | `/auth/forgot-password` | anonymous | `ForgotPasswordRequest` | *rate:password* Always returns 202 so account existence is not revealed. The reset code is delivered out of band. |
| POST | `/auth/reset-password` | anonymous | `ResetPasswordRequest` | *rate:password* |
| GET | `/auth/google/start` | anonymous | `?returnUrl&deviceId` | *rate:auth* Starts Google sign-in (browser redirect). Optional returnUrl must be listed in Authentication:Google:AllowedReturnUrls; tokens are then delivered in the URL fragment, otherwise /complete returns them as JSON. Returns 400 GOOGLE_NOT_CONFIGURED until ClientId/ClientSecret are set. |
| GET | `/auth/google/complete` | anonymous | `?returnUrl&deviceId` | Google redirects to /api/v1/auth/google/callback (handled by the authentication middleware, which validates state), then here. Exchanges the verified Google identity for WorkLedger tokens. Only existing members can sign in. |


#### Business — `/business`

| Method | Path | Access | Body / query | Notes |
|---|---|---|---|---|
| GET | `/business` | any member |  | Business profile, payroll rules and document numbering settings. |
| PUT | `/business` | Owner | `UpdateBusinessRequest` |  |
| GET | `/business/members` | Owner, Admin |  |  |
| POST | `/business/members` | Owner | `AddMemberRequest` |  |
| PUT | `/business/members/{userId}` | Owner | `UpdateMemberRequest` |  |


### 6.2 Clients, projects and quotations

#### Clients — `/clients`

| Method | Path | Access | Body / query | Notes |
|---|---|---|---|---|
| GET | `/clients` | any member | `?search&includeArchived&page&pageSize` | ?search=&page=&pageSize=&includeArchived= |
| POST | `/clients` | Owner, Admin | `ClientRequest` |  |
| GET | `/clients/{clientId}` | any member |  |  |
| PUT | `/clients/{clientId}` | Owner, Admin | `ClientRequest` |  |
| DELETE | `/clients/{clientId}` | Owner, Admin |  | Deletes a client without projects; archives a client that has project history. Returns { deleted, archived }. |
| GET | `/clients/{clientId}/projects` | any member | `?clientId&status&place&search&includeArchived&page&pageSize` |  |
| POST | `/clients/{clientId}/projects` | Owner, Admin | `ProjectRequest` | Creates a project. Total area = ground floor + first floor unless an Owner/Administrator overrides it. |


#### Projects — `/projects`

| Method | Path | Access | Body / query | Notes |
|---|---|---|---|---|
| GET | `/projects` | any member | `?clientId&status&place&search&includeArchived&page&pageSize` | ?clientId=&status=&place=&search=&page=&pageSize=. Site Supervisors and Viewers see assigned projects only. |
| GET | `/projects/{projectId}` | any member |  | Project with balance, attachments and assigned members. |
| PUT | `/projects/{projectId}` | Owner, Admin | `ProjectRequest` |  |
| POST | `/projects/{projectId}/attachments` | Owner, Admin, Supervisor | multipart: `Files`, `Type`, `Title` | *rate:uploads* multipart/form-data: files (one or more images/PDFs), type (ThreeD\|GroundFloor\|FirstFloor\|Other), title. |
| GET | `/projects/{projectId}/attachments` | any member |  |  |
| GET | `/projects/{projectId}/ledger` | any member | `?from&to` | Project ledger: ?from=YYYY-MM-DD&to=YYYY-MM-DD. Credits − debits = balance. |
| POST | `/projects/{projectId}/advances` | Owner, Admin | `ClientAdvanceRequest` | *idempotent* Records a client advance: project ledger credit + cashbook inflow. Supports Idempotency-Key. |
| GET | `/projects/{projectId}/advances` | any member |  |  |
| GET | `/projects/{projectId}/quotations` | any member |  |  |
| POST | `/projects/{projectId}/quotations` | Owner, Admin | `QuotationRequest` | Creates a draft quotation. Send phases, or set useDefaultTemplate=true for the sample construction template. |
| GET | `/projects/{projectId}/settlement-preview` | Owner, Admin |  | Live settlement calculation from the project ledger (nothing is saved). |
| GET | `/projects/{projectId}/settlements` | Owner, Admin |  |  |
| POST | `/projects/{projectId}/settlements` | Owner, Admin | `CreateSettlementRequest` | Saves a draft settlement snapshot (supersedes earlier drafts). |
| POST | `/projects/{projectId}/reopen` | Owner | `ReopenProjectRequest` | Reopens a closed project. Owner only; a reason is required and audited. |
| GET | `/projects/{projectId}/assignments` | any member |  |  |
| POST | `/projects/{projectId}/assignments` | Owner, Admin | `AssignmentRequest` | Gives a Site Supervisor or Viewer access to this project. |
| DELETE | `/projects/{projectId}/assignments/{userId}` | Owner, Admin |  |  |


#### Quotation Templates — `/quotation-templates`

| Method | Path | Access | Body / query | Notes |
|---|---|---|---|---|
| GET | `/quotation-templates` | any member |  | Editable starting templates. The sample totals ₹2,12,700 labour + ₹4,43,500 materials/design = ₹6,56,200. |


#### Quotations — `/quotations`

Lifecycle: draft → submit → approve | reject → revise. Approval adds one project credit.

| Method | Path | Access | Body / query | Notes |
|---|---|---|---|---|
| GET | `/quotations/{quotationId}` | any member |  |  |
| PUT | `/quotations/{quotationId}` | Owner, Admin | `QuotationRequest` | Drafts only. Totals are recalculated server-side from the lines. |
| POST | `/quotations/{quotationId}/submit` | Owner, Admin |  |  |
| POST | `/quotations/{quotationId}/approve` | Owner, Admin | `QuotationDecisionRequest` | *idempotent* Permission-checked and idempotent (also honours Idempotency-Key). Creates exactly one project credit. |
| POST | `/quotations/{quotationId}/reject` | Owner, Admin | `RejectQuotationRequest` |  |
| POST | `/quotations/{quotationId}/revise` | Owner, Admin |  | Creates a new draft version. The approved version stays in force until the revision is approved. |
| GET | `/quotations/{quotationId}/pdf` | any member |  |  |


### 6.3 Vendors, material bills and captures

#### Vendors — `/vendors`

| Method | Path | Access | Body / query | Notes |
|---|---|---|---|---|
| GET | `/vendors` | any member | `?search&category&includeArchived&page&pageSize` | ?search=&category=&page=&pageSize=. Includes the remaining payable per vendor. |
| POST | `/vendors` | Owner, Admin | `VendorRequest` | Creates a vendor; a non-zero opening balance is posted to the vendor ledger. |
| GET | `/vendors/{vendorId}` | any member |  |  |
| PUT | `/vendors/{vendorId}` | Owner, Admin | `VendorRequest` |  |
| DELETE | `/vendors/{vendorId}` | Owner, Admin |  | Archives the vendor (history is kept). |
| GET | `/vendors/{vendorId}/ledger` | Owner, Admin | `?from&to` | Vendor ledger ?from&to with opening, running and closing payable. |
| GET | `/vendors/{vendorId}/payments` | Owner, Admin |  |  |
| POST | `/vendors/{vendorId}/payments` | Owner, Admin | `VendorPaymentRequest` | *idempotent* Pays the vendor: vendor ledger debit + cashbook outflow. Supports Idempotency-Key. |

#### Material Bills — `/material-bills`

Draft → review → post (confirm total) → void / returns. net = gross + freight + loading + other − returns + adjustment + rounding.

| Method | Path | Access | Body / query | Notes |
|---|---|---|---|---|
| GET | `/material-bills` | any member | `?projectId&vendorId&from&to&status&search&page&pageSize` | ?projectId=&vendorId=&from=&to=&status=&search=&page=&pageSize= |
| POST | `/material-bills` | Owner, Admin, Supervisor | `MaterialBillRequest` | Creates a draft bill (manual entry). Zero-rate lines are allowed; return lines reduce the net. |
| GET | `/material-bills/{billId}` | any member |  |  |
| PUT | `/material-bills/{billId}` | Owner, Admin, Supervisor | `MaterialBillRequest` | Draft or reviewed bills only; editing sends the bill back to Draft. |
| POST | `/material-bills/{billId}/review` | Owner, Admin, Supervisor |  |  |
| POST | `/material-bills/{billId}/post` | Owner, Admin | `PostMaterialBillRequest` | *idempotent* Posts the bill after the user confirms the final total: vendor liability + project material cost. Idempotent. |
| POST | `/material-bills/{billId}/void` | Owner, Admin | `VoidMaterialBillRequest` | Voids a bill; posted bills get audited reversal entries in both ledgers. |
| POST | `/material-bills/{billId}/returns` | Owner, Admin | `MaterialReturnRequest` | *idempotent* Records goods returned after posting: vendor ledger debit + project ledger credit. Supports Idempotency-Key. |
| POST | `/material-bills/{billId}/attachments` | Owner, Admin, Supervisor | multipart: `Files` | *rate:uploads* multipart/form-data: files (bill photos/PDFs) attached to an existing bill. |


#### Captures — `/captures`

Image / PDF / voice capture. Uploads create review drafts; nothing financial is posted until /confirm after review.

| Method | Path | Access | Body / query | Notes |
|---|---|---|---|---|
| GET | `/captures` | Owner, Admin, Supervisor | `?state&mode&projectId&page&pageSize` |  |
| GET | `/captures/{captureId}` | Owner, Admin, Supervisor |  |  |
| POST | `/captures/images` | Owner, Admin, Supervisor | multipart: `Files`, `Target`, `ProjectId`, `VendorId` | *rate:uploads* multipart/form-data: files (jpeg/png/webp/heic, several pages allowed), target (MaterialBill\|Expense), projectId, vendorId. |
| POST | `/captures/pdfs` | Owner, Admin, Supervisor | multipart: `Files`, `Target`, `ProjectId`, `VendorId` | *rate:uploads* multipart/form-data: files (PDF; signature, page count and active content are checked), target, projectId, vendorId. |
| POST | `/captures/voice` | Owner, Admin, Supervisor | multipart: `Audio`, `Transcript`, `Target`, `ProjectId`, `VendorId` | *rate:uploads* multipart/form-data: audio (optional), transcript (optional text), target, projectId, vendorId. One of audio/transcript is required. |
| PUT | `/captures/{captureId}/review` | Owner, Admin, Supervisor | `ReviewCaptureRequest` | Saves the reviewer's edited draft (original extraction is kept alongside). |
| POST | `/captures/{captureId}/confirm` | Owner, Admin | `ConfirmCaptureRequest` | Creates and posts the material bill (confirmedNetAmount must match) or records the expense. Owner/Administrator. |
| POST | `/captures/{captureId}/reject` | Owner, Admin, Supervisor | `RejectCaptureRequest` |  |
| POST | `/captures/{captureId}/reprocess` | Owner, Admin, Supervisor |  | Re-runs OCR / transcript parsing on the stored originals without creating duplicates. |


### 6.4 Cashbook

#### Cash Accounts — `/cash-accounts`

| Method | Path | Access | Body / query | Notes |
|---|---|---|---|---|
| GET | `/cash-accounts` | Owner, Admin |  | Cash, bank and UPI accounts with their current balance. |
| POST | `/cash-accounts` | Owner, Admin | `CashAccountRequest` |  |
| PUT | `/cash-accounts/{accountId}` | Owner, Admin | `CashAccountRequest` |  |


#### Cashbook — `/cashbook`

Cashbook / daybook: actual cash and bank movements in date order.

| Method | Path | Access | Body / query | Notes |
|---|---|---|---|---|
| GET | `/cashbook` | Owner, Admin | `?from&to&accountId` | ?from=&to=&accountId=. Closing = opening + inflows − outflows, per account and in total. |
| POST | `/cashbook/entries` | Owner, Admin | `ManualCashEntryRequest` | *idempotent* Manual entry such as bank charges or interest. Audited. |
| POST | `/cashbook/transfers` | Owner, Admin | `CashTransferRequest` | *idempotent* Moves money between accounts (excluded from profit and loss). |
| POST | `/cashbook/reconcile` | Owner, Admin | `ReconcileRequest` | Marks entries reconciled (or unreconciled) against the bank statement. |


### 6.5 People and payroll

#### Employees — `/employees`

| Method | Path | Access | Body / query | Notes |
|---|---|---|---|---|
| GET | `/employees` | Owner, Admin, Supervisor | `?search&isActive&page&pageSize` |  |
| POST | `/employees` | Owner, Admin | `EmployeeRequest` |  |
| GET | `/employees/{employeeId}` | Owner, Admin, Supervisor |  |  |
| PUT | `/employees/{employeeId}` | Owner, Admin | `EmployeeRequest` | Rate changes apply to future payroll only; generated payments keep their snapshot. |
| DELETE | `/employees/{employeeId}` | Owner, Admin |  | Deactivates and archives the employee. |
| GET | `/employees/{employeeId}/advances` | Owner, Admin |  |  |
| POST | `/employees/{employeeId}/advances` | Owner, Admin | `EmployeeAdvanceRequest` | *idempotent* Pays an advance (cashbook outflow). It is recovered from the next generated payroll. Supports Idempotency-Key. |
| POST | `/employees/{employeeId}/advances/{advanceId}/cancel` | Owner, Admin | `CancelAdvanceRequest` |  |


#### Attendance — `/attendance`

| Method | Path | Access | Body / query | Notes |
|---|---|---|---|---|
| GET | `/attendance` | Owner, Admin, Supervisor | `?from&to&employeeId&projectId&status&page&pageSize` | ?from=&to=&projectId=&employeeId=&status=&page=&pageSize= |
| GET | `/attendance/{attendanceId}` | Owner, Admin, Supervisor |  |  |
| POST | `/attendance` | Owner, Admin, Supervisor | `AttendanceRequest` | One record per employee per date (409 DUPLICATE_RECORD otherwise). Status: FullDay \| HalfDay \| Absent \| Leave. |
| PUT | `/attendance/{attendanceId}` | Owner, Admin, Supervisor | `AttendanceUpdateRequest` | Edits are audited; records in an approved payroll run are locked. |
| POST | `/attendance/bulk` | Owner, Admin, Supervisor | `BulkAttendanceRequest` |  |


#### Payroll — `/payroll`

Weekly payroll: generate (snapshot) → approve → mark each payment paid.

| Method | Path | Access | Body / query | Notes |
|---|---|---|---|---|
| GET | `/payroll/weeks` | Owner, Admin | `?from&to&status&page&pageSize` | Payroll runs overlapping ?from&to (optional status). |
| POST | `/payroll/weeks/generate` | Owner, Admin | `GeneratePayrollRequest` | *idempotent* Generates the run for the week containing weekStart. Re-running adds missing employees only; supports Idempotency-Key. |
| GET | `/payroll/runs/{runId}` | Owner, Admin |  |  |
| POST | `/payroll/runs/{runId}/approve` | Owner, Admin |  | *idempotent* |
| GET | `/payroll/runs/{runId}/pdf` | Owner, Admin |  |  |
| POST | `/payroll/payments/{paymentId}/mark-paid` | Owner, Admin | `MarkPaidRequest` | *idempotent* Pays one employee: cashbook outflow (net) + project labour allocation debits. Idempotent; supports Idempotency-Key. |
| POST | `/payroll/payments/{paymentId}/cancel` | Owner, Admin | `CancelPaymentRequest` |  |
| GET | `/payroll/deductions` | Owner, Admin | `?employeeId&from&to&page&pageSize` |  |
| POST | `/payroll/deductions` | Owner, Admin | `PayrollDeductionRequest` |  |
| PUT | `/payroll/deductions/{deductionId}` | Owner, Admin | `PayrollDeductionRequest` |  |
| DELETE | `/payroll/deductions/{deductionId}` | Owner, Admin |  |  |


### 6.6 Vehicles, assets and expenses

#### Vehicles — `/vehicles`

| Method | Path | Access | Body / query | Notes |
|---|---|---|---|---|
| GET | `/vehicles` | Owner, Admin | `?search&status&page&pageSize` |  |
| POST | `/vehicles` | Owner, Admin | `VehicleRequest` |  |
| GET | `/vehicles/{vehicleId}` | Owner, Admin |  |  |
| PUT | `/vehicles/{vehicleId}` | Owner, Admin | `VehicleRequest` |  |
| GET | `/vehicles/{vehicleId}/transactions` | Owner, Admin | `?from&to` | Transactions ?from&to with income, expenses by category and margin (income − expenses). |
| POST | `/vehicles/{vehicleId}/transactions` | Owner, Admin | `VehicleTransactionRequest` | *idempotent* Income (cashbook inflow) or expense (cashbook outflow, plus project debit when projectId is set). Supports Idempotency-Key. |
| PUT | `/vehicles/{vehicleId}/transactions/{transactionId}` | Owner, Admin | `VehicleTransactionRequest` | Corrects a transaction: earlier postings are reversed and the new values posted. |
| DELETE | `/vehicles/{vehicleId}/transactions/{transactionId}` | Owner, Admin | `?reason` |  |


#### Assets And Expenses — `/assets-and-expenses`

Equipment/tools (Asset), administration (Overhead) and project site costs (SiteExpense).

| Method | Path | Access | Body / query | Notes |
|---|---|---|---|---|
| GET | `/assets-and-expenses` | any member | `?kind&category&from&to&projectId&status&search&page&pageSize` | ?kind=&category=&from=&to=&projectId=&status=&search=&page=&pageSize= |
| GET | `/assets-and-expenses/{expenseId}` | any member |  |  |
| POST | `/assets-and-expenses` | Owner, Admin | `AssetExpenseRequest` | *idempotent* Posts a cashbook outflow (or vendor liability) and, if a project is set, a project site-expense debit. Supports Idempotency-Key. |
| PUT | `/assets-and-expenses/{expenseId}` | Owner, Admin | `AssetExpenseRequest` | Corrects the record by reversing its postings and posting the new values. |
| DELETE | `/assets-and-expenses/{expenseId}` | Owner, Admin | `?reason` | Voids (soft-deletes) the record with audited reversals. |


### 6.7 Settlement, reports, exports, files and audit

#### Settlements — `/settlements`

| Method | Path | Access | Body / query | Notes |
|---|---|---|---|---|
| GET | `/settlements/{settlementId}` | Owner, Admin |  |  |
| POST | `/settlements/{settlementId}/finalize` | Owner, Admin |  | *idempotent* Locks the snapshot, renders the PDF certificate and closes the project. Idempotent; supports Idempotency-Key. |
| GET | `/settlements/{settlementId}/pdf` | Owner, Admin |  | The closing certificate (available after finalize). |


#### Reports — `/reports`

All reports take ?from=YYYY-MM-DD&to=YYYY-MM-DD (default: current month in the business timezone) and state their filters and inclusions.

| Method | Path | Access | Body / query | Notes |
|---|---|---|---|---|
| GET | `/reports/dashboard` | Owner, Admin | `?from&to&projectId&vendorId&employeeId&vehicleId&accountId` |  |
| GET | `/reports/projects/{projectId}/statement` | any member | `?from&to&projectId&vendorId&employeeId&vehicleId&accountId` |  |
| GET | `/reports/vendors/{vendorId}/statement` | Owner, Admin | `?from&to&projectId&vendorId&employeeId&vehicleId&accountId` |  |
| GET | `/reports/payroll` | Owner, Admin | `?from&to&projectId&vendorId&employeeId&vehicleId&accountId` | ?from&to&employeeId |
| GET | `/reports/vehicles` | Owner, Admin | `?from&to&projectId&vendorId&employeeId&vehicleId&accountId` | ?from&to&vehicleId&projectId |
| GET | `/reports/cashbook` | Owner, Admin | `?from&to&projectId&vendorId&employeeId&vehicleId&accountId` | ?from&to&accountId |
| GET | `/reports/profit-loss` | any member | `?from&to&projectId&vendorId&employeeId&vehicleId&accountId` | ?from&to&projectId. Business-wide when projectId is omitted (Owner/Administrator). |


#### Exports — `/exports`

| Method | Path | Access | Body / query | Notes |
|---|---|---|---|---|
| POST | `/exports` | any member | `ExportRequest` | *idempotent, rate:exports* Generates a whitelisted report as pdf, xlsx or csv. The result carries a short-lived download URL. Supports Idempotency-Key. |
| GET | `/exports` | any member | `?page&pageSize` |  |
| GET | `/exports/{exportId}` | any member |  | Status and a fresh signed download URL (until the export expires). |


#### Shares — `/shares`

| Method | Path | Access | Body / query | Notes |
|---|---|---|---|---|
| GET | `/shares` | Owner, Admin |  |  |
| POST | `/shares` | Owner, Admin | `ShareRequest` | Expiring link (1–168 h, default 24) to an export or attachment. Never permanent. |
| DELETE | `/shares/{shareId}` | Owner, Admin |  | Revokes the link immediately. |


#### Shared — `/shared`

Anonymous download through a share link (signed, expiring, revocable).

| Method | Path | Access | Body / query | Notes |
|---|---|---|---|---|
| GET | `/shared/{token}` | anonymous |  |  |


#### Files — `/files`

Private files are served only here: with a valid bearer token for the owning business, or a short-lived signed token.

| Method | Path | Access | Body / query | Notes |
|---|---|---|---|---|
| GET | `/files/{fileId}/info` | any member |  |  |
| GET | `/files/{fileId}` | anonymous | `?token` |  |


#### Audit — `/audit`

| Method | Path | Access | Body / query | Notes |
|---|---|---|---|---|
| GET | `/audit` | Owner, Admin | `?entityType&entityId&action&fromUtc&toUtc&page&pageSize` | ?entityType=&entityId=&action=&fromUtc=&toUtc=&page=&pageSize= |

