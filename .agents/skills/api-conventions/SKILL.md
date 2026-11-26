---
name: api-conventions
description: >-
  Request/response envelopes, validation, JSON and multipart form-data, authentication/authorization,
  middleware, and security conventions for the WorkLedger .NET API. Use before writing or reviewing
  any controller, filter, middleware, auth, or upload code in HeavenArchitecture.
---

# API conventions

## Envelopes
- Success: `ApiResponse.Ok(dto)` → `{ "data": {...}, "meta": {} }`; lists: `ApiResponse.Paged(page)`
  → `meta.page/pageSize/totalCount/totalPages`.
- Errors are produced only by `Api/Middleware/ExceptionHandlingMiddleware.cs` mapping domain exceptions
  to codes: `UNAUTHENTICATED` 401, `FORBIDDEN` 403, `NOT_FOUND` 404, `VALIDATION_ERROR` 400 (with
  `fields`), `BUSINESS_RULE_VIOLATION` 400, `FILE_UPLOAD_FAILED` 400, `GOOGLE_NOT_CONFIGURED` 400,
  `CONFLICT`/`DUPLICATE_RECORD`/`INVALID_STATE`/`PROJECT_CLOSED`/`IDEMPOTENCY_CONFLICT` 409,
  `RATE_LIMITED` 429, `PROCESSING_FAILED` 502, `INTERNAL_ERROR` 500. Every error includes `traceId`.
  To add a code: add an exception in `Domain/Exceptions`, map it in the middleware, and document it in
  `docs/api/endpoints.md`.

## Accepting input
- **JSON**: `sealed record` request types in the feature's Contracts file + `AbstractValidator<T>`.
  `ValidationFilter` runs model-binding errors and validators for every action argument and returns 400;
  `ApiBehaviorOptions.SuppressModelStateInvalidFilter` stays true.
- **Query strings**: `[FromQuery] SomeQuery query` where `SomeQuery : PagingQuery`. Enums bind by
  name, dates as `yyyy-MM-dd`.
- **multipart/form-data**: `[Consumes("multipart/form-data")]` and `[FromForm] SomeForm form` (class
  with `List<IFormFile> Files` or `IFormFile?` plus scalar properties). Buffer `IFormFile` into a
  `MemoryStream`, wrap in `Application.Common.FileUpload`, and hand to a service. Validation of content
  type, size (`Storage:MaxUploadBytes`, 25 MB), file count (`MaxFilesPerRequest`), magic bytes, and PDF
  page count/active content happens in `AttachmentService`. Apply `[EnableRateLimiting("uploads")]`.
- Optional bodies: declare the parameter nullable (`XRequest? request`) and substitute a default in
  the controller.

## Authentication and authorization
- JWT bearer configured in `Program.cs` (`MapInboundClaims = false`; claims `sub`, `email`, `name`,
  `bid`, `role`). `HttpCurrentUser` exposes them as `ICurrentUser`; it also implements
  `ICurrentUserOverride` for signed anonymous flows.
- `[Authorize]` on every controller class. Policies (`Api/Security/Policies.cs`): `OwnerOnly`,
  `ManageOperations` (Owner/Administrator), `SiteWork` (+SiteSupervisor). Reads need no policy, but
  project-scoped data goes through `ProjectAccessService` so SiteSupervisor/Viewer only reach assigned
  projects (404 otherwise). Add a new policy there rather than inline role strings.
- 401/403 responses from the JWT handler are rewritten into the error envelope in `JwtBearerEvents`
  (`OnChallenge`, `OnForbidden`).
- Refresh tokens: opaque, hashed (`ITokenService.Hash`), rotated on every refresh, family revoked on
  reuse (`AuthService.RefreshAsync`). Logout revokes.
- Google sign-in: `AddGoogle` with an External cookie; `/auth/google/start` → `/auth/google/callback`
  (middleware) → `/auth/google/complete`; returns `GOOGLE_NOT_CONFIGURED` until
  `Authentication:Google:ClientId/ClientSecret` exist. Links only existing members by verified email.
- Anonymous access is limited to: `/api/v1/auth/*` (rate limited `auth`/`password`), `/health/live`,
  `/health/ready`, `/health`, `/api/v1/files/{id}?token=`, `/api/v1/shared/{token}`. Signed tokens
  come from `ISignedUrlService` (HMAC, expiring); verify before `ICurrentUserOverride.SetContext`.

## Middleware and filter order (`Program.cs`)
`UseForwardedHeaders` → `ExceptionHandlingMiddleware` → Swagger (Development) → optional
`UseHttpsRedirection` (`Security:HttpsRedirect`) → `UseCors` → `UseRateLimiter` →
`UseAuthentication` → `UseAuthorization` → endpoints. New middleware goes after exception handling
and before CORS unless it must see the principal (then after authorization). Prefer action filters
(`Api/Filters`) for per-endpoint concerns such as `[Idempotent]`.

## Security checklist for every change
- `BusinessId` from `ICurrentUser`, never from the request. Queries rely on the global filter;
  `IgnoreQueryFilters()` only in background jobs with explicit tenant handling.
- No secrets in code or appsettings (except dev placeholders). Never log tokens, passwords, bodies of
  financial payloads, or file contents.
- Validate every input (FluentValidation) and every referenced id. Reject negative money. Use `Money.Round`.
- Destructive or money-changing actions: `[Idempotent]`, transaction, `LedgerPostingService` (reversals,
  never edits), audit event with reason.
- Files: whitelist content types, check magic bytes, cap size, store outside web root, serve through
  signed links only.
- Keep CORS to configured origins; keep rate limits on auth, password, uploads, and exports.
